using System.Drawing;
using System.Windows.Forms;

namespace UniLoad
{
    public static class UiTheme
    {
        public static bool Dark { get; set; }
        public static readonly object Preserve = new object();
        public static Color Window { get { return Dark ? Color.FromArgb(12, 19, 29) : Color.FromArgb(241, 245, 250); } }
        public static Color Panel { get { return Dark ? Color.FromArgb(22, 32, 47) : Color.White; } }
        public static Color Plot { get { return Dark ? Color.FromArgb(16, 25, 38) : Color.FromArgb(252, 253, 255); } }
        public static Color Ink { get { return Dark ? Color.FromArgb(225, 234, 245) : Color.FromArgb(30, 45, 65); } }
        public static Color Muted { get { return Dark ? Color.FromArgb(154, 172, 194) : Color.FromArgb(105, 121, 142); } }
        public static Color Grid { get { return Dark ? Color.FromArgb(48, 64, 84) : Color.FromArgb(218, 226, 235); } }
        public static Color Border { get { return Dark ? Color.FromArgb(70, 91, 116) : Color.FromArgb(185, 200, 218); } }
        public static Color Blue { get { return Dark ? Color.FromArgb(83, 171, 255) : Color.FromArgb(0, 111, 211); } }
        public static Color Orange { get { return Dark ? Color.FromArgb(255, 174, 86) : Color.FromArgb(214, 117, 26); } }
        public static Color Disabled { get { return Dark ? Color.FromArgb(38, 50, 68) : Color.FromArgb(236, 240, 245); } }
        public static Color LockedInk { get { return Dark ? Color.FromArgb(186, 202, 222) : Color.FromArgb(76, 94, 116); } }
        // Shared look of every box a value is typed or picked in: locked, ready, or under the mouse.
        public static Color Field(bool active, bool over) { return !active ? Disabled : over ? (Dark ? Color.FromArgb(27, 62, 100) : Color.FromArgb(221, 238, 255)) : Panel; }
        public static Color FieldBorder(bool active, bool highlight) { return !active ? Grid : highlight ? Blue : Border; }
        // Setting a color repaints the control even when nothing changed, so periodic refreshes go through here.
        public static void SetColors(Control control, Color back, Color fore)
        {
            if (control.BackColor != back) control.BackColor = back;
            if (control.ForeColor != fore) control.ForeColor = fore;
        }
        private static bool Is(Color value, int r, int g, int b) { return value.ToArgb() == Color.FromArgb(r, g, b).ToArgb(); }
        private static Color MapInk(Color value)
        {
            if (Is(value, 0, 111, 211) || Is(value, 83, 171, 255)) return Blue;
            if (Is(value, 214, 117, 26) || Is(value, 255, 174, 86)) return Orange;
            if (Is(value, 105, 121, 142) || Is(value, 154, 172, 194) || Is(value, 103, 118, 138)) return Muted;
            if (Is(value, 0, 139, 116) || Is(value, 98, 215, 184)) return Dark ? Color.FromArgb(98, 215, 184) : Color.FromArgb(0, 139, 116);
            if (Is(value, 206, 93, 45) || Is(value, 255, 161, 104)) return Dark ? Color.FromArgb(255, 161, 104) : Color.FromArgb(206, 93, 45);
            if (Is(value, 119, 84, 184) || Is(value, 185, 154, 255)) return Dark ? Color.FromArgb(185, 154, 255) : Color.FromArgb(119, 84, 184);
            return Ink;
        }
        public static void Apply(Control control)
        {
            if (control is TrafficLog) { control.BackColor = Plot; control.ForeColor = Ink; control.Invalidate(); return; }
            if (control.Tag == Preserve) return;
            FlexibleNumericUpDown field = control as FlexibleNumericUpDown;
            if (field != null) { field.RefreshColors(); field.Invalidate(true); return; }
            Color back = control.BackColor;
            if (control is Form) { control.BackColor = Window; control.ForeColor = Ink; }
            else if (control is NumericUpDown || control is ComboBox || control is TextBoxBase) { control.BackColor = Panel; control.ForeColor = Ink; }
            else if (control is Button)
            {
                Button button = (Button)control;
                bool action = back == Color.FromArgb(21, 144, 87) || back == Color.FromArgb(207, 65, 65) || back == Color.FromArgb(0, 111, 211) || back == Color.FromArgb(190, 130, 29);
                if (!action || !button.Enabled) { button.BackColor = button.Enabled ? Panel : Disabled; button.ForeColor = button.Enabled ? Ink : Muted; }
                button.FlatAppearance.BorderColor = Border;
            }
            else
            {
                if (back == Color.White || Is(back, 22, 32, 47) || Is(back, 246, 248, 251)) control.BackColor = Panel;
                else if (Is(back, 241, 245, 250) || Is(back, 12, 19, 29) || back == SystemColors.Control) control.BackColor = Window;
                control.ForeColor = MapInk(control.ForeColor);
            }
            foreach (Control child in control.Controls) Apply(child);
            control.Invalidate();
        }
    }
}
