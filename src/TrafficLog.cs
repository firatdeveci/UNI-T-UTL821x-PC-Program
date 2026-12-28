using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace UniLoad
{
    public sealed class TrafficLog : ScrollableControl
    {
        private sealed class Entry { public string Text; public Color Color; public List<string> Lines; public bool Raw, Measurement; }
        private sealed class Row { public string Text; public Color Color; public bool Header; }
        private readonly List<Entry> entries = new List<Entry>();
        private readonly List<Row> rows = new List<Row>();
        private int wrapColumns = 80;
        private bool showRaw;
        private bool pauseOnError;
        public bool IsPaused { get; private set; }
        public bool PauseOnError { get { return pauseOnError; } set { pauseOnError = value; if (!value) Resume(); } }
        public event EventHandler PausedChanged;
        public bool AutoFollow { get; set; }
        public bool ShowRaw { get { return showRaw; } set { if (showRaw != value) { showRaw = value; RebuildRows(); UpdateScroll(AutoFollow); Invalidate(); } } }
        public override string Text { get { return String.Join(Environment.NewLine, entries.Select(e => e.Text)); } set { Clear(); } }
        public int TextLength { get { return Text.Length; } }
        public int WrappedLineCount { get { return rows.Count; } }
        public TrafficLog()
        {
            DoubleBuffered = true; AutoScroll = true; AutoFollow = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(12, 21, 34); Font = new Font("Consolas", 9);
        }
        private int LineHeight { get { return Font.Height + 4; } }
        private bool IsAtBottom { get { return -AutoScrollPosition.Y + ClientSize.Height >= AutoScrollMinSize.Height - LineHeight * 2; } }
        public void AppendEntry(string text, Color color) { AppendEntry(text, color, false); }
        public void AppendEntry(string text, Color color, bool raw)
        { AppendEntry(text, color, raw, false); }
        public void AppendEntry(string text, Color color, bool raw, bool error)
        {
            Add(new Entry { Text = text, Color = color, Lines = Wrap(text), Raw = raw });
            if (error && PauseOnError && !IsPaused) { IsPaused = true; UpdateScroll(true); OnPausedChanged(); }
        }
        public void Resume() { if (!IsPaused) return; IsPaused = false; OnPausedChanged(); }
        private void OnPausedChanged() { EventHandler handler = PausedChanged; if (handler != null) handler(this, EventArgs.Empty); }
        public void AppendMeasurement(int channel, MeasurementSample sample, double? reference, string referenceUnit = "A", int decimalPlaces = 3)
        {
            string header = DateTime.Now.ToString("HH:mm:ss") + "  CH" + channel + (reference.HasValue ? "  Ref " + reference.Value.ToString("F" + decimalPlaces, I18n.Culture) + " " + referenceUnit : "  " + I18n.Text("Ölçüm"));
            string a = "V " + Value(sample.Voltage).PadLeft(7) + "   A " + Value(sample.Current).PadLeft(7);
            string b = "W " + Value(sample.Power).PadLeft(7) + "   Ω " + Value(sample.Resistance).PadLeft(7);
            Add(new Entry { Text = header + Environment.NewLine + a + Environment.NewLine + b, Color = Color.FromArgb(225, 234, 245), Lines = new List<string> { header, a, b, "" }, Measurement = true });
        }
        private static string Value(double value)
        {
            return !MeasurementSample.IsFinite(value) ? "—" : value.ToString(Math.Abs(value) >= 1000 ? "0.##E+0" : "0.000", I18n.Culture);
        }
        private bool ShouldDisplay(Entry entry) { return showRaw ? !entry.Measurement : !entry.Raw; }
        private void Add(Entry entry)
        {
            if (IsPaused) return;
            bool follow = AutoFollow && IsAtBottom; entries.Add(entry);
            bool pruned = false;
            if (entries.Count(e => e.Raw == entry.Raw) > (entry.Raw ? 1200 : 800))
            {
                HashSet<Entry> oldest = new HashSet<Entry>(entries.Where(e => e.Raw == entry.Raw).Take(200));
                entries.RemoveAll(e => oldest.Contains(e)); pruned = true;
            }
            if (pruned) RebuildRows(); else if (ShouldDisplay(entry)) AddRows(entry);
            UpdateScroll(follow); Invalidate();
        }
        private List<string> Wrap(string text)
        {
            List<string> result = new List<string>(); string remaining = text;
            while (remaining.Length > Math.Max(1, wrapColumns - (result.Count == 0 ? 0 : 2)))
            {
                int limit = Math.Max(1, wrapColumns - (result.Count == 0 ? 0 : 2));
                int split = remaining.LastIndexOfAny(new[] { ' ', ',' }, Math.Min(limit - 1, remaining.Length - 1), Math.Min(limit, remaining.Length));
                int count = split >= limit / 2 ? split + 1 : limit;
                result.Add((result.Count == 0 ? "" : "  ") + remaining.Substring(0, count)); remaining = remaining.Substring(count);
            }
            if (remaining.Length > 0 || result.Count == 0) result.Add((result.Count == 0 ? "" : "  ") + remaining);
            return result;
        }
        private void AddRows(Entry entry)
        {
            for (int i = 0; i < entry.Lines.Count; i++) rows.Add(new Row { Text = entry.Lines[i], Color = entry.Measurement && i == 0 ? Color.FromArgb(108, 194, 255) : entry.Color, Header = entry.Measurement && i == 0 });
        }
        private void RebuildRows() { rows.Clear(); foreach (Entry entry in entries) if (ShouldDisplay(entry)) AddRows(entry); }
        private void Rewrap()
        {
            if (entries == null) return;
            double characterWidth = Math.Max(1, TextRenderer.MeasureText("0000000000", Font, new Size(Int32.MaxValue, Int32.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width / 10.0);
            int columns = ClientSize.Width < 40 ? 80 : Math.Max(4, (int)((ClientSize.Width - 16) / characterWidth));
            if (columns == wrapColumns) return;
            bool follow = AutoFollow && IsAtBottom; wrapColumns = columns;
            foreach (Entry entry in entries) if (!entry.Measurement) entry.Lines = Wrap(entry.Text);
            RebuildRows(); UpdateScroll(follow); Invalidate();
        }
        private void UpdateScroll(bool follow)
        {
            AutoScrollMinSize = new Size(0, rows.Count * LineHeight + 10);
            if (follow) AutoScrollPosition = new Point(0, AutoScrollMinSize.Height);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Rewrap(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); wrapColumns = 0; Rewrap(); }
        public void Clear() { if (entries == null) return; entries.Clear(); rows.Clear(); AutoScrollMinSize = Size.Empty; AutoScrollPosition = Point.Empty; Resume(); Invalidate(); }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int top = Math.Max(0, -AutoScrollPosition.Y / LineHeight), bottom = Math.Min(rows.Count, top + ClientSize.Height / LineHeight + 2);
            for (int i = top; i < bottom; i++)
            {
                Color ink = rows[i].Color;
                if (!UiTheme.Dark)
                {
                    if (rows[i].Header) ink = UiTheme.Blue;
                    else if (ink.R > 190 && ink.G < 170) ink = Color.FromArgb(175, 40, 40);
                    else if (ink.G > 190 && ink.R < 160) ink = Color.FromArgb(0, 110, 90);
                    else if (ink.B > 190 && ink.R < 160) ink = UiTheme.Blue;
                    else ink = UiTheme.Ink;
                }
                TextRenderer.DrawText(e.Graphics, rows[i].Text, Font, new Point(7, 5 + i * LineHeight + AutoScrollPosition.Y), ink, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }
}
