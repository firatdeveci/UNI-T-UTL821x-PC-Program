using System;
using System.Globalization;
using System.Windows.Forms;

namespace UniLoad
{
    public sealed class FlexibleNumericUpDown : NumericUpDown
    {
        private bool inputEnabled = true;
        public bool InputEnabled { get { return inputEnabled; } }
        public void SetInputEnabled(bool value)
        {
            inputEnabled = value; ReadOnly = !value; InterceptArrowKeys = value;
            ForeColor = value ? UiTheme.Ink : UiTheme.Muted; BackColor = UiTheme.Panel;
            foreach (Control child in Controls) { TextBoxBase edit = child as TextBoxBase; if (edit != null) edit.ReadOnly = !value; else child.Enabled = value; }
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
