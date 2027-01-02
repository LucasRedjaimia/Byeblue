using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace WinCrashDoctor
{
    /// <summary>
    /// Enquête: the crash that repeats, one known setting tried at a time, and a result once the PC has stayed quiet for
    /// long enough. The reasoning is in <see cref="Investigation"/>; this file only shows it.
    /// </summary>
    public partial class MainWindow
    {
        private Grid _pageInvestigation;
        private TextBlock _lblInvNav, _lblInvTitle, _lblInvBody, _lblInvCase;
        private StackPanel _invDetails, _invLeadsList, _invChangesList, _invButtons, _invLegend;
        private Button _btnInvChange;
        private TextBlock _lblInvRhythm, _lblInvLeads, _lblInvChanges;
        private CrashRhythm _invRhythm;
        private Investigation _investigation;
        private List<SystemChange> _invChanges;
        private DateTime _invChangesFor;

        // Home
        private ClickableCard _homeCase;
        private TextBlock _lblHomeCaseTitle, _lblHomeCaseSub, _lblHomeCaseLink;

        private void BuildInvestigationPage()
        {
            _pageInvestigation = new Grid { Visibility = Visibility.Collapsed };
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var stack = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            sv.Content = stack;
            _pageInvestigation.Children.Add(sv);

            _lblInvNav = ResFg(new TextBlock { FontSize = 28, FontWeight = FontWeights.SemiBold, FontFamily = Ds.DisplayFont }, "TextPrimary");
            stack.Children.Add(_lblInvNav);
            _lblInvCase = ResFg(new TextBlock { FontSize = 14, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap }, "TextSecondary");
            stack.Children.Add(_lblInvCase);
            _lblInvTitle = ResFg(new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = Ds.DisplayFont, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 26, 0, 4) }, "TextPrimary");
            AutomationProperties.SetLiveSetting(_lblInvTitle, AutomationLiveSetting.Polite);
            stack.Children.Add(_lblInvTitle);
            _lblInvBody = ResFg(new TextBlock { FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left }, "TextSecondary");
            stack.Children.Add(_lblInvBody);
            _invButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
            stack.Children.Add(_invButtons);

            _invDetails = new StackPanel { Visibility = Visibility.Collapsed };
            stack.Children.Add(_invDetails);

            Grid head = new Grid { Margin = new Thickness(0, 34, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _lblInvRhythm = MakeSectionTitle();
            head.Children.Add(_lblInvRhythm);
            _invLegend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_invLegend, 1);
            head.Children.Add(_invLegend);
            _invDetails.Children.Add(head);
            _invRhythm = new CrashRhythm { Height = 84 };
            _invRhythm.SetResourceReference(CrashRhythm.QuietBrushProperty, "BorderStrong");
            _invRhythm.SetResourceReference(CrashRhythm.CrashBrushProperty, "DangerFg");
            _invRhythm.SetResourceReference(CrashRhythm.TrialBrushProperty, "SuccessFg");
            _invRhythm.SetResourceReference(CrashRhythm.LabelBrushProperty, "TextMuted");
            _invDetails.Children.Add(_invRhythm);
            _invRecording = new StackPanel { Margin = new Thickness(0, 32, 0, 0) };
            _invDetails.Children.Add(_invRecording);

            Grid lower = new Grid { Margin = new Thickness(0, 32, 0, 0) };
            lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            StackPanel left = new StackPanel(), right = new StackPanel();
            _lblInvLeads = MakeSectionTitle();
            left.Children.Add(_lblInvLeads);
            _invLeadsList = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            left.Children.Add(_invLeadsList);
            _btnInvChange = CreateFlatButton("", "BgCard", "TextPrimary", "BorderStrong", new Thickness(14, 7, 14, 7), 13);
            _btnInvChange.HorizontalAlignment = HorizontalAlignment.Left;
            _btnInvChange.Margin = new Thickness(0, 10, 0, 0);
            _btnInvChange.Click += (s, e) => AskPcChange();
            left.Children.Add(_btnInvChange);
            _lblInvChanges = MakeSectionTitle();
            right.Children.Add(_lblInvChanges);
            _invChangesList = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            right.Children.Add(_invChangesList);
            Grid.SetColumn(right, 2);
            lower.Children.Add(left);
            lower.Children.Add(right);
            _invDetails.Children.Add(lower);
        }

        /// <summary>Line of the Home page under the score: where the investigation stands.</summary>
        private UIElement BuildHomeCase()
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(MakeIconTile(Glyph.Search, "BgSubtle", "TextSecondary"));
            StackPanel t = new StackPanel { Margin = new Thickness(12, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            _lblHomeCaseTitle = ResFg(new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, "TextPrimary");
            _lblHomeCaseSub = ResFg(new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) }, "TextSecondary");
            t.Children.Add(_lblHomeCaseTitle);
            t.Children.Add(_lblHomeCaseSub);
            Grid.SetColumn(t, 1);
            row.Children.Add(t);
            _lblHomeCaseLink = ResFg(new TextBlock { FontSize = 14, VerticalAlignment = VerticalAlignment.Center }, "AccentText");
            Grid.SetColumn(_lblHomeCaseLink, 2);
            row.Children.Add(_lblHomeCaseLink);

            _homeCase = ResBorder(ResBg(new ClickableCard
            {
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 12, 18, 12),
                Margin = new Thickness(0, 0, 0, 32), Visibility = Visibility.Collapsed, Child = row
            }, "BgCard"), "BorderCard");
            _homeCase.Activated += () => SwitchTab(TabInvestigation);
            return _homeCase;
        }

        private void RefreshInvestigationLabels()
        {
            if (_lblInvNav == null) return;
            _lblInvNav.Text = Localizer.S("investigation.title");
            _lblInvRhythm.Text = Localizer.S("investigation.rhythm");
            _lblInvLeads.Text = Localizer.S("investigation.one_lead_at_a_time");
            _lblHomeCaseLink.Text = Localizer.S("investigation.see");
            _btnInvChange.Content = Localizer.S("investigation.change_add");
            _invLegend.Children.Clear();
            _invLegend.Children.Add(LegendItem("DangerFg", Localizer.S("investigation.legend_crash")));
            if (HasCase && _investigation.Current != null && _investigation.Current.Start.HasValue)
                _invLegend.Children.Add(LegendItem("SuccessFg", Localizer.S("investigation.legend_trial")));
            if (_lastResult == null)
            {
                _lblInvTitle.Text = Localizer.S("main_window.scanning_system");
                _lblInvBody.Text = "";
            }
        }

        // ==================== RENDERING ====================

        /// <summary>Works the case out again (after a scan, a fix or an undo).</summary>
        private void UpdateInvestigation(ScanResult res)
        {
            DateTime now = DateTime.Now;
            _investigation = res.EventLogUnreadable ? null
                : Investigation.Build(res.EntriesForInvestigation(now), res.Fixes, res.Hardware, History.Journal(), res.Boots, res.LogStart, now, History.PcChanges().Changes);
        }

        private bool HasCase { get { return _investigation != null && _investigation.Phase != InvestigationPhase.None; } }

        private void RenderInvestigation()
        {
            RefreshInvestigationLabels();
            var inv = _investigation;
            _invDetails.Visibility = HasCase ? Visibility.Visible : Visibility.Collapsed;
            _homeCase.Visibility = HasCase ? Visibility.Visible : Visibility.Collapsed;
            _lblInvCase.Visibility = HasCase ? Visibility.Visible : Visibility.Collapsed;
            _invButtons.Children.Clear();
            if (!HasCase)
            {
                bool unread = _lastResult != null && _lastResult.EventLogUnreadable;
                _lblInvTitle.Text = Localizer.S(unread ? "diagnostics_engine.scan_incomplete_title" : "investigation.nothing_title");
                _lblInvBody.Text = unread ? "" : Localizer.S("investigation.nothing_body");
                return;
            }

            _lblInvCase.Text = Localizer.P("investigation.case", inv.Crashes.Count, CaseName(inv), Localizer.DayMonth(inv.First))
                               + (inv.OtherCrashes > 0 ? "  ·  " + Localizer.P("investigation.others", inv.OtherCrashes) : "");
            string title, body;
            InvestigationTexts(inv, out title, out body);
            _lblInvTitle.Text = title;
            _lblInvBody.Text = body;
            _lblHomeCaseTitle.Text = Localizer.S("investigation.home_prefix") + title;
            _lblHomeCaseSub.Text = body;
            AutomationProperties.SetName(_homeCase, _lblHomeCaseTitle.Text + ". " + Localizer.S("investigation.see"));

            // Buttons
            var next = inv.Next;
            if (next != null)
            {
                string id = next.Fix.Id;
                Button go = CreatePrimaryButton(Localizer.S("investigation.try_next"), "Accent", "OnAccent", new Thickness(16, 7, 16, 7), 13);
                go.Margin = new Thickness(0, 0, 8, 0);
                go.Click += (s, e) => ExecuteSingleFix(id + "_apply", id, s);
                _invButtons.Children.Add(go);
            }
            string key = inv.Latest.Key;
            if (_crashEntries.Any(c => c.Key == key))
            {
                Button see = CreateFlatButton(Localizer.S("home.view_crash"), "BgCard", "TextPrimary", "BorderStrong", new Thickness(14, 7, 14, 7), 13);
                see.Margin = new Thickness(0, 0, 8, 0);
                see.Click += (s, e) => OpenCrash(key);
                _invButtons.Children.Add(see);
            }
            Button copy = CreateFlatButton(Localizer.S("crashes.copy_for_forum"), "BgCard", "TextPrimary", "BorderStrong", new Thickness(14, 7, 14, 7), 13);
            copy.Click += (s, e) => CopyInvestigation(inv);
            _invButtons.Children.Add(copy);

            // Rhythm
            var trial = inv.Current;
            _invRhythm.Set(inv.Crashes, trial != null ? trial.Start : null, trial != null ? inv.DaysLeft ?? 0 : 0, DateTime.Now);
            AutomationProperties.SetName(_invRhythm, Localizer.S("investigation.rhythm") + ". " + _lblInvCase.Text + " " + string.Join(", ", inv.Crashes.Select(Localizer.DayMonth)));

            RenderInvestigationRecording();

            _invLeadsList.Children.Clear();
            for (int i = 0; i < inv.Leads.Count; i++) _invLeadsList.Children.Add(LeadRow(inv.Leads[i], i == 0));
            if (inv.Leads.Count == 0) _invLeadsList.Children.Add(MakeEmptyLine(Glyph.Info, "TextMuted", Localizer.S("investigation.no_known_setting")));

            RenderInvestigationChanges();
            LoadInvestigationChanges();
        }

        /// <summary>A blue screen is known by its stop code, everything else by its usual title.</summary>
        private static string CaseName(Investigation inv)
        {
            var e = inv.Latest;
            if (e.Category != CrashCategory.BSOD) return e.Title;
            string tech = (e.TechLine ?? "").Split('·')[0].Trim();
            return Localizer.CategoryName(CrashCategory.BSOD) + (tech.Length > 0 ? " " + tech : "");
        }

        private void InvestigationTexts(Investigation inv, out string title, out string body)
        {
            var trial = inv.LastTrial;
            string tried = trial == null ? "" : string.Join(" + ", trial.FixIds.Select(id => inv.Leads.Where(l => l.Fix.Id == id).Select(l => l.Fix.Title).FirstOrDefault() ?? id));
            switch (inv.Phase)
            {
                case InvestigationPhase.AwaitingRestart:
                    title = Localizer.S("investigation.restart_title");
                    body = Localizer.F("investigation.restart_body", tried);
                    break;
                case InvestigationPhase.Running:
                    title = inv.CalmDays == 0 ? Localizer.S("investigation.started_today") : Localizer.P("investigation.running_title", inv.CalmDays);
                    body = inv.DaysLeft.HasValue ? Localizer.P("investigation.days_left", Math.Max(1, inv.DaysLeft.Value)) : Localizer.S(inv.AlreadyCalm ? "investigation.change_already_calm" : "investigation.too_few");
                    break;
                case InvestigationPhase.Worked:
                    title = Localizer.P("investigation.worked_title", inv.CalmDays);
                    body = Localizer.F("investigation.worked_body", Math.Min(1000, (int)Math.Round(1 / Math.Max(0.001, inv.Chance))));
                    break;
                default:
                    bool failed = trial != null && trial.CrashedAt.HasValue;
                    int left = inv.Leads.Count(l => l.State == LeadState.Next || l.State == LeadState.Later);
                    title = failed ? Localizer.S("investigation.crashed_again") + Localizer.DayMonth(inv.Crashes[inv.Crashes.Count - 1])
                        : left > 0 ? Localizer.P("investigation.leads_title", left) : Localizer.S("investigation.no_lead_title");
                    body = (failed ? Localizer.F("investigation.not_enough", tried) + " " : "")
                        + Localizer.S(left > 1 ? "investigation.leads_body" : left == 1 ? "investigation.one_lead_body" : "investigation.no_lead_body");
                    return;
            }
            if (trial.FixIds.Count > 1) body += " " + Localizer.S("investigation.together");
        }

        private UIElement LeadRow(InvestigationLead lead, bool first)
        {
            string label, fg = "TextMuted", detail = lead.Fix.Explanation;
            string since = lead.Since.HasValue ? Localizer.DayMonth(lead.Since.Value) : "";
            switch (lead.State)
            {
                case LeadState.Next: label = "investigation.state_next"; fg = "AccentText"; break;
                case LeadState.AwaitingRestart: label = "investigation.state_restart"; fg = "WarnFg"; break;
                case LeadState.Running: label = "investigation.state_running"; fg = "AccentText"; detail = Localizer.S("investigation.since") + since; break;
                case LeadState.Worked: label = "investigation.state_worked"; fg = "SuccessFg"; detail = Localizer.S("investigation.since") + since; break;
                case LeadState.NotEnough:
                    label = "investigation.state_not_enough"; fg = "DangerFg";
                    detail = Localizer.F("investigation.tried_then_crashed", since, Localizer.DayMonth(lead.CrashedAt.Value));
                    break;
                case LeadState.AlreadyActive:
                    label = "investigation.state_active";
                    detail = lead.Since.HasValue ? Localizer.S("investigation.since") + since : Localizer.S("investigation.active_unknown_date");
                    break;
                case LeadState.Undone:
                    label = "investigation.state_undone";
                    if (lead.Change != null && lead.UndoneAt.HasValue) detail = Localizer.F("investigation.change_calm_between", since, Localizer.DayMonth(lead.UndoneAt.Value));
                    break;
                default: label = "investigation.state_later"; break;
            }
            string note = lead.Change != null ? lead.Change.Note : null;
            if (!string.IsNullOrEmpty(note)) detail = string.IsNullOrEmpty(detail) ? note : detail + "  ·  " + note;

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel t = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            t.Children.Add(ResFg(new TextBlock { Text = lead.Fix.Title, FontSize = 14, TextWrapping = TextWrapping.Wrap }, "TextPrimary"));
            t.Children.Add(ResFg(new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }, "TextSecondary"));
            row.Children.Add(t);
            TextBlock state = ResFg(new TextBlock { Text = Localizer.S(label), FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, fg);
            Grid.SetColumn(state, 1);
            row.Children.Add(state);

            var wrap = ResBorder(new ClickableCard { BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0), Padding = new Thickness(0, 10, 0, 10), Background = Brushes.Transparent, Child = row }, "BorderCard");
            string id = lead.Fix.Id;
            if (lead.Change == null) wrap.Activated += () => OpenFix(id);
            else
            {
                wrap.Activated += () => RemovePcChange(id);
                wrap.ToolTip = Localizer.S("investigation.change_remove_tip");
            }
            AutomationProperties.SetName(wrap, lead.Fix.Title + ". " + (string.IsNullOrEmpty(note) ? "" : note + ". ") + state.Text);
            return wrap;
        }

        // ==================== WHAT CHANGED BEFORE ====================

        private const int ChangesWindowDays = 30;

        /// <summary>Slow Windows queries: only for an open case, off the UI thread, once per first crash.</summary>
        private async void LoadInvestigationChanges()
        {
            DateTime first = _investigation.First;
            if (_invChangesFor == first) return;
            _invChangesFor = first;
            _invChanges = null;
            RenderInvestigationChanges();
            var found = await Task.Run(() => SystemChanges.Between(first.AddDays(-ChangesWindowDays), first));
            if (_invChangesFor != first) return; // another case since
            _invChanges = found;
            RenderInvestigationChanges();
        }

        private void RenderInvestigationChanges()
        {
            if (!HasCase) return;
            _invChangesList.Children.Clear();
            _lblInvChanges.Text = Localizer.S("investigation.before_first");
            if (!_investigation.FirstIsKnown) _invChangesList.Children.Add(ChangesNote("investigation.first_unknown"));
            if (_invChanges == null || _invChanges.Count == 0)
            {
                _invChangesList.Children.Add(MakeEmptyLine(Glyph.Info, "TextMuted", Localizer.S(_invChanges == null ? "investigation.searching" : "investigation.no_change")));
                return;
            }
            DateTime first = _investigation.First;
            for (int i = 0; i < Math.Min(5, _invChanges.Count); i++)
            {
                var c = _invChanges[i];
                int days = (first.Date - c.Date.Date).Days;
                StackPanel t = new StackPanel();
                t.Children.Add(ResFg(new TextBlock { Text = c.Name, FontSize = 14, TextWrapping = TextWrapping.Wrap }, "TextPrimary"));
                t.Children.Add(ResFg(new TextBlock
                {
                    Text = Localizer.DayMonth(c.Date) + "  ·  " + (days == 0 ? Localizer.S("investigation.same_day") : Localizer.P("investigation.days_before", days)),
                    FontSize = 12, Margin = new Thickness(0, 2, 0, 0)
                }, "TextSecondary"));
                _invChangesList.Children.Add(ResBorder(new Border { BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0), Padding = new Thickness(0, 10, 0, 10), Child = t }, "BorderCard"));
            }
            _invChangesList.Children.Add(ChangesNote("investigation.not_a_proof"));
        }

        private UIElement ChangesNote(string key)
        {
            return ResFg(new TextBlock { Text = Localizer.S(key), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4) }, "TextSecondary");
        }

        // ==================== CHANGES MADE OUTSIDE BYEBLUE ====================

        private ComboBox _cbChangeKind, _cbChangeDay;
        private TextBox _txtChangeNote;

        /// <summary>What was changed, which day (today first), and a free note.</summary>
        private Window BuildPcChangeDialog(DateTime today)
        {
            _cbChangeKind = new ComboBox { Margin = new Thickness(0, 4, 0, 12) };
            foreach (string k in PcChange.Kinds) _cbChangeKind.Items.Add(PcChange.KindName(k));
            _cbChangeDay = new ComboBox { Margin = new Thickness(0, 4, 0, 12), MaxDropDownHeight = 260 };
            for (int i = 0; i < Investigation.LookBackDays; i++) _cbChangeDay.Items.Add(today.AddDays(-i).ToString("D", Localizer.Culture));
            _cbChangeKind.SelectedIndex = _cbChangeDay.SelectedIndex = 0;
            _txtChangeNote = ResFg(new TextBox { MaxLength = PcChange.MaxNote, Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 14 }, "TextPrimary");
            var noteBox = ResBorder(ResBg(new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 4, 0, 0), Child = _txtChangeNote }, "BgInput"), "BorderCard");

            var form = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            Action<string, Control, UIElement> field = (key, input, shown) =>
            {
                form.Children.Add(ResFg(new TextBlock { Text = Localizer.S(key), FontSize = 12, TextWrapping = TextWrapping.Wrap }, "TextSecondary"));
                AutomationProperties.SetName(input, Localizer.S(key));
                form.Children.Add(shown);
            };
            field("investigation.change_what", _cbChangeKind, _cbChangeKind);
            field("investigation.change_when", _cbChangeDay, _cbChangeDay);
            field("investigation.change_note", _txtChangeNote, noteBox);
            return BuildConfirmDialog(Localizer.S("investigation.change_question"), false, true, form,
                                      Localizer.S("investigation.change_save"), Localizer.S("investigation.change_cancel"));
        }

        private void AskPcChange()
        {
            DateTime today = DateTime.Today;
            if (!ShowDialogOverApp(BuildPcChangeDialog(today))) return;
            string kind = PcChange.Kinds[_cbChangeKind.SelectedIndex];
            DateTime day = today.AddDays(-_cbChangeDay.SelectedIndex);
            string note = _txtChangeNote.Text;
            History.EditPcChanges(log => { log.AddByHand(kind, day, note); return true; });
            RefreshCase();
        }

        /// <summary>A wrong date or a mistake: forgets the change, touches nothing on the PC.</summary>
        private void RemovePcChange(string id)
        {
            if (!Confirm(Localizer.S("investigation.change_remove"))) return;
            History.EditPcChanges(log => log.Changes.RemoveAll(c => c.Id == id) > 0);
            RefreshCase();
        }

        private void RefreshCase()
        {
            if (_lastResult == null) return;
            UpdateInvestigation(_lastResult);
            RenderHome(_lastResult);
            RenderInvestigation();
        }

        // ==================== ACTIONS ====================

        private void CopyInvestigation(Investigation inv)
        {
            try
            {
                Clipboard.SetText(inv.ForumLines() + "\n" + CrashCatalog.ForumMarkdown(inv.Latest, _lastResult));
                SetToast(Localizer.S("crashes.summary_copied_ready_to_paste_on"), "SuccessFg");
            }
            catch (Exception ex) { Log.Warn(ex, "clipboard"); }
        }

        /// <summary>A second setting during a trial makes its result unreadable: ask first. False = the user keeps waiting.</summary>
        private bool ConfirmDuringTrial(string opCode, string fixId)
        {
            if (!opCode.EndsWith("_apply", StringComparison.Ordinal) || !HasCase || !_investigation.TrialUnderWay) return true;
            if (!_investigation.IsLead(fixId) || _investigation.Current.FixIds.Contains(fixId)) return true;
            return Confirm(Localizer.S("investigation.confirm_second"), true, false);
        }

        /// <summary>Same question before applying everything at once while a case is open.</summary>
        private bool ConfirmAllAtOnce(List<RegistryFixItem> pending)
        {
            if (!HasCase || pending.Count < 2 || !pending.Any(f => _investigation.IsLead(f.Id))) return true;
            return Confirm(Localizer.S("investigation.confirm_all"), true, false);
        }
    }
}
