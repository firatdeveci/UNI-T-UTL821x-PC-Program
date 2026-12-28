using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UniLoad
{
    internal enum ActionGlyph { Connect, Disconnect, Search, Cancel }
    // Native vector glyphs stay crisp at the Windows display scale.
    internal sealed class ActionButton : UiButton
    {
        public ActionGlyph Glyph { get; set; }
        public ActionButton() { Padding = new Padding(23, 0, 0, 0); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            g.TranslateTransform(12 * scale, Height / 2f - 9 * scale);
            g.ScaleTransform(scale, scale);
            Color color = !Enabled ? Color.FromArgb(155, 166, 180) : ForeColor;
            using (Pen pen = new Pen(color, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (Glyph == ActionGlyph.Search)
                {
                    g.DrawEllipse(pen, 0, 0, 12, 12); g.DrawLine(pen, 11, 11, 18, 18);
                    g.DrawLine(pen, 6, 3, 6, 9); g.DrawLine(pen, 3, 6, 9, 6);
                }
                else if (Glyph == ActionGlyph.Cancel)
                {
                    g.DrawEllipse(pen, 0, 0, 17, 17); g.DrawLine(pen, 5, 5, 12, 12); g.DrawLine(pen, 12, 5, 5, 12);
                }
                else
                {
                g.DrawLine(pen, 0, 5, 6, 5); g.DrawLine(pen, 0, 12, 6, 12);
                g.DrawLine(pen, 6, 5, 6, 12);
                g.DrawLine(pen, 13, 5, 19, 5); g.DrawLine(pen, 13, 12, 19, 12);
                g.DrawLine(pen, 13, 5, 13, 12);
                if (Glyph == ActionGlyph.Disconnect) { g.DrawLine(pen, 7, 3, 12, 14); }
                else { g.DrawLine(pen, 6, 8.5f, 13, 8.5f); }
                }
            }
            g.Restore(state);
        }
    }
}
