using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace UniLoad
{
    public sealed class ChannelTestPanel : UserControl
    {
        private static readonly Color Muted = Color.FromArgb(105, 121, 142);
        private readonly ComboBox loadMode = new ThemeComboBox();
        private readonly RadioButton constantChoice = new ThemeRadioButton(), sweepChoice = new ThemeRadioButton();
        private readonly RadioButton voltageCutoffChoice = new ThemeRadioButton(), timeCutoffChoice = new ThemeRadioButton();
        private NumericUpDown loadCurrent, loadCutoff, loadStep, batteryCurrent, batteryCutoff, batteryMinutes;
        private NumericUpDown stepMilliseconds;
        private Button loadStart, loadStop, batteryStart, batteryStop;
        private readonly GroupBox loadGroup, batteryGroup;
        private readonly Dictionary<NumericUpDown, Label> units = new Dictionary<NumericUpDown, Label>();
        private readonly Dictionary<NumericUpDown, Label> titles = new Dictionary<NumericUpDown, Label>();
        private readonly decimal[] levels = { 1, 5, 10, 10 };
        private decimal sweepTarget = 1;
        private TestPlan loadPlan, batteryPlan;
        private bool loading, running;
        public const int PanelHeight = 184;
        public int Channel { get; private set; }
        public bool BatterySelected { get; private set; }
        public bool ListSelected;
        private bool dual;
        public bool Dual
        {
            get { return dual; }
            set
            {
                if (dual == value) return;
                dual = value;
                // Lowering a maximum also lowers a larger value already entered in the box.
                decimal max = LoadModes.Maximum(LoadMode.CC, dual), shown = loadCurrent.Value;
                bool previous = loading; loading = true;
                foreach (LoadMode mode in Enum.GetValues(typeof(LoadMode))) levels[(int)mode] = Math.Min(LoadModes.Maximum(mode, dual), levels[(int)mode]);
                sweepTarget = Math.Min(max, sweepTarget);
                loadStep.Maximum = max; batteryCurrent.Maximum = max;
                loading = previous;
                SetLoadLevel(shown); SaveSettings();
            }
        }
        readonly GroupBox listBox=new GroupBox {Dock=DockStyle.Fill};
        readonly Label progress=new Label{AutoSize=true,Location=new Point(12,23),Tag=I18n.Dynamic};
        readonly Button configure=NewButton("Listeyi Düzenle"),begin=NewButton("Başlat"),end=NewButton("Durdur");
        StepList steps=new StepList();
        public TestPlan CurrentPlan { get { if(ListSelected)return new TestPlan{Kind=TestKind.List,Steps=steps.Copy()}; return (BatterySelected ? batteryPlan : loadPlan).Copy(); } }
        public event EventHandler SettingsChanged, StartRequested, StopRequested;

        public ChannelTestPanel(int channel)
        {
            Channel = channel; Height = PanelHeight; Dock = DockStyle.Fill; Margin = new Padding(0); BackColor = Color.White;
            loadPlan = new TestPlan { Kind = TestKind.ConstantCurrent, CurrentA = 1, Level = 1, StepA = 0.1m, CutoffV = 5 };
            batteryPlan = new TestPlan { Kind = TestKind.BatteryVoltage, CurrentA = 1, StepA = 0.1m, CutoffV = channel == 1 ? 9 : 18, DurationSeconds = 60 };
            loading = true;
            Panel editor = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            loadGroup = BuildGroup(false); batteryGroup = BuildGroup(true); editor.Controls.Add(loadGroup); editor.Controls.Add(batteryGroup);
            listBox.Text="Liste Testi · CH"+channel;
            editor.Controls.Add(listBox);
            listBox.Controls.Add(progress);
            foreach(var b in new[]{configure,begin,end}){listBox.Controls.Add(b);b.Dock=DockStyle.None;}
            configure.SetBounds(10,89,222,30);begin.SetBounds(10,126,108,32);end.SetBounds(124,126,108,32);
            configure.Click+=(s,e)=>{using(var dialog=new ListDialog(steps,Channel,Dual)){
                if(dialog.ShowDialog(this)==DialogResult.OK){steps=dialog.Result; Changed();}
            }};
            begin.Click+=(s,e)=>{if(StartRequested!=null)StartRequested(this,e);};
            end.Click+=(s,e)=>{if(StopRequested!=null)StopRequested(this,e);};
            Controls.Add(editor);
            loading = false; SetLoadLevel(1); SaveSettings(); RefreshState(null, false, false, false);
        }
        private GroupBox BuildGroup(bool battery)
        {
            GroupBox group = new GroupBox { Text = (battery ? "Batarya Testi" : "Klasik Testler") + " · CH" + Channel, Dock = DockStyle.Fill, Padding = new Padding(6), Margin = new Padding(0), Font = new Font("Segoe UI", 9) };
            TableLayoutPanel table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 7, Margin = new Padding(0) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52)); table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            for (int i = 0; i < 4; i++) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Panel options = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            RadioButton first = battery ? voltageCutoffChoice : constantChoice, second = battery ? timeCutoffChoice : sweepChoice;
            first.Text = battery ? "Gerilim Kesimi" : "Sabit Yükleme"; second.Text = battery ? "Süre Kesimi" : "Yükleme Testi";
            foreach (RadioButton choice in new[] { first, second }) { choice.AutoSize = true; choice.Font = new Font("Segoe UI", 8.5f); }
            first.Checked = true; first.Location = new Point(0, 1); second.Location = new Point(116, 1);
            options.Controls.Add(first); options.Controls.Add(second); table.Controls.Add(options, 0, 0); table.SetColumnSpan(options, 2);
            NumericUpDown cutoff = AddNumeric(table, 1, "Kesme Gerilimi", "V", 0, 150, 2, battery ? (Channel == 1 ? 9 : 18) : 5);
            NumericUpDown middle = AddNumeric(table, 2, battery ? "Kesme Süresi" : "Akım Adımı", battery ? "dk" : "A", battery ? 0.1m : 0.01m, battery ? 1440 : 40, battery ? 1 : 3, battery ? 1 : 0.1m);
            NumericUpDown level = AddNumeric(table, 3, battery ? "Deşarj Akımı" : "Yük Akımı", "A", 0.001m, 40, 3, 1);
            Button start = NewButton("Başlat"), stop = NewButton("Durdur");
            table.Controls.Add(start, 0, 5); table.Controls.Add(stop, 1, 5); group.Controls.Add(table);
            if (battery) { batteryCutoff = cutoff; batteryMinutes = middle; batteryCurrent = level; batteryStart = start; batteryStop = stop; }
            else
            {
                loadCutoff = cutoff; loadStep = middle; loadCurrent = level; loadStart = start; loadStop = stop;
                stepMilliseconds = AddNumeric(table, 4, "Adım Süresi", "ms", 50, 50000, 0, 50);
                stepMilliseconds.Increment = 1;
                stepMilliseconds.ValueChanged += (s, e) => Changed();
                loadMode.DropDownStyle = ComboBoxStyle.DropDownList; loadMode.Dock = DockStyle.Fill; loadMode.Margin = new Padding(0); loadMode.Font = new Font("Segoe UI", 8.5f);
                loadMode.Items.AddRange(new object[] { LoadMode.CC, LoadMode.CV, LoadMode.CR, LoadMode.CP }); loadMode.SelectedIndex = 0;
                ((ThemeComboBox)loadMode).AlignRight = true;
                Panel modeHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0, 0, 23, 0) };
                modeHost.Controls.Add(loadMode); middle.Parent.Parent.Controls.Add(modeHost); modeHost.BringToFront();
                loadMode.SelectedIndexChanged += (s, e) =>
                {
                    if (loading) return;
                    levels[(int)loadPlan.Mode] = loadCurrent.Value;
                    SetLoadLevel(levels[(int)(LoadMode)loadMode.SelectedItem]); Changed();
                };
            }
            // "min" is wider than the other units; the same width on every row keeps the boxes aligned.
            if (battery) foreach (NumericUpDown numeric in new[] { cutoff, middle, level }) ((TableLayoutPanel)numeric.Parent).ColumnStyles[1].Width = 32;
            foreach (NumericUpDown numeric in new[] { cutoff, middle, level }) numeric.ValueChanged += (s, e) => Changed();
            first.CheckedChanged += (s, e) => { if (first.Checked) KindChanged(battery); };
            second.CheckedChanged += (s, e) => { if (second.Checked) KindChanged(battery); };
            start.Click += (s, e) => { SaveSettings(); EventHandler handler = StartRequested; if (handler != null) handler(this, EventArgs.Empty); };
            stop.Click += (s, e) => { EventHandler handler = StopRequested; if (handler != null) handler(this, EventArgs.Empty); };
            return group;
        }
        private NumericUpDown AddNumeric(TableLayoutPanel table, int row, string title, string unit, decimal min, decimal max, int places, decimal value)
        {
            Label label = new Label { Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5f), Margin = new Padding(0) };
            NumericUpDown numeric = new FlexibleNumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = places, Increment = 0.1m, Value = value, Anchor = AnchorStyles.Left | AnchorStyles.Right, TextAlign = HorizontalAlignment.Right, Font = new Font("Segoe UI", 8.5f), Margin = new Padding(0, 0, 2, 0) };
            Panel host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            TableLayoutPanel entry = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            entry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); entry.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 21));
            Label suffix = new Label { Text = unit, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9, FontStyle.Bold), Margin = new Padding(0) };
            suffix.UseCompatibleTextRendering = true;
            entry.Controls.Add(numeric, 0, 0); entry.Controls.Add(suffix, 1, 0); host.Controls.Add(entry); table.Controls.Add(label, 0, row); table.Controls.Add(host, 1, row);
            titles[numeric] = label; units[numeric] = suffix; return numeric;
        }
        private void SetLoadLevel(decimal value)
        {
            bool previous = loading; loading = true;
            LoadMode mode = sweepChoice.Checked ? LoadMode.CC : (LoadMode)loadMode.SelectedItem;
            loadCurrent.Value = loadCurrent.Minimum; loadCurrent.Maximum = LoadModes.Maximum(mode, dual);
            loadCurrent.DecimalPlaces = LoadModes.DecimalPlaces(mode); loadCurrent.Increment = sweepChoice.Checked || loadCurrent.DecimalPlaces == 2 ? 0.01m : 0.001m; loadCurrent.Minimum = Math.Max(loadCurrent.Increment, LoadModes.Minimum(mode));
            loadCurrent.Value = Math.Min(loadCurrent.Maximum, Math.Max(loadCurrent.Minimum, LoadModes.Quantize(mode, value))); loading = previous;
        }
        private void KindChanged(bool battery)
        {
            if (loading) return;
            if (!battery)
            {
                if (loadPlan.Kind == TestKind.CurrentSweep) sweepTarget = loadCurrent.Value; else levels[(int)loadPlan.Mode] = loadCurrent.Value;
                SetLoadLevel(sweepChoice.Checked ? sweepTarget : levels[(int)(LoadMode)loadMode.SelectedItem]);
            }
            Changed();
        }
        private void SaveSettings()
        {
            if (loading) return;
            LoadMode mode = (LoadMode)loadMode.SelectedItem;
            if (sweepChoice.Checked) sweepTarget = loadCurrent.Value; else levels[(int)mode] = loadCurrent.Value;
            loadPlan = new TestPlan { Kind = sweepChoice.Checked ? TestKind.CurrentSweep : TestKind.ConstantCurrent, Mode = mode, Level = loadCurrent.Value, CurrentA = sweepChoice.Checked || mode == LoadMode.CC ? loadCurrent.Value : 1, StepA = loadStep.Value, StepMilliseconds = (int)stepMilliseconds.Value, CutoffV = (double)loadCutoff.Value };
            batteryPlan = new TestPlan { Kind = timeCutoffChoice.Checked ? TestKind.BatteryTime : TestKind.BatteryVoltage, CurrentA = batteryCurrent.Value, StepA = 0.1m, CutoffV = (double)batteryCutoff.Value, DurationSeconds = (double)batteryMinutes.Value * 60 };
        }
        private void Changed()
        {
            if (loading) return;
            SaveSettings(); RefreshEditor(); EventHandler handler = SettingsChanged; if (handler != null) handler(this, EventArgs.Empty);
        }
        public void SetBatterySelected(bool battery,bool list=false)
        {
            if (running || (BatterySelected == battery && ListSelected==list)) return;
            ListSelected=list; BatterySelected = battery; Changed();
        }
        private void RefreshEditor()
        {
            listBox.Visible=ListSelected; loadGroup.Visible = !BatterySelected&&!ListSelected; batteryGroup.Visible = BatterySelected;
            loadMode.Parent.Visible = !sweepChoice.Checked; loadMode.Visible = !sweepChoice.Checked; loadStep.Parent.Visible = sweepChoice.Checked;
            stepMilliseconds.Parent.Parent.Visible = titles[stepMilliseconds].Visible = sweepChoice.Checked;
            ((TableLayoutPanel)titles[stepMilliseconds].Parent).RowStyles[4].Height = sweepChoice.Checked ? 26 : 0;
            titles[loadStep].Text = I18n.Text(sweepChoice.Checked ? "Akım Adımı" : "Yük Modu");
            LoadMode mode = sweepChoice.Checked ? LoadMode.CC : (LoadMode)loadMode.SelectedItem;
            titles[loadCurrent].Text = I18n.Text(sweepChoice.Checked ? "Hedef Akım" : mode == LoadMode.CV ? "Yük Gerilimi" : mode == LoadMode.CR ? "Yük Direnci" : mode == LoadMode.CP ? "Yük Gücü" : "Yük Akımı");
            units[loadCurrent].Text = LoadModes.Unit(mode);
        }
        public void RefreshState(LoadTestState state, bool connected, bool busy, bool demo)
        {
            running = state != null && state.IsRunning; bool editable = connected && !running && !busy;
            configure.Enabled=!running&&!busy;begin.Enabled=editable;end.Enabled=connected&&running&&!busy;
            ColorButton(begin,Color.FromArgb(21,144,87));ColorButton(end,Color.FromArgb(207,65,65));
            if(ListSelected){
                bool en=I18n.English;
                int index=running?state.ListIndex:0;
                progress.Text=(en?"Step ":"Adım ")+(running?index+"/":"")+steps.Count+"   ·   "+(en?"Repeat ":"Tekrar ")+(running?state.ListCycle+"/":"")+(steps.Continuous?"∞":steps.Repeat.ToString());
                if(index>0){
                    var row=steps.Rows[index-1];
                    progress.Text+="\n"+steps.Mode+"   "+row.Value.ToString("F"+LoadModes.DecimalPlaces(steps.Mode))+" "+LoadModes.Unit(steps.Mode)+"   ·   "+row.Milliseconds+" ms";
                    progress.Text+="\n"+(en?"Cutoff voltage  ":"Kesme Gerilimi  ")+(row.Cutoff==0?(en?"Off":"Kapalı"):row.Cutoff.ToString("0.###")+" V");
                }else progress.Text+="\n"+steps.Mode+"   ·   "+(running?(en?"Preparing":"Hazırlanıyor"):(en?"Single mode":"Tek mod"));
            }
            RefreshEditor(); loadGroup.Enabled = batteryGroup.Enabled = true;
            constantChoice.Enabled = sweepChoice.Enabled = voltageCutoffChoice.Enabled = timeCutoffChoice.Enabled = editable;
            bool shortly = connected && !running && busy;
            ((ThemeComboBox)loadMode).Waiting = shortly; loadMode.Enabled = editable;
            ((FlexibleNumericUpDown)loadCurrent).SetInputEnabled(editable, shortly); ((FlexibleNumericUpDown)loadCutoff).SetInputEnabled(editable, shortly); ((FlexibleNumericUpDown)batteryCurrent).SetInputEnabled(editable, shortly);
            ((FlexibleNumericUpDown)loadStep).SetInputEnabled(editable && sweepChoice.Checked, shortly && sweepChoice.Checked);
            ((FlexibleNumericUpDown)stepMilliseconds).SetInputEnabled(editable && sweepChoice.Checked, shortly && sweepChoice.Checked);
            ((FlexibleNumericUpDown)batteryCutoff).SetInputEnabled(editable && voltageCutoffChoice.Checked, shortly && voltageCutoffChoice.Checked); ((FlexibleNumericUpDown)batteryMinutes).SetInputEnabled(editable && timeCutoffChoice.Checked, shortly && timeCutoffChoice.Checked);
            loadStart.Enabled = batteryStart.Enabled = editable; loadStop.Enabled = batteryStop.Enabled = connected && running && !busy;
            foreach (Button start in new[] { loadStart, batteryStart }) ColorButton(start, Color.FromArgb(21, 144, 87));
            foreach (Button stop in new[] { loadStop, batteryStop }) ColorButton(stop, Color.FromArgb(207, 65, 65));
        }
        private static Button NewButton(string text)
        {
            Button button = new UiButton { Text = text, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(1, 1, 3, 1) };
            button.FlatAppearance.BorderSize = 0; return button;
        }
        private static void ColorButton(Button button, Color color) { UiTheme.SetColors(button, button.Enabled ? color : UiTheme.Disabled, button.Enabled ? Color.White : UiTheme.Muted); }
    }
}


