using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace UniLoad
{
    internal enum CaptionKind { Minimize, Maximize, Close }
    internal sealed class CaptionButton : UiButton
    {
        public CaptionKind Kind { get; set; }
        public bool IsMaximized { get; set; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics; GraphicsState state = g.Save();
            float scale = DeviceDpi / 96f; g.TranslateTransform(Width / 2f - 5 * scale, Height / 2f - 5 * scale); g.ScaleTransform(scale, scale);
            using (Pen pen = new Pen(ForeColor, 1.2f))
            {
                if (Kind == CaptionKind.Minimize) g.DrawLine(pen, 0, 6, 10, 6);
                else if (Kind == CaptionKind.Close) { g.DrawLine(pen, 1, 1, 9, 9); g.DrawLine(pen, 9, 1, 1, 9); }
                else if (IsMaximized) { g.DrawRectangle(pen, 3, 0, 7, 7); using (Brush fill = new SolidBrush(BackColor)) g.FillRectangle(fill, 0, 3, 7, 7); g.DrawRectangle(pen, 0, 3, 7, 7); }
                else g.DrawRectangle(pen, 0, 0, 10, 10);
            }
            g.Restore(state);
        }
    }
    public class ThemeRadioButton : RadioButton
    {
        public ThemeRadioButton() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            // RadioButton's native background painting can leave the previous label
            // behind during a live language/theme change. Repaint the entire surface.
            using (Brush background = new SolidBrush(Parent == null ? UiTheme.Panel : Parent.BackColor))
                g.FillRectangle(background, ClientRectangle);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Color ink = Enabled ? UiTheme.Ink : UiTheme.Muted, accent = Enabled ? UiTheme.Blue : UiTheme.Muted;
            float scale = DeviceDpi / 96f, diameter = 12 * scale, top = (Height - diameter) / 2;
            using (Brush fill = new SolidBrush(UiTheme.Panel)) g.FillEllipse(fill, 1, top, diameter, diameter);
            using (Pen border = new Pen(Checked ? accent : UiTheme.Muted, 1.2f * scale)) g.DrawEllipse(border, 1, top, diameter, diameter);
            if (Checked) using (Brush dot = new SolidBrush(accent)) g.FillEllipse(dot, 1 + 3 * scale, top + 3 * scale, 6 * scale, 6 * scale);
            TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(18 * scale), 0, Width - (int)(18 * scale), Height), ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle((int)(17 * scale), 1, Width - (int)(17 * scale), Height - 2), ink, BackColor);
        }
    }
    public class UiButton : Button
    {
        private bool over, down;
        public UiButton() { DoubleBuffered = true; }
        protected override void OnMouseEnter(System.EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(System.EventArgs e) { base.OnMouseLeave(e); over = down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color background = BackColor;
            if (Enabled && over) background = FlatAppearance.MouseOverBackColor.IsEmpty ? ControlPaint.Light(background, 0.12f) : FlatAppearance.MouseOverBackColor;
            if (Enabled && down) background = ControlPaint.Dark(background, 0.08f);
            using (Brush fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, ClientRectangle);
            if (FlatAppearance.BorderSize > 0)
                using (Pen border = new Pen(FlatAppearance.BorderColor.IsEmpty ? UiTheme.Border : FlatAppearance.BorderColor, FlatAppearance.BorderSize))
                    e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical),
                Enabled ? ForeColor : UiTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ForeColor, background);
        }
    }
    public class ThemeComboBox : ComboBox
    {
        public bool AlignRight { get; set; }
        private bool over, waiting;
        // Keeps the ready look while a command is being sent, so the box does not flash.
        public bool Waiting { get { return waiting; } set { if (waiting != value) { waiting = value; Invalidate(); } } }
        public Color FieldColor { get { return UiTheme.Field(Enabled || waiting, over && Enabled); } }
        protected Color FieldInk { get { return Enabled || waiting ? UiTheme.Ink : UiTheme.LockedInk; } }
        protected override void OnMouseEnter(System.EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(System.EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
        public ThemeComboBox() { DrawMode = DrawMode.OwnerDrawFixed; FlatStyle = FlatStyle.Flat; }
        [StructLayout(LayoutKind.Sequential)]
        private struct PaintInfo { public System.IntPtr Hdc; public int Erase, Left, Top, Right, Bottom, Restore, Update; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved; }
        [DllImport("user32.dll")] private static extern System.IntPtr BeginPaint(System.IntPtr window, out PaintInfo info);
        [DllImport("user32.dll")] private static extern bool EndPaint(System.IntPtr window, ref PaintInfo info);
        // The native box erases and redraws itself on every mouse move. Draw it in one buffered step instead.
        protected override void WndProc(ref Message m)
        {
            if (DropDownStyle == ComboBoxStyle.DropDownList)
            {
                if (m.Msg == 0x0014) { m.Result = new System.IntPtr(1); return; }
                if (m.Msg == 0x000F && Width > 0 && Height > 0)
                {
                    PaintInfo info = new PaintInfo(); bool own = m.WParam == System.IntPtr.Zero;
                    System.IntPtr target = own ? BeginPaint(Handle, out info) : m.WParam;
                    try { using (BufferedGraphics buffer = BufferedGraphicsManager.Current.Allocate(target, ClientRectangle)) { PaintBox(buffer.Graphics); buffer.Render(); } }
                    finally { if (own) EndPaint(Handle, ref info); }
                    m.Result = System.IntPtr.Zero; return;
                }
            }
            base.WndProc(ref m);
        }
        private void PaintBox(Graphics g)
        {
            float scale = DeviceDpi / 96f; int arrow = SystemInformation.VerticalScrollBarWidth;
            using (Brush fill = new SolidBrush(FieldColor)) g.FillRectangle(fill, ClientRectangle);
            using (Brush strip = new SolidBrush(over && Enabled ? FieldColor : UiTheme.Disabled)) g.FillRectangle(strip, Width - arrow, 1, arrow - 1, Height - 2);
            if (SelectedIndex >= 0)
                OnDrawItem(new DrawItemEventArgs(g, Font, new Rectangle(3, 3, Width - 4 - arrow, Height - 6), SelectedIndex, DrawItemState.ComboBoxEdit, UiTheme.Ink, UiTheme.Panel));
            float x = Width - arrow / 2f - 0.5f, y = Height / 2f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush ink = new SolidBrush(FieldInk))
                g.FillPolygon(ink, new[] { new PointF(x - 3.5f * scale, y - 1.5f * scale), new PointF(x + 3.5f * scale, y - 1.5f * scale), new PointF(x, y + 2.5f * scale) });
            g.SmoothingMode = SmoothingMode.Default;
            using (Pen border = new Pen(UiTheme.FieldBorder(Enabled || waiting, over && Enabled))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool field = (e.State & DrawItemState.ComboBoxEdit) != 0, selected = !field && (e.State & DrawItemState.Selected) != 0;
            Color background = selected ? UiTheme.Blue : field ? FieldColor : UiTheme.Panel, ink = selected ? Color.White : FieldInk;
            using (Brush fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, e.Bounds);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, Rectangle.Inflate(e.Bounds, -2, 0), ink,
                (AlignRight ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

