using System.Drawing;
using System.Windows.Forms;

namespace UniLoad
{
    public sealed class LineWidthPicker : ThemeComboBox
    {
        public float SelectedWidth { get { return SelectedIndex + 1; } }
        public LineWidthPicker()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            Items.AddRange(new object[] { "İnce", "Az Kalın", "Orta", "Kalın" });
            Width = 80; DropDownWidth = 135; SelectedIndex = 1; AccessibleName = "Çizgi Kalınlığı Önizlemesi";
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool field = (e.State & DrawItemState.ComboBoxEdit) != 0, selected = !field && (e.State & DrawItemState.Selected) != 0;
            Color ink = selected ? Color.White : FieldInk;
            using (Brush fill = new SolidBrush(selected ? UiTheme.Blue : field ? FieldColor : UiTheme.Panel)) e.Graphics.FillRectangle(fill, e.Bounds);
            using (Pen pen = new Pen(ink, e.Index + 1))
                e.Graphics.DrawLine(pen, e.Bounds.Left + 7, e.Bounds.Top + e.Bounds.Height / 2, e.Bounds.Left + (field ? e.Bounds.Width - 9 : 42), e.Bounds.Top + e.Bounds.Height / 2);
            if (!field) TextRenderer.DrawText(e.Graphics, I18n.Text(Items[e.Index].ToString()), Font, new Point(e.Bounds.Left + 49, e.Bounds.Top + 2), ink);
        }
    }
}
