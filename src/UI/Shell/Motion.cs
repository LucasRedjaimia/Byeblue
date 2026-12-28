using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinCrashDoctor
{
    /// <summary>
    /// Every movement of the window, with one set of durations and curves. Nothing moves when "Animation effects" is
    /// off in Windows or under a contrast theme: each call then goes straight to its final state.
    /// </summary>
    internal static class Motion
    {
        private const int EnterMs = 380, FadeMs = 240, LeaveMs = 160, MarkMs = 320, ExpandMs = 300;

        /// <summary>Long enough for any movement here to be over (self-tests).</summary>
        internal const int LongestMs = 420;

        private static readonly IEasingFunction Out = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
        private static readonly IEasingFunction InOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseInOut });

        private static IEasingFunction Frozen(EasingFunctionBase e) { e.Freeze(); return e; }

        public static bool Enabled
        {
            get { return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; }
        }

        private static DoubleAnimation To(double from, double to, int ms, IEasingFunction ease)
        {
            // Stop: once over, the property goes back to its own value, which is always the final one.
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        }

        private static TranslateTransform Shift(UIElement el)
        {
            var t = el.RenderTransform as TranslateTransform;
            if (t == null || t.IsFrozen) el.RenderTransform = t = new TranslateTransform();
            return t;
        }

        // ==================== PAGES AND PANELS ====================
        /// <summary>The element fades in while it slides to its place from (dx, dy).</summary>
        public static void Enter(FrameworkElement el, double dx, double dy)
        {
            if (el == null || !Enabled) return;
            el.BeginAnimation(UIElement.OpacityProperty, To(0, 1, FadeMs, Out));
            TranslateTransform t = Shift(el);
            t.BeginAnimation(TranslateTransform.XProperty, dx == 0 ? null : To(dx, 0, EnterMs, Out));
            t.BeginAnimation(TranslateTransform.YProperty, dy == 0 ? null : To(dy, 0, EnterMs, Out));
        }

        private static readonly HashSet<FrameworkElement> Leaving = new HashSet<FrameworkElement>();

        /// <summary>
        /// One view replaces another in the same place: the new one comes from (dx, dy), the old one fades the other way.
        /// The caller has already set both visibilities; the old view is only kept on screen the time of its exit.
        /// </summary>
        public static void Swap(FrameworkElement old, FrameworkElement now, double dx, double dy)
        {
            if (now == null) return;
            if (Leaving.Remove(now))
            {
                now.IsHitTestVisible = true;
                now.BeginAnimation(UIElement.OpacityProperty, null);
            }
            // Nothing to show while the window is hidden (notification area) or the page is not on screen
            if (!Enabled || !now.IsLoaded || !now.IsVisible) return;
            Enter(now, dx, dy);
            if (old == null || old == now) return;

            Leaving.Add(old);
            old.Visibility = Visibility.Visible;
            old.IsHitTestVisible = false;
            DoubleAnimation fade = To(1, 0, LeaveMs, Out);
            fade.FillBehavior = FillBehavior.HoldEnd; // no last flash before it is hidden
            fade.Completed += (s, e) =>
            {
                if (!Leaving.Remove(old)) return; // it came back meanwhile
                old.Visibility = Visibility.Collapsed;
                old.IsHitTestVisible = true;
                old.BeginAnimation(UIElement.OpacityProperty, null);
                TranslateTransform back = Shift(old);
                back.BeginAnimation(TranslateTransform.XProperty, null);
                back.BeginAnimation(TranslateTransform.YProperty, null);
            };
            TranslateTransform t = Shift(old);
            t.BeginAnimation(TranslateTransform.XProperty, dx == 0 ? null : To(0, -dx / 2, LeaveMs * 2, Out));
            t.BeginAnimation(TranslateTransform.YProperty, dy == 0 ? null : To(0, -dy / 2, LeaveMs * 2, Out));
            old.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // ==================== ACCENT MARK (menu, tabs, list) ====================
        /// <summary>
        /// Moves a mark to its place from where the former one stood (dx, dy from its own place), a little stretched on
        /// the way. <paramref name="done"/> also runs at once when nothing moves.
        /// </summary>
        public static void SlideMark(FrameworkElement mark, double dx, double dy, Action done = null)
        {
            if (mark == null || !Enabled || (Math.Abs(dx) < 1 && Math.Abs(dy) < 1)) { if (done != null) done(); return; }
            var scale = new ScaleTransform(1, 1);
            var move = new TranslateTransform();
            mark.RenderTransformOrigin = new Point(0.5, 0.5);
            mark.RenderTransform = new TransformGroup { Children = { scale, move } };

            bool across = Math.Abs(dx) > Math.Abs(dy);
            double stretch = 1 + Math.Min(1.4, Math.Abs(across ? dx : dy) / 90);
            var pull = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            pull.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0)));
            pull.KeyFrames.Add(new EasingDoubleKeyFrame(stretch, KeyTime.FromPercent(0.45), InOut));
            pull.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), InOut));
            pull.Duration = TimeSpan.FromMilliseconds(MarkMs);
            scale.BeginAnimation(across ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty, pull);

            DoubleAnimation x = To(dx, 0, MarkMs, InOut);
            if (done != null) x.Completed += (s, e) => done();
            move.BeginAnimation(TranslateTransform.XProperty, x);
            move.BeginAnimation(TranslateTransform.YProperty, To(dy, 0, MarkMs, InOut));
        }

        /// <summary>How far the mark still is from its place (0, 0 at rest).</summary>
        public static Vector Offset(FrameworkElement mark)
        {
            var g = mark == null ? null : mark.RenderTransform as TransformGroup;
            var move = g == null || g.Children.Count < 2 ? null : g.Children[1] as TranslateTransform;
            return move == null ? new Vector() : new Vector(move.X, move.Y);
        }

        /// <summary>Line under the active tab: slides from the former tab to the new one of the same strip.</summary>
        public static void SlideTabMark(Control from, Control to)
        {
            if (from == null || to == null || !Enabled || !from.IsVisible || !to.IsVisible || from.ActualWidth <= 0 || to.ActualWidth <= 0) return;
            to.ApplyTemplate();
            var mark = to.Template.FindName("Mark", to) as FrameworkElement;
            if (mark == null) return;
            Point end = to.TranslatePoint(new Point(to.ActualWidth / 2, to.ActualHeight), from);
            Vector left = Offset(from.Template.FindName("Mark", from) as FrameworkElement); // clicked again before it arrived
            SlideMark(mark, from.ActualWidth / 2 - end.X + left.X, from.ActualHeight - end.Y + left.Y);
        }

        // ==================== TEXT THAT UNFOLDS ====================
        private sealed class Fold { public Thickness Margin; public int Turn; public FrameworkElement Content; }
        private static readonly ConditionalWeakTable<Border, Fold> Folds = new ConditionalWeakTable<Border, Fold>();

        /// <summary>Opens or closes a section: its content slides down from under its header, what follows moves along.</summary>
        public static void Expand(Border body, bool open)
        {
            var parent = VisualTreeHelper.GetParent(body) as FrameworkElement;
            if (!Enabled || parent == null || !parent.IsVisible)
            {
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            Fold fold;
            if (!Folds.TryGetValue(body, out fold))
            {
                // The content sits in a StackPanel, which never squeezes it: only the visible part changes, not its layout.
                fold = new Fold { Margin = body.Margin, Content = body.Child as FrameworkElement };
                body.Child = null;
                var host = new StackPanel();
                if (fold.Content != null) host.Children.Add(fold.Content);
                body.Child = host;
                body.ClipToBounds = true;
                Folds.Add(body, fold);
            }
            int turn = ++fold.Turn;
            bool shown = body.Visibility == Visibility.Visible;
            double from = shown ? body.ActualHeight : 0;
            Thickness flat = new Thickness(fold.Margin.Left, 0, fold.Margin.Right, 0);
            Thickness marginFrom = shown ? body.Margin : flat;
            double opacityFrom = shown ? body.Opacity : 0;

            body.BeginAnimation(FrameworkElement.HeightProperty, null);
            body.BeginAnimation(FrameworkElement.MarginProperty, null);
            body.Visibility = Visibility.Visible;
            parent.UpdateLayout();
            double full = body.ActualHeight, to = open ? full : 0;

            var height = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ExpandMs)) { EasingFunction = InOut };
            height.Completed += (s, e) =>
            {
                if (turn != fold.Turn) return; // clicked again meanwhile
                if (!open) body.Visibility = Visibility.Collapsed;
                body.BeginAnimation(FrameworkElement.HeightProperty, null);
                body.BeginAnimation(FrameworkElement.MarginProperty, null);
                body.BeginAnimation(UIElement.OpacityProperty, null);
                if (fold.Content != null) Shift(fold.Content).BeginAnimation(TranslateTransform.YProperty, null);
            };
            if (fold.Content != null)
                Shift(fold.Content).BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(from - full, to - full, TimeSpan.FromMilliseconds(ExpandMs)) { EasingFunction = InOut });
            body.BeginAnimation(FrameworkElement.MarginProperty,
                new ThicknessAnimation(marginFrom, open ? fold.Margin : flat, TimeSpan.FromMilliseconds(ExpandMs)) { EasingFunction = InOut });
            body.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(opacityFrom, open ? 1 : 0, TimeSpan.FromMilliseconds(ExpandMs)) { EasingFunction = InOut });
            body.BeginAnimation(FrameworkElement.HeightProperty, height);
        }

        /// <summary>Turns a chevron (its transform is a RotateTransform) to an angle.</summary>
        public static void Turn(FrameworkElement chevron, double angle)
        {
            var r = (RotateTransform)chevron.RenderTransform;
            double from = r.Angle;
            r.Angle = angle;
            if (Enabled) r.BeginAnimation(RotateTransform.AngleProperty, To(from, angle, ExpandMs, InOut));
        }

        // ==================== THE REST ====================
        public static void FadeOut(FrameworkElement el, Action done)
        {
            if (!Enabled) { done(); return; }
            var fade = new DoubleAnimation(el.Opacity, 0, TimeSpan.FromMilliseconds(FadeMs)) { EasingFunction = Out };
            fade.Completed += (s, e) => done();
            el.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        /// <summary>Layer that shows under the mouse (0 or 1), as quick as on the buttons.</summary>
        public static void Hover(UIElement layer, bool over)
        {
            double from = layer.Opacity;
            layer.Opacity = over ? 1 : 0;
            if (Enabled) layer.BeginAnimation(UIElement.OpacityProperty, To(from, over ? 1 : 0, over ? 150 : 250, Out));
        }

        /// <summary>Width from one value to another; the caller sets the final one in <paramref name="done"/>.</summary>
        public static void Resize(FrameworkElement el, double from, double to, Action done)
        {
            var w = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ExpandMs)) { EasingFunction = InOut };
            w.Completed += (s, e) => done();
            el.BeginAnimation(FrameworkElement.WidthProperty, w);
        }
    }
}
