using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinCrashDoctor
{
    /// <summary>
    /// --ui-selftest &lt;out.txt&gt;: accessibility and keyboard checks on the real window (phase 7 regressions).
    /// Contrast of every text / surface pair of both palettes (WCAG AA 4.5:1), an accessible name on every button
    /// of every page, keyboard shortcuts, clickable cards exposed as buttons (Invoke / ExpandCollapse), and the
    /// pseudo-locale keeping placeholders and plural labels intact. Settings are read-only. Exit code = failures.
    /// </summary>
    public partial class MainWindow
    {
        public static int RunUiSelfTest(string outPath)
        {
            Localizer.ReadOnlySettings = true;
            WindowShell.ForceSolidBackground = true;
            AppSettings saved = Localizer.LoadSettings();
            saved.Language = (int)AppLang.EN;
            Localizer.Current = AppLang.EN;
            int failures = 0;

            var app = new Application();
            var win = new MainWindow(saved);
            win.Loaded += async (s, e) =>
            {
                var sb = new StringBuilder();
                try
                {
                    await Task.Delay(500);
                    failures = await win.UiChecks(sb);
                }
                catch (Exception ex)
                {
                    failures++;
                    sb.AppendLine("[FAIL] exception: " + ex);
                }
                sb.AppendLine(failures == 0 ? "CONFORME" : failures + " ÉCHEC(S)");
                File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
                Environment.Exit(failures);
            };
            app.Run(win);
            return failures;
        }

        private async Task<int> UiChecks(StringBuilder sb)
        {
            int bad = 0;
            Action<string, bool> expect = (label, ok) => { if (!ok) bad++; sb.AppendLine((ok ? "[OK]   " : "[FAIL] ") + label); };

            // ---- First scan: the result-dependent buttons stay hidden until it ends (slow PCs, CI runners)
            if (_lastResult == null)
            {
                expect("Pendant la 1re analyse : boutons du résumé masqués", _heroButtons.Visibility != Visibility.Visible);
                var early = new List<string>();
                UpdateLayout();
                CollectNameless(this, early, "accueil-analyse", new int[1]);
                expect("Pendant la 1re analyse : aucun contrôle sans nom" + (early.Count > 0 ? " : " + string.Join(", ", early.Distinct()) : ""), early.Count == 0);
            }
            else
                sb.AppendLine("[SKIP] analyse déjà finie au démarrage du test : état « pendant l'analyse » non vérifié");
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while ((_lastResult == null || _scanInProgress) && waited.Elapsed.TotalSeconds < 120) await Task.Delay(250);
            expect("1re analyse terminée (" + (int)waited.Elapsed.TotalSeconds + " s)", _lastResult != null && !_scanInProgress);
            expect("Après l'analyse : boutons du résumé affichés", _heroButtons.Visibility == Visibility.Visible);
            await Settle();

            // ---- Focus ring: for the keyboard only, a click must not leave one
            SwitchTab(0);
            await Settle();
            Activate();
            var ringOn = _navButtons[0];
            ringOn.Focus();
            await Settle();
            var ring = ringOn.Template.FindName("Focus", ringOn) as Border;
            if (ring == null || !ringOn.IsKeyboardFocused) sb.AppendLine("[SKIP] Contour de focus : la fenêtre n'a pas le clavier");
            else
            {
                var source = PresentationSource.FromVisual(this);
                Action click = () => ringOn.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent });
                Action tab = () => ringOn.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, 0, System.Windows.Input.Key.Tab) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                click();
                bool clicked = ring.Visibility == Visibility.Visible;
                tab();
                bool tabbed = ring.Visibility == Visibility.Visible;
                click();
                expect("Contour de focus : absent après un clic, présent au clavier", !clicked && tabbed && ring.Visibility != Visibility.Visible);
            }

            // ---- Stability chart: the tooltip sits over the hovered day's point and follows it
            SwitchTab(0);
            await Settle();
            var tip = _stabilityChart.ToolTip as ToolTip;
            var placed = new List<string>();
            bool follows = tip != null && _stabilityChart.ActualWidth > 0;
            if (follows)
            {
                double lastX = double.NaN;
                foreach (int day in new[] { 9, 20 })
                {
                    _stabilityChart.SetHover(day);
                    tip.IsOpen = true;
                    await Settle();
                    Point pt = _stabilityChart.PointToScreen(_stabilityChart.HoverPoint);
                    Point tipTop = tip.PointToScreen(new Point(tip.ActualWidth / 2, 0));
                    Point tipBottom = tip.PointToScreen(new Point(tip.ActualWidth / 2, tip.ActualHeight));
                    bool centred = Math.Abs(tipTop.X - pt.X) <= 2;
                    bool clear = tipBottom.Y <= pt.Y || tipTop.Y >= pt.Y;   // above the point, or below it near the top of the screen
                    placed.Add("jour " + day + " : écart " + (tipTop.X - pt.X).ToString("0.#") + " px");
                    follows &= tip.IsOpen && centred && clear && (double.IsNaN(lastX) || tipTop.X > lastX + 20);
                    lastX = tipTop.X;
                }
                tip.IsOpen = false;
            }
            expect("Graphe de stabilité : infobulle centrée sur le point survolé et qui le suit (" + string.Join(", ", placed) + ")", follows);

            // ---- Stability chart: a day with a crash opens it, whatever its place in the list
            int crashDay = _stabilityChart.Days.FindIndex(d => d.Main != null);
            if (crashDay < 0) sb.AppendLine("[SKIP] Graphe de stabilité : aucun crash sur 30 jours, clic sur un jour non testé");
            else
            {
                foreach (int day in new[] { crashDay, _stabilityChart.Days.FindLastIndex(d => d.Main != null) })
                {
                    SwitchTab(TabHome);
                    await Settle();
                    var d = _stabilityChart.Days[day];
                    _stabilityChart.SetHover(day);
                    bool hand = _stabilityChart.Cursor == Cursors.Hand && _stabilityChart.DayAt(_stabilityChart.HoverPoint.X) == day;
                    _stabilityChart.Choose(day);
                    await Settle();
                    var opened = _crashEntries.FirstOrDefault(c => c.Key == _selectedCrashKey);
                    var line = _crashListPanel.Children.OfType<ClickableCard>().FirstOrDefault(r => (r.Tag as string) == _selectedCrashKey);
                    var list = _crashListPanel.Parent as ScrollViewer;
                    double y = line != null && list != null ? line.TranslatePoint(new Point(0, 0), list).Y : double.NaN;
                    expect("Graphe de stabilité : le jour du " + d.Date.ToString("dd/MM") + " ouvre son crash, visible dans la liste",
                        hand && _activeTab == TabCrashes && opened != null && opened.Time.Date == d.Date && opened.Category == d.Main.Category
                        && _crashDrawer.Visibility == Visibility.Visible && y >= -1 && y + line.ActualHeight <= list.ActualHeight + 1);
                }
                int quiet = _stabilityChart.Days.FindIndex(d => d.Main == null);
                if (quiet >= 0)
                {
                    SwitchTab(TabHome);
                    _stabilityChart.SetHover(quiet);
                    _stabilityChart.Choose(quiet);
                    expect("Graphe de stabilité : un jour sans crash n'ouvre rien", _activeTab == TabHome && _stabilityChart.Cursor != Cursors.Hand);
                }
                SwitchTab(TabHome);
                await Settle();
            }

            // ---- Hardware › GPU curve (only on a PC with MSI Afterburner and an NVIDIA card)
            if (await OpenGpuCurveForCapture())
            {
                ShowGpuCurveProfileForCapture(null);
                await Settle();
                VfCurveChart vc = GpuCurveChartForTest;
                var vtip = vc != null ? vc.ToolTip as ToolTip : null;
                bool ok = vc != null && vtip != null && vc.ActualWidth > 0 && vc.Count > 10;
                string gap = "";
                if (ok)
                {
                    vc.SetHover(vc.Count - 20);
                    vtip.IsOpen = true;
                    await Settle();
                    Point pt = vc.PointToScreen(vc.HoverPoint);
                    Point top = vtip.PointToScreen(new Point(vtip.ActualWidth / 2, 0));
                    gap = (top.X - pt.X).ToString("0.#") + " px";
                    ok = vtip.IsOpen && Math.Abs(top.X - pt.X) <= 2 && !string.IsNullOrEmpty(AutomationProperties.GetName(vc));
                    vtip.IsOpen = false;
                }
                expect("Courbe GPU : onglet ouvert, graphe nommé, infobulle sur le point survolé (" + gap + ")", ok);
                SwitchHealthSubTab(0);
            }
            else sb.AppendLine("[SKIP] Courbe GPU : pas de MSI Afterburner avec une carte NVIDIA sur ce PC");

            // ---- Investigation: "one by one" only when there are several leads
            string caseTitle, oneLead, twoLeads;
            InvestigationTexts(InvestigationSelfTest.WithLeads("mpo"), out caseTitle, out oneLead);
            InvestigationTexts(InvestigationSelfTest.WithLeads("mpo", "shader_cache"), out caseTitle, out twoLeads);
            expect("Enquête : une seule piste, pas de « une par une »", oneLead == Localizer.S("investigation.one_lead_body") && twoLeads == Localizer.S("investigation.leads_body") && oneLead != twoLeads);

            // ---- Sentinel notifications
            var turns = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            DateTime t0 = DateTime.UtcNow;
            expect("Sentinelle : une notification par application et par heure",
                TraySentinel.TakeAppTurn(turns, "jeu.exe", t0) && !TraySentinel.TakeAppTurn(turns, "JEU.exe", t0.AddMinutes(20))
                && TraySentinel.TakeAppTurn(turns, "autre.exe", t0.AddMinutes(20)) && TraySentinel.TakeAppTurn(turns, "jeu.exe", t0.AddMinutes(61)));
            Func<CrashCategory, int, CrashEntry> crash = (cat, minutesAgo) => new CrashEntry
                { Event = new CrashEventItem { Category = cat, Timestamp = DateTime.Now.AddMinutes(-minutesAgo), CodeOrId = cat + "" + minutesAgo, SummaryFr = "", SummaryEn = "" } };
            var some = new List<CrashEntry> { crash(CrashCategory.HardwareWhea, 1), crash(CrashCategory.AppCrash, 2), crash(CrashCategory.BSOD, 5), crash(CrashCategory.UnexpectedReboot, 90) };
            var keys = some.Select(c => c.Key).ToList();
            expect("Sentinelle : au démarrage, seul le dernier écran bleu ou arrêt imprévu est annoncé",
                PcCrashToAnnounce(some, keys, 0) == some[2]
                && PcCrashToAnnounce(some, keys, DateTime.UtcNow.Ticks) == null
                && PcCrashToAnnounce(some, new List<string>(), 0) == null);
            expect("Sentinelle : première phrase de l'explication",
                FirstSentence("La carte a cessé de répondre. Causes possibles : le pilote.", 170) == "La carte a cessé de répondre."
                && FirstSentence("nvlddmkm.sys a planté. Suite", 170) == "nvlddmkm.sys a planté." && FirstSentence(new string('a', 300), 170).Length == 170);

            string link = WindowsToast.LinkFor("nav:crash:evu|638|Crash c0000005");
            expect("Notification : le lien ramène au crash, et rien d'autre qu'une page de l'app n'est accepté",
                WindowsToast.CommandOf(link) == "nav:crash:evu|638|Crash c0000005" && WindowsToast.CommandOf("byeblue:--undo") == null
                && WindowsToast.CommandOf("https://exemple.fr") == null && WindowsToast.Xml("A & <B>", "\"", null).Contains("A &amp; &lt;B&gt;"));

            // ---- Contrast (WCAG 2.1 AA: 4.5:1 for text)
            AppThemeMode keep = ThemeManager.CurrentMode;
            foreach (AppThemeMode mode in new[] { AppThemeMode.Dark, AppThemeMode.Light })
            {
                ThemeManager.ApplyTheme(this, mode);
                var low = new List<string>();
                string[] surfaces = { "BgShell", "BgLayer", "BgCard", "BgSubtle", "ToastBg" };
                foreach (string fg in new[] { "TextPrimary", "TextSecondary", "TextMuted", "AccentText" })
                    foreach (string bg in surfaces) CheckPair(fg, bg, low);
                foreach (string tone in new[] { "Success", "Warn", "Danger" })
                {
                    CheckPair(tone + "Fg", tone + "SoftBg", low);
                    CheckPair(tone + "Fg", "BgCard", low);
                }
                CheckPair("AccentText", "AccentSoftBg", low);
                CheckPair("OnAccent", "Accent", low);
                expect("Contraste " + mode + " ≥ 4,5:1 (texte, statuts, boutons)" + (low.Count > 0 ? " : " + string.Join(", ", low) : ""), low.Count == 0);
            }
            ThemeManager.ApplyTheme(this, keep);

            // ---- Contrast theme palette (system colours, forced): applied and reverted
            ThemeManager.ForceHighContrast = true;
            ThemeManager.ApplyTheme(this, keep);
            Brush hcText = Resources["TextMuted"] as Brush;
            expect("Thème contrasté : couleurs système appliquées", ThemeManager.HighContrastApplied && hcText == SystemColors.WindowTextBrush);
            ThemeManager.ForceHighContrast = false;
            ThemeManager.ApplyTheme(this, keep);
            expect("Thème contrasté : palette normale rétablie", !ThemeManager.HighContrastApplied && Resources["TextMuted"] != SystemColors.WindowTextBrush);

            // ---- Accessible names: every visible button on every page
            var nameless = new List<string>();
            var seen = new int[1];
            for (int tab = 0; tab < NavCount; tab++)
            {
                SwitchTab(tab);
                await Settle();
                CollectNameless(this, nameless, "tab" + tab, seen);
            }
            SwitchTab(TabHardware);
            for (int sub = 1; sub <= 3; sub++) // conflicts, system, drivers
            {
                SwitchHealthSubTab(sub);
                await Settle();
                CollectNameless(this, nameless, "hw" + sub, seen);
            }
            SwitchHealthSubTab(0);
            SwitchTab(TabCrashes);
            SwitchCrashSubTab(true);
            await Settle();
            CollectNameless(this, nameless, "guide", seen);
            SwitchCrashSubTab(false);
            expect("Nom accessible sur chaque bouton, liste, curseur visible (" + seen[0] + " vérifiés)" + (nameless.Count > 0 ? " : " + string.Join(", ", nameless.Distinct().Take(12)) : ""), nameless.Count == 0);

            // ---- Keyboard shortcuts
            SwitchTab(TabHome);
            bool used = HandleShortcut(Key.D4, ModifierKeys.Control);
            expect("Ctrl+4 ouvre Matériel", used && _activeTab == TabHardware);
            used = HandleShortcut(Key.NumPad7, ModifierKeys.Control);
            expect("Ctrl+7 (pavé numérique) ouvre Paramètres", used && _activeTab == TabSettings);
            expect("Ctrl+8 n'est pas utilisé", !HandleShortcut(Key.D8, ModifierKeys.Control) && _activeTab == TabSettings);
            expect("Alt+1 n'est pas utilisé", !HandleShortcut(Key.D1, ModifierKeys.Alt));
            HandleShortcut(Key.D3, ModifierKeys.Control);
            await Settle();

            // ---- Yes / No questions: named buttons, default answer focused, Yes / No / Escape give the right answer
            foreach (bool defaultYes in new[] { true, false })
                foreach (string answer in new[] { "yes", "no", "escape" })
                {
                    string seenInDialog = "";
                    Task probe = ProbeConfirm(answer, defaultYes, r => seenInDialog = r);
                    bool result = Confirm("Title?\n\nBody", warning: false, defaultYes: defaultYes);
                    await probe;
                    expect("Question (" + (defaultYes ? "Oui" : "Non") + " par défaut), réponse " + answer + (seenInDialog.Length > 0 ? " : " + seenInDialog : ""),
                        seenInDialog.Length == 0 && result == (answer == "yes") && _dialogScrim.Visibility != Visibility.Visible);
                }

            // ---- Crash rows: buttons for UI Automation, Invoke selects, Esc closes the panel
            var rows = _crashListPanel.Children.OfType<ClickableCard>().ToList();
            if (rows.Count >= 2)
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(rows[1]);
                var invoke = peer != null ? peer.GetPattern(PatternInterface.Invoke) as IInvokeProvider : null;
                expect("Ligne de crash : type Bouton + nom", peer != null && peer.GetAutomationControlType() == AutomationControlType.Button && !string.IsNullOrEmpty(peer.GetName()));
                string target = rows[1].Tag as string;
                if (invoke != null) invoke.Invoke();
                expect("Ligne de crash : Invoke sélectionne le crash", target != null && _selectedCrashKey == target);
                expect("Ligne de crash : panneau de détail ouvert", _crashDrawer.Visibility == Visibility.Visible);
                expect("Échap ferme le panneau de détail", HandleShortcut(Key.Escape, ModifierKeys.None) && _crashDrawer.Visibility != Visibility.Visible);
                expect("Échap sans panneau ouvert n'est pas utilisé", !HandleShortcut(Key.Escape, ModifierKeys.None));
            }
            else
                sb.AppendLine("[SKIP] moins de 2 crashs sur ce PC : lignes de crash non testées");

            // ---- Knowledge-base cards: expandable for UI Automation
            RenderKnowledgeBase();
            var kb = _guideListPanel.Children.OfType<ClickableCard>().ToList();
            expect("Base de connaissances : cartes cliquables", kb.Count > 0);
            if (kb.Count >= 2)
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(kb[1]);
                var ec = peer != null ? peer.GetPattern(PatternInterface.ExpandCollapse) as IExpandCollapseProvider : null;
                expect("Carte : motif Développer / Réduire, réduite au départ", ec != null && ec.ExpandCollapseState == ExpandCollapseState.Collapsed);
                if (ec != null)
                {
                    ec.Expand();
                    expect("Carte : Expand l'ouvre", ec.ExpandCollapseState == ExpandCollapseState.Expanded && kb[1].Expanded == true);
                    ec.Collapse();
                    expect("Carte : Collapse la referme", ec.ExpandCollapseState == ExpandCollapseState.Collapsed);
                }
            }

            // ---- Pseudo-locale: placeholders and plural labels kept
            string ps = Localizer.PseudoText("one: {0} crash | other: {0} crashes");
            expect("Pseudo-langue : {0} et catégories de pluriel intacts (" + ps + ")",
                ps.StartsWith("one: [", StringComparison.Ordinal) && ps.Contains("| other: [") && ps.Split(new[] { "{0}" }, StringSplitOptions.None).Length == 3);
            string pg = Localizer.PseudoText("✓ Applied");
            string glyph, rest;
            expect("Pseudo-langue : préfixe d'icône conservé en tête", Glyph.TrySplitLegacyPrefix(pg, out glyph, out rest) && rest.StartsWith("[", StringComparison.Ordinal));

            return bad;
        }

        private void CheckPair(string fgKey, string bgKey, List<string> low)
        {
            var fg = Resources[fgKey] as SolidColorBrush;
            var bg = Resources[bgKey] as SolidColorBrush;
            if (fg == null || bg == null) { low.Add(fgKey + "/" + bgKey + " absent"); return; }
            // Translucent layers: window, veil, content layer, card, then the surface itself. The window is the solid colour, or
            // the acrylic at its worst: over a black desktop in light mode, over a white one in dark mode.
            foreach (Color behind in new[] { ((SolidColorBrush)Resources["BgShell"]).Color, ThemeManager.IsDark ? Color.FromRgb(0x33, 0x33, 0x33) : Color.FromRgb(0xD6, 0xD6, 0xD6) })
            {
                Color window = Over(((SolidColorBrush)Resources["BgVeil"]).Color, behind);
                Color layer = Over(((SolidColorBrush)Resources["BgLayer"]).Color, window);
                Color card = Over(((SolidColorBrush)Resources["BgCard"]).Color, layer);
                Color back = bgKey == "BgShell" ? window : bgKey == "BgLayer" ? layer : bgKey == "BgCard" ? card : Over(bg.Color, card);
                double r = Contrast(fg.Color, back);
                if (r < 4.5) low.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}/{1} {2:0.00}", fgKey, bgKey, r));
            }
        }

        private static Color Over(Color top, Color under)
        {
            double a = top.A / 255.0;
            Func<byte, byte, byte> mix = (t, u) => (byte)Math.Round(t * a + u * (1 - a));
            return Color.FromRgb(mix(top.R, under.R), mix(top.G, under.G), mix(top.B, under.B));
        }

        internal static double Contrast(Color a, Color b)
        {
            double la = RelLum(a), lb = RelLum(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static double RelLum(Color c)
        {
            Func<byte, double> ch = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B);
        }

        /// <summary>Checks the question opened by Confirm, then answers it. Reports what is wrong ("" = nothing).</summary>
        private async Task ProbeConfirm(string answer, bool defaultYes, Action<string> report)
        {
            await Task.Delay(400);   // Confirm blocks its caller, not the dispatcher
            Window dlg = OwnedWindows.Cast<Window>().FirstOrDefault(w => w.IsVisible);
            if (dlg == null) { report("fenêtre absente"); return; }
            var wrong = new List<string>();
            CollectNameless(dlg, wrong, "question", new int[1]);
            var buttons = new List<Button>();
            CollectButtons(dlg, buttons);
            Button yes = buttons.FirstOrDefault(b => !b.IsCancel), no = buttons.FirstOrDefault(b => b.IsCancel);
            if (buttons.Count != 2 || yes == null || no == null) wrong.Add("boutons : " + buttons.Count);
            else
            {
                if (yes.IsDefault != defaultYes || no.IsDefault == defaultYes) wrong.Add("bouton par défaut");
                if (FocusManager.GetFocusedElement(dlg) != (defaultYes ? yes : no)) wrong.Add("focus");
                if (_dialogScrim.Visibility != Visibility.Visible) wrong.Add("fond non assombri");
            }
            report(string.Join(", ", wrong));
            if (answer == "escape" || yes == null || no == null)
            {
                // Escape reaches IsCancel buttons through the access key of the window, as a real key press does.
                System.Windows.Input.AccessKeyManager.ProcessKey(PresentationSource.FromVisual(dlg), "\x001B", false);
                await Task.Delay(50);
                if (dlg.IsVisible) { report("Échap sans effet"); dlg.Close(); }
                return;
            }
            ((IInvokeProvider)new ButtonAutomationPeer(answer == "yes" ? yes : no).GetPattern(PatternInterface.Invoke)).Invoke();
        }

        private static void CollectButtons(DependencyObject root, List<Button> found)
        {
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(root); i < n; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is Button) found.Add((Button)child);
                else CollectButtons(child, found);
            }
        }

        /// <summary>Visible, enabled-or-not buttons whose UI Automation name is empty.</summary>
        private static void CollectNameless(DependencyObject root, List<string> found, string where, int[] seen)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                var fe = child as FrameworkElement;
                if (fe != null && fe.Visibility != Visibility.Visible) continue;
                // Buttons, drop-down lists, sliders and secret fields: anything the user operates.
                var btn = (child is System.Windows.Controls.Primitives.ButtonBase || child is ComboBox || child is Slider || child is PasswordBox) ? (Control)child : null;
                if (btn != null && btn.IsVisible && btn.Focusable && !(btn.TemplatedParent is Control))
                {
                    seen[0]++;
                    var peer = UIElementAutomationPeer.CreatePeerForElement(btn);
                    if (peer == null || string.IsNullOrWhiteSpace(peer.GetName()))
                        {
                        var lb = AutomationProperties.GetLabeledBy(btn) as TextBlock;
                        found.Add(where + ":" + btn.GetType().Name + "(" + Describe(btn is ContentControl ? ((ContentControl)btn).Content : null) + (lb != null ? ", libellé « " + lb.Text + " »" : "") + ")");
                    }
                }
                CollectNameless(child, found, where, seen);
            }
        }

        private static string Describe(object content)
        {
            var s = content as string;
            if (s != null) return "\"" + s + "\"";
            var tb = content as TextBlock;
            if (tb != null) return "glyph U+" + (tb.Text.Length > 0 ? ((int)tb.Text[0]).ToString("X4") : "");
            return content == null ? "vide" : content.GetType().Name;
        }

        private async Task Settle()
        {
            UpdateLayout();
            await Task.Delay(250);
            UpdateLayout();
        }
    }
}
