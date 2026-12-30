using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace WinCrashDoctor
{
    /// <summary>
    /// First-run welcome (5 screens; after an update, only the new ones, once) + one contextual tip the first time each section is opened.
    /// Replaces the former 23-step spotlight tour.
    /// </summary>
    public partial class MainWindow : Window
    {
        private Grid _rootGrid;
        private Grid _onboardingOverlay;
        private Button _btnTourGuide;
        private bool _initialTourTriggered = false;
        private AppSettings _appSettings;

        private bool _onboardingActive;
        private int _onboardingStepIndex;
        private StackPanel _onbDots;
        private TextBlock _lblOnbKicker;
        private TextBlock _lblOnbTitle;
        private TextBlock _lblOnbBody;
        private Button _btnOnbSkip;
        private Button _btnOnbBack;
        private Button _btnOnbNext;
        private Border _onbIllustration;

        private const int OnboardingSteps = 5;
        /// <summary>
        /// Raise it when screens are added at the end, and point <see cref="FirstNewStep"/> at the first of them: people who
        /// already went through the welcome then see only those, once.
        /// </summary>
        internal const int CurrentNews = 1;
        private const int FirstNewStep = 3;
        private int _onboardingFirstStep;

        /// <summary>Welcome not seen yet, or screens added since.</summary>
        internal static bool OnboardingDue(AppSettings s) { return s == null || !s.HasCompletedTour || s.SeenNews < CurrentNews; }

        private void BuildOnboardingOverlay()
        {
            _onboardingOverlay = new Grid { Visibility = Visibility.Collapsed };
            Border scrim = new Border();
            scrim.SetResourceReference(Border.BackgroundProperty, "ScrimBg");
            _onboardingOverlay.Children.Add(scrim);

            Border card = ResBorder(ResBg(new Border
            {
                Width = 520,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(32, 30, 32, 24),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { BlurRadius = 48, ShadowDepth = 14, Direction = 270, Opacity = 0.22, Color = Colors.Black }
            }, "ToastBg"), "BorderCard");

            StackPanel sp = new StackPanel();
            _onbIllustration = new Border { Height = 88, Margin = new Thickness(0, 0, 0, 22) };
            sp.Children.Add(_onbIllustration);

            _lblOnbKicker = ResFg(new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold }, "AccentText");
            _lblOnbTitle = ResFg(new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = Ds.DisplayFont, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) }, "TextPrimary");
            _lblOnbBody = ResFg(new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 21, MinHeight = 84 }, "TextSecondary");
            sp.Children.Add(_lblOnbKicker);
            sp.Children.Add(_lblOnbTitle);
            sp.Children.Add(_lblOnbBody);

            Grid foot = new Grid { Margin = new Thickness(0, 26, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _onbDots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foot.Children.Add(_onbDots);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            _btnOnbSkip = CreateFlatButton("", "Clear", "TextSecondary", "Clear", new Thickness(12, 7, 12, 7), 13);
            _btnOnbSkip.BorderThickness = new Thickness(0);
            _btnOnbSkip.Click += (s, e) => EndOnboarding();
            _btnOnbBack = CreateFlatButton("", "BgCard", "TextPrimary", "BorderStrong", new Thickness(14, 7, 14, 7), 13);
            _btnOnbBack.Margin = new Thickness(6, 0, 0, 0);
            _btnOnbBack.Click += (s, e) => PrevOnboardingStep();
            _btnOnbNext = CreatePrimaryButton("", "Accent", "OnAccent", new Thickness(18, 7, 18, 7), 13);
            _btnOnbNext.Margin = new Thickness(8, 0, 0, 0);
            _btnOnbNext.Click += (s, e) => NextOnboardingStep();
            btns.Children.Add(_btnOnbSkip);
            btns.Children.Add(_btnOnbBack);
            btns.Children.Add(_btnOnbNext);
            Grid.SetColumn(btns, 2);
            foot.Children.Add(btns);
            sp.Children.Add(foot);

            card.Child = sp;
            _onboardingOverlay.Children.Add(card);

            _onboardingOverlay.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { EndOnboarding(); e.Handled = true; }
                else if (e.Key == Key.Right || e.Key == Key.Enter) { NextOnboardingStep(); e.Handled = true; }
                else if (e.Key == Key.Left) { PrevOnboardingStep(); e.Handled = true; }
            };
        }

        /// <summary>The whole welcome, or only what is new for someone who has seen it.</summary>
        private void StartOnboardingIfDue()
        {
            if (OnboardingDue(_appSettings)) StartOnboarding(_appSettings != null && _appSettings.HasCompletedTour);
        }

        public void StartOnboarding(bool onlyNew = false)
        {
            _onboardingActive = true;
            _onboardingStepIndex = _onboardingFirstStep = onlyNew ? FirstNewStep : 0;
            _onboardingOverlay.Visibility = Visibility.Visible;
            Motion.Enter(_onboardingOverlay, 0, 0);
            ShowCurrentOnboardingStep();
            _btnOnbNext.Focus();
        }

        public void EndOnboarding()
        {
            _onboardingActive = false;
            _onboardingOverlay.Visibility = Visibility.Collapsed;
            if (_appSettings != null)
            {
                _appSettings.HasCompletedTour = true;
                _appSettings.SeenNews = CurrentNews;
                Localizer.SaveFullSettings(_appSettings);
            }
            if (_pendingUpdate != null) { var u = _pendingUpdate; _pendingUpdate = null; ShowUpdate(u); }
        }

        public void NextOnboardingStep()
        {
            if (!_onboardingActive) return;
            if (_onboardingStepIndex >= OnboardingSteps - 1) { EndOnboarding(); return; }
            _onboardingStepIndex++;
            ShowCurrentOnboardingStep();
        }

        public void PrevOnboardingStep()
        {
            if (!_onboardingActive || _onboardingStepIndex == _onboardingFirstStep) return;
            _onboardingStepIndex--;
            ShowCurrentOnboardingStep();
        }

        /// <summary>Replays the welcome and re-arms the per-section tips (Settings › Help).</summary>
        private void ReplayIntroduction()
        {
            if (_appSettings != null)
            {
                _appSettings.SeenTips = "";
                Localizer.SaveFullSettings(_appSettings);
            }
            SwitchTab(TabHome);
            StartOnboarding();
        }

        private void ShowCurrentOnboardingStep()
        {
            int i = _onboardingStepIndex;
            _lblOnbKicker.Text = _onboardingFirstStep > 0 ? Localizer.S("onboarding.new") : i == 0 ? Localizer.S("onboarding.welcome") : Localizer.F("onboarding.step_of", i + 1, OnboardingSteps);
            switch (i)
            {
                case 0:
                    _lblOnbTitle.Text = Localizer.S("onboarding.understand_why_your_pc_crashes");
                    _lblOnbBody.Text = Localizer.S("onboarding.when_windows_crashes_it_leaves_traces");
                    _onbIllustration.Child = IllustrationLogo();
                    break;
                case 1:
                    _lblOnbTitle.Text = Localizer.S("onboarding.the_scan_is_already_running");
                    _lblOnbBody.Text = Localizer.S("onboarding.30_days_of_logs_dmp_files");
                    _onbIllustration.Child = IllustrationIcons(new[] { Glyph.Document, Glyph.Diagnostic, Glyph.Component, Glyph.Shield });
                    break;
                case 2:
                    _lblOnbTitle.Text = Localizer.S("onboarding.your_dashboard");
                    _lblOnbBody.Text = Localizer.S("onboarding.home_shows_a_30_day_stability");
                    _onbIllustration.Child = IllustrationScore();
                    break;
                case 3:
                    _lblOnbTitle.Text = Localizer.S("investigation.one_lead_at_a_time");
                    _lblOnbBody.Text = Localizer.F("onboarding.investigation_body", Localizer.S("investigation.change_add"));
                    _onbIllustration.Child = IllustrationTrial();
                    break;
                default:
                    _lblOnbTitle.Text = Localizer.S("onboarding.recorder_title");
                    _lblOnbBody.Text = Localizer.S("onboarding.recorder_body");
                    _onbIllustration.Child = IllustrationCurve();
                    break;
            }

            _btnOnbSkip.Content = Localizer.S("onboarding.skip");
            _btnOnbBack.Content = Localizer.S("onboarding.back");
            _btnOnbBack.Visibility = i == _onboardingFirstStep ? Visibility.Collapsed : Visibility.Visible;
            _btnOnbSkip.Visibility = i == OnboardingSteps - 1 ? Visibility.Collapsed : Visibility.Visible;
            _btnOnbNext.Content = i == OnboardingSteps - 1
                ? Localizer.S(_onboardingFirstStep > 0 ? "onboarding.got_it" : "onboarding.get_started")
                : Localizer.S("onboarding.next");

            _onbDots.Children.Clear();
            for (int d = _onboardingFirstStep; d < OnboardingSteps; d++)
            {
                Border dot = ResBg(new Border { Height = 6, Width = d == i ? 20 : 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0) }, d == i ? "Accent" : "BorderStrong");
                _onbDots.Children.Add(dot);
            }
            Motion.Enter(_onbIllustration, PanelShift, 0);
        }

        private UIElement IllustrationLogo()
        {
            Image logo = new Image { Width = 80, Height = 80, HorizontalAlignment = HorizontalAlignment.Left };
            logo.SetResourceReference(Image.SourceProperty, "BrandLogo");
            return logo;
        }

        private UIElement IllustrationIcons(string[] glyphs)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var g in glyphs)
            {
                Border tile = MakeIconTile(g, "AccentSoftBg", "AccentText", 56);
                ((TextBlock)tile.Child).HorizontalAlignment = HorizontalAlignment.Left;
                tile.Margin = new Thickness(0, 0, 12, 0);
                sp.Children.Add(tile);
            }
            return sp;
        }

        private UIElement IllustrationScore()
        {
            // The home page's 30-day strip, in small
            StackPanel g = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            int[] score = { 100, 100, 100, 100, 62, 70, 77, 84, 91, 97, 100, 100, 74, 82, 89, 95, 100, 100, 100, 100 };
            for (int i = 0; i < score.Length; i++)
                g.Children.Add(ResBg(new Border { Width = 6, Height = 72 * score[i] / 100.0, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Bottom },
                    i == 4 ? "DangerFg" : i == 12 ? "WarnFg" : "BorderStrong"));
            return g;
        }

        /// <summary>The rhythm of the Investigation, in small: crashes, then a trial without any.</summary>
        private UIElement IllustrationTrial()
        {
            StackPanel g = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            for (int i = 0; i < 24; i++)
            {
                bool crash = i == 2 || i == 5 || i == 9 || i == 11;
                g.Children.Add(ResBg(new Border { Width = 6, Height = crash ? 72 : 36, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Bottom },
                    crash ? "DangerFg" : i > 11 ? "SuccessFg" : "BorderStrong"));
            }
            return g;
        }

        /// <summary>A curve of the recorder: the load drops, then the crash.</summary>
        private UIElement IllustrationCurve()
        {
            const double width = 330, height = 72;
            var c = new Canvas { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
            var line = new System.Windows.Shapes.Polyline { StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
            line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "AccentText");
            for (int x = 0; x <= 280; x += 8) line.Points.Add(new Point(x, 22 + 5 * Math.Sin(x * 0.11) + 3 * Math.Sin(x * 0.37)));
            line.Points.Add(new Point(286, 62));
            line.Points.Add(new Point(width - 4, 64));
            var ground = new System.Windows.Shapes.Line { X1 = 0, X2 = width, Y1 = height - 1, Y2 = height - 1, StrokeThickness = 1 };
            ground.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "BorderStrong");
            var crash = new System.Windows.Shapes.Line { X1 = width - 2, X2 = width - 2, Y1 = 0, Y2 = height, StrokeThickness = 2 };
            crash.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "DangerFg");
            c.Children.Add(ground);
            c.Children.Add(line);
            c.Children.Add(crash);
            return c;
        }

        // ==================== CONTEXTUAL TIPS (once per section) ====================
        private void OnUserSwitchedTab(int tabIdx)
        {
            if (_onboardingActive || _appSettings == null || !_appSettings.HasCompletedTour) return;
            // Saved by number before the Investigation came second: the others keep the number users already have on disk.
            string id = tabIdx == TabInvestigation ? "investigation" : "tab" + (tabIdx > TabInvestigation ? tabIdx - 1 : tabIdx);
            var seen = new HashSet<string>((_appSettings.SeenTips ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            if (seen.Contains(id)) return;

            string tip = SectionTip(tabIdx);
            if (tip == null) return;
            seen.Add(id);
            _appSettings.SeenTips = string.Join(",", seen);
            Localizer.SaveFullSettings(_appSettings);
            ShowToast(tip, ToastKind.Info, true);
        }

        private static string SectionTip(int tabIdx)
        {
            switch (tabIdx)
            {
                case TabInvestigation:
                    return Localizer.S("investigation.tip");
                case TabCrashes:
                    return Localizer.S("onboarding.tip_click_a_crash_to_open");
                case TabHardware:
                    return Localizer.S("onboarding.tip_the_system_tab_lists");
                case TabFixes:
                    return Localizer.S("onboarding.tip_the_registry_is_backed_up");
                case TabTools:
                    return Localizer.S("onboarding.tip_report_export_gathers_the_whole");
                default:
                    return null;
            }
        }
    }
}
