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
            bool follows = false, disturbed = true;
            // Someone using the PC meanwhile (window moved, or another one clicked: Windows then closes tooltips) says nothing
            // about the app: measured again, up to three times.
            for (int attempt = 0; attempt < 3 && disturbed && tip != null && _stabilityChart.ActualWidth > 0; attempt++)
            {
                placed.Clear();
                Activate();
                await Settle();
                bool left = !IsActive;
                EventHandler note = (s, e) => left = true;
                Deactivated += note;
                LocationChanged += note;
                follows = true;
                double lastX = double.NaN;
                foreach (int day in new[] { 9, 20 })
                {
                    _stabilityChart.SetHover(day);
                    tip.IsOpen = true;
                    await Settle();
                    if (!tip.IsOpen || PresentationSource.FromVisual(tip) == null) { follows = false; placed.Add("jour " + day + " : fermée"); break; }
                    Point pt = _stabilityChart.PointToScreen(_stabilityChart.HoverPoint);
                    Point tipTop = tip.PointToScreen(new Point(tip.ActualWidth / 2, 0));
                    Point tipBottom = tip.PointToScreen(new Point(tip.ActualWidth / 2, tip.ActualHeight));
                    bool centred = Math.Abs(tipTop.X - pt.X) <= 2;
                    bool clear = tipBottom.Y <= pt.Y || tipTop.Y >= pt.Y;   // above the point, or below it near the top of the screen
                    placed.Add("jour " + day + " : écart " + (tipTop.X - pt.X).ToString("0.#") + " px" + (clear ? "" : ", sur le point"));
                    follows &= centred && clear && (double.IsNaN(lastX) || tipTop.X > lastX + 20);
                    lastX = tipTop.X;
                }
                tip.IsOpen = false;
                Deactivated -= note;
                LocationChanged -= note;
                disturbed = left && !follows;
            }
            if (disturbed && tip != null) sb.AppendLine("[SKIP] Graphe de stabilité : fenêtre déplacée ou quittée pendant les trois mesures de l'infobulle");
            else expect("Graphe de stabilité : infobulle centrée sur le point survolé et qui le suit (" + string.Join(", ", placed) + ")", follows);

            // ---- Tooltips: a long text wraps, it does not run past the window
            var longTip = new ToolTip { Content = string.Join(" ", Enumerable.Repeat("graphics card", 40)), PlacementTarget = _heroBody };
            longTip.IsOpen = true;
            await Settle();
            double tipWidth = longTip.ActualWidth, tipHeight = longTip.ActualHeight;
            longTip.IsOpen = false;
            if (tipWidth <= 0) sb.AppendLine("[SKIP] Infobulle : Windows l'a fermée avant la mesure");
            else expect("Infobulle : un texte long passe à la ligne (" + (int)tipWidth + " × " + (int)tipHeight + " px)", tipWidth <= 420 && tipHeight > 60);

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
                bool vDisturbed = ok;
                for (int attempt = 0; attempt < 3 && vDisturbed; attempt++) // same reason as for the stability chart
                {
                    Activate();
                    await Settle();
                    bool left = !IsActive;
                    EventHandler note = (s, e) => left = true;
                    Deactivated += note;
                    LocationChanged += note;
                    vc.SetHover(vc.Count - 20);
                    vtip.IsOpen = true;
                    await Settle();
                    ok = vtip.IsOpen && PresentationSource.FromVisual(vtip) != null;
                    gap = "fermée";
                    if (ok)
                    {
                        double off = vtip.PointToScreen(new Point(vtip.ActualWidth / 2, 0)).X - vc.PointToScreen(vc.HoverPoint).X;
                        gap = off.ToString("0.#") + " px";
                        ok = Math.Abs(off) <= 2 && !string.IsNullOrEmpty(AutomationProperties.GetName(vc));
                    }
                    vtip.IsOpen = false;
                    Deactivated -= note;
                    LocationChanged -= note;
                    vDisturbed = left && !ok;
                }
                if (vDisturbed) sb.AppendLine("[SKIP] Courbe GPU : fenêtre déplacée ou quittée pendant les trois mesures de l'infobulle");
                else expect("Courbe GPU : onglet ouvert, graphe nommé, infobulle sur le point survolé (" + gap + ")", ok);
                SwitchHealthSubTab(0);
            }
            else sb.AppendLine("[SKIP] Courbe GPU : pas de MSI Afterburner avec une carte NVIDIA sur ce PC");

            // ---- Investigation: "one by one" only when there are several leads
            string caseTitle, oneLead, twoLeads;
            InvestigationTexts(InvestigationSelfTest.WithLeads("mpo"), out caseTitle, out oneLead);
            InvestigationTexts(InvestigationSelfTest.WithLeads("mpo", "shader_cache"), out caseTitle, out twoLeads);
            expect("Enquête : une seule piste, pas de « une par une »", oneLead == Localizer.S("investigation.one_lead_body") && twoLeads == Localizer.S("investigation.leads_body") && oneLead != twoLeads);

            // ---- Investigation: a change made outside Byeblue, dated by hand
            Window ask = BuildPcChangeDialog(new DateTime(2026, 3, 2));
            _cbChangeDay.SelectedIndex = 2;
            expect("Enquête : changement à dater, chaque choix a son texte, aujourd'hui en premier", _cbChangeKind.Items.Cast<string>().Distinct().Count() == PcChange.Kinds.Length
                && !_cbChangeKind.Items.Cast<string>().Any(x => x.Contains("investigation.")) && _cbChangeDay.Items.Count == Investigation.LookBackDays
                && (string)_cbChangeDay.SelectedItem == new DateTime(2026, 2, 28).ToString("D", Localizer.Culture));
            ask.Close();
            var noted = new InvestigationLead { Fix = new RegistryFixItem { Id = "change:1", Title = "CPU" }, State = LeadState.Running, Since = new DateTime(2026, 3, 2), Change = new PcChange { Id = "change:1", Kind = "cpu", Note = "CO -20, 105 W" } };
            expect("Enquête : champ de note nommé et limité, note lue avec le changement", AutomationProperties.GetName(_txtChangeNote) == Localizer.S("investigation.change_note")
                && _txtChangeNote.MaxLength == PcChange.MaxNote && AutomationProperties.GetName(LeadRow(noted, true)).Contains("CO -20, 105 W"));

            // ---- Welcome screens: everything the first time, only the new ones after an update, then nothing
            expect("Introduction : due à la première ouverture et après des nouveautés, une seule fois", OnboardingDue(null) && OnboardingDue(new AppSettings())
                && OnboardingDue(new AppSettings { HasCompletedTour = true }) && !OnboardingDue(new AppSettings { HasCompletedTour = true, SeenNews = CurrentNews }));
            Func<bool, List<string>> screens = onlyNew =>
            {
                var titles = new List<string>();
                StartOnboarding(onlyNew);
                PrevOnboardingStep(); // nothing before the first one
                for (int n = 0; _onboardingActive && n < 20; n++) { titles.Add(_lblOnbKicker.Text + " | " + _lblOnbTitle.Text); NextOnboardingStep(); }
                return titles;
            };
            var welcome = screens(false);
            var news = screens(true);
            expect("Introduction : cinq écrans différents, les deux derniers seuls après une mise à jour", welcome.Distinct().Count() == OnboardingSteps && welcome.Count == OnboardingSteps
                && news.Count == OnboardingSteps - FirstNewStep && news.All(x => x.StartsWith(Localizer.S("onboarding.new") + " | "))
                && news.Last().Split('|')[1] == welcome.Last().Split('|')[1] && !welcome.Concat(news).Any(x => x.Contains("onboarding.")));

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
                int menu = Spread(AcrylicSeen()), content = Spread(AcrylicSeen().Select(c => Over(((SolidColorBrush)Resources["BgLayer"]).Color, c)));
                expect("Transparence " + mode + " : le contenu change bien moins que le menu selon le fond (" + content + " / " + menu + ")", content > 0 && content * 3 <= menu);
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

            // ---- Crashes that read the same: one row with a count, each one still reachable
            var realCrashes = _crashEntries;
            string realKey = _selectedCrashKey;
            int realRange = _selectedRangeMode, realFilter = _eventFilterMode;
            Func<string, int, CrashEntry> game = (exe, minutesAgo) => new CrashEntry
            {
                Event = new CrashEventItem { Category = CrashCategory.AppCrash, Source = exe, Module = "ntdll.dll", CodeOrId = "Crash c0000005", Timestamp = DateTime.Now.AddMinutes(-minutesAgo), SummaryFr = exe, SummaryEn = exe }
            };
            _crashEntries = new List<CrashEntry> { game("a.exe", 1), game("b.exe", 2), game("a.exe", 3), game("a.exe", 4) };
            _selectedRangeMode = 2;
            _eventFilterMode = 0;
            string older = _crashEntries[3].Key;
            SwitchTab(TabCrashes);
            SelectCrash(older);
            var grouped = _crashListPanel.Children.OfType<ClickableCard>().ToList();
            expect("Crashs identiques : une ligne pour trois, l'autre programme à part", grouped.Count == 2
                && AutomationProperties.GetName(grouped[0]).Contains(Localizer.P("crashes.times", 3)) && !AutomationProperties.GetName(grouped[1]).Contains(Localizer.P("crashes.times", 1)));
            expect("Crashs identiques : un crash plus ancien reste ouvert et sa ligne le désigne", _selectedCrashKey == older && grouped.Count > 0 && (grouped[0].Tag as string) == older
                && _cbOccurrence != null && _cbOccurrence.Items.Count == 3 && _cbOccurrence.SelectedIndex == 2);
            if (_cbOccurrence != null) _cbOccurrence.SelectedIndex = 1;
            await Settle();
            expect("Crashs identiques : la liste des dates ouvre le crash choisi", _selectedCrashKey == _crashEntries[2].Key && _cbOccurrence != null && _cbOccurrence.SelectedIndex == 1);
            _crashEntries = realCrashes;
            _selectedRangeMode = realRange;
            _eventFilterMode = realFilter;
            _selectedCrashKey = realKey;
            RenderCrashList();

            // ---- Fix cards: a fix that is on shows its state as text, and "Undo" only when there is a value to go back to
            Func<FixStatus, JournalEntry, List<string>> buttons = (status, undo) =>
            {
                var names = new List<string>();
                var todo = new Stack<object>(new object[] { BuildFixCard(new RegistryFixItem { Id = "test", Title = "T", Explanation = "E", ApplyBtn = "Go", CurrentValue = "", Status = status }, (a, b, c) => { }, undo, false) });
                while (todo.Count > 0)
                {
                    var el = todo.Pop() as DependencyObject;
                    if (el == null) continue;
                    var b = el as Button;
                    if (b != null) names.Add(UIElementAutomationPeer.CreatePeerForElement(b).GetName());
                    foreach (object child in LogicalTreeHelper.GetChildren(el)) todo.Push(child);
                }
                return names;
            };
            string undoName = WithoutIcon(Localizer.S("history.undo"));
            expect("Correctif actif : son état, aucun bouton", buttons(FixStatus.Applied, null).Count == 0);
            var withUndo = buttons(FixStatus.Applied, new JournalEntry());
            expect("Correctif actif posé par Byeblue : bouton Annuler (" + string.Join(", ", withUndo) + ")", withUndo.SequenceEqual(new[] { undoName }));
            expect("Correctif à appliquer : son bouton", buttons(FixStatus.Recommended, null).Contains("Go"));
            expect("Correctifs : le bouton « Appliquer » ou « Aucun correctif requis », jamais les deux", _btnApplyAllRec.Visibility != Visibility.Visible || _nothingToFix.Visibility != Visibility.Visible);

            // ---- Movements: everything ends exactly in its place, even when clicked again before the end
            SwitchTab(TabHome);
            await Settle();
            bool moves = Motion.Enabled;
            SwitchTab(TabTools);
            bool travels = _navMark.Visibility == Visibility.Visible && _pageHome.Visibility == Visibility.Visible;
            SwitchTab(TabSettings);
            SwitchTab(TabTools);
            await Settle();
            expect("Menu : la marque glisse, puis une seule reste, à sa place", (travels || !moves) && _navMark.Visibility != Visibility.Visible
                && _navIndicators[TabTools].Opacity == 1 && _navIndicators.Count(m => m.Visibility == Visibility.Visible) == 1);
            expect("Menu : une seule page affichée après trois clics rapides", new FrameworkElement[] { _pageHome, _pageInvestigation, _pageCrashes, _pageHealth, _pageFixes, _pageWinTools, _pageSettings }
                .All(p => (p.Visibility == Visibility.Visible) == (p == _pageWinTools) && p.IsHitTestVisible && p.Opacity == 1));
            SwitchToolsSubTab(0);
            await Settle();
            SwitchToolsSubTab(2);
            await Task.Delay(60);
            double shift = _svHistory.RenderTransform.Value.OffsetX, markLeft = Motion.Offset(_btnToolsSubHistory.Template.FindName("Mark", _btnToolsSubHistory) as FrameworkElement).X;
            bool upwards = _svHistory.RenderTransform.Value.OffsetY != 0;
            await Settle();
            expect("Outils : le panneau vient du côté, sa marque suit (" + shift.ToString("0") + " / " + markLeft.ToString("0") + " px)", !moves || (shift > 1 && markLeft < -1 && !upwards));
            SwitchToolsSubTab(1);
            SwitchToolsSubTab(0);
            await Settle();
            expect("Outils : un seul panneau affiché après deux clics rapides", _svWinTools.IsVisible && !_reportSubPanel.IsVisible && !_svHistory.IsVisible
                && _svWinTools.Opacity == 1 && _svWinTools.IsHitTestVisible && _svWinTools.RenderTransform.Value.IsIdentity);
            var under = new Border { Height = 10 };
            var fold = new Border { Margin = new Thickness(0, 8, 0, 2), Visibility = Visibility.Collapsed, Child = new Border { Height = 120 } };
            var foldHost = new StackPanel { Children = { fold, under } };
            _toastHost.Children.Add(foldHost);
            _toastHost.UpdateLayout();
            Motion.Expand(fold, true);
            await Task.Delay(120);
            double half = fold.ActualHeight;
            await Settle();
            bool full = fold.ActualHeight == 120 && double.IsNaN(fold.Height) && under.TranslatePoint(new Point(0, 0), foldHost).Y == 130;
            Motion.Expand(fold, false);
            Motion.Expand(fold, true);
            await Settle();
            bool still = fold.Visibility == Visibility.Visible && fold.ActualHeight == 120 && fold.Opacity == 1;
            Motion.Expand(fold, false);
            await Settle();
            expect("Texte à dérouler : s'ouvre peu à peu (" + half.ToString("0") + " px sur 120), en entier, et se referme",
                (!moves || (half > 0 && half < 120)) && full && still && fold.Visibility == Visibility.Collapsed && under.TranslatePoint(new Point(0, 0), foldHost).Y == 0);
            _toastHost.Children.Remove(foldHost);

            // The real cards: each one unfolds; inside the hardware ones, "Learn more" too
            SwitchTab(TabHardware);
            SwitchHealthSubTab(0);
            await Settle();
            var checks = _hwCardsContainer.Children.OfType<ClickableCard>().ToList();
            expect("Matériel : une carte par contrôle", checks.Count == (_lastResult == null || _lastResult.HardwareChecks == null ? 0 : _lastResult.HardwareChecks.Count));
            await ExpectCardUnfolds("Carte Matériel", checks.FirstOrDefault(c => c.Expanded == false), _healthHwPanel, moves, expect, sb);
            foreach (ClickableCard c in checks) c.OpenNow();
            await Settle();
            await ExpectUnfolds("En savoir plus", _svHealthHw, b => HasText(b, WithoutIcon(Localizer.S("health.learn_more"))), moves, expect, sb);
            SwitchTab(TabFixes);
            await Settle();
            await ExpectCardUnfolds("Groupe de correctifs", _fixPaths.Values.Where(p => p.Length == 2).Select(p => p[0]).FirstOrDefault(c => c.Expanded == false), _fixesListPanel, moves, expect, sb);
            string folded1 = _fixPaths.Where(p => p.Value.Length == 2 && p.Value.All(c => c.Expanded == false)).Select(p => p.Key).FirstOrDefault();
            if (folded1 == null) sb.AppendLine("[SKIP] Correctif dans un groupe fermé : aucun sur ce PC");
            else
            {
                OpenFix(folded1);
                await Settle();
                expect("Lien vers un correctif d'un groupe fermé : le groupe et la carte s'ouvrent", IsFixFocused(folded1) && _fixPaths[folded1].All(c => c.Expanded == true && c.IsVisible));
                RenderFixesCards(_lastResult.Fixes);
                expect("Correctifs : une carte ouverte le reste après une nouvelle analyse", _fixPaths[folded1].All(c => c.Expanded == true));
            }
            int clicks = 0;
            var text = new TextBlock { Text = "x" };
            ClickableCard reading = FoldCard("test:reading", true, "T", null, null, null, null, text);
            reading.Activated += () => clicks++;
            foreach (RoutedEvent ev in new[] { UIElement.MouseDownEvent, UIElement.MouseUpEvent })
                text.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = ev });
            expect("Carte ouverte : un clic sur son texte ne la referme pas", clicks == 0 && reading.Expanded == true);
            _foldOpen.Clear();
            RenderFixesCards(_lastResult.Fixes);
            RenderHealthAndDumps(_lastResult);

            // Menu folded and unfolded
            bool folded = _sidebarCollapsed;
            ApplySidebarCollapsed(!folded, false);
            await Task.Delay(120);
            double between = _sidebar.ActualWidth;
            await Settle();
            double there = _sidebar.ActualWidth;
            ApplySidebarCollapsed(folded, false);
            await Settle();
            double wantThere = folded ? SidebarExpandedWidth : SidebarCollapsedWidth, wantBack = folded ? SidebarCollapsedWidth : SidebarExpandedWidth;
            expect("Menu replié puis rouvert : largeur progressive (" + between.ToString("0") + " px), puis exacte (" + there.ToString("0") + " / " + _sidebar.ActualWidth.ToString("0") + ")",
                (!moves || (between > SidebarCollapsedWidth && between < SidebarExpandedWidth)) && Math.Abs(there - wantThere) < 1 && Math.Abs(_sidebar.ActualWidth - wantBack) < 1);

            // ---- Tools: the whole card opens the tool (nothing is launched here)
            expect("Outils : 9 cartes cliquables, nommées, sans bouton à l'intérieur", _winToolCards.All(c => c != null && c.Focusable
                && UIElementAutomationPeer.CreatePeerForElement(c).GetPattern(PatternInterface.Invoke) != null
                && UIElementAutomationPeer.CreatePeerForElement(c).GetName().Length > 10 && FindButton(c, b => true) == null));
            int activations = 0;
            var testCard = new ClickableCard();
            testCard.Activated += () => activations++;
            Action<RoutedEvent> mouse = ev => testCard.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = ev });
            mouse(UIElement.MouseLeftButtonUpEvent);
            int released = activations;
            mouse(UIElement.MouseLeftButtonDownEvent);
            mouse(UIElement.MouseLeftButtonUpEvent);
            expect("Carte : s'ouvre au clic, pas quand la souris est seulement relâchée dessus", released == 0 && activations == 1);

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

        /// <summary>Clicks the first matching button of a page: the page must grow little by little, and come back to its size.</summary>
        private async Task ExpectUnfolds(string label, FrameworkElement page, Func<Button, bool> match, bool moves, Action<string, bool> expect, StringBuilder sb)
        {
            Button button = FindButton(page, match);
            if (button == null) { sb.AppendLine("[SKIP] " + label + " : aucun bouton sur cette page"); return; }
            var scroll = page as ScrollViewer;
            FrameworkElement grows = scroll != null ? (FrameworkElement)scroll.Content : page;
            await ExpectGrows(label, grows, () => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)), moves, expect);
        }

        /// <summary>The same, for a card or a group that opens on click.</summary>
        private async Task ExpectCardUnfolds(string label, ClickableCard card, FrameworkElement grows, bool moves, Action<string, bool> expect, StringBuilder sb)
        {
            if (card == null) { sb.AppendLine("[SKIP] " + label + " : aucune carte fermée sur cette page"); return; }
            await ExpectGrows(label, grows, card.Activate, moves, expect);
        }

        private async Task ExpectGrows(string label, FrameworkElement grows, Action click, bool moves, Action<string, bool> expect)
        {
            // Not ActualHeight: a list shorter than the window is stretched to it, and would seem not to grow.
            double closed = grows.DesiredSize.Height;
            click();
            await Task.Delay(120);
            double partly = grows.DesiredSize.Height - closed;
            await Settle();
            double open = grows.DesiredSize.Height - closed;
            click();
            await Settle();
            double after = grows.DesiredSize.Height - closed;
            expect(label + " : le texte se déroule (" + partly.ToString("0") + " puis " + open.ToString("0") + " px) et se replie",
                open > 20 && (!moves || (partly > 0 && partly < open)) && Math.Abs(after) < 1);
        }

        private static bool HasText(DependencyObject root, string text)
        {
            var t = root as TextBlock;
            if (t != null && t.Text.Contains(text)) return true;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                if (HasText(VisualTreeHelper.GetChild(root, i), text)) return true;
            return false;
        }

        private static Button FindButton(DependencyObject root, Func<Button, bool> match)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                var b = child as Button;
                if (b != null && b.IsVisible && match(b)) return b;
                b = FindButton(child, match);
                if (b != null) return b;
            }
            return null;
        }

        private static List<Color> AcrylicSeen()
        {
            Color veil = ThemeManager.Veil(ThemeManager.IsDark).Color;
            string[] measured = ThemeManager.IsDark
                ? new[] { "#929285", "#999605", "#07B304", "#06A59E", "#E11182", "#F7071B", "#3327F6", "#353544" }
                : new[] { "#E4E4D7", "#F5F105", "#64FC62", "#4CFBF4", "#F982C3", "#FA7C85", "#8A83F6", "#868695" };
            return measured.Select(m => Over(veil, ThemeManager.Hex(m).Color)).ToList();
        }

        private void CheckPair(string fgKey, string bgKey, List<string> low)
        {
            var fg = Resources[fgKey] as SolidColorBrush;
            var bg = Resources[bgKey] as SolidColorBrush;
            if (fg == null || bg == null) { low.Add(fgKey + "/" + bgKey + " absent"); return; }
            // Translucent layers: window, content layer, card, then the surface itself. The window is the solid colour, or the
            // veil over the acrylic at its worst: colours measured on screen with white, yellow, green, cyan, pink, red, blue and
            // black behind the window.
            List<Color> windows = AcrylicSeen();
            windows.Add(((SolidColorBrush)Resources["BgShell"]).Color);
            foreach (Color window in windows)
            {
                Color layer = Over(((SolidColorBrush)Resources["BgLayer"]).Color, window);
                Color card = Over(((SolidColorBrush)Resources["BgCard"]).Color, layer);
                Color back = bgKey == "BgShell" ? window : bgKey == "BgLayer" ? layer : bgKey == "BgCard" ? card : Over(bg.Color, card);
                double r = Contrast(fg.Color, back);
                if (r < 4.5) low.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}/{1} {2:0.00} ({3})", fgKey, bgKey, r, window));
            }
        }

        /// <summary>How much a surface changes with what is behind the window: widest gap between two desktops, 0 to 255.</summary>
        private static int Spread(IEnumerable<Color> seen)
        {
            var all = seen.ToList();
            return new Func<Color, int>[] { c => c.R, c => c.G, c => c.B }.Max(ch => all.Max(ch) - all.Min(ch));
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
            await Task.Delay(Motion.LongestMs);
            UpdateLayout();
        }
    }
}
