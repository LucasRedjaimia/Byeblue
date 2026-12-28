using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using System.Windows.Threading;

namespace WinCrashDoctor
{
    public enum ToastKind
    {
        Info,
        Success,
        Warning,
        Error
    }

    /// <summary>
    /// Window shell: custom title bar, collapsible sidebar, toast notifications,
    /// quiet status line and page transitions.
    /// </summary>
    public partial class MainWindow
    {
        private Button _btnCaptionMax;
        private Button _btnCaptionMin;
        private Button _btnCaptionClose;
        private Button _btnSidebarToggle;
        private Button _navSettingsButton;
        private StackPanel _toastHost;
        private Border _statusDot;
        private const int MaxToasts = 4;

        // ==================== TITLE BAR ====================
        private UIElement BuildTitleBar()
        {
            Grid bar = new Grid { Background = Brushes.Transparent };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

            Button toggle = CreateNavButton(ResFg(Ds.Icon(Glyph.GlobalNav, 14), "TextSecondary"));
            _btnSidebarToggle = toggle;
            toggle.Width = 40;
            toggle.Height = 32;
            toggle.Padding = new Thickness(0);
            toggle.Margin = new Thickness(0, 0, 8, 0);
            toggle.Click += (s, e) => ApplySidebarCollapsed(!_sidebarCollapsed, true);
            WindowChrome.SetIsHitTestVisibleInChrome(toggle, true);
            left.Children.Add(toggle);

            Image logo = new Image { Width = 16, Height = 16, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            logo.SetResourceReference(Image.SourceProperty, "BrandLogoSmall");
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
            left.Children.Add(logo);

            TextBlock word = new TextBlock { Text = "Byeblue", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            ResFg(word, "TextPrimary");
            left.Children.Add(word);

            // Full version (6.5.1, not 6.5): after a fix release the badge must show that the update happened.
            string versionText = UpdateChecker.CurrentVersionText;
            TextBlock ver = ResFg(new TextBlock { Text = versionText, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }, "TextMuted");
            left.Children.Add(ver);

            Grid.SetColumn(left, 0);
            bar.Children.Add(left);

            StackPanel caps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            _btnCaptionMin = CaptionButton(Glyph.Minimize, "DfCaptionButton", () => WindowState = WindowState.Minimized);
            caps.Children.Add(_btnCaptionMin);
            _btnCaptionMax = CaptionButton(Glyph.Maximize, "DfCaptionButton",
                () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            caps.Children.Add(_btnCaptionMax);
            _btnCaptionClose = CaptionButton(Glyph.Close, "DfCaptionCloseButton", () => Close());
            caps.Children.Add(_btnCaptionClose);
            if (WindowShell.NativeCaptionButtons)
            {
                // DWM paints the real buttons here; keep the space free (3 x 46 px).
                caps.Children.Clear();
                caps.Width = 138;
                _btnCaptionMin = _btnCaptionMax = _btnCaptionClose = null;
            }
            Grid.SetColumn(caps, 2);
            bar.Children.Add(caps);

            StateChanged += (s, e) =>
            {
                if (_btnCaptionMax != null)
                    _btnCaptionMax.Content = WindowState == WindowState.Maximized ? Glyph.Restore : Glyph.Maximize;
            };

            RefreshShellLabels();
            return bar;
        }

        private Button CaptionButton(string glyph, string styleKey, Action onClick)
        {
            Button b = new Button { Content = glyph, Height = WindowShell.TitleBarHeight };
            b.SetResourceReference(StyleProperty, styleKey);
            b.Click += (s, e) => onClick();
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }

        private static void SetCaptionName(Button b, string name)
        {
            if (b == null) return;
            b.ToolTip = name;
            System.Windows.Automation.AutomationProperties.SetName(b, name);
        }

        /// <summary>Title-bar tooltips / automation names and collapsed-sidebar tooltips (called on every language switch).</summary>
        private void RefreshShellLabels()
        {
            if (_btnSidebarToggle != null)
            {
                _btnSidebarToggle.ToolTip = Localizer.S("shell.collapse_expand_menu");
                System.Windows.Automation.AutomationProperties.SetName(_btnSidebarToggle, Localizer.S("shell.menu"));
            }
            SetCaptionName(_btnCaptionMin, Localizer.S("shell.minimize"));
            SetCaptionName(_btnCaptionMax, Localizer.S("shell.maximize"));
            SetCaptionName(_btnCaptionClose, Localizer.S("shell.close"));

            // Sidebar entries: name + Ctrl+N shortcut for screen readers and in the tooltip.
            for (int i = 0; i < _navLabels.Length; i++)
            {
                if (_navLabels[i] == null || _navButtons[i] == null) continue;
                _navButtons[i].ToolTip = NavTooltip(i);
                System.Windows.Automation.AutomationProperties.SetName(_navButtons[i], _navLabels[i].Text);
                System.Windows.Automation.AutomationProperties.SetAcceleratorKey(_navButtons[i], NavShortcut(i));
            }
        }

        /// <summary>Collapsed sidebar: the section name (the label is hidden); always the keyboard shortcut.</summary>
        private string NavTooltip(int i)
        {
            return _sidebarCollapsed ? _navLabels[i].Text + "  ·  " + NavShortcut(i) : NavShortcut(i);
        }

        // ==================== SIDEBAR COLLAPSE ====================
        /// <summary>Used by the --screenshot harness; does not persist the choice.</summary>
        public void SetSidebarCollapsedForCapture(bool collapsed)
        {
            ApplySidebarCollapsed(collapsed, false);
        }

        private void ApplySidebarCollapsed(bool collapsed, bool persist)
        {
            _sidebarCollapsed = collapsed;
            if (_sidebarColumn == null) return;

            double width = collapsed ? SidebarCollapsedWidth : SidebarExpandedWidth, before = _sidebar.ActualWidth;
            int turn = ++_sidebarTurn;
            Action settle = () =>
            {
                if (turn != _sidebarTurn) return;
                _sidebar.BeginAnimation(WidthProperty, null);
                _sidebarColumn.Width = new GridLength(width);
            };
            if (IsLoaded && Motion.Enabled && Math.Abs(before - width) > 1)
            {
                _sidebarColumn.Width = GridLength.Auto; // follows the sidebar while it moves
                Motion.Resize(_sidebar, before, width, settle);
                if (!collapsed) Motion.Enter(_sidebarBottomStack, 0, 0);
            }
            else settle();
            _sidebar.Padding = collapsed ? new Thickness(10, 6, 10, 14) : new Thickness(12, 6, 12, 14);
            _sidebarBottomStack.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;

            for (int i = 0; i < _navLabels.Length; i++)
            {
                if (_navLabels[i] == null) continue;
                _navLabels[i].Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
                _navButtons[i].ToolTip = NavTooltip(i);
                _navButtons[i].Padding = collapsed ? new Thickness(6, 9, 6, 9) : new Thickness(8, 9, 10, 9);
            }
            RefreshNavBadgesForCollapse();

            if (persist && Localizer.CachedSettings != null)
            {
                Localizer.CachedSettings.SidebarCollapsed = collapsed;
                Localizer.SaveFullSettings(Localizer.CachedSettings);
            }
        }

        /// <summary>In collapsed mode the count badges would overflow: hide them (the icon tooltip remains).</summary>
        private void RefreshNavBadgesForCollapse()
        {
            if (!_sidebarCollapsed) return;
            if (_navHealthBadge != null) _navHealthBadge.Visibility = Visibility.Collapsed;
            if (_navFixesBadge != null) _navFixesBadge.Visibility = Visibility.Collapsed;
        }

        private int _sidebarTurn;

        /// <summary>
        /// The mark that travels along the menu. Each entry keeps its own mark for when nothing moves: this one, above the
        /// whole sidebar, replaces it on the way because the menu's scroll area would cut it off towards Settings.
        /// </summary>
        private Border _navMark;
        private int _navMarkTurn;

        private UIElement BuildNavMark()
        {
            _navMark = ResBg(new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Visibility = Visibility.Collapsed }, "Accent");
            var over = new Canvas { IsHitTestVisible = false };
            over.Children.Add(_navMark);
            return over;
        }

        private void SlideNavMark(Border from, Border to)
        {
            int turn = ++_navMarkTurn;
            to.Opacity = 1;
            if (from != null) from.Opacity = 1;
            if (!Motion.Enabled || !IsLoaded || from == null || from == to || !to.IsVisible || to.ActualHeight <= 0) { _navMark.Visibility = Visibility.Collapsed; return; }
            var over = (Canvas)_navMark.Parent;
            Point start = _navMark.Visibility == Visibility.Visible   // clicked again before it arrived
                ? new Point(Canvas.GetLeft(_navMark), Canvas.GetTop(_navMark)) + Motion.Offset(_navMark)
                : from.TranslatePoint(new Point(0, 0), over);
            Point end = to.TranslatePoint(new Point(0, 0), over);
            Canvas.SetLeft(_navMark, end.X);
            Canvas.SetTop(_navMark, end.Y);
            _navMark.Visibility = Visibility.Visible;
            to.Opacity = 0;
            Motion.SlideMark(_navMark, start.X - end.X, start.Y - end.Y, () =>
            {
                if (turn != _navMarkTurn) return; // already on its way elsewhere
                to.Opacity = 1;
                _navMark.Visibility = Visibility.Collapsed;
            });
        }

        // ==================== PAGE TRANSITIONS ====================
        private const double PanelShift = 72, PageShift = 32;

        /// <summary>Tabs of a page: the new panel comes from the side its tab is on.</summary>
        private static void SwapPanels(FrameworkElement old, FrameworkElement now, Button oldTab, Button nowTab)
        {
            if (old == now) return;
            Motion.Swap(old, now, TabSide(oldTab, nowTab) * PanelShift, 0);
        }

        /// <summary>1 when the second tab is on the right of the first one, -1 on its left.</summary>
        private static int TabSide(Button from, Button to)
        {
            var strip = to == null ? null : to.Parent as Panel;
            return strip == null || from == null ? 1 : Math.Sign(strip.Children.IndexOf(to) - strip.Children.IndexOf(from));
        }

        // ==================== STATUS LINE ====================
        private void SetStatus(string text, bool accent)
        {
            if (_lblToast == null) return;
            _lblToast.Text = text;
            _lblToast.SetResourceReference(TextBlock.ForegroundProperty, accent ? "AccentText" : "TextMuted");
            if (_statusDot != null) _statusDot.SetResourceReference(Border.BackgroundProperty, accent ? "Accent" : "TextMuted");
        }

        // ==================== TOASTS ====================
        /// <summary>Used by the --screenshot harness to capture the toast styles.</summary>
        public void ShowToastPreviewForCapture()
        {
            ShowToast(Localizer.S("shell.multiplane_overlay_mpo_disabled_overlayt"), ToastKind.Success);
            ShowToast(Localizer.S("shell.operation_cancelled_at_the_uac_administr"), ToastKind.Warning);
        }

        private UIElement BuildToastHost()
        {
            _toastHost = new StackPanel
            {
                Width = 380,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 24, 40)
            };
            return _toastHost;
        }

        private FrameworkElement _activeTipToast;

        private void ShowToast(string text, ToastKind kind, bool isTip = false)
        {
            if (_toastHost == null) { SetStatus(text, false); return; }
            text = text.TrimStart('✓', '✔', ' '); // the toast icon already says "success"

            // Collapse an identical toast that is still on screen instead of stacking duplicates.
            foreach (UIElement child in _toastHost.Children)
            {
                var existing = child as FrameworkElement;
                if (existing != null && (existing.Tag as string) == text) return;
            }
            while (_toastHost.Children.Count >= MaxToasts)
                _toastHost.Children.RemoveAt(0);

            string fg, glyph;
            switch (kind)
            {
                case ToastKind.Success: fg = "SuccessFg"; glyph = Glyph.Completed; break;
                case ToastKind.Warning: fg = "WarnFg"; glyph = Glyph.Warning; break;
                case ToastKind.Error: fg = "DangerFg"; glyph = Glyph.ErrorBadge; break;
                default: fg = "TextSecondary"; glyph = Glyph.Lightbulb; break;
            }

            Border card = ResBorder(ResBg(new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 11, 8, 11),
                Margin = new Thickness(0, 8, 0, 0),
                Tag = text,
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = ThemeManager.IsDark ? 0.4 : 0.14, Color = Colors.Black }
            }, "ToastBg"), "BorderCard");
            System.Windows.Automation.AutomationProperties.SetLiveSetting(card, System.Windows.Automation.AutomationLiveSetting.Polite);
            System.Windows.Automation.AutomationProperties.SetName(card, text);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border ic = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(4),
                VerticalAlignment = VerticalAlignment.Top,
                Child = ResFg(Ds.Icon(glyph, 16), fg)
            };
            Grid.SetColumn(ic, 0);
            g.Children.Add(ic);

            TextBlock msg = ResFg(new TextBlock
            {
                Text = text,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 60,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(11, 4, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            }, "TextPrimary");
            Grid.SetColumn(msg, 1);
            g.Children.Add(msg);

            Button close = CreateNavButton(ResFg(Ds.Icon(Glyph.Cancel, 10), "TextMuted"));
            close.Width = 26;
            close.Height = 26;
            close.Padding = new Thickness(0);
            close.Margin = new Thickness(0);
            close.VerticalAlignment = VerticalAlignment.Top;
            System.Windows.Automation.AutomationProperties.SetName(close, Localizer.S("shell.dismiss"));
            Grid.SetColumn(close, 2);
            g.Children.Add(close);

            card.Child = g;
            if (isTip)
            {
                // Only one section tip at a time: a new section replaces the previous tip.
                if (_activeTipToast != null) _toastHost.Children.Remove(_activeTipToast);
                _activeTipToast = card;
            }
            _toastHost.Children.Add(card);

            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(kind == ToastKind.Error ? 8 : kind == ToastKind.Warning ? 6 : kind == ToastKind.Info ? 8 : 4.5)
            };
            timer.Tick += (s, e) => { timer.Stop(); DismissToast(card); };
            card.MouseEnter += (s, e) => timer.Stop();
            card.MouseLeave += (s, e) => timer.Start();
            close.Click += (s, e) => { timer.Stop(); DismissToast(card); };
            timer.Start();

            Motion.Enter(card, 0, 24);
        }

        private void DismissToast(FrameworkElement card)
        {
            if (card == null || !_toastHost.Children.Contains(card)) return;
            Motion.FadeOut(card, () => _toastHost.Children.Remove(card));
        }
    }
}
