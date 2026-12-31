using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UniLoad
{
    public sealed class AnalogGauge : Control
    {
        public string Title { get; set; }
        public string Unit { get; set; }
        public double Value { get; private set; }
        public double Maximum { get; private set; }
        public double Limit { get; private set; }
        public bool IsScaleLocked { get; private set; }
        private readonly double initialMaximum;
        private bool firstReading = true;
        private int lowReadings;
        public AnalogGauge(string title, string unit, double initialMaximum, double limit = Double.PositiveInfinity)
        {
            Title = title; Unit = unit; this.initialMaximum = initialMaximum; Maximum = initialMaximum; Limit = limit; Value = Double.NaN;
            DoubleBuffered = true; BackColor = Color.White;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }
        public void SetMeasurement(double value)
        {
            double shownValue = Value, shownMaximum = Maximum;
            Value = value;
            if (MeasurementSample.IsFinite(value) && !IsScaleLocked)
            {
                double target = Math.Max(Unit == "A" ? 0.1 : 1, Math.Abs(value) * 1.15);
                double magnitude = Math.Pow(10, Math.Floor(Math.Log10(target)));
                double normalized = target / magnitude;
                target = Math.Min(Limit, (normalized <= 1 ? 1 : normalized <= 1.5 ? 1.5 : normalized <= 2 ? 2 : normalized <= 2.5 ? 2.5 : normalized <= 3 ? 3 : normalized <= 4 ? 4 : normalized <= 5 ? 5 : normalized <= 6 ? 6 : normalized <= 8 ? 8 : 10) * magnitude);
                if (firstReading || target > Maximum) { Maximum = target; lowReadings = 0; }
                else if (target <= Maximum * 0.5) { if (++lowReadings >= 4) { Maximum = target; lowReadings = 0; } }
                else lowReadings = 0;
                firstReading = false;
            }
            if (!Value.Equals(shownValue) || !Maximum.Equals(shownMaximum)) Invalidate();
        }
        public void FreezeScale(double expectedMaximum)
        {
            IsScaleLocked = false; firstReading = true; double reading = Value;
            SetMeasurement(Math.Max(Unit == "A" ? 0.01 : 1, expectedMaximum)); Value = reading; IsScaleLocked = true; Invalidate();
        }
        public void SetTenStepScale(double basis)
        {
            if (!MeasurementSample.IsFinite(basis)) basis = 0;
            double shown = Maximum; Maximum = Math.Min(Limit, Math.Max(10, Math.Ceiling(Math.Max(0, basis) / 10) * 10));
            IsScaleLocked = true; if (!Maximum.Equals(shown)) Invalidate();
        }
        public void ResetScale() { IsScaleLocked = false; Maximum = initialMaximum; firstReading = true; lowReadings = 0; Value = Double.NaN; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 60 || Height < 70) return;
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            float radius = Math.Min(Width / 2f - 25, Height - 60);
            PointF center = new PointF(Width / 2f, radius + 34);
            if (radius < 10) return;
            RectangleF arc = new RectangleF(center.X - radius, center.Y - radius, radius * 2, radius * 2);
            using (Font title = new Font("Segoe UI", 8, FontStyle.Bold))
            using (Font ticks = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            using (Font number = new Font("Segoe UI", 9, FontStyle.Bold))
            using (Brush muted = new SolidBrush(UiTheme.Muted))
            using (Brush ink = new SolidBrush(UiTheme.Ink))
            {
                CenterText(g, I18n.Text(Title), title, muted, Width / 2f, 4);
                using (Pen green = new Pen(Color.FromArgb(99, 188, 121), 6))
                using (Pen yellow = new Pen(Color.FromArgb(239, 199, 75), 6))
                using (Pen red = new Pen(Color.FromArgb(221, 89, 83), 6))
                {
                    g.DrawArc(green, arc, 180, 120); g.DrawArc(yellow, arc, 300, 33); g.DrawArc(red, arc, 333, 27);
                }
                using (Pen tick = new Pen(UiTheme.Muted, 1))
                    for (int i = 0; i <= 25; i++)
                    {
                        double angle = Math.PI + Math.PI * i / 25;
                        g.DrawLine(tick, OnCircle(center, radius - (i % 5 == 0 ? 5 : 2), angle), OnCircle(center, radius + 3, angle));
                        if (i % 5 == 0)
                        {
                            PointF label = OnCircle(center, radius + 13, angle);
                            CenterText(g, (Maximum * i / 25).ToString("0.##", I18n.Culture), ticks, muted, label.X, label.Y - ticks.Height / 2f);
                        }
                    }
                double ratio = MeasurementSample.IsFinite(Value) ? Math.Max(0, Math.Min(1, Value / Maximum)) : 0;
                double needleAngle = Math.PI + Math.PI * ratio;
                PointF tip = OnCircle(center, radius * 0.85f, needleAngle);
                PointF a = OnCircle(center, 3, needleAngle + Math.PI / 2), b = OnCircle(center, 3, needleAngle - Math.PI / 2);
                g.FillPolygon(ink, new[] { a, tip, b }); g.FillEllipse(ink, center.X - 4, center.Y - 4, 8, 8);
                CenterText(g, (MeasurementSample.IsFinite(Value) ? Value.ToString("0.###", I18n.Culture) : "—") + " " + Unit, number, ink, Width / 2f, center.Y + 9);
            }
        }
        private static PointF OnCircle(PointF center, float radius, double angle)
        {
            return new PointF(center.X + radius * (float)Math.Cos(angle), center.Y + radius * (float)Math.Sin(angle));
        }
        private static void CenterText(Graphics g, string text, Font font, Brush brush, float x, float y)
        {
            g.DrawString(text, font, brush, x - g.MeasureString(text, font).Width / 2, y);
        }
    }
}
