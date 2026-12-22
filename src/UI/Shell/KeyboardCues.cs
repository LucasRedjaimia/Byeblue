using System.Windows;
using System.Windows.Input;

namespace WinCrashDoctor
{
    /// <summary>
    /// The focus ring is for people who move around with the keyboard. A click gives the focus too, but must not leave a
    /// ring on the button: the ring shows from the first Tab or arrow key until the next click.
    /// </summary>
    public static class KeyboardCues
    {
        /// <summary>Set on each window and inherited by its controls; the templates of Controls.xaml read it.</summary>
        public static readonly DependencyProperty ShowProperty = DependencyProperty.RegisterAttached("Show", typeof(bool), typeof(KeyboardCues),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

        public static bool GetShow(DependencyObject o) { return (bool)o.GetValue(ShowProperty); }
        public static void SetShow(DependencyObject o, bool value) { o.SetValue(ShowProperty, value); }

        private static bool _keyboard, _installed;

        public static void Install()
        {
            if (_installed) return;
            _installed = true;
            EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler((s, e) => { if (Moves(e)) Update(s, true); }), true);
            EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((s, e) => Update(s, false)), true);
            // A question opened with the keyboard shows its default button at once
            EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewGotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((s, e) => Update(s, _keyboard)), true);
        }

        private static void Update(object window, bool keyboard)
        {
            _keyboard = keyboard;
            SetShow((Window)window, keyboard);
        }

        private static bool Moves(KeyEventArgs e)
        {
            Key k = e.Key;
            return k == Key.Tab || k == Key.F6 || (k >= Key.PageUp && k <= Key.Down)
                || ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && ((k >= Key.D0 && k <= Key.D9) || (k >= Key.NumPad0 && k <= Key.NumPad9)));
        }
    }
}
