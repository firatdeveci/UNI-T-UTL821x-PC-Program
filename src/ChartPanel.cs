using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace UniLoad
{
    public struct PlotRange
    {
        public double Minimum, Maximum;
        public static PlotRange Calculate(IEnumerable<double> values)
        {
            double[] finite = values.Where(MeasurementSample.IsFinite).ToArray();
            if (finite.Length == 0) return new PlotRange { Minimum = 0, Maximum = 1 };
            double min = finite.Min(), max = finite.Max(), span = max - min;
            double padding = span <= Math.Max(1, Math.Abs(max)) * 1e-10 ? Math.Max(Math.Abs(max) * 0.1, 1e-3) : span * 0.06;
            if (max == 0 && min == 0) padding = 1;
            return new PlotRange { Minimum = min >= 0 ? Math.Max(0, min - padding) : min - padding, Maximum = max + padding };
        }
        public static PlotRange FromZero(IEnumerable<double> values, bool tenths = false)
        {
            double max = values.Where(MeasurementSample.IsFinite).DefaultIfEmpty(0).Max();
            if (max <= 0) return new PlotRange { Minimum = 0, Maximum = 1 };
            double padded = max * 1.06;
            if (tenths) return new PlotRange { Minimum = 0, Maximum = Math.Max(0.1, Math.Ceiling(padded * 10 - 1e-8) / 10) };
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(padded)));
            double normalized = padded / magnitude;
            double[] steps = { 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 };
            return new PlotRange { Minimum = 0, Maximum = steps.First(s => s >= normalized) * magnitude };
        }
    }
    public sealed class GraphHit
    {
        public MeasurementSample Sample { get; internal set; }
        public bool Secondary { get; internal set; }
        public PointF Location { get; internal set; }
    }
    public sealed class ChartPanel : Control
    {
        public static Color Y1Color { get { return UiTheme.Blue; } }
        public static Color Y2Color { get { return UiTheme.Orange; } }
        private readonly List<MeasurementSample> samples = new List<MeasurementSample>();
        private readonly ToolTip pointTip = new ToolTip();
        private PlotQuantity xQuantity = PlotQuantity.Current, y1Quantity = PlotQuantity.Voltage, y2Quantity = PlotQuantity.None;
        private PlotRange? zoomedX;
        private bool xDragged, draggingXAxis, draggingXMinimum;
        private PlotRange axisDragXRange;
        private double? fixedY1Maximum, fixedY2Maximum;
        private double fixedY1Minimum, fixedY2Minimum;
        private bool panning, panMoved, suppressContextMenu;
        private Point panStart;
        private PlotRange panX, panY1, panY2;
        private bool draggingYAxis, draggingSecondary;
        private Point axisDragStart;
        private double axisDragMaximum;
        private GraphHit hover;
        private Point lastPointer;
        public PlotQuantity XQuantity { get { return xQuantity; } set { if (xQuantity != value) { xQuantity = value; ResetXAxis(); } } }
        public PlotQuantity Y1Quantity { get { return y1Quantity; } set { if (y1Quantity != value) { y1Quantity = value; ResetYAxis(false); } } }
        public PlotQuantity Y2Quantity { get { return y2Quantity; } set { if (y2Quantity != value) { y2Quantity = value; ResetYAxis(true); } } }
        public bool ShowGrid { get; set; }
        public bool ShowSymbols { get; set; }
        private bool plotSuppressed;
        public bool PlotSuppressed { get { return plotSuppressed; } set { if (plotSuppressed != value) { plotSuppressed = value; Invalidate(); } } }
        public float LineThickness { get; set; }
        private float StrokeWidth { get { return Math.Max(0.5f, Math.Min(8, LineThickness)); } }
        private float SymbolRadius { get { return StrokeWidth + 2; } }
        public int SampleCount { get { return samples.Count; } }
        private double? expectedCurrentMaximum;
        public double? ExpectedCurrentMaximum { get { return expectedCurrentMaximum; } set { if (expectedCurrentMaximum != value) { expectedCurrentMaximum = value; Invalidate(); } } }
        public bool IsXAxisFixed { get { return zoomedX.HasValue; } }
        public bool IsZoomed { get { return zoomedX.HasValue || fixedY1Maximum.HasValue || fixedY2Maximum.HasValue; } }
        public PlotRange VisibleXRange { get { return zoomedX ?? RangeFor(XQuantity); } }
        public PlotRange VisibleY1Range { get { return YRangeFor(Y1Quantity, fixedY1Minimum, fixedY1Maximum); } }
        public PlotRange VisibleY2Range { get { return YRangeFor(Y2Quantity, fixedY2Minimum, fixedY2Maximum); } }
        public Rectangle PlotBounds { get { return new Rectangle(68, 42, Math.Max(40, Width - (Y2Quantity != PlotQuantity.None ? 136 : 98)), Math.Max(40, Height - 96)); } }
        public ChartPanel()
        {
            DoubleBuffered = true; TabStop = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = UiTheme.Panel; ShowGrid = true; ShowSymbols = true; LineThickness = 2;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Sıfırla", null, (s, e) => ResetView());
            menu.Items.Add("Kaydet…", null, (s, e) => ChooseSaveImage());
            ToolStripMenuItem autoY1 = (ToolStripMenuItem)menu.Items.Add("Y1 Ölçeği: Otomatik", null, (s, e) => ResetYAxis(false));
            ToolStripMenuItem autoY2 = (ToolStripMenuItem)menu.Items.Add("Y2 Ölçeği: Otomatik", null, (s, e) => ResetYAxis(true));
            ToolStripMenuItem autoX = (ToolStripMenuItem)menu.Items.Add("X Ölçeği: Otomatik", null, (s, e) => ResetXAxis());
            menu.Opening += (s, e) => { if (suppressContextMenu) { suppressContextMenu = false; e.Cancel = true; return; } autoX.Checked = !zoomedX.HasValue; autoY1.Checked = !IsYAxisFixed(false); autoY2.Checked = !IsYAxisFixed(true); autoY2.Visible = Y2Quantity != PlotQuantity.None; };
            ContextMenuStrip = menu; ApplyLanguage();
        }
        public void SetSamples(IEnumerable<MeasurementSample> values)
        {
            // Refreshed ten times a second; an unchanged trace needs no repaint.
            List<MeasurementSample> next = values.ToList(); if (next.SequenceEqual(samples)) return;
            samples.Clear(); samples.AddRange(next);
            if (hover != null)
            {
                PointF? point = samples.Contains(hover.Sample) ? PointFor(hover.Sample, hover.Secondary) : null;
                if (point.HasValue && Math.Pow(point.Value.X - lastPointer.X, 2) + Math.Pow(point.Value.Y - lastPointer.Y, 2) <= 25) hover.Location = point.Value;
                else ClearHover();
            }
            Invalidate();
        }
        private static bool UsesTenths(PlotQuantity quantity) { return quantity == PlotQuantity.Voltage || quantity == PlotQuantity.Current; }
        private static bool IsCurrent(PlotQuantity quantity) { return quantity == PlotQuantity.Current; }
        public PlotRange RangeFor(PlotQuantity quantity)
        {
            if (IsCurrent(quantity) && ExpectedCurrentMaximum.HasValue) return PlannedCurrentRange(quantity);
            PlotRange range = PlotRange.Calculate(samples.Select(s => s.Value(quantity)));
            if (range.Minimum >= 0) range.Minimum = 0;
            if (UsesTenths(quantity))
            {
                range.Minimum = Math.Floor(range.Minimum * 10 + 1e-8) / 10;
                range.Maximum = Math.Ceiling(range.Maximum * 10 - 1e-8) / 10;
                if (range.Maximum - range.Minimum < 0.1 - 1e-8) range.Maximum = range.Minimum + 0.1;
            }
            return range;
        }
        private PlotRange YRangeFor(PlotQuantity quantity, double minimum, double? fixedMaximum)
        {
            if (!fixedMaximum.HasValue && IsCurrent(quantity) && ExpectedCurrentMaximum.HasValue) return PlannedCurrentRange(quantity);
            return fixedMaximum.HasValue ? new PlotRange { Minimum = minimum, Maximum = fixedMaximum.Value } : PlotRange.FromZero(samples.Select(s => s.Value(quantity)), UsesTenths(quantity));
        }
        private PlotRange PlannedCurrentRange(PlotQuantity quantity)
        {
            double maximum = Math.Max(0.1, Math.Ceiling(ExpectedCurrentMaximum.Value * 1.06 * 10 - 1e-8) / 10);
            double peak = samples.Select(s => s.Value(quantity)).Where(MeasurementSample.IsFinite).DefaultIfEmpty(0).Max();
            if (peak > maximum) maximum = Math.Ceiling(peak * 1.06 * 10) / 10;
            return new PlotRange { Minimum = 0, Maximum = maximum };
        }
        public bool IsYAxisFixed(bool secondary) { return secondary ? fixedY2Maximum.HasValue : fixedY1Maximum.HasValue; }
        public void SetYMaximum(bool secondary, double maximum)
        {
            if (!MeasurementSample.IsFinite(maximum) || maximum <= 0) throw new ArgumentOutOfRangeException("maximum");
            maximum = Math.Max(1e-9, Math.Min(1e12, maximum));
            maximum = Math.Max(0.1, Math.Round(maximum * 10, MidpointRounding.AwayFromZero) / 10);
            if (secondary) { fixedY2Minimum = 0; fixedY2Maximum = maximum; } else { fixedY1Minimum = 0; fixedY1Maximum = maximum; }
            ClearHover(); Invalidate();
        }
        public void ResetYAxis(bool secondary)
        {
            EndAxisDrag(); if (secondary) { fixedY2Maximum = null; fixedY2Minimum = 0; } else { fixedY1Maximum = null; fixedY1Minimum = 0; } ClearHover(); Invalidate();
        }
        public void SetXRange(double minimum, double maximum)
        {
            if (!MeasurementSample.IsFinite(minimum) || !MeasurementSample.IsFinite(maximum) || maximum <= minimum) throw new ArgumentOutOfRangeException("maximum");
            minimum = Math.Max(-1e12, Math.Min(1e12 - 1, minimum)); maximum = Math.Max(minimum + 1e-9, Math.Min(1e12, maximum));
            minimum = Math.Round(minimum * 10, MidpointRounding.AwayFromZero) / 10;
            maximum = Math.Max(minimum + 0.1, Math.Round(maximum * 10, MidpointRounding.AwayFromZero) / 10);
            zoomedX = new PlotRange { Minimum = minimum, Maximum = maximum }; xDragged = true; ClearHover(); Invalidate();
        }
        public void ResetXAxis() { EndAxisDrag(); zoomedX = null; xDragged = false; ClearHover(); Invalidate(); }
        public void ResetDataView() { if (!xDragged) zoomedX = null; ClearHover(); Invalidate(); }
        public void ResetView() { ResetXAxis(); fixedY1Maximum = fixedY2Maximum = null; fixedY1Minimum = fixedY2Minimum = 0; ClearHover(); Invalidate(); }
        public void ZoomAt(Point location, int wheelDelta, bool vertical)
        {
            Rectangle plot = PlotBounds;
            if (!plot.Contains(location) || wheelDelta == 0) return;
            double adjustment = wheelDelta / 120.0 * 0.1;
            if (vertical)
            {
                SetYMaximum(false, Math.Max(0.1, VisibleY1Range.Maximum - adjustment));
                if (Y2Quantity != PlotQuantity.None) SetYMaximum(true, Math.Max(0.1, VisibleY2Range.Maximum - adjustment));
            }
            else
            {
                PlotRange current = VisibleXRange;
                double span = current.Maximum - current.Minimum;
                double nextSpan = Math.Max(0.1, Math.Round((span - adjustment) * 10, MidpointRounding.AwayFromZero) / 10);
                double fraction = (location.X - plot.Left) / (double)plot.Width;
                double anchor = current.Minimum + fraction * span;
                double minimum = Math.Round((anchor - fraction * nextSpan) * 10, MidpointRounding.AwayFromZero) / 10;
                SetXRange(minimum, minimum + nextSpan);
            }
            ClearHover(); Invalidate();
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
        private int AxisAt(Point point)
        {
            Rectangle plot = PlotBounds;
            if (new Rectangle(plot.Left - 65, plot.Top - 13, 78, 27).Contains(point)) return 1;
            if (Y2Quantity != PlotQuantity.None && new Rectangle(plot.Right - 13, plot.Top - 13, 78, 27).Contains(point)) return 2;
            if (new Rectangle(plot.Left - 13, plot.Bottom - 10, 65, 34).Contains(point)) return 3;
            if (new Rectangle(plot.Right - 52, plot.Bottom - 10, 65, 34).Contains(point)) return 4;
            return 0;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) panMoved = suppressContextMenu = false;
            if (e.Button == MouseButtons.Right && PlotBounds.Contains(e.Location))
            {
                Focus(); panning = true; panMoved = suppressContextMenu = false; panStart = e.Location;
                panX = VisibleXRange; panY1 = VisibleY1Range; panY2 = VisibleY2Range; Capture = true; Cursor = Cursors.SizeAll; ClearHover(); return;
            }
            int axis = AxisAt(e.Location);
            if (e.Button != MouseButtons.Left || axis == 0) return;
            Focus(); draggingXAxis = axis >= 3; draggingYAxis = !draggingXAxis; draggingSecondary = axis == 2; axisDragStart = e.Location;
            draggingXMinimum = axis == 3; axisDragXRange = VisibleXRange;
            axisDragMaximum = draggingSecondary ? VisibleY2Range.Maximum : VisibleY1Range.Maximum;
            Capture = true; Cursor = draggingXAxis ? Cursors.SizeWE : Cursors.SizeNS; ClearHover();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right) { suppressContextMenu = panMoved; panning = false; Capture = false; Cursor = Cursors.Default; }
            if (e.Button == MouseButtons.Left) EndAxisDrag();
        }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) draggingYAxis = draggingXAxis = panning = false; }
        private void EndAxisDrag() { draggingYAxis = draggingXAxis = panning = false; if (Capture) Capture = false; Cursor = Cursors.Default; }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e); int axis = AxisAt(e.Location);
            if (e.Button == MouseButtons.Left && axis != 0) { if (axis >= 3) ResetXAxis(); else ResetYAxis(axis == 2); }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e); ZoomAt(e.Location, e.Delta, (ModifierKeys & Keys.Control) != 0);
        }
        public PointF? PointFor(MeasurementSample sample, bool secondary)
        {
            if (secondary && Y2Quantity == PlotQuantity.None) return null;
            double xv = sample.Value(XQuantity), yv = sample.Value(secondary ? Y2Quantity : Y1Quantity);
            if (!MeasurementSample.IsFinite(xv) || !MeasurementSample.IsFinite(yv)) return null;
            PlotRange x = VisibleXRange, y = secondary ? VisibleY2Range : VisibleY1Range;
            if (xv < x.Minimum || xv > x.Maximum || yv < y.Minimum || yv > y.Maximum) return null;
            return Mapped(sample, secondary ? Y2Quantity : Y1Quantity, PlotBounds, x, y);
        }
        public GraphHit HitTest(Point location)
        {
            double nearest = 25; GraphHit result = null;
            PlotRange x = VisibleXRange, y1 = VisibleY1Range, y2 = VisibleY2Range;
            Rectangle plot = PlotBounds;
            foreach (MeasurementSample sample in samples)
                for (int series = 0; series < (Y2Quantity == PlotQuantity.None ? 1 : 2); series++)
                {
                    PlotQuantity quantity = series == 1 ? Y2Quantity : Y1Quantity;
                    PlotRange y = series == 1 ? y2 : y1;
                    double xv = sample.Value(XQuantity), yv = sample.Value(quantity);
                    if (!MeasurementSample.IsFinite(xv) || !MeasurementSample.IsFinite(yv) || xv < x.Minimum || xv > x.Maximum || yv < y.Minimum || yv > y.Maximum) continue;
                    PointF point = Mapped(sample, quantity, plot, x, y);
                    double dx = point.X - location.X, dy = point.Y - location.Y, distance = dx * dx + dy * dy;
                    if (distance <= nearest) { nearest = distance; result = new GraphHit { Sample = sample, Secondary = series == 1, Location = point }; }
                }
            return result;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (panning)
            {
                int dx = e.X - panStart.X, dy = e.Y - panStart.Y;
                if (Math.Abs(dx) + Math.Abs(dy) <= 3 && !panMoved) return;
                panMoved = true;
                double shiftX = Math.Round(-dx * (panX.Maximum - panX.Minimum) / PlotBounds.Width * 10, MidpointRounding.AwayFromZero) / 10;
                zoomedX = new PlotRange { Minimum = panX.Minimum + shiftX, Maximum = panX.Maximum + shiftX }; xDragged = true;
                double shift1 = Math.Round(dy * (panY1.Maximum - panY1.Minimum) / PlotBounds.Height * 10, MidpointRounding.AwayFromZero) / 10;
                fixedY1Minimum = panY1.Minimum + shift1; fixedY1Maximum = panY1.Maximum + shift1;
                if (Y2Quantity != PlotQuantity.None)
                {
                    double shift2 = Math.Round(dy * (panY2.Maximum - panY2.Minimum) / PlotBounds.Height * 10, MidpointRounding.AwayFromZero) / 10;
                    fixedY2Minimum = panY2.Minimum + shift2; fixedY2Maximum = panY2.Maximum + shift2;
                }
                ClearHover(); Invalidate(); return;
            }
            if (draggingXAxis)
            {
                double delta = Math.Truncate((e.X - axisDragStart.X) / 4.0) / 10.0;
                if (draggingXMinimum) SetXRange(Math.Min(axisDragXRange.Maximum - 0.1, axisDragXRange.Minimum + delta), axisDragXRange.Maximum);
                else SetXRange(axisDragXRange.Minimum, Math.Max(axisDragXRange.Minimum + 0.1, axisDragXRange.Maximum + delta));
                return;
            }
            if (draggingYAxis)
            {
                double delta = Math.Truncate((e.Y - axisDragStart.Y) / 4.0) / 10.0;
                SetYMaximum(draggingSecondary, Math.Max(0.1, axisDragMaximum + delta)); return;
            }
            int axis = AxisAt(e.Location); Cursor = axis == 0 ? Cursors.Default : axis >= 3 ? Cursors.SizeWE : Cursors.SizeNS;
            lastPointer = e.Location; GraphHit found = HitTest(e.Location);
            if (found == null) { ClearHover(); return; }
            if (hover != null && hover.Sample == found.Sample && hover.Secondary == found.Secondary) return;
            hover = found;
            string text = "X · " + MeasurementSample.Label(XQuantity) + ": " + Detail(found.Sample.Value(XQuantity)) +
                "\nY1 · " + MeasurementSample.Label(Y1Quantity) + ": " + Detail(found.Sample.Value(Y1Quantity));
            if (Y2Quantity != PlotQuantity.None) text += "\nY2 · " + MeasurementSample.Label(Y2Quantity) + ": " + Detail(found.Sample.Value(Y2Quantity));
            pointTip.Show(text, this, e.X + 12, e.Y + 17, 10000); Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); ClearHover(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); EndAxisDrag(); ClearHover(); }
        private void ClearHover() { if (hover != null) { hover = null; pointTip.Hide(this); Invalidate(); } }
        private static string Detail(double value) { return MeasurementSample.IsFinite(value) ? value.ToString("0.######", I18n.Culture) : "—"; }
        public void ApplyLanguage()
        {
            if (ContextMenuStrip == null) return;
            string[] labels = { "Sıfırla", "Kaydet…", "Y1 Ölçeği: Otomatik", "Y2 Ölçeği: Otomatik", "X Ölçeği: Otomatik" };
            for (int i = 0; i < labels.Length; i++) ContextMenuStrip.Items[i].Text = I18n.Text(labels[i]);
            ContextMenuStrip.BackColor = UiTheme.Panel; ContextMenuStrip.ForeColor = UiTheme.Ink;
            ContextMenuStrip.Renderer = new ToolStripProfessionalRenderer(new ThemeMenuColors());
            foreach (ToolStripItem item in ContextMenuStrip.Items) { item.BackColor = UiTheme.Panel; item.ForeColor = UiTheme.Ink; }
            Invalidate();
        }
        private sealed class ThemeMenuColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return UiTheme.Dark ? Color.FromArgb(48, 74, 105) : Color.FromArgb(218, 235, 255); } }
            public override Color MenuItemBorder { get { return UiTheme.Blue; } }
            public override Color MenuBorder { get { return UiTheme.Border; } }
            public override Color ImageMarginGradientBegin { get { return UiTheme.Panel; } }
            public override Color ImageMarginGradientMiddle { get { return UiTheme.Panel; } }
            public override Color ImageMarginGradientEnd { get { return UiTheme.Panel; } }
            public override Color ToolStripDropDownBackground { get { return UiTheme.Panel; } }
        }
        private void ChooseSaveImage()
        {
            using (SaveFileDialog dialog = new SaveFileDialog { Title = I18n.Text("Grafiği kaydet"), Filter = I18n.Text("PNG görüntüsü (*.png)|*.png|JPEG görüntüsü (*.jpg)|*.jpg"), DefaultExt = "png", AddExtension = true, FileName = "UTL821x-Grafik-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { SaveImage(dialog.FileName); }
                    catch (Exception ex) { MessageBox.Show(this, I18n.Text(ex.Message), I18n.Text("Grafik kaydedilemedi"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        public void SaveImage(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            ImageFormat format = extension == ".jpg" || extension == ".jpeg" ? ImageFormat.Jpeg : extension == ".png" ? ImageFormat.Png : null;
            if (format == null) throw new ArgumentException("Grafiği .png veya .jpg uzantısıyla kaydedin.");
            GraphHit savedHover = hover; hover = null;
            try { using (Bitmap bitmap = new Bitmap(Width, Height)) { DrawToBitmap(bitmap, new Rectangle(Point.Empty, Size)); bitmap.Save(path, format); } }
            finally { hover = savedHover; }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { pointTip.Dispose(); if (ContextMenuStrip != null) ContextMenuStrip.Dispose(); }
            base.Dispose(disposing);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (Width < 180 || Height < 160) return;
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            bool second = Y2Quantity != PlotQuantity.None; Rectangle plot = PlotBounds;
            PlotRange x = VisibleXRange, y1 = VisibleY1Range, y2 = VisibleY2Range;
            using (Pen grid = new Pen(UiTheme.Grid))
            using (Pen border = new Pen(UiTheme.Border))
            using (Brush muted = new SolidBrush(UiTheme.Muted))
            using (Brush blue = new SolidBrush(Y1Color))
            using (Brush orange = new SolidBrush(Y2Color))
            using (Font font = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            {
                using (Brush background = new SolidBrush(UiTheme.Plot)) g.FillRectangle(background, plot);
                grid.DashStyle = DashStyle.Solid;
                foreach (double tick in AxisTicks(x, XQuantity))
                {
                    float px = plot.Left + (float)((tick - x.Minimum) / (x.Maximum - x.Minimum) * plot.Width);
                    if (ShowGrid) g.DrawLine(grid, px, plot.Top, px, plot.Bottom);
                    DrawCentered(g, AxisLabel(tick, XQuantity), font, muted, px, plot.Bottom + 8);
                }
                foreach (double tick in AxisTicks(y1, Y1Quantity))
                {
                    float py = plot.Bottom - (float)((tick - y1.Minimum) / (y1.Maximum - y1.Minimum) * plot.Height);
                    if (ShowGrid) g.DrawLine(grid, plot.Left, py, plot.Right, py);
                    string label = AxisLabel(tick, Y1Quantity); SizeF size = g.MeasureString(label, font);
                    g.DrawString(label, font, blue, plot.Left - size.Width - 10, py - size.Height / 2);
                }
                if (second) foreach (double tick in AxisTicks(y2, Y2Quantity))
                    g.DrawString(AxisLabel(tick, Y2Quantity), font, orange, plot.Right + 9, plot.Bottom - (float)((tick - y2.Minimum) / (y2.Maximum - y2.Minimum) * plot.Height) - font.Height / 2f);
                g.DrawRectangle(border, plot);
                DrawAxisHandle(g, new Point(plot.Left, plot.Top), Y1Color, IsYAxisFixed(false));
                if (second) DrawAxisHandle(g, new Point(plot.Right, plot.Top), Y2Color, IsYAxisFixed(true));
                DrawXHandle(g, new Point(plot.Left, plot.Bottom), zoomedX.HasValue);
                DrawXHandle(g, new Point(plot.Right, plot.Bottom), zoomedX.HasValue);
                DrawCentered(g, MeasurementSample.Label(XQuantity), font, muted, plot.Left + plot.Width / 2f, plot.Bottom + 29);
                DrawVertical(g, "Y1 · " + MeasurementSample.Label(Y1Quantity), font, blue, 10, plot.Top + plot.Height / 2f);
                if (second) DrawVertical(g, "Y2 · " + MeasurementSample.Label(Y2Quantity), font, orange, Width - 10, plot.Top + plot.Height / 2f);
                Legend(g, font, Y1Color, "Y1  " + MeasurementSample.Label(Y1Quantity), plot.Left, 13);
                if (second) Legend(g, font, Y2Color, "Y2  " + MeasurementSample.Label(Y2Quantity), plot.Left + plot.Width / 2f, 13);
                GraphicsState saved = g.Save(); g.SetClip(plot);
                DrawSeries(g, plot, x, y1, Y1Quantity, Y1Color, false);
                if (second) DrawSeries(g, plot, x, y2, Y2Quantity, Y2Color, true);
                if (ShowSymbols || samples.Count == 1)
                {
                    DrawMarkers(g, plot, x, y1, Y1Quantity, Y1Color, false);
                    if (second) DrawMarkers(g, plot, x, y2, Y2Quantity, Y2Color, true);
                }
                g.Restore(saved);
                if (hover != null)
                    using (Pen marker = new Pen(hover.Secondary ? Y2Color : Y1Color, 2))
                    {
                        float radius = SymbolRadius * 1.2f + 2;
                        g.DrawEllipse(marker, hover.Location.X - radius, hover.Location.Y - radius, radius * 2, radius * 2);
                    }
            }
        }
        private static void DrawAxisHandle(Graphics g, Point point, Color color, bool locked)
        {
            Rectangle handle = new Rectangle(point.X - 4, point.Y - 6, 8, 12);
            using (Brush fill = new SolidBrush(locked ? color : Color.White))
            using (Pen border = new Pen(color))
            using (Pen grip = new Pen(locked ? Color.White : color))
            {
                g.FillRectangle(fill, handle); g.DrawRectangle(border, handle);
                for (int y = -2; y <= 2; y += 2) g.DrawLine(grip, point.X - 2, point.Y + y, point.X + 2, point.Y + y);
            }
        }
        private static void DrawXHandle(Graphics g, Point point, bool locked)
        {
            Color color = Color.FromArgb(105, 121, 142); Rectangle handle = new Rectangle(point.X - 6, point.Y - 4, 12, 8);
            using (Brush fill = new SolidBrush(locked ? color : Color.White))
            using (Pen border = new Pen(color))
            using (Pen grip = new Pen(locked ? Color.White : color))
            {
                g.FillRectangle(fill, handle); g.DrawRectangle(border, handle);
                for (int x = -2; x <= 2; x += 2) g.DrawLine(grip, point.X + x, point.Y - 2, point.X + x, point.Y + 2);
            }
        }
        private PointF Mapped(MeasurementSample sample, PlotQuantity quantity, Rectangle plot, PlotRange x, PlotRange y)
        {
            return new PointF(plot.Left + (float)((sample.Value(XQuantity) - x.Minimum) / (x.Maximum - x.Minimum) * plot.Width), plot.Bottom - (float)((sample.Value(quantity) - y.Minimum) / (y.Maximum - y.Minimum) * plot.Height));
        }
        private void DrawSeries(Graphics g, Rectangle plot, PlotRange x, PlotRange y, PlotQuantity quantity, Color color, bool secondary)
        {
            PointF? previous = null;
            using (Pen line = new Pen(color, StrokeWidth))
                foreach (MeasurementSample sample in samples)
                {
                    double xv = sample.Value(XQuantity), yv = sample.Value(quantity);
                    if (!MeasurementSample.IsFinite(xv) || !MeasurementSample.IsFinite(yv)) { previous = null; continue; }
                    PointF point = Mapped(sample, quantity, plot, x, y);
                    if (Math.Abs(point.X) > 1e7 || Math.Abs(point.Y) > 1e7) { previous = null; continue; }
                    if (previous.HasValue) g.DrawLine(line, previous.Value, point);
                    previous = point;
                }
        }
        private void DrawMarkers(Graphics g, Rectangle plot, PlotRange x, PlotRange y, PlotQuantity quantity, Color color, bool secondary)
        {
            foreach (MeasurementSample sample in samples)
            {
                if (!MeasurementSample.IsFinite(sample.Value(XQuantity)) || !MeasurementSample.IsFinite(sample.Value(quantity))) continue;
                PointF point = Mapped(sample, quantity, plot, x, y);
                if (Rectangle.Inflate(plot, 10, 10).Contains(Point.Round(point))) DrawSymbol(g, color, UiTheme.Plot, point, secondary);
            }
        }
        private void DrawSymbol(Graphics g, Color color, Color background, PointF point, bool secondary)
        {
            float radius = SymbolRadius;
            using (Brush fill = new SolidBrush(background))
            using (Pen outline = new Pen(color, Math.Max(1, StrokeWidth * 0.6f)))
            {
                if (secondary)
                {
                    radius *= 1.2f;
                    PointF[] triangle = { new PointF(point.X, point.Y - radius), new PointF(point.X - radius, point.Y + radius * 0.9f), new PointF(point.X + radius, point.Y + radius * 0.9f) };
                    g.FillPolygon(fill, triangle); g.DrawPolygon(outline, triangle);
                }
                else { g.FillEllipse(fill, point.X - radius, point.Y - radius, radius * 2, radius * 2); g.DrawEllipse(outline, point.X - radius, point.Y - radius, radius * 2, radius * 2); }
            }
        }
        public static double[] AxisTicks(PlotRange range, PlotQuantity quantity)
        {
            if (!UsesTenths(quantity)) return Enumerable.Range(0, 6).Select(i => range.Minimum + (range.Maximum - range.Minimum) * i / 5).ToArray();
            double step = Math.Max(0.1, Math.Ceiling((range.Maximum - range.Minimum) / 5 * 10 - 1e-8) / 10);
            double first = Math.Ceiling(range.Minimum / step - 1e-8) * step;
            List<double> ticks = new List<double>();
            for (int i = 0; i < 8; i++)
            {
                double value = Math.Round((first + i * step) * 10, MidpointRounding.AwayFromZero) / 10;
                if (value > range.Maximum + 1e-8) break;
                if (value >= range.Minimum - 1e-8) ticks.Add(value);
            }
            if (Math.Abs(range.Minimum * 10 - Math.Round(range.Minimum * 10)) < 1e-7)
            {
                if (ticks.Count > 0 && ticks[0] - range.Minimum < step * 0.5) ticks.RemoveAt(0);
                ticks.Insert(0, range.Minimum);
            }
            if (Math.Abs(range.Maximum * 10 - Math.Round(range.Maximum * 10)) < 1e-7)
            {
                if (ticks.Count > 0 && range.Maximum - ticks[ticks.Count - 1] < step * 0.5) ticks.RemoveAt(ticks.Count - 1);
                ticks.Add(range.Maximum);
            }
            return ticks.Distinct().ToArray();
        }
        public static string AxisLabel(double value, PlotQuantity quantity)
        {
            if (UsesTenths(quantity)) return (Math.Abs(value) < 0.05 ? 0 : value).ToString("F1", I18n.Culture);
            double abs = Math.Abs(value); return value.ToString(abs >= 100000 || (abs > 0 && abs < 0.001) ? "0.##E+0" : abs >= 10 ? "0.#" : abs >= 1 ? "0.##" : "0.###", I18n.Culture);
        }
        private static void DrawCentered(Graphics g, string text, Font font, Brush brush, float x, float y)
        { SizeF size = g.MeasureString(text, font); g.DrawString(text, font, brush, x - size.Width / 2, y); }
        private static void DrawVertical(Graphics g, string text, Font font, Brush brush, float x, float y)
        {
            GraphicsState state = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(-90);
            SizeF size = g.MeasureString(text, font); g.DrawString(text, font, brush, -size.Width / 2, -size.Height / 2); g.Restore(state);
        }
        private void Legend(Graphics g, Font font, Color color, string text, float x, float y)
        {
            using (Pen pen = new Pen(color, StrokeWidth)) using (Brush brush = new SolidBrush(color))
            { g.DrawLine(pen, x, y + 8, x + 21, y + 8); if (ShowSymbols) DrawSymbol(g, color, BackColor, new PointF(x + 10, y + 8), color == Y2Color); g.DrawString(text, font, brush, x + 27, y); }
        }
    }
}
