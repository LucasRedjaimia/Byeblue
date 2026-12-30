using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WinCrashDoctor
{
    /// <summary>"Just before the crash": the Sentinel's recording, in the details of a crash and in the investigation.</summary>
    public partial class MainWindow
    {
        private CrashRecorder _recorder;
        private System.Windows.Controls.Primitives.ToggleButton _btnRecorder;
        private TextBlock _lblSetRecorderTitle, _lblSetRecorderDesc, _lblRecorderState;
        private StackPanel _invRecording;

        private bool RecorderWanted { get { return _sentinelEnabled && (_appSettings == null || !_appSettings.RecorderDisabled); } }

        /// <summary>Starts or stops the recorder according to the settings.</summary>
        private void UpdateRecorder(bool exiting = false)
        {
            bool want = RecorderWanted && !exiting;
            if (want && _recorder == null) _recorder = CrashRecorder.Start();
            else if (!want && _recorder != null)
            {
                _recorder.Dispose();
                _recorder = null;
            }
            RefreshRecorderVisual();
        }

        // ==================== Settings row ====================
        private UIElement BuildRecorderRow()
        {
            _btnRecorder = CreateSwitch();
            _btnRecorder.Click += (s, e) => SetRecorder(!RecorderWanted);
            var row = SettingRow(Glyph.Health, out _lblSetRecorderTitle, out _lblSetRecorderDesc, _btnRecorder, false);
            _lblRecorderState = AddStateLine(_lblSetRecorderDesc);
            // Kept up to date only while someone can read it.
            var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            tick.Tick += (s, e) => RefreshRecorderState();
            row.IsVisibleChanged += (s, e) =>
            {
                tick.IsEnabled = row.IsVisible;
                if (row.IsVisible) { RefreshRecorderState(); RefreshAutostartVisual(); }
            };
            return row;
        }

        /// <summary>Line under the description of a setting: what really happens, hidden when there is nothing to say.</summary>
        private static TextBlock AddStateLine(TextBlock desc)
        {
            var line = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            ((Panel)desc.Parent).Children.Add(line);
            return line;
        }

        private static void SetStateLine(TextBlock line, string text, string brush)
        {
            line.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
            if (text == null) return;
            line.Text = text;
            ResFg(line, brush);
        }

        private void RefreshRecorderState()
        {
            int ago = 0;
            var r = _recorder;
            if (r == null) { SetStateLine(_lblRecorderState, null, null); return; }
            switch (r.Health(DateTime.UtcNow, out ago))
            {
                case RecorderHealth.Recording: SetStateLine(_lblRecorderState, Localizer.F("recorder.state_recording", ago), "SuccessFg"); break;
                case RecorderHealth.Starting: SetStateLine(_lblRecorderState, Localizer.S("recorder.state_starting"), "TextSecondary"); break;
                default: SetStateLine(_lblRecorderState, Localizer.S("recorder.state_stopped"), "WarnFg"); break;
            }
        }

        private void SetRecorder(bool on)
        {
            if (_appSettings != null)
            {
                _appSettings.RecorderDisabled = !on;
                Localizer.SaveFullSettings(_appSettings);
            }
            if (on && !_sentinelEnabled) ToggleSentinel(); // it is the Sentinel that records
            UpdateRecorder();
            if (_lastResult != null) RenderInvestigation();
            var open = _crashEntries.FirstOrDefault(c => c.Key == _selectedCrashKey);
            if (open != null && _crashDrawer.Visibility == Visibility.Visible) ShowCrashDrawer(open);
        }

        private void RefreshRecorderVisual()
        {
            if (_btnRecorder == null) return;
            _btnRecorder.IsChecked = RecorderWanted;
            _btnRecorder.Content = Localizer.S(RecorderWanted ? "sentinel.on" : "sentinel.off");
            _lblSetRecorderTitle.Text = Localizer.S("recorder.setting_title");
            _lblSetRecorderDesc.Text = Localizer.S("recorder.setting_desc");
            RefreshRecorderState();
        }

        // ==================== Showing a recording ====================

        private RecorderChart MakeRecorderChart(Recording main, Recording before, int minutes)
        {
            var c = new RecorderChart { Margin = new Thickness(0, 14, 0, 0) };
            c.SetResourceReference(RecorderChart.LineBrushProperty, "AccentText");
            c.SetResourceReference(RecorderChart.BeforeBrushProperty, "TextMuted");
            c.SetResourceReference(RecorderChart.GridBrushProperty, "BorderStrong");
            c.SetResourceReference(RecorderChart.LabelBrushProperty, "TextMuted");
            c.SetResourceReference(RecorderChart.TextBrushProperty, "TextPrimary");
            c.SetResourceReference(RecorderChart.CrashBrushProperty, "DangerFg");
            c.SetResourceReference(RecorderChart.WarnBrushProperty, "WarnFg");
            c.Set(main, before, minutes);
            return c;
        }

        /// <summary>What was unusual, the curves, and what they are worth; or how to have them next time.</summary>
        private void AddRecording(Panel into, Recording r, int minutes)
        {
            if (r == null)
            {
                into.Children.Add(ResFg(new TextBlock { Text = Localizer.S(RecorderWanted ? "recorder.none_on" : "recorder.none_off"), FontSize = 12, TextWrapping = TextWrapping.Wrap }, "TextSecondary"));
                if (RecorderWanted) return;
                Button on = CreateFlatButton(Localizer.S("recorder.turn_on"), "BgCard", "TextPrimary", "BorderStrong", new Thickness(12, 5, 12, 5), 12);
                on.HorizontalAlignment = HorizontalAlignment.Left;
                on.Margin = new Thickness(0, 8, 0, 0);
                on.Click += (s, e) => SetRecorder(true);
                into.Children.Add(on);
                return;
            }

            var facts = RecFact.Of(r);
            foreach (var f in facts) into.Children.Add(MakeEmptyLine(Glyph.Warning, "WarnFg", f.Text));
            if (facts.Count == 0) into.Children.Add(MakeEmptyLine(Glyph.Info, "TextMuted", Localizer.S("recorder.nothing")));
            into.Children.Add(MakeRecorderChart(r, null, minutes));
            string app = r.App.Length > 0 ? Localizer.F("recorder.in_front", r.App) + "  ·  " : "";
            into.Children.Add(ResFg(new TextBlock { Text = app + Localizer.S("recorder.not_a_proof"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) }, "TextSecondary"));
        }

        /// <summary>Investigation: the last crash, or the same program before it and since the fix once there is enough use to compare.</summary>
        private void RenderInvestigationRecording()
        {
            _invRecording.Children.Clear();
            var inv = _investigation;
            Recording last = Recording.For(inv.Latest, _lastResult.Recordings, _lastResult.Boots), since = null, before = null;
            var trial = inv.Current;
            if (last != null && trial != null && trial.Start.HasValue && _lastResult.Usage != null)
            {
                since = CrashRecorder.Comparable(_lastResult.Usage, last.App, trial.Start.Value);
                before = last.ByMinute();
            }

            bool compare = since != null && before != null;
            Grid head = new Grid();
            TextBlock title = MakeSectionTitle();
            title.Text = Localizer.S(compare ? "recorder.compare_title" : "recorder.last_crash");
            title.Margin = new Thickness(0, 0, 0, 4);
            head.Children.Add(title);
            _invRecording.Children.Add(head);
            if (!compare) { AddRecording(_invRecording, last, 10); return; }

            var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            legend.Children.Add(LegendItem("TextMuted", true, Localizer.S("recorder.legend_before")));
            legend.Children.Add(LegendItem("AccentText", false, Localizer.S("recorder.legend_since")));
            head.Children.Add(legend);
            _invRecording.Children.Add(MakeRecorderChart(since, before, 10));
            _invRecording.Children.Add(ResFg(new TextBlock { Text = Localizer.F("recorder.compare_note", last.App), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) }, "TextSecondary"));
        }
    }
}
