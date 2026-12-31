using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace UniLoad
{
    public class ThemeSwitch : Control
    {
        private bool dark, pressed, moved;
        private int downX;
        public bool Checked { get { return dark; } set { if (dark != value) { dark = value; Invalidate(); EventHandler handler = CheckedChanged; if (handler != null) handler(this, EventArgs.Empty); } } }
        public event EventHandler CheckedChanged;
        public virtual string StateText { get { return I18n.Text(Checked ? "Koyu" : "Açık"); } }
        public ThemeSwitch() { Size = new Size(80, 24); TabStop = true; Cursor = Cursors.Hand; DoubleBuffered = true; AccessibleRole = AccessibleRole.CheckButton; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(2, 2, Width - 4, Height - 4);
            using (Pen line = new Pen(Checked ? Color.FromArgb(53, 135, 225) : Color.FromArgb(166, 180, 198), track.Height))
            { line.StartCap = line.EndCap = LineCap.Round; e.Graphics.DrawLine(line, track.Left + track.Height / 2, track.Top + track.Height / 2, track.Right - track.Height / 2, track.Top + track.Height / 2); }
            int diameter = track.Height - 2, x = Checked ? track.Right - diameter - 1 : track.Left + 1;
            using (Brush knob = new SolidBrush(Color.White)) e.Graphics.FillEllipse(knob, x, track.Top + 1, diameter, diameter);
            Rectangle label = Checked ? new Rectangle(track.Left + 3, track.Top, track.Width - diameter - 7, track.Height) : new Rectangle(track.Left + diameter + 3, track.Top, track.Width - diameter - 7, track.Height);
            using (Font font = new Font("Segoe UI", 8, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, StateText, font, label, Checked ? Color.White : Color.FromArgb(35, 52, 73), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); pressed = true; moved = false; downX = e.X; Capture = true; } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (pressed && Math.Abs(e.X - downX) > 3) { moved = true; Checked = e.X >= Width / 2; } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left && pressed) { if (!moved) Checked = !Checked; pressed = false; Capture = false; } }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; } base.OnKeyDown(e); }
    }

    public sealed class ChannelSwitch : ThemeSwitch
    {
        public override string StateText { get { return Checked ? "CH2" : "CH1"; } }
        public int SelectedIndex { get { return Checked ? 1 : 0; } set { Checked = value == 1 && Enabled; } }
    }

    // Panels cover the borderless form's edges, so they hand edge hits down to the form itself.
    public sealed class EdgePanel : Panel
    {
        protected override void WndProc(ref Message m) { if (!WindowFrame.PassEdge(this, ref m)) base.WndProc(ref m); }
    }
    public sealed class EdgeTable : TableLayoutPanel
    {
        protected override void WndProc(ref Message m) { if (!WindowFrame.PassEdge(this, ref m)) base.WndProc(ref m); }
    }
    public sealed class ResizeGrip : Control
    {
        public const int Side = 24;
        public ResizeGrip() { Size = new Size(Side, Side); TabStop = false; SetStyle(ControlStyles.Selectable, false); DoubleBuffered = true; AccessibleRole = AccessibleRole.Grip; }
        protected override void WndProc(ref Message m) { if (!WindowFrame.PassEdge(this, ref m)) base.WndProc(ref m); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(UiTheme.Window); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen line = new Pen(UiTheme.Muted, 2))
                for (int length = 6; length <= 16; length += 5) e.Graphics.DrawLine(line, Width - 4 - length, Height - 4, Width - 4, Height - 4 - length);
        }
    }

    public class WindowFrame : Form
    {
        public const int CaptionHeight = 34;
        protected readonly Panel ContentHost = new EdgePanel();
        protected readonly ThemeSwitch ThemeToggle = new ThemeSwitch();
        protected readonly ComboBox LanguagePicker = new ThemeComboBox();
        private const int EdgeWidth = 5;
        private readonly ResizeGrip grip = new ResizeGrip();
        private readonly Panel caption = new Panel();
        private readonly Label captionText = new Label();
        private readonly Button minimize = new CaptionButton { Kind = CaptionKind.Minimize }, maximize = new CaptionButton { Kind = CaptionKind.Maximize }, close = new CaptionButton { Kind = CaptionKind.Close };
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        public WindowFrame()
        {
            FormBorderStyle = FormBorderStyle.None; Tag = I18n.Dynamic; Padding = new Padding(1);
            TableLayoutPanel frame = new EdgeTable { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0) };
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, CaptionHeight)); frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            caption.Dock = DockStyle.Fill; caption.Margin = new Padding(0);
            ContentHost.Dock = DockStyle.Fill; ContentHost.Margin = new Padding(0);
            captionText.Dock = DockStyle.Fill; captionText.Padding = new Padding(33, 0, 0, 0); captionText.TextAlign = ContentAlignment.MiddleLeft;
            captionText.Font = new Font("Segoe UI", 9); captionText.Tag = I18n.Dynamic; captionText.AutoEllipsis = true;
            FlowLayoutPanel buttons = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 282, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            LanguagePicker.DropDownStyle = ComboBoxStyle.DropDownList; LanguagePicker.Items.AddRange(new object[] { "TR", "EN" }); LanguagePicker.SelectedIndex = 0;
            LanguagePicker.Width = 54; LanguagePicker.Font = new Font("Segoe UI", 8); LanguagePicker.Margin = new Padding(0, 6, 7, 0);
            ThemeToggle.Margin = new Padding(0, 5, 8, 0);
            buttons.Controls.Add(LanguagePicker); buttons.Controls.Add(ThemeToggle);
            foreach (Button button in new[] { minimize, maximize, close })
            {
                button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = 0; button.Size = new Size(40, CaptionHeight); button.Margin = new Padding(0); button.Font = new Font("Segoe UI", 11); button.TabStop = false;
                buttons.Controls.Add(button);
            }
            minimize.AccessibleName = "Minimize"; maximize.AccessibleName = "Maximize / Restore"; close.AccessibleName = "Close";
            minimize.Click += (s, e) => WindowState = FormWindowState.Minimized;
            maximize.Click += (s, e) => ToggleMaximized(); close.Click += (s, e) => Close();
            caption.Controls.Add(captionText); caption.Controls.Add(buttons);
            caption.Paint += (s, e) => { if (Icon != null) e.Graphics.DrawIcon(Icon, new Rectangle(9, 8, 18, 18)); };
            captionText.Paint += (s, e) => { if (Icon != null) e.Graphics.DrawIcon(Icon, new Rectangle(9, 8, 18, 18)); };
            MouseEventHandler drag = (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); } };
            caption.MouseDown += drag; captionText.MouseDown += drag;
            caption.DoubleClick += (s, e) => ToggleMaximized(); captionText.DoubleClick += (s, e) => ToggleMaximized();
            frame.Controls.Add(caption, 0, 0); frame.Controls.Add(ContentHost, 0, 1); Controls.Add(frame);
            Controls.Add(grip); grip.BringToFront();
            TextChanged += (s, e) => captionText.Text = Text;
        }
        private void ToggleMaximized() { MaximizedBounds = Screen.FromControl(this).WorkingArea; WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int disabled = 1; DwmSetWindowAttribute(Handle, 2, ref disabled, sizeof(int)); }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e); CaptionButton button = maximize as CaptionButton;
            if (button != null) { button.IsMaximized = WindowState == FormWindowState.Maximized; button.Invalidate(); }
            grip.Visible = WindowState != FormWindowState.Maximized; grip.Location = new Point(ClientSize.Width - grip.Width - 1, ClientSize.Height - grip.Height - 1);
            Invalidate(true);
        }
        protected override CreateParams CreateParams
        {
            get { CreateParams parameters = base.CreateParams; parameters.Style = (parameters.Style | 0x40000 | 0x20000 | 0x10000 | 0x80000) & ~0xC00000; return parameters; }
        }
        protected void ApplyFrameTheme()
        {
            BackColor = UiTheme.Border; ContentHost.BackColor = UiTheme.Window; caption.BackColor = UiTheme.Panel; captionText.ForeColor = UiTheme.Ink;
            foreach (Button button in new[] { minimize, maximize, close }) { button.BackColor = UiTheme.Panel; button.ForeColor = UiTheme.Ink; button.FlatAppearance.MouseOverBackColor = UiTheme.Disabled; }
            close.FlatAppearance.MouseOverBackColor = Color.FromArgb(207, 65, 65);
            ThemeToggle.AccessibleName = I18n.Text("Koyu Tema"); LanguagePicker.AccessibleName = I18n.Text("Dil"); caption.Invalidate();
        }
        // Returns the Windows hit-test code (HTLEFT..HTBOTTOMRIGHT) for a screen point, or 0 inside the window.
        private int EdgeAt(Point screen)
        {
            if (WindowState == FormWindowState.Maximized) return 0;
            Point p = PointToClient(screen);
            if (p.X >= ClientSize.Width - grip.Width - 1 && p.Y >= ClientSize.Height - grip.Height - 1) return 17;
            bool left = p.X < EdgeWidth, right = p.X >= ClientSize.Width - EdgeWidth, top = p.Y < EdgeWidth, bottom = p.Y >= ClientSize.Height - EdgeWidth;
            return top ? left ? 13 : right ? 14 : 12 : bottom ? left ? 16 : 15 : left ? 10 : right ? 11 : 0;
        }
        private static Point MessagePoint(Message message) { long packed = message.LParam.ToInt64(); return new Point((short)(packed & 0xffff), (short)((packed >> 16) & 0xffff)); }
        internal static bool PassEdge(Control child, ref Message message)
        {
            if (message.Msg != 0x84) return false;
            WindowFrame frame = child.FindForm() as WindowFrame;
            if (frame == null || frame.EdgeAt(MessagePoint(message)) == 0) return false;
            message.Result = new IntPtr(-1); return true;
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x83) { message.Result = System.IntPtr.Zero; return; }
            if (message.Msg == 0x85) { message.Result = IntPtr.Zero; return; }
            if (message.Msg == 0x86) { message.Result = new IntPtr(1); return; }
            if (message.Msg == 0x84)
            {
                int edge = EdgeAt(MessagePoint(message));
                if (edge != 0) { message.Result = new IntPtr(edge); return; }
            }
            base.WndProc(ref message);
        }
    }
}


