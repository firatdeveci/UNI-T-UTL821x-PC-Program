using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace UniLoad
{
    public sealed class FlexibleNumericUpDown : NumericUpDown
    {
        private bool inputEnabled = true, waiting, over, entered;
        public bool InputEnabled { get { return inputEnabled; } }
        public FlexibleNumericUpDown()
        {
            DoubleBuffered = true; MouseEnter += PointerEntered; MouseLeave += PointerLeft;
            foreach (Control child in Controls) { child.MouseEnter += PointerEntered; child.MouseLeave += PointerLeft; }
        }
        private void PointerEntered(object sender, EventArgs e) { over = true; RefreshColors(); }
        // Moving between the text and its arrows also raises leave, so look where the pointer really is.
        private void PointerLeft(object sender, EventArgs e) { over = IsHandleCreated && ClientRectangle.Contains(PointToClient(MousePosition)); RefreshColors(); }
        protected override void OnEnter(EventArgs e) { base.OnEnter(e); entered = true; Invalidate(); }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); entered = false; Invalidate(); }
        public void RefreshColors()
        {
            bool active = inputEnabled || waiting;
            UiTheme.SetColors(this, UiTheme.Field(active, over && inputEnabled), active ? UiTheme.Ink : UiTheme.LockedInk);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen border = new Pen(UiTheme.FieldBorder(inputEnabled || waiting, inputEnabled && (over || entered)))) e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
        // "shortly" keeps the ready look while a command is being sent, so the box does not flash.
        public void SetInputEnabled(bool value, bool shortly = false)
        {
            waiting = shortly && !value;
            inputEnabled = value; if (ReadOnly == value) ReadOnly = !value; InterceptArrowKeys = value;
            RefreshColors();
            foreach (Control child in Controls) { TextBoxBase edit = child as TextBoxBase; if (edit != null) { edit.ReadOnly = !value; edit.Cursor = value ? Cursors.IBeam : Cursors.Default; } else child.Enabled = value; }
        }
        public static bool TryParseDecimal(string text, out decimal value)
        {
            // Neither separator is a thousands separator in a setpoint field.
            return Decimal.TryParse((text ?? "").Trim().Replace(',', '.'),
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value);
        }
        protected override void ValidateEditText()
        {
            decimal parsed; string text = Text; UserEdit = false;
            if (TryParseDecimal(text, out parsed))
            {
                parsed = Decimal.Round(parsed, DecimalPlaces, MidpointRounding.AwayFromZero);
                Value = Math.Min(Maximum, Math.Max(Minimum, parsed));
            }
            UpdateEditText();
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (e.KeyChar == ',' || e.KeyChar == '.')
                e.KeyChar = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0];
            base.OnKeyPress(e);
        }
        protected override void OnLostFocus(EventArgs e) { ValidateEditText(); base.OnLostFocus(e); }
        public override void UpButton() { if (!inputEnabled) return; ValidateEditText(); base.UpButton(); }
        public override void DownButton() { if (!inputEnabled) return; ValidateEditText(); base.DownButton(); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (inputEnabled) base.OnMouseWheel(e); }
        public void RefreshNumberFormat() { ValidateEditText(); }
    }
}
