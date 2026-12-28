using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinCrashDoctor
{
    /// <summary>
    /// Crashs: one list for events and .dmp files, a detail panel per crash (plain explanation,
    /// dump analysis, related fixes, AI, forum copy) and the "common crashes" encyclopedia.
    /// </summary>
    public partial class MainWindow
    {
        private Grid _pageCrashes;
        private TextBlock _lblCrashesTitle;
        private TextBlock _lblCrashesSub;
        private Button _btnCrashSubList;
        private Button _btnCrashSubGuide;
        private Grid _crashListView;
        private StackPanel _crashListPanel;
        private Border _crashDrawer;
        private Border _crashMark;
        private ColumnDefinition _crashDrawerColumn;
        private StackPanel _crashFilterBar;

        private List<CrashEntry> _crashEntries = new List<CrashEntry>();
        private string _selectedCrashKey;
        private bool _crashGuideActive;

        // AI state of the panel (one request at a time)
        private bool _drawerAiBusy;

        private void BuildCrashesPage()
        {
            _pageCrashes = new Grid { Visibility = Visibility.Collapsed };
            _pageCrashes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _pageCrashes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _pageCrashes.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel titles = new StackPanel();
            _lblCrashesTitle = ResFg(new TextBlock { FontSize = 28, FontWeight = FontWeights.SemiBold, FontFamily = Ds.DisplayFont }, "TextPrimary");
            _lblCrashesSub = ResFg(new TextBlock { FontSize = 14, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap }, "TextSecondary");
            titles.Children.Add(_lblCrashesTitle);
            titles.Children.Add(_lblCrashesSub);
            hdr.Children.Add(titles);

            StackPanel seg = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnCrashSubList = CreateFlatButton("", "Accent", "OnAccent", "Accent", new Thickness(14, 6, 14, 6), 12);
            _btnCrashSubList.Margin = new Thickness(0, 0, 6, 0);
            _btnCrashSubList.Click += (s, e) => SwitchCrashSubTab(false);
            _btnCrashSubGuide = CreateFlatButton("", "BgCard", "TextSecondary", "BorderCard", new Thickness(14, 6, 14, 6), 12);
            _btnCrashSubGuide.Click += (s, e) => SwitchCrashSubTab(true);
            seg.Children.Add(_btnCrashSubList);
            seg.Children.Add(_btnCrashSubGuide);
            Grid.SetColumn(seg, 1);
            hdr.Children.Add(seg);
            _pageCrashes.Children.Add(hdr);

            // Filter bar: period + category + dump tools
            _crashFilterBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            _cbTimeframe = new ComboBox { MinWidth = 170, Margin = new Thickness(0, 0, 8, 0) };
            _cbTimeframe.SelectionChanged += (s, e) =>
            {
                if (_suppressDropdownEvents || _cbTimeframe.SelectedIndex < 0) return;
                int previous = _selectedRangeMode;
                _selectedRangeMode = _cbTimeframe.SelectedIndex;
                // The scan covers 30 days; only "all history" needs a deeper scan.
                if (_selectedRangeMode == 3 && previous != 3) RunScanAsync();
                else if (_lastResult != null) RenderCrashList();
            };
            _crashFilterBar.Children.Add(_cbTimeframe);
            _cbEventCategory = new ComboBox { MinWidth = 190, Margin = new Thickness(0, 0, 8, 0) };
            _cbEventCategory.SelectionChanged += (s, e) =>
            {
                if (_suppressDropdownEvents || _cbEventCategory.SelectedIndex < 0) return;
                _eventFilterMode = _cbEventCategory.SelectedIndex;
                if (_lastResult != null) RenderCrashList();
            };
            _crashFilterBar.Children.Add(_cbEventCategory);
            _btnOpenDmpFile = CreateFlatButton("", "BgCard", "TextPrimary", "BorderCard", new Thickness(12, 6, 12, 6), 12);
            _btnOpenDmpFile.Margin = new Thickness(0, 0, 8, 0);
            _btnOpenDmpFile.Click += OnOpenDumpFileClick;
            _crashFilterBar.Children.Add(_btnOpenDmpFile);
            _btnAdminScanDumps = CreateFlatButton("", "BgCard", "TextPrimary", "BorderCard", new Thickness(12, 6, 12, 6), 12);
            _btnAdminScanDumps.Click += OnRunAdminDeepScanClick;
            _crashFilterBar.Children.Add(_btnAdminScanDumps);
            Grid.SetRow(_crashFilterBar, 1);
            _pageCrashes.Children.Add(_crashFilterBar);

            // Body: list + detail panel
            _crashListView = new Grid();
            _crashListView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 340 });
            _crashDrawerColumn = new ColumnDefinition { Width = new GridLength(0) };
            _crashListView.ColumnDefinitions.Add(_crashDrawerColumn);

            Border listCard = new Border();
            ScrollViewer svList = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _crashListPanel = new StackPanel();
            svList.Content = _crashListPanel;
            listCard.Child = svList;
            _crashListView.Children.Add(listCard);

            _crashDrawer = MakeCard(new Thickness(0), new Thickness(24, 0, 0, 0));
            _crashDrawer.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_crashDrawer, 1);
            _crashListView.Children.Add(_crashDrawer);

            Grid.SetRow(_crashListView, 2);
            _pageCrashes.Children.Add(_crashListView);

            // Encyclopedia (re-parented from the former Guide page)
            DetachFromParent(_svGuide);
            _svGuide.Visibility = Visibility.Collapsed;
            Grid.SetRow(_svGuide, 1);
            Grid.SetRowSpan(_svGuide, 2);
            _pageCrashes.Children.Add(_svGuide);
        }

        private static void DetachFromParent(FrameworkElement el)
        {
            if (el == null) return;
            var p = el.Parent;
            if (p is Panel) ((Panel)p).Children.Remove(el);
            else if (p is Decorator) ((Decorator)p).Child = null;
            else if (p is ContentControl) ((ContentControl)p).Content = null;
        }

        private void SwitchCrashSubTab(bool guide)
        {
            bool changed = _crashGuideActive != guide;
            _crashGuideActive = guide;
            _crashFilterBar.Visibility = guide ? Visibility.Collapsed : Visibility.Visible;
            _crashListView.Visibility = guide ? Visibility.Collapsed : Visibility.Visible;
            _svGuide.Visibility = guide ? Visibility.Visible : Visibility.Collapsed;
            StyleTogglePill(_btnCrashSubList, !guide);
            StyleTogglePill(_btnCrashSubGuide, guide);
            if (!changed) return;
            if (guide) SwapPanels(_crashListView, _svGuide, _btnCrashSubList, _btnCrashSubGuide);
            else SwapPanels(_svGuide, _crashListView, _btnCrashSubGuide, _btnCrashSubList);
        }

        private void RefreshCrashesLabels()
        {
            if (_lblCrashesTitle == null) return;
            _lblCrashesTitle.Text = Localizer.S("crashes.crashes");
            _lblCrashesSub.Text = Localizer.S("crashes.each_crash_brings_together_the_windows");
            _btnCrashSubGuide.Content = Localizer.S("crashes.common_crashes");
            _btnOpenDmpFile.Content = Localizer.S("crashes.open_a_dmp");
            _btnAdminScanDumps.Content = Localizer.S("crashes.read_c_windows_minidump");
            _btnAdminScanDumps.ToolTip = Localizer.S("crashes.blue_screen_dumps_are_protected_administ");
            UpdateCrashListTabLabel();
        }

        private void UpdateCrashListTabLabel()
        {
            int n = FilteredCrashes().Count();
            string baseLabel = Localizer.S("crashes.history");
            _btnCrashSubList.Content = n > 0 ? baseLabel + " (" + n + ")" : baseLabel;
        }

        /// <summary>Rebuilds the merged crash list from the last scan (called on every scan / language switch).</summary>
        private void RebuildCrashEntries(ScanResult res)
        {
            _crashEntries = CrashCatalog.Build(res);
            if (_curveInfo != null) RenderGpuCurve();   // its first tip counts graphics driver crashes
        }

        private IEnumerable<CrashEntry> FilteredCrashes()
        {
            if (_lastResult == null) return Enumerable.Empty<CrashEntry>();
            DateTime? start = GetStartTimeForRange(_lastResult.Hardware);
            IEnumerable<CrashEntry> q = _crashEntries;
            if (start.HasValue) q = q.Where(c => c.Time >= start.Value);
            switch (_eventFilterMode)
            {
                case 1: q = q.Where(c => c.Category == CrashCategory.BSOD || c.Category == CrashCategory.UnexpectedReboot); break;
                case 2: q = q.Where(c => c.Category == CrashCategory.GpuDriver); break;
                case 3: q = q.Where(c => c.Category == CrashCategory.StorageNvme); break;
                case 4: q = q.Where(c => c.Category == CrashCategory.HardwareWhea || c.Category == CrashCategory.MemoryExhaustion); break;
                case 5: q = q.Where(c => c.Category == CrashCategory.BrowserGpu || c.Category == CrashCategory.AppCrash); break;
            }
            return q;
        }

        private void RenderCrashList()
        {
            if (_crashListPanel == null) return;
            UpdateCrashListTabLabel();
            _btnAdminScanDumps.Visibility = (_lastResult != null && _lastResult.MinidumpFolderNeedsAdmin) ? Visibility.Visible : Visibility.Collapsed;

            var list = FilteredCrashes().ToList();
            _crashListPanel.Children.Clear();

            if (list.Count == 0)
            {
                _crashListPanel.Children.Add(MakeEmptyState(Glyph.Completed, "SuccessFg",
                    Localizer.S("crashes.no_crash_in_this_period"),
                    Localizer.S("crashes.widen_the_period_or_category_above")));
                CloseCrashDrawer();
                return;
            }

            if (_selectedCrashKey == null || !list.Any(c => c.Key == _selectedCrashKey))
                _selectedCrashKey = list[0].Key;

            // Crashes that read the same share one row, at the place of the latest one
            foreach (var g in list.GroupBy(c => c.GroupKey).Take(150))
                _crashListPanel.Children.Add(BuildCrashRow(g.OrderByDescending(c => c.Time).ToList()));

            var selected = list.FirstOrDefault(c => c.Key == _selectedCrashKey);
            if (selected != null) ShowCrashDrawer(selected);
        }

        /// <summary>One row for the crashes that read the same, latest first.</summary>
        private UIElement BuildCrashRow(List<CrashEntry> same)
        {
            CrashEntry c = same[0];
            bool selected = same.Any(x => x.Key == _selectedCrashKey);
            string count = same.Count > 1 ? Localizer.P("crashes.times", same.Count) : "";
            string bg, fg;
            CategoryColors(c.Category, out bg, out fg);

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(MakeIconTile(CategoryGlyph(c.Category), bg, fg));

            StackPanel t = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(ResFg(new TextBlock { Text = c.ShortTitle, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis }, "TextPrimary"));

            // One line under the title: new, kind of crash (an application crash shows its program instead), detail, dump
            string category = Localizer.CategoryName(c.Category);
            TextBlock line2 = ResFg(new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) }, "TextMuted");
            if (same.Any(x => _newCrashKeys.Contains(x.Key))) AddMetaRun(line2, Localizer.S("crashes.new"), "DangerFg");
            if (c.Category != CrashCategory.AppCrash && c.ShortTitle != category) AddMetaRun(line2, category, fg);
            AddMetaRun(line2, c.ShortDetail, null);
            if (same.Any(x => x.Dump != null)) AddMetaRun(line2, ".dmp", null);
            t.Children.Add(line2);
            Grid.SetColumn(t, 1);
            row.Children.Add(t);

            StackPanel when = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            when.Children.Add(ResFg(new TextBlock { Text = c.Time.ToString("dd/MM HH:mm"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right }, "TextMuted"));
            if (count.Length > 0)
                when.Children.Add(ResFg(new TextBlock { Text = count, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) }, "TextPrimary"));
            Grid.SetColumn(when, 2);
            row.Children.Add(when);

            var wrap = new ClickableCard
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand,
                Focusable = true,
                Child = row
            };
            if (selected)
            {
                wrap.SetResourceReference(Border.BackgroundProperty, "AccentSoftBg");
                wrap.BorderBrush = Brushes.Transparent;
                // Accent mark on the left, like a selected row in Windows 11
                _crashMark = ResBg(new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-13, 0, 0, 0) }, "Accent");
                row.Children.Add(_crashMark);
            }
            else
            {
                wrap.Background = Brushes.Transparent;
                wrap.BorderBrush = Brushes.Transparent;
                wrap.MouseEnter += (s, e) => wrap.SetResourceReference(Border.BackgroundProperty, "HoverOverlay");
                wrap.MouseLeave += (s, e) => wrap.Background = Brushes.Transparent;
            }
            // The row answers for the open crash of the group, else for its latest one
            string key = selected ? _selectedCrashKey : c.Key;
            wrap.Tag = key;
            wrap.Activated += () => SelectCrash(key);
            System.Windows.Automation.AutomationProperties.SetName(wrap, category + " — " + c.ShortTitle + " — " + c.ShortDetail
                + " — " + c.Time.ToString("g", Localizer.Culture) + (count.Length > 0 ? " — " + count : ""));
            return wrap;
        }

        /// <summary>Adds one part to a line of small text, after a " · " when it is not the first.</summary>
        private static void AddMetaRun(TextBlock line, string text, string fgKey)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (line.Inlines.Count > 0) line.Inlines.Add(new System.Windows.Documents.Run("  ·  "));
            var run = new System.Windows.Documents.Run(text);
            if (fgKey != null) run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, fgKey);
            line.Inlines.Add(run);
        }

        private void SelectCrash(string key)
        {
            // The list is rebuilt: give the keyboard focus back to the chosen row.
            bool hadFocus = _crashListPanel != null && _crashListPanel.IsKeyboardFocusWithin;
            bool another = _selectedCrashKey != key;
            Border oldMark = _crashMark;
            double? oldY = another && oldMark != null && oldMark.IsVisible ? oldMark.TranslatePoint(new Point(0, 0), _crashListPanel).Y : (double?)null;
            _selectedCrashKey = key;
            RenderCrashList();
            if (another && IsVisible)
            {
                // The accent mark slides to the chosen row, and the panel's text comes in softly
                _crashListPanel.UpdateLayout();
                if (oldY.HasValue && _crashMark != null && _crashMark != oldMark && _crashMark.IsVisible)
                    Motion.SlideMark(_crashMark, 0, oldY.Value - _crashMark.TranslatePoint(new Point(0, 0), _crashListPanel).Y);
                Motion.Enter(_crashDrawer.Child as FrameworkElement, 24, 0);
            }
            if (!hadFocus) return;
            foreach (object child in _crashListPanel.Children)
            {
                var row = child as ClickableCard;
                if (row != null && (row.Tag as string) == key) { row.Focus(); break; }
            }
        }

        /// <summary>Navigates to Crashs and opens the given crash (used by the home page).</summary>
        private void OpenCrash(string key)
        {
            _selectedCrashKey = key;
            var c = _crashEntries.FirstOrDefault(x => x.Key == key);
            if (c != null && _lastResult != null)
            {
                DateTime? start = GetStartTimeForRange(_lastResult.Hardware);
                if (start.HasValue && c.Time < start.Value)
                {
                    _selectedRangeMode = 2;
                    _suppressDropdownEvents = true;
                    _cbTimeframe.SelectedIndex = 2;
                    _suppressDropdownEvents = false;
                }
            }
            _eventFilterMode = 0;
            _suppressDropdownEvents = true;
            _cbEventCategory.SelectedIndex = 0;
            _suppressDropdownEvents = false;
            SwitchTab(TabCrashes);
            if (_crashGuideActive) SwitchCrashSubTab(false);
            RenderCrashList();
            // Once the rows have their place: an older crash is further down the list.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                var row = _crashListPanel.Children.OfType<ClickableCard>().FirstOrDefault(r => (r.Tag as string) == key);
                if (row != null) row.BringIntoView();
            }));
        }

        private void CloseCrashDrawer()
        {
            _crashDrawer.Visibility = Visibility.Collapsed;
            _crashDrawerColumn.Width = new GridLength(0);
        }

        // ==================== DETAIL PANEL ====================
        private ComboBox _cbOccurrence;

        /// <summary>"4 times" and the dates: the list has one row for them, each crash is opened from here.</summary>
        private UIElement BuildOccurrencePicker(CrashEntry open, List<CrashEntry> same)
        {
            string count = Localizer.P("crashes.times", same.Count);
            StackPanel line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            line.Children.Add(ResFg(new TextBlock { Text = count, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }, "TextPrimary"));
            ComboBox cb = new ComboBox { MinWidth = 170 };
            foreach (var x in same) cb.Items.Add(x.Time.ToString("g", Localizer.Culture));
            cb.SelectedIndex = same.FindIndex(x => x.Key == open.Key);
            System.Windows.Automation.AutomationProperties.SetName(cb, open.ShortTitle + " — " + count);
            cb.SelectionChanged += (s, e) =>
            {
                if (cb.SelectedIndex < 0) return;
                string key = same[cb.SelectedIndex].Key;
                bool hadFocus = cb.IsKeyboardFocusWithin;
                // The panel is rebuilt: let the drop-down close first, then give the focus back to the new one.
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_cbOccurrence != cb) return;
                    SelectCrash(key);
                    if (hadFocus && _cbOccurrence != null) _cbOccurrence.Focus();
                }));
            };
            _cbOccurrence = cb;
            line.Children.Add(cb);
            return line;
        }

        private TextBox _drawerAiOutput;
        private Button _btnDrawerAi;

        private void ShowCrashDrawer(CrashEntry c)
        {
            // Another crash: stop its AI stream so the new "Ask the AI" button starts instead of cancelling.
            bool keepAiStream = PrepareDrawerAiFor(c.Key);
            TextBox previousAiOutput = _drawerAiOutput;
            _crashDrawerColumn.Width = new GridLength(400);
            _crashDrawer.Visibility = Visibility.Visible;

            Grid shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel p = new StackPanel { Margin = new Thickness(20, 18, 16, 12) };
            sv.Content = p;
            shell.Children.Add(sv);

            // Pills + close
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            WrapPanel pills = new WrapPanel();
            string bg, fg;
            CategoryColors(c.Category, out bg, out fg);
            Border catPill = MakePill(Localizer.CategoryName(c.Category), bg, fg);
            catPill.Margin = new Thickness(0, 0, 6, 0);
            pills.Children.Add(catPill);
            if (c.Dump != null)
                pills.Children.Add(MakePill(Localizer.S("crashes.dump_decoded"), "BgSubtle", "TextSecondary"));
            top.Children.Add(pills);
            Button close = CreateNavButton(ResFg(Ds.Icon(Glyph.Cancel, 11), "TextMuted"));
            close.Width = 28;
            close.Height = 28;
            close.Padding = new Thickness(0);
            close.Margin = new Thickness(0);
            close.ToolTip = Localizer.S("crashes.close_panel");
            close.Click += (s, e) => CloseCrashDrawer();
            Grid.SetColumn(close, 1);
            top.Children.Add(close);
            p.Children.Add(top);

            p.Children.Add(ResFg(new TextBlock { Text = c.ShortTitle, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 4) }, "TextPrimary"));
            if (c.ShortDetail.Length > 0)
                p.Children.Add(ResFg(new TextBlock { Text = c.ShortDetail, FontSize = 12, TextWrapping = TextWrapping.Wrap }, "TextMuted"));
            var same = FilteredCrashes().Where(x => x.GroupKey == c.GroupKey).OrderByDescending(x => x.Time).ToList();
            _cbOccurrence = null;
            if (same.Count > 1 && same.Any(x => x.Key == c.Key))
                p.Children.Add(BuildOccurrencePicker(c, same));
            else
                p.Children.Add(ResFg(new TextBlock { Text = c.Time.ToString("f", Localizer.Culture), FontSize = 12, Margin = new Thickness(0, 2, 0, 0) }, "TextMuted"));

            // Plain explanation
            string plain = CrashCatalog.PlainExplanation(c);
            if (!string.IsNullOrWhiteSpace(plain))
            {
                Border box = new Border { Margin = new Thickness(0, 16, 0, 0) };
                TextBlock tb = ResFg(new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 21 }, "TextPrimary");
                var lead = new System.Windows.Documents.Run(Localizer.S("crashes.in_plain_words")) { FontWeight = FontWeights.SemiBold };
                lead.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "TextPrimary");
                tb.Inlines.Add(lead);
                tb.Inlines.Add(new System.Windows.Documents.Run(plain));
                box.Child = tb;
                p.Children.Add(box);
            }

            // The last minutes, as the Sentinel recorded them
            p.Children.Add(DrawerLabel(Localizer.S("recorder.title")));
            AddRecording(p, _lastResult == null ? null : Recording.For(c, _lastResult.Recordings, _lastResult.Boots), 5);

            // Dump analysis
            if (c.Dump != null)
            {
                p.Children.Add(DrawerLabel(Localizer.S("crashes.dump_analysis")));
                bool proven = c.Dump.Certainty == CulpritCertainty.Proven; // red and a check mark are for proof only
                Grid kv = new Grid();
                kv.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                kv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                AddKv(kv, CrashCatalog.ModuleLabel(c.Dump), CrashCatalog.ModuleValue(c.Dump), proven ? "DangerFg" : null);
                AddKv(kv, Localizer.S("crashes.code"), c.Dump.BugCheckOrException, null);
                if (!string.Equals(c.Dump.ProcessName, "System", StringComparison.OrdinalIgnoreCase))
                    AddKv(kv, Localizer.S("crashes.process"), c.Dump.ProcessName, null);
                if (c.Dump.StackModules != null && c.Dump.StackModules.Count > 0)
                    AddKv(kv, Localizer.S("crashes.drivers_on_the_stack"), string.Join(" → ", c.Dump.StackModules), null);
                if (c.Dump.BugCheckParameters != null && c.Dump.BugCheckParameters.Count == 4)
                    AddKv(kv, Localizer.S("crashes.parameters"), string.Join("\n", c.Dump.BugCheckParameters), null);
                if (c.Dump.OsBuild > 0)
                    AddKv(kv, Localizer.S("crashes.windows_build"), c.Dump.OsBuild.ToString(), null);
                AddKv(kv, Localizer.S("crashes.file"), c.Dump.FileName + "  (" + CrashCatalog.FormatSize(c.Dump.FileSizeBytes) + ")", null);
                p.Children.Add(kv);

                string evidence = Localizer.T(c.Dump.CulpritEvidenceFr, c.Dump.CulpritEvidenceEn);
                if (!string.IsNullOrEmpty(evidence))
                {
                    StackPanel ev = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                    TextBlock evIcon = ResFg(Ds.Icon(c.Dump.WinDbgDisagrees ? Glyph.Warning : proven ? Glyph.CheckMark : Glyph.Info, 11),
                        c.Dump.WinDbgDisagrees ? "WarnFg" : proven ? "SuccessFg" : "TextMuted");
                    evIcon.Margin = new Thickness(0, 2, 7, 0);
                    evIcon.VerticalAlignment = VerticalAlignment.Top;
                    ev.Children.Add(evIcon);
                    ev.Children.Add(ResFg(new TextBlock { Text = evidence, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 }, "TextSecondary"));
                    p.Children.Add(ev);
                }

                DriverInfo drv = _lastResult != null ? DriverInventory.FindByImage(_lastResult.Drivers, c.Dump.PrimaryCulpritModule) : null;
                if (drv != null)
                {
                    p.Children.Add(DrawerLabel(Localizer.S("crashes.installed_driver")));
                    Border db = ResBorder(new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Padding = new Thickness(12, 9, 10, 9) }, "BorderCard");
                    Grid dg = new Grid();
                    dg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    dg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    StackPanel dt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                    dt.Children.Add(ResFg(new TextBlock { Text = drv.DeviceName, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, "TextPrimary"));
                    string ver = drv.Provider + " " + drv.Version + (drv.Date.HasValue ? " · " + Localizer.DayMonthYear(drv.Date.Value) : "");
                    dt.Children.Add(ResFg(new TextBlock { Text = ver, FontSize = 12, FontFamily = Ds.MonoFont, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }, drv.IsOld ? "WarnFg" : "TextMuted"));
                    dg.Children.Add(dt);
                    Button upd = CreateFlatButton(Localizer.S("crashes.update"), "BgCard", "TextPrimary", "BorderCard", new Thickness(10, 4, 10, 4), 12);
                    upd.VerticalAlignment = VerticalAlignment.Center;
                    string q = drv.Provider + " " + drv.DeviceName + " driver download";
                    upd.Click += (s, e) => ExecuteQuickAction(null, q);
                    Grid.SetColumn(upd, 1);
                    dg.Children.Add(upd);
                    db.Child = dg;
                    p.Children.Add(db);
                }

                p.Children.Add(BuildDeepAnalysisSection(c));
            }
            else if (c.Event != null && (c.Category == CrashCategory.BSOD) && _lastResult != null && _lastResult.MinidumpFolderNeedsAdmin)
            {
                p.Children.Add(DrawerLabel(Localizer.S("crashes.dump_analysis")));
                Button unlock = CreateFlatButton(_btnAdminScanDumps.Content as string ?? Localizer.S("crashes.read_c_windows_minidump_2"),
                    "AccentSoftBg", "AccentText", "AccentSoftBg", new Thickness(12, 6, 12, 6), 12);
                unlock.HorizontalAlignment = HorizontalAlignment.Left;
                unlock.Click += OnRunAdminDeepScanClick;
                p.Children.Add(ResFg(new TextBlock
                {
                    Text = Localizer.S("crashes.this_blue_screen_s_dmp_file"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 8)
                }, "TextSecondary"));
                p.Children.Add(unlock);
            }

            // Raw event (collapsed by default)
            if (c.Event != null)
            {
                string raw = Localizer.T(c.Event.DetailsFr, c.Event.DetailsEn);
                if (!string.IsNullOrWhiteSpace(raw) && raw.Trim() != plain)
                {
                    Expander ex = new Expander { Margin = new Thickness(0, 14, 0, 0) };
                    ex.Header = ResFg(new TextBlock { Text = Localizer.S("crashes.full_windows_message"), FontSize = 12, FontWeight = FontWeights.SemiBold }, "TextSecondary");
                    ex.SetResourceReference(Control.ForegroundProperty, "TextSecondary");
                    TextBox rawBox = ResFg(new TextBox
                    {
                        Text = c.Event.Source + " · " + c.Event.CodeOrId + "\n\n" + raw,
                        IsReadOnly = true,
                        TextWrapping = TextWrapping.Wrap,
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        FontFamily = Ds.MonoFont,
                        FontSize = 12,
                        Margin = new Thickness(0, 8, 0, 0)
                    }, "TextSecondary");
                    ex.Content = rawBox;
                    p.Children.Add(ex);
                }
            }

            // Related fixes
            var ids = CrashCatalog.RelatedFixIds(c);
            var related = (_lastResult != null && _lastResult.Fixes != null)
                ? ids.Select(id => _lastResult.Fixes.FirstOrDefault(f => f.Id == id))
                     .Where(f => f != null && f.IsApplicableTo(_lastResult.Hardware) && f.Status != FixStatus.Info)
                     .Take(4).ToList()
                : new List<RegistryFixItem>();
            if (related.Count > 0)
            {
                p.Children.Add(DrawerLabel(Localizer.S("crashes.related_fixes")));
                foreach (var f in related)
                    p.Children.Add(BuildDrawerFixRow(f));
            }

            p.Children.Add(BuildForumHelpBox(c));

            // AI answer area
            p.Children.Add(DrawerLabel(Localizer.S("crashes.ai_opinion")));
            _drawerAiOutput = ResFg(new TextBox
            {
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 14,
                Text = AiHintText()
            }, "TextSecondary");
            p.Children.Add(_drawerAiOutput);

            // Footer actions
            Border foot = ResBorder(new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 12, 16, 14) }, "BorderCard");
            Grid fg2 = new Grid();
            fg2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fg2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            fg2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _btnDrawerAi = CreatePrimaryButton(Localizer.S("crashes.ask_the_ai"), "Accent", "OnAccent", new Thickness(12, 7, 12, 7), 13);
            _btnDrawerAi.HorizontalAlignment = HorizontalAlignment.Stretch;
            CrashEntry captured = c;
            string capturedKey = c.Key;
            _btnDrawerAi.Click += (s, e) => RunDrawerAi(AiAssistant.BuildStructuredPrompt(_lastResult, CrashCatalog.AiFocusQuestion(captured)), capturedKey);
            fg2.Children.Add(_btnDrawerAi);
            if (keepAiStream) ReattachDrawerAi(previousAiOutput);
            Button forum = CreateFlatButton(Localizer.S("crashes.copy_for_forum"), "BgCard", "TextPrimary", "BorderStrong", new Thickness(12, 7, 12, 7), 13);
            forum.HorizontalAlignment = HorizontalAlignment.Stretch;
            forum.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(CrashCatalog.ForumMarkdown(captured, _lastResult));
                    SetToast(Localizer.S("crashes.summary_copied_ready_to_paste_on"), "SuccessFg");
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Clipboard");
                    SetToast(Localizer.S("ai.clipboard_busy_try_again"), "WarnFg");
                }
            };
            Grid.SetColumn(forum, 2);
            fg2.Children.Add(forum);
            foot.Child = fg2;
            Grid.SetRow(foot, 1);
            shell.Children.Add(foot);

            _crashDrawer.Child = shell;
        }

        /// <summary>
        /// A dump alone can mislead: invites the user to share the whole picture (summary, .dmp file,
        /// what they were doing) when asking for help, instead of relying on the explanation alone.
        /// </summary>
        private UIElement BuildForumHelpBox(CrashEntry c)
        {
            StackPanel host = new StackPanel();
            host.Children.Add(DrawerLabel(Localizer.S("crashes.asking_for_help")));
            Border box = ResBorder(new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 11)
            }, "BorderCard");
            StackPanel inner = new StackPanel();
            // Grid, not a horizontal StackPanel: the text must wrap to the drawer's width.
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock icon = ResFg(Ds.Icon(Glyph.Info, 11), "TextMuted");
            icon.Margin = new Thickness(0, 2, 8, 0);
            icon.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(icon);
            string dumpPath = c.Dump != null ? ReadableDumpPath(c.Dump) : null;
            TextBlock body = ResFg(new TextBlock
            {
                Text = Localizer.S(dumpPath != null ? "crashes.forum_help_with_dump" : "crashes.forum_help_no_dump"),
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap
            }, "TextSecondary");
            Grid.SetColumn(body, 1);
            row.Children.Add(body);
            inner.Children.Add(row);
            if (dumpPath != null)
            {
                Button show = CreateFlatButton(Localizer.S("crashes.show_the_dmp_file"), "BgCard", "TextPrimary", "BorderCard", new Thickness(10, 4, 10, 4), 12);
                show.HorizontalAlignment = HorizontalAlignment.Left;
                show.Margin = new Thickness(19, 8, 0, 0);
                show.Click += (s, e) =>
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                            Arguments = "/select,\"" + dumpPath + "\"",
                            UseShellExecute = false
                        });
                    }
                    catch (Exception ex) { Log.Warn(ex, "Show dump"); }
                };
                inner.Children.Add(show);
            }
            box.Child = inner;
            host.Children.Add(box);
            return host;
        }

        // ==================== DEEP ANALYSIS (WinDbg) ====================
        private readonly HashSet<string> _deepRunning = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static string ReadableDumpPath(MinidumpReportItem d)
        {
            if (d == null) return null;
            if (!string.IsNullOrEmpty(d.LocalCopyPath) && System.IO.File.Exists(d.LocalCopyPath)) return d.LocalCopyPath;
            try
            {
                using (System.IO.File.OpenRead(d.FullPath)) { }
                return d.FullPath;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The module WinDbg names replaces ours everywhere at once: crash, fixes, drivers, text report.</summary>
        private void ApplyDeepResult(string path)
        {
            if (_lastResult == null || _lastResult.Minidumps == null) return;
            foreach (var d in _lastResult.Minidumps.Where(d => string.Equals(d.LocalCopyPath, path, StringComparison.OrdinalIgnoreCase)
                                                             || string.Equals(d.FullPath, path, StringComparison.OrdinalIgnoreCase)))
                DeepAnalyzer.ApplyCached(d);
            RebuildCrashEntries(_lastResult);
            RenderDrivers(_lastResult);
            _txtReportBox.Text = GeneratePlainReportV4(_lastResult);
        }

        private UIElement BuildDeepAnalysisSection(CrashEntry c)
        {
            StackPanel host = new StackPanel();
            host.Children.Add(DrawerLabel(Localizer.S("crashes.windbg_analysis")));
            string path = ReadableDumpPath(c.Dump);
            DeepAnalysisResult cached = DeepAnalyzer.Cached(c.Dump);

            if (cached != null && cached.Ok)
            {
                Grid kv = new Grid();
                kv.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                kv.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                AddKv(kv, "Bucket", cached.BucketId, "DangerFg");
                AddKv(kv, Localizer.S("crashes.image"), cached.ImageName + (string.IsNullOrEmpty(cached.ImageVersion) ? "" : "  (" + cached.ImageVersion + ")"), null);
                AddKv(kv, Localizer.S("crashes.symbol"), cached.SymbolName, null);
                host.Children.Add(kv);
                if (cached.StackFrames != null && cached.StackFrames.Count > 0)
                {
                    Expander ex = new Expander { Margin = new Thickness(0, 4, 0, 0) };
                    ex.Header = ResFg(new TextBlock { Text = Localizer.S("crashes.symbolized_call_stack"), FontSize = 12, FontWeight = FontWeights.SemiBold }, "TextSecondary");
                    ex.SetResourceReference(Control.ForegroundProperty, "TextSecondary");
                    ex.Content = ResFg(new TextBox
                    {
                        Text = string.Join("\n", cached.StackFrames),
                        IsReadOnly = true,
                        TextWrapping = TextWrapping.NoWrap,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        FontFamily = Ds.MonoFont,
                        FontSize = 12,
                        Margin = new Thickness(0, 6, 0, 0)
                    }, "TextSecondary");
                    host.Children.Add(ex);
                }
                return host;
            }

            TextBlock status = ResFg(new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }, "TextSecondary");
            host.Children.Add(status);

            if (path == null)
            {
                status.Text = Localizer.S("crashes.the_dmp_file_is_protected_read");
                return host;
            }

            if (!DeepAnalyzer.IsAvailable)
            {
                status.Text = Localizer.S("crashes.microsoft_s_debugger_windbg_gives_the");
                Button install = CreateFlatButton(Localizer.S("crashes.install_windbg"), "BgCard", "TextPrimary", "BorderCard", new Thickness(12, 6, 12, 6), 12);
                install.HorizontalAlignment = HorizontalAlignment.Left;
                install.Click += (s, e) =>
                {
                    if (DeepAnalyzer.LaunchInstaller())
                        SetToast(Localizer.S("crashes.windbg_install_started_come_back_to"), "AccentText");
                };
                host.Children.Add(install);
                return host;
            }

            bool running = _deepRunning.Contains(path);
            status.Text = running
                ? Localizer.S("crashes.analyzing_20_s_longer_the_first")
                : (cached != null && !cached.Ok
                    ? Localizer.S("crashes.the_last_analysis_failed") + cached.Error
                    : Localizer.S("crashes.windbg_is_installed_run_analyze_v"));
            Button run = CreateFlatButton(Localizer.S("crashes.run_windbg_analysis"), "BgCard", "TextPrimary", "BorderCard", new Thickness(12, 6, 12, 6), 12);
            run.HorizontalAlignment = HorizontalAlignment.Left;
            run.IsEnabled = !running;
            string key = c.Key;
            run.Click += async (s, e) =>
            {
                _deepRunning.Add(path);
                if (_selectedCrashKey == key) RenderCrashList();
                DeepAnalysisResult r;
                try
                {
                    r = await System.Threading.Tasks.Task.Run(() => DeepAnalyzer.Analyze(path));
                }
                finally
                {
                    _deepRunning.Remove(path);
                }
                SetToast(r.Ok
                        ? Localizer.S("crashes.windbg_analysis_done") + r.BucketId
                        : Localizer.S("crashes.windbg_analysis_failed") + r.Error,
                    r.Ok ? "SuccessFg" : "WarnFg");
                if (r.Ok) ApplyDeepResult(path);
                if (_selectedCrashKey == key) RenderCrashList();
            };
            host.Children.Add(run);
            return host;
        }

        private TextBlock DrawerLabel(string text)
        {
            return ResFg(new TextBlock
            {
                Text = text,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 24, 0, 8)
            }, "TextPrimary");
        }

        private void AddKv(Grid kv, string key, string value, string valueBrush)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            int r = kv.RowDefinitions.Count;
            kv.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock k = ResFg(new TextBlock { Text = key, FontSize = 12, Margin = new Thickness(0, 0, 14, 6) }, "TextMuted");
            Grid.SetRow(k, r);
            kv.Children.Add(k);
            TextBlock v = ResFg(new TextBlock { Text = value, FontSize = 12, FontFamily = Ds.MonoFont, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }, valueBrush ?? "TextPrimary");
            Grid.SetRow(v, r);
            Grid.SetColumn(v, 1);
            kv.Children.Add(v);
        }

        private UIElement BuildDrawerFixRow(RegistryFixItem f)
        {
            Border b = ResBorder(new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 6)
            }, "BorderCard");
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            t.Children.Add(ResFg(new TextBlock { Text = f.Title, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, "TextPrimary"));
            t.Children.Add(ResFg(new TextBlock { Text = f.CurrentValue, FontSize = 12, FontFamily = Ds.MonoFont, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) }, "TextMuted"));
            g.Children.Add(t);

            UIElement right;
            if (f.Status == FixStatus.Applied)
            {
                right = MakePill(Localizer.S("crashes.active"), "SuccessSoftBg", "SuccessFg");
            }
            else
            {
                string id = f.Id;
                Button apply = CreateFlatButton(Localizer.S("opt_tweaks.apply"),
                    f.Status == FixStatus.Recommended ? "Accent" : "BgCard",
                    f.Status == FixStatus.Recommended ? "OnAccent" : "AccentText",
                    f.Status == FixStatus.Recommended ? "Accent" : "BorderCard",
                    new Thickness(11, 4, 11, 4), 12);
                apply.VerticalAlignment = VerticalAlignment.Center;
                apply.Click += (s, e) => ExecuteSingleFix(id + "_apply", id, s);
                right = apply;
            }
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            b.Child = g;
            return b;
        }

        private string AiHintText()
        {
            var prov = Localizer.CachedSettings != null ? (AiProviderType)Localizer.CachedSettings.AiProvider : AiProviderType.Gemini;
            bool ready = prov == AiProviderType.OllamaLocal || (Localizer.CachedSettings != null && !string.IsNullOrEmpty(Localizer.CachedSettings.AiApiKey));
            return ready
                ? Localizer.S("crashes.ask_the_ai_sends_this_crash")
                : Localizer.S("crashes.no_ai_assistant_set_up_yet");
        }

        private System.Threading.CancellationTokenSource _aiCts;
        /// <summary>Crash key (or <see cref="SystemReviewAiKey"/>) the running AI stream belongs to.</summary>
        private string _drawerAiKey;
        private const string SystemReviewAiKey = "\u0001system-review";

        /// <summary>Stops the running drawer AI stream (if any) and frees the panel for a new request.</summary>
        private void CancelDrawerAi()
        {
            var cts = _aiCts;
            _aiCts = null;          // the old run sees it is no longer current and leaves the UI alone
            _drawerAiBusy = false;
            _drawerAiKey = null;
            if (cts != null)
            {
                try { cts.Cancel(); }
                catch (ObjectDisposedException) { }
            }
        }

        /// <summary>
        /// Called before the drawer is rebuilt for <paramref name="key"/>: a stream for another crash is
        /// cancelled; a stream for the same crash keeps running and is re-attached to the new controls.
        /// </summary>
        private bool PrepareDrawerAiFor(string key)
        {
            if (!_drawerAiBusy) return false;
            if (_drawerAiKey == key) return true;
            CancelDrawerAi();
            return false;
        }

        /// <summary>Re-attaches a still-running stream to a rebuilt drawer (same crash).</summary>
        private void ReattachDrawerAi(TextBox previousOutput)
        {
            if (_btnDrawerAi != null) _btnDrawerAi.Content = Localizer.S("crashes.stop");
            if (_drawerAiOutput != null && previousOutput != null && !ReferenceEquals(previousOutput, _drawerAiOutput))
            {
                _drawerAiOutput.Text = previousOutput.Text;
                _drawerAiOutput.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
            }
        }

        private async void RunDrawerAi(string prompt, string aiKey)
        {
            if (_drawerAiOutput == null) return;
            if (_drawerAiBusy)
            {
                // Second click = stop.
                if (_aiCts != null) _aiCts.Cancel();
                return;
            }
            var s = Localizer.CachedSettings ?? new AppSettings();
            AiProviderType provider = Enum.IsDefined(typeof(AiProviderType), s.AiProvider) ? (AiProviderType)s.AiProvider : AiProviderType.Gemini;
            string key = s.AiApiKey ?? "";
            string model = provider == AiProviderType.Claude ? s.ClaudeModel
                         : provider == AiProviderType.OllamaLocal ? (string.IsNullOrWhiteSpace(s.OllamaModel) ? "llama3.2" : s.OllamaModel)
                         : null;
            if (provider != AiProviderType.OllamaLocal && string.IsNullOrEmpty(key))
            {
                SetToast(Localizer.S("crashes.set_up_an_ai_assistant_in"), "WarnFg");
                SwitchTab(TabSettings);
                return;
            }

            _drawerAiBusy = true;
            _drawerAiKey = aiKey;
            var cts = new System.Threading.CancellationTokenSource();
            _aiCts = cts;
            // The drawer can be rebuilt for the same crash while streaming: always write to the
            // current controls, and only while this run is still the current one.
            Func<bool> isCurrent = () => ReferenceEquals(_aiCts, cts);
            object btnContent = _btnDrawerAi != null ? _btnDrawerAi.Content : null;
            if (_btnDrawerAi != null) _btnDrawerAi.Content = Localizer.S("crashes.stop");
            _drawerAiOutput.Text = Localizer.S("crashes.thinking");
            _drawerAiOutput.SetResourceReference(Control.ForegroundProperty, "TextMuted");

            bool first = true;
            Action<string> onDelta = chunk => Dispatcher.BeginInvoke(new Action(() =>
            {
                TextBox target = _drawerAiOutput;
                if (!isCurrent() || target == null) return;
                if (first) { target.Text = ""; target.SetResourceReference(Control.ForegroundProperty, "TextPrimary"); first = false; }
                target.AppendText(chunk);
            }));

            try
            {
                AiReply reply = await AiAssistant.StreamAsync(provider, key, model, prompt, onDelta, cts.Token);
                // Let queued chunks land, then show the authoritative final text.
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                if (isCurrent() && _drawerAiOutput != null)
                {
                    _drawerAiOutput.Text = reply.Text;
                    _drawerAiOutput.SetResourceReference(Control.ForegroundProperty, reply.Ok ? "TextPrimary" : "WarnFg");
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "AI query");
                if (isCurrent() && _drawerAiOutput != null)
                {
                    _drawerAiOutput.Text = ex.Message;
                    _drawerAiOutput.SetResourceReference(Control.ForegroundProperty, "DangerFg");
                }
            }
            finally
            {
                if (isCurrent())
                {
                    _drawerAiBusy = false;
                    _drawerAiKey = null;
                    _aiCts = null;
                    if (_btnDrawerAi != null) _btnDrawerAi.Content = btnContent;
                }
                cts.Dispose();
            }
        }
        /// <summary>Whole-system AI review from the home page when there is no crash to focus on.</summary>
        private void OpenSystemAiReview()
        {
            SwitchTab(TabCrashes);
            bool keepAiStream = PrepareDrawerAiFor(SystemReviewAiKey);
            TextBox previousAiOutput = _drawerAiOutput;
            if (_crashGuideActive) SwitchCrashSubTab(false);
            _crashDrawerColumn.Width = new GridLength(400);
            _crashDrawer.Visibility = Visibility.Visible;

            StackPanel p = new StackPanel { Margin = new Thickness(20, 18, 20, 16) };
            p.Children.Add(MakePill(Localizer.S("crashes.full_check_up"), "AccentSoftBg", "AccentText"));
            p.Children.Add(ResFg(new TextBlock { Text = Localizer.S("crashes.ai_system_check_up"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 12) }, "TextPrimary"));
            _drawerAiOutput = ResFg(new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 14, Text = AiHintText() }, "TextSecondary");
            p.Children.Add(_drawerAiOutput);
            _btnDrawerAi = CreatePrimaryButton(Localizer.S("crashes.run_check_up"), "Accent", "OnAccent", new Thickness(14, 7, 14, 7), 13);
            _btnDrawerAi.HorizontalAlignment = HorizontalAlignment.Left;
            _btnDrawerAi.Margin = new Thickness(0, 14, 0, 0);
            _btnDrawerAi.Click += (s, e) => RunDrawerAi(AiAssistant.BuildStructuredPrompt(_lastResult, ""), SystemReviewAiKey);
            p.Children.Add(_btnDrawerAi);
            if (keepAiStream) ReattachDrawerAi(previousAiOutput);
            _crashDrawer.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p };
        }

        private UIElement MakeEmptyState(string glyph, string fgKey, string title, string body)
        {
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(32, 48, 32, 48), MaxWidth = 460 };
            Border ic = ResBg(new Border { Height = 40, HorizontalAlignment = HorizontalAlignment.Center, Child = ResFg(Ds.Icon(glyph, 32), fgKey) }, "Clear");
            sp.Children.Add(ic);
            sp.Children.Add(ResFg(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 6) }, "TextPrimary"));
            sp.Children.Add(ResFg(new TextBlock { Text = body, FontSize = 14, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, LineHeight = 19 }, "TextSecondary"));
            return sp;
        }
    }
}
