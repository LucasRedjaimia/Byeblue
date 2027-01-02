using System;
using System.Media;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace WinCrashDoctor
{
    /// <summary>Yes / No questions in the app's own style (they used to be plain Windows message boxes).</summary>
    public partial class MainWindow
    {
        private Border _dialogScrim;

        /// <summary>
        /// Asks a Yes / No question and waits for the answer. The first paragraph of the message is shown as the
        /// title. Escape answers No. defaultYes: which answer Enter gives.
        /// </summary>
        private bool Confirm(string message, bool warning = false, bool defaultYes = true)
        {
            if (warning) SystemSounds.Exclamation.Play();
            return ShowDialogOverApp(BuildConfirmDialog(message, warning, defaultYes));
        }

        private bool ShowDialogOverApp(Window dlg)
        {
            // Asked from the tray or while minimized: there is no visible window to sit on.
            if (IsVisible && WindowState != WindowState.Minimized)
            {
                dlg.Owner = this;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dlg.Topmost = true;
                dlg.ShowInTaskbar = true;
            }
            _dialogScrim.Visibility = Visibility.Visible;
            Motion.Enter(_dialogScrim, 0, 0);
            try { return dlg.ShowDialog() == true; }
            finally { _dialogScrim.Visibility = Visibility.Collapsed; }
        }

        private UIElement BuildDialogScrim()
        {
            _dialogScrim = ResBg(new Border { Visibility = Visibility.Collapsed }, "ScrimBg");
            return _dialogScrim;
        }

        /// <param name="form">Fields between the question and the buttons; the first one gets the focus.</param>
        private Window BuildConfirmDialog(string message, bool warning, bool defaultYes, Panel form = null, string yesText = null, string noText = null)
        {
            var dlg = new Window
            {
                Title = "Byeblue",
                Icon = Icon,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                FontFamily = FontFamily,
                Language = Language,
                UseLayoutRounding = true
            };
            dlg.Resources.MergedDictionaries.Add(Resources);   // same palette and control styles
            TextOptions.SetTextFormattingMode(dlg, TextFormattingMode.Ideal);

            string text = message.Replace("\r\n", "\n").Trim();
            int cut = text.IndexOf("\n\n", StringComparison.Ordinal);
            string title = cut < 0 ? text : text.Substring(0, cut);
            string body = cut < 0 ? "" : text.Substring(cut).Trim();

            Border card = ResBorder(ResBg(new Border
            {
                Width = 460,
                Margin = new Thickness(40),   // room for the shadow
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24, 22, 24, 20),
                Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 10, Direction = 270, Opacity = 0.22, Color = Colors.Black }
            }, "ToastBg"), "BorderCard");
            card.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) dlg.DragMove(); };

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border tile = MakeIconTile(warning ? Glyph.Warning : Glyph.Info, warning ? "WarnSoftBg" : "AccentSoftBg", warning ? "WarnFg" : "AccentText", 36);
            tile.Margin = new Thickness(0, 0, 14, 0);
            tile.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(tile);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(ResFg(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, LineHeight = 21 }, "TextPrimary"));
            if (body.Length > 0)
            {
                texts.Children.Add(new ScrollViewer   // the list of apps to remove can be long
                {
                    MaxHeight = Math.Max(160, SystemParameters.WorkArea.Height - 320),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Focusable = false,
                    Margin = new Thickness(0, 8, 0, 0),
                    Content = ResFg(new TextBlock { Text = body, FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 19.5 }, "TextSecondary")
                });
            }
            Grid.SetColumn(texts, 1);
            head.Children.Add(texts);

            Button yes = defaultYes
                ? CreatePrimaryButton(yesText ?? Localizer.S("sysinfo.yes"), "Accent", "OnAccent", new Thickness(18, 7, 18, 7), 13)
                : CreateFlatButton(yesText ?? Localizer.S("sysinfo.yes"), "BgCard", "TextPrimary", "BorderStrong", new Thickness(18, 7, 18, 7), 13);
            Button no = defaultYes
                ? CreateFlatButton(noText ?? Localizer.S("sysinfo.no"), "BgCard", "TextPrimary", "BorderStrong", new Thickness(18, 7, 18, 7), 13)
                : CreatePrimaryButton(noText ?? Localizer.S("sysinfo.no"), "Accent", "OnAccent", new Thickness(18, 7, 18, 7), 13);
            yes.MinWidth = no.MinWidth = 88;
            no.Margin = new Thickness(8, 0, 0, 0);
            yes.IsDefault = defaultYes;
            no.IsDefault = !defaultYes;
            no.IsCancel = true;
            yes.Click += (s, e) => dlg.DialogResult = true;
            // Screen readers announce the focused button: give them the question with it.
            AutomationProperties.SetHelpText(yes, text);
            AutomationProperties.SetHelpText(no, text);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
            buttons.Children.Add(yes);
            buttons.Children.Add(no);

            var content = new StackPanel();
            content.Children.Add(head);
            if (form != null) content.Children.Add(form);
            content.Children.Add(buttons);
            card.Child = content;
            dlg.Content = card;
            dlg.Loaded += (s, e) => { if (form == null) (defaultYes ? yes : no).Focus(); else form.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); Motion.Enter(card, 0, 16); };
            return dlg;
        }

        /// <summary>Screenshot harness: a question shown without waiting; close it with HideConfirmForCapture.</summary>
        public Window ShowConfirmForCapture(bool warning)
        {
            return ShowForCapture(warning
                ? BuildConfirmDialog(Localizer.F("health.restore_all_registry_keys_to_their", DateTime.Now.ToString("g", Localizer.Culture)), true, false)
                : BuildConfirmDialog(Localizer.F("running_copies.older_running", "6.6.2", UpdateChecker.CurrentVersionText), false, true));
        }

        /// <summary>Screenshot harness: "I changed something else…", with a note.</summary>
        public Window ShowPcChangeForCapture()
        {
            Window dlg = BuildPcChangeDialog(DateTime.Today);
            _cbChangeKind.SelectedIndex = Array.IndexOf(PcChange.Kinds, "cpu");
            _txtChangeNote.Text = "CO -20, 105 W";
            return ShowForCapture(dlg);
        }

        private Window ShowForCapture(Window dlg)
        {
            dlg.Owner = this;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            _dialogScrim.Visibility = Visibility.Visible;
            Motion.Enter(_dialogScrim, 0, 0);
            dlg.Show();
            return dlg;
        }

        public void HideConfirmForCapture(Window dlg)
        {
            dlg.Close();
            _dialogScrim.Visibility = Visibility.Collapsed;
        }
    }
}
