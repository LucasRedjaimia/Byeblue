using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace WinCrashDoctor
{
    /// <summary>
    /// The last minutes before a crash: one small curve per measurement, all on the same time axis that ends at the crash.
    /// The mouse reads every curve at the same instant. A second recording can be drawn over the first one (before / since).
    /// </summary>
    public class RecorderChart : FrameworkElement
    {
        public static readonly DependencyProperty LineBrushProperty = Reg("LineBrush");
        public static readonly DependencyProperty BeforeBrushProperty = Reg("BeforeBrush");
        public static readonly DependencyProperty GridBrushProperty = Reg("GridBrush");
        public static readonly DependencyProperty LabelBrushProperty = Reg("LabelBrush");
        public static readonly DependencyProperty TextBrushProperty = Reg("TextBrush");
        public static readonly DependencyProperty CrashBrushProperty = Reg("CrashBrush");
        public static readonly DependencyProperty WarnBrushProperty = Reg("WarnBrush");

        private static DependencyProperty Reg(string name)
        {
            return DependencyProperty.Register(name, typeof(Brush), typeof(RecorderChart),
                new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
        }

        public Brush LineBrush { get { return (Brush)GetValue(LineBrushProperty); } set { SetValue(LineBrushProperty, value); } }
        public Brush BeforeBrush { get { return (Brush)GetValue(BeforeBrushProperty); } set { SetValue(BeforeBrushProperty, value); } }
        public Brush GridBrush { get { return (Brush)GetValue(GridBrushProperty); } set { SetValue(GridBrushProperty, value); } }
        public Brush LabelBrush { get { return (Brush)GetValue(LabelBrushProperty); } set { SetValue(LabelBrushProperty, value); } }
        public Brush TextBrush { get { return (Brush)GetValue(TextBrushProperty); } set { SetValue(TextBrushProperty, value); } }
        public Brush CrashBrush { get { return (Brush)GetValue(CrashBrushProperty); } set { SetValue(CrashBrushProperty, value); } }
        public Brush WarnBrush { get { return (Brush)GetValue(WarnBrushProperty); } set { SetValue(WarnBrushProperty, value); } }

        private sealed class Lane
        {
            public string Key, Prefix = "", Unit = "";
            public Func<RecSample, float> Of;
            public RecFactKind[] Facts = new RecFactKind[0];
            /// <summary>Height of a value in the curve, 0 to 100, from the value and the highest one shown; null: already a percentage.</summary>
            public Func<double, double, double> Height;
        }

        private static readonly Lane[] AllLanes =
        {
            new Lane { Key = "recorder.lane_gpu", Unit = " %", Of = s => s.Gpu, Facts = new[] { RecFactKind.GpuJump, RecFactKind.GpuRest, RecFactKind.GpuSilent } },
            new Lane { Key = "recorder.lane_vram", Unit = " %", Of = s => s.Vram, Facts = new[] { RecFactKind.VramFull } },
            new Lane { Key = "recorder.lane_temp", Unit = " °C", Of = s => s.GpuTemp, Facts = new[] { RecFactKind.GpuHot } },
            new Lane { Key = "recorder.lane_power", Unit = " W", Of = s => s.Watts, Height = (v, most) => 100 * v / Math.Max(50, most) },
            new Lane { Key = "recorder.lane_pstate", Prefix = "P", Of = s => s.PState, Height = (v, most) => 100 - 100 * v / Math.Max(8, most) }, // P0, the fastest, at the top
            new Lane { Key = "recorder.lane_pcie", Prefix = "Gen ", Of = s => s.PcieGen, Height = (v, most) => 100 * v / Math.Max(5, most) },
            new Lane { Key = "recorder.lane_cpu", Unit = " %", Of = s => s.Cpu },
            new Lane { Key = "recorder.lane_commit", Unit = " %", Of = s => s.Commit, Facts = new[] { RecFactKind.MemoryFull } },
            new Lane { Key = "recorder.lane_disk", Unit = " %", Of = s => s.DiskBusy, Facts = new[] { RecFactKind.DiskStuck } }
        };

        private const double Header = 20, Plot = 34, RowGap = 14, Axis = 20, ColumnGap = 32, OneColumnUnder = 560;

        private List<RecSample> _main = new List<RecSample>(), _before;
        private List<Lane> _lanes = new List<Lane>();
        private HashSet<RecFactKind> _facts = new HashSet<RecFactKind>();
        private double _seconds = 300;
        private double _hover = double.NaN; // seconds before the end

        /// <param name="before">Drawn behind, dashed; null when there is nothing to compare.</param>
        public void Set(Recording main, Recording before, int minutes)
        {
            _seconds = minutes * 60;
            _main = Last(main);
            _before = before == null ? null : Last(before);
            if (before != null) _seconds = Math.Max(60, Math.Max(Ago(_main, _main[0]), Ago(_before, _before[0]))); // averages: the first one ends a minute later
            _facts = new HashSet<RecFactKind>(before == null ? RecFact.Of(main).Select(f => f.Kind) : new RecFactKind[0]);
            _lanes = AllLanes.Where(l => _main.Any(s => !float.IsNaN(l.Of(s)))).ToList();
            _hover = double.NaN;
            System.Windows.Automation.AutomationProperties.SetName(this, string.Join(", ", _lanes.Select(l => LaneName(l) + " " + Value(l))));
            InvalidateMeasure();
            InvalidateVisual();
        }

        private List<RecSample> Last(Recording r)
        {
            DateTime end = r.Samples[r.Samples.Count - 1].Utc;
            return r.Samples.Where(s => (end - s.Utc).TotalSeconds <= _seconds).ToList();
        }

        private int Columns(double w) { return w < OneColumnUnder ? 1 : 3; }

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsInfinity(available.Width) ? 360 : available.Width;
            int rows = (_lanes.Count + Columns(w) - 1) / Columns(w);
            return new Size(w, rows == 0 ? 0 : rows * (Header + Plot) + (rows - 1) * RowGap + Axis);
        }

        private static string LaneName(Lane l) { return Localizer.S(l.Key); }

        private static double Ago(List<RecSample> list, RecSample s) { return (list[list.Count - 1].Utc - s.Utc).TotalSeconds; }

        /// <summary>Value at the mouse, else the last one measured.</summary>
        private string Read(Lane l, List<RecSample> list)
        {
            RecSample at = double.IsNaN(_hover) ? list.LastOrDefault(s => !float.IsNaN(l.Of(s))) : list.OrderBy(s => Math.Abs(Ago(list, s) - _hover)).First();
            bool none = at == null || float.IsNaN(l.Of(at)) || (!double.IsNaN(_hover) && Math.Abs(Ago(list, at) - _hover) > 60);
            return none ? "—" : l.Prefix + Math.Round(l.Of(at)).ToString(CultureInfo.InvariantCulture) + l.Unit;
        }

        private string Value(Lane l) { return _before == null ? Read(l, _main) : Read(l, _before) + " → " + Read(l, _main); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); // the whole area answers the mouse
            if (_lanes.Count == 0 || w < 60) return;
            int cols = Columns(w);
            double cw = (w - (cols - 1) * ColumnGap) / cols;
            var face = new Typeface(Ds.UiFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            Func<string, Brush, FormattedText> text = (s, b) => new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 12, b, dpi);

            for (int i = 0; i < _lanes.Count; i++)
            {
                Lane l = _lanes[i];
                double x = i % cols * (cw + ColumnGap), y = i / cols * (Header + Plot + RowGap), top = y + Header, bottom = top + Plot;
                bool flagged = l.Facts.Any(_facts.Contains);
                var value = text(Value(l), TextBrush);
                var name = text(LaneName(l), LabelBrush);
                name.MaxLineCount = 1;
                name.Trimming = TextTrimming.CharacterEllipsis;
                name.MaxTextWidth = Math.Max(20, cw - value.Width - 24);
                if (flagged) dc.DrawEllipse(WarnBrush, null, new Point(x + 4, y + 8), 4, 4);
                dc.DrawText(name, new Point(x + (flagged ? 14 : 0), y));
                dc.DrawText(value, new Point(x + cw - value.Width, y));

                dc.DrawLine(new Pen(GridBrush, 1), new Point(x, bottom + 0.5), new Point(x + cw, bottom + 0.5));
                if (_before != null) Curve(dc, l, _before, x, cw, top, new Pen(BeforeBrush, 2) { DashStyle = new DashStyle(new double[] { 2, 1.5 }, 0), LineJoin = PenLineJoin.Round });
                Curve(dc, l, _main, x, cw, top, new Pen(LineBrush, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
                if (_before == null) dc.DrawLine(new Pen(CrashBrush, 2), new Point(x + cw - 1, top - 2), new Point(x + cw - 1, bottom));
                if (!double.IsNaN(_hover)) dc.DrawLine(new Pen(LabelBrush, 1), new Point(X(_hover, x, cw), top - 2), new Point(X(_hover, x, cw), bottom));

                if (i + cols < _lanes.Count) continue; // axis under the last curve of each column
                var left = text(double.IsNaN(_hover) ? Localizer.F("recorder.axis_minutes", (int)Math.Round(_seconds / 60)) : Localizer.F("recorder.axis_seconds", (int)Math.Round(_hover)), LabelBrush);
                dc.DrawText(left, new Point(double.IsNaN(_hover) ? x : Math.Max(x, Math.Min(x + cw - left.Width, X(_hover, x, cw) - left.Width / 2)), bottom + 4));
                if (_before != null || !double.IsNaN(_hover)) continue;
                var right = text(Localizer.S("recorder.axis_crash"), LabelBrush);
                dc.DrawText(right, new Point(x + cw - right.Width, bottom + 4));
            }
        }

        private double X(double ago, double x, double w) { return x + (1 - Math.Max(0, Math.Min(1, ago / _seconds))) * w; }

        private void Curve(DrawingContext dc, Lane l, List<RecSample> list, double x, double w, double top, Pen pen)
        {
            // Nothing measured for a while (PC asleep, card silent): the line stops instead of joining the two sides.
            double usual = list.Count < 2 ? 2 : Math.Max(2, Ago(list, list[0]) / (list.Count - 1));
            double most = l.Height == null ? 100 : _main.Concat(_before ?? new List<RecSample>()).Select(s => (double)l.Of(s)).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max();
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                RecSample last = null;
                foreach (var s in list)
                {
                    float v = l.Of(s);
                    if (float.IsNaN(v)) { last = null; continue; }
                    double height = l.Height == null ? v : l.Height(v, most);
                    var p = new Point(X(Ago(list, s), x, w), top + (1 - Math.Max(0, Math.Min(100, height)) / 100) * Plot);
                    if (last == null || (s.Utc - last.Utc).TotalSeconds > 4 * usual) c.BeginFigure(p, false, false);
                    else c.LineTo(p, true, true);
                    last = s;
                }
            }
            dc.DrawGeometry(null, pen, g);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int cols = Columns(ActualWidth);
            double cw = (ActualWidth - (cols - 1) * ColumnGap) / cols, x = e.GetPosition(this).X % (cw + ColumnGap);
            _hover = Math.Max(0, Math.Min(1, 1 - x / cw)) * _seconds;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = double.NaN;
            InvalidateVisual();
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new FrameworkElementAutomationPeer(this); }
    }
}
