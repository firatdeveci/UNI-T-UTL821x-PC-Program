using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]
namespace UniLoad
{
    public sealed class MainForm : WindowFrame
    {
        private static readonly Color Ink = Color.FromArgb(30, 45, 65);
        private static readonly Color Muted = Color.FromArgb(105, 121, 142);
        private static readonly Color Accent = Color.FromArgb(0, 111, 211);
        public const string ProgramTitle = "UNI-T UTL821x Pc Program V1.1";
        public const string AuthorUrl = "https://www.firatdeveci.com";
        private readonly UserPreferences preferences;
        private bool localizing, refreshingPorts;
        private readonly Dictionary<ComboBox, PlotQuantity[]> axisChoices = new Dictionary<ComboBox, PlotQuantity[]>();
        private readonly SerialConnection connection;
        private readonly Func<string[]> portProvider;
        private readonly ComboBox ports = new ThemeComboBox();
        private readonly ChannelSwitch channels = new ChannelSwitch();
        private readonly ComboBox xAxis = new ThemeComboBox();
        private readonly ComboBox y1Axis = new ThemeComboBox();
        private readonly ComboBox y2Axis = new ThemeComboBox();
        private readonly Button scan = new ActionButton { Glyph = ActionGlyph.Search };
        private readonly Button cancel = new ActionButton { Glyph = ActionGlyph.Cancel };
        private readonly Button connect = new ActionButton();
        private readonly Button disconnect = new ActionButton { Glyph = ActionGlyph.Disconnect };
        private readonly Button logToggle = new UiButton();
        private readonly Button dataSave = new UiButton();
        private readonly MeasurementRecording recording = new MeasurementRecording();
        private readonly Dictionary<int, Guid> recordingRuns = new Dictionary<int, Guid>();
        private readonly Dictionary<int, ChannelTestPanel> channelTests = new Dictionary<int, ChannelTestPanel>();
        private readonly Label[] readings2 = new Label[6];
        private TableLayoutPanel dashboard, measurementsHost;
        private Control secondMeasurements;
        private Panel sidebarContent;
        private int visibleChannelCount = 1, fullHeight;
        private bool gaugesShown = true;
        private readonly Button logClear = new UiButton();
        private readonly Button logClose = new UiButton();
        private readonly Label status = new Label();
        private readonly Label channelStatus = new Label();
        private readonly TrafficLog log = new TrafficLog();
        private readonly ChartPanel chart = new ChartPanel();
        private readonly Timer monitor = new Timer();
        private readonly ToolTip hints = new ToolTip();
        private readonly TableLayoutPanel body = new TableLayoutPanel();
        private Panel logPanel;
        private readonly Label[] readings = new Label[6];
        private readonly Dictionary<int, List<MeasurementSample>> history = new Dictionary<int, List<MeasurementSample>>();
        private readonly Stopwatch sessionClock = new Stopwatch();
        private readonly AnalogGauge voltageGauge = new AnalogGauge("GERİLİM", "V", 20, 150);
        private readonly AnalogGauge currentGauge = new AnalogGauge("AKIM", "A", 5, 40);
        private readonly AnalogGauge voltageGauge2 = new AnalogGauge("GERİLİM", "V", 20, 150);
        private readonly AnalogGauge currentGauge2 = new AnalogGauge("AKIM", "A", 5, 40);
        
        private bool scanning;
        private readonly RadioButton eventsView = new ThemeRadioButton(), rawView = new ThemeRadioButton();
        private readonly CheckBox logFollow = new CheckBox();
        private readonly CheckBox logPauseOnError = new CheckBox();
        private readonly Button logResume = new Button();
        private readonly PictureBox brandLogo = new PictureBox();
        private readonly RadioButton loadChoice = new ThemeRadioButton();
        private readonly RadioButton listChoice=new ThemeRadioButton();
        private readonly RadioButton batteryChoice = new ThemeRadioButton();
        private TableLayoutPanel testLayout, gaugesHost;
        private Panel secondGaugePanel;
        
        private readonly Dictionary<int, MeasurementSample> liveMeasurements = new Dictionary<int, MeasurementSample>();
        private readonly Dictionary<int, bool> testTrace = new Dictionary<int, bool>();
        private readonly LoadTestController testController;
        private readonly Dictionary<int, double> timeOffsets = new Dictionary<int, double>();
        private bool busy, shuttingDown, allowClose, checking;
        private int heartbeatFailures;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private CancellationTokenSource operation;
        private string[] lastPorts = new string[0];

        public MainForm() : this(new SerialConnection(), SerialPort.GetPortNames, UserPreferences.LoadDefault()) { }
        public MainForm(SerialConnection service, Func<string[]> portEnumerator) : this(service, portEnumerator, new UserPreferences()) { }
        public MainForm(SerialConnection service, Func<string[]> portEnumerator, UserPreferences settings)
        {
            preferences = settings; UiTheme.Dark = preferences.Dark; I18n.SetLanguage(preferences.English);
            ThemeToggle.Checked = preferences.Dark; LanguagePicker.SelectedIndex = preferences.English ? 1 : 0;
            connection = service; portProvider = portEnumerator; testController = new LoadTestController(connection); testController.Updated += OnTestUpdate;
            history[1] = new List<MeasurementSample>(); history[2] = new List<MeasurementSample>();
            for (int channel = 1; channel <= 2; channel++)
            {
                testTrace[channel] = false;
                timeOffsets[channel] = 0;
            }
            Text = ProgramTitle + " - Disconnected";
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("UniLoad.Assets.app.ico"))
            using (Icon original = new Icon(stream)) Icon = (Icon)original.Clone();
            AutoScaleMode = AutoScaleMode.Dpi; Font = new Font("Segoe UI", 10);
            BackColor = Color.FromArgb(241, 245, 250); ForeColor = Ink;
            ClientSize = new Size(1340, 880); MinimumSize = new Size(1100, 800);
            StartPosition = FormStartPosition.CenterScreen;
            TableLayoutPanel root = new EdgeTable { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4), ColumnCount = 1, RowCount = 3 };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            ContentHost.Controls.Add(root);
            root.Controls.Add(BuildConnection(), 0, 0);
            body.Dock = DockStyle.Fill; body.Margin = new Padding(0, 8, 0, 0);
            body.ColumnCount = 2; body.RowCount = 1;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));
            dashboard = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            dashboard.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            dashboard.Controls.Add(BuildWorkspace(), 0, 0); dashboard.Controls.Add(BuildMeasurements(), 0, 1);
            body.Controls.Add(dashboard, 0, 0);
            logPanel = BuildLog(); body.Controls.Add(logPanel, 1, 0);
            root.Controls.Add(body, 0, 1); root.Controls.Add(BuildFooter(), 0, 2);
            status.TextChanged += (s, e) =>
            {
                if (!connection.IsOpen)
                {
                    string warning = I18n.Text("Baud hızı 115200 olmalı.");
                    status.ForeColor = Color.FromArgb(207, 65, 65);
                    if (!status.Text.Contains(warning)) status.Text += " | " + warning;
                }
                else status.ForeColor = UiTheme.Muted;
            };
            ShowChannelLayout(1);
            SetLogVisible(false);
            dataSave.EnabledChanged += (s, e) => StyleDataSave();
            connect.Click += async (s, e) => await OpenPortAsync(false);
            disconnect.Click += async (s, e) => await ClosePortAsync(false);
            scan.Click += async (s, e) => await OpenPortAsync(true);
            cancel.Click += (s, e) => { if (operation != null) { operation.Cancel(); cancel.Enabled = false; status.Text = I18n.Text("Bağlanmadı | İşlem iptal ediliyor…"); } };
            ports.SelectedIndexChanged += (s, e) => { if (!refreshingPorts && ports.SelectedItem != null && (string)ports.SelectedItem != "---") { preferences.Port = (string)ports.SelectedItem; StorePreferences(); } UpdateButtons(); };
            ThemeToggle.CheckedChanged += (s, e) => { preferences.Dark = ThemeToggle.Checked; ApplyAppearance(); StorePreferences(); };
            LanguagePicker.SelectedIndexChanged += (s, e) => { preferences.English = LanguagePicker.SelectedIndex == 1; ApplyLanguage(); StorePreferences(); };
            channels.CheckedChanged += (s, e) => { SetDefaultAxes(); UpdateGraph(); };
            connection.Traffic += OnTraffic;
            monitor.Interval = 100; monitor.Tick += async (s, e) => await MonitorAsync();
            FormClosing += OnFormClosing;
            FormClosed += (s, e) => { connection.Traffic -= OnTraffic; testController.Updated -= OnTestUpdate; monitor.Dispose(); hints.Dispose(); lifetime.Dispose(); recording.Dispose(); };
            RefreshPorts();
            if (connection.IsOpen) SetConnected(); else SetDisconnected();
            ApplyLanguage(); ApplyAppearance(); UpdateButtons();
            AddLog("Hazır. Bağlan veya Otomatik Bağlan düğmesini kullanın.");
            // Port discovery only: opening the window never opens or probes a serial device.
            monitor.Start();
        }

        // Compact start: the smallest size that fits both channels. Set here because creating the
        // borderless window handle changes a size assigned in the constructor.
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e); Size = new Size(1100, 728); CenterToScreen();
        }
        private Control BuildConnection()
        {
            Panel card = Card();
            TableLayoutPanel bar = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10, 3, 10, 3), ColumnCount = 2, RowCount = 1 };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
            FlowLayoutPanel row = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0, 6, 0, 0), WrapContents = false };
            ports.DropDownStyle = ComboBoxStyle.DropDownList; ports.Width = 162; ports.DropDownWidth = 185;
            ports.AccessibleName = "Cihaz veya COM port seçimi"; ports.Margin = new Padding(0, 4, 12, 0); row.Controls.Add(ports);
            StyleButton(connect, "Bağlan", 100, true); row.Controls.Add(connect);
            StyleButton(disconnect, "Bağlantı Kes", 136, false); row.Controls.Add(disconnect);
            StyleButton(scan, "Otomatik Bağlan", 154, false); row.Controls.Add(scan);
            StyleButton(cancel, "İptal", 82, false); row.Controls.Add(cancel);
            foreach (Button button in new[] { connect, disconnect, scan, cancel }) button.Margin = new Padding(0, 0, 6, 0);
            Panel branding = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            brandLogo.Image = AssetImage("logo.png"); brandLogo.Size = new Size(48, 48); brandLogo.Location = new Point(120, 0);
            brandLogo.Anchor = AnchorStyles.Top | AnchorStyles.Left; brandLogo.SizeMode = PictureBoxSizeMode.Zoom; brandLogo.Cursor = Cursors.Hand;
            brandLogo.AccessibleName = "Fırat Deveci"; brandLogo.AccessibleDescription = AuthorUrl;
            brandLogo.Click += (s, e) => OpenAuthorSite(); hints.SetToolTip(brandLogo, "Fırat Deveci"); branding.Controls.Add(brandLogo);
            StyleButton(dataSave, "Data Kaydet", 108, false); dataSave.Size = new Size(108, 32); dataSave.Location = new Point(2, 8);
            dataSave.Enabled = false; dataSave.Click += (s, e) => SaveData(); branding.Controls.Add(dataSave);
            bar.Controls.Add(row, 0, 0); bar.Controls.Add(branding, 1, 0); card.Controls.Add(bar);
            return card;
        }

        private Control BuildWorkspace()
        {
            TableLayoutPanel area = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            area.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); area.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
            Panel graphCard = Card(); graphCard.Margin = new Padding(0, 0, 10, 0);
            FlowLayoutPanel first = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12, 5, 0, 0), WrapContents = false };
            first.Controls.Add(new Label { Text = "GRAFİK", AutoSize = true, ForeColor = Muted, Font = new Font("Segoe UI", 9, FontStyle.Bold), Margin = new Padding(0, 6, 12, 0) });
            channels.Size = new Size(68, 24); channels.AccessibleName = "CH1 / CH2";
            channels.Margin = new Padding(0, 2, 4, 0); channels.SelectedIndex = 0; channels.Enabled = false; first.Controls.Add(channels);
            CheckBox grid = new CheckBox { Text = "Izgara", Checked = true, AutoSize = true, Margin = new Padding(0, 5, 12, 0), Font = new Font("Segoe UI", 9) };
            grid.CheckedChanged += (s, e) => { chart.ShowGrid = grid.Checked; chart.Invalidate(); }; first.Controls.Add(grid);
            CheckBox symbols = new CheckBox { Text = "Noktalar", Checked = true, AutoSize = true, Margin = new Padding(0, 5, 0, 0), Font = new Font("Segoe UI", 9) };
            symbols.CheckedChanged += (s, e) => { chart.ShowSymbols = symbols.Checked; chart.Invalidate(); }; first.Controls.Add(symbols);
            first.Controls.Add(new Label { Text = "Çizgi", AutoSize = true, Margin = new Padding(12, 5, 5, 0), Font = new Font("Segoe UI", 9) });
            LineWidthPicker thickness = new LineWidthPicker { Width = 50, Font = new Font("Segoe UI", 9), Margin = new Padding(0, 3, 0, 0) };
            thickness.SelectedIndexChanged += (s, e) => { chart.LineThickness = thickness.SelectedWidth; chart.Invalidate(); };
            first.Controls.Add(thickness);
            AddAxis(first, "X", xAxis, false, PlotQuantity.Current, q => chart.XQuantity = q);
            AddAxis(first, "Y1", y1Axis, false, PlotQuantity.Voltage, q => chart.Y1Quantity = q);
            AddAxis(first, "Y2", y2Axis, true, PlotQuantity.None, q => chart.Y2Quantity = q);
            hints.SetToolTip(y1Axis, "Sol Y ekseni · mavi eğri"); hints.SetToolTip(y2Axis, "Sağ Y ekseni · turuncu eğri. Yok seçilirse kapanır.");

            chart.AccessibleDescription = "X ekseninin sol/sağ ucunu sürükleyin: alt/üst sınır · Y ekseninin üst ucunu sürükleyin: üst sınır · Tutamaca çift tık: otomatik · Tekerlek: X yakınlaştırma · Ctrl+tekerlek: Y ölçeği · Sağ tık: Sıfırla / Kaydet";
            chart.Dock = DockStyle.Fill; graphCard.Controls.Add(chart); area.Controls.Add(graphCard, 0, 0);
            Panel tests = Card(); tests.AutoScroll = false; tests.Resize += (s, e) => FitGauges();
            sidebarContent = new Panel { Dock = DockStyle.Top, Height = 332, BackColor = Color.White };
            testLayout = new TableLayoutPanel { Dock = DockStyle.Top, Height = 204, ColumnCount = 1, RowCount = 4, Padding = new Padding(8, 5, 8, 3) };
            testLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22)); testLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            testLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, ChannelTestPanel.PanelHeight)); testLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            testLayout.Padding = new Padding(8, 5, 8, 3);
            testLayout.Controls.Add(new Label { Text = "TEST AYARLARI", ForeColor = Muted, Font = new Font("Segoe UI", 9, FontStyle.Bold), Dock = DockStyle.Fill }, 0, 0);
            Panel kind = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), AccessibleName = "Test türü" };
            loadChoice.Text = "Klasik"; loadChoice.Checked = true; loadChoice.AutoSize = true; loadChoice.Font = new Font("Segoe UI", 9); loadChoice.Location = new Point(4, 5);
            batteryChoice.Text = "Batarya"; batteryChoice.AutoSize = true; batteryChoice.Font = new Font("Segoe UI", 9); batteryChoice.Location = new Point(84, 5);
            listChoice.Text="Liste";listChoice.AutoSize=true;listChoice.Location=new Point(178,5);
            listChoice.Font=batteryChoice.Font;kind.Controls.Add(listChoice);
            listChoice.CheckedChanged+=(s,e)=>{if(listChoice.Checked)ChangeTestType();};
            kind.Controls.Add(loadChoice); kind.Controls.Add(batteryChoice); testLayout.Controls.Add(kind, 0, 1);
            for (int number = 1; number <= 2; number++)
            {
                int channel = number; ChannelTestPanel editor = new ChannelTestPanel(channel); channelTests[channel] = editor;
                testLayout.Controls.Add(editor, 0, channel + 1); editor.Visible = channel == 1;
                editor.StartRequested += async (s, e) => await ChangeTestAsync(channel, true);
                editor.StopRequested += async (s, e) => await ChangeTestAsync(channel, false);
                editor.SettingsChanged += (s, e) => { if (SuppressPlot(channel)) history[channel].Clear(); UpdateChartAndReadings(); UpdateTestPanel(); };
            }
            loadChoice.CheckedChanged += (s, e) => { if (loadChoice.Checked) ChangeTestType(); };
            batteryChoice.CheckedChanged += (s, e) => { if (batteryChoice.Checked) ChangeTestType(); };
            sidebarContent.Controls.Add(BuildAnalogStrip()); sidebarContent.Controls.Add(testLayout); tests.Controls.Add(sidebarContent); area.Controls.Add(tests, 1, 0);
            TableLayoutPanel workspace = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0) };
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 38)); workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            first.BackColor = Color.White; first.Padding = new Padding(10, 3, 0, 0); first.Margin = new Padding(0, 0, 0, 4);
            workspace.Controls.Add(first, 0, 0); workspace.Controls.Add(area, 0, 1); return workspace;
        }
        private Control BuildAnalogStrip()
        {
            gaugesHost = new TableLayoutPanel { Dock = DockStyle.Top, Height = 128, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), BackColor = Color.White, Padding = new Padding(4) };
            gaugesHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 120)); gaugesHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            gaugesHost.Controls.Add(GaugePair(voltageGauge, currentGauge, 1), 0, 0);
            secondGaugePanel = GaugePair(voltageGauge2, currentGauge2, 2); gaugesHost.Controls.Add(secondGaugePanel, 0, 1); secondGaugePanel.Visible = false;
            ShowChannelGauges(1); return gaugesHost;
        }
        private Panel GaugePair(AnalogGauge voltage, AnalogGauge current, int channel)
        {
            Panel panel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            TableLayoutPanel row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            voltage.Dock = current.Dock = DockStyle.Fill; voltage.Margin = current.Margin = new Padding(0);
            row.Controls.Add(voltage, 0, 0); row.Controls.Add(current, 1, 0); panel.Controls.Add(row);
            panel.Controls.Add(new Label { Text = "Kanal " + channel, AccessibleName = "Analog Göstergeler · Kanal " + channel, Dock = DockStyle.Top, Height = 18, Padding = new Padding(6, 0, 0, 0), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Accent });
            return panel;
        }
        private void ShowChannelGauges(int count)
        {
            bool dual = count == 2;
            gaugesHost.Height = dual ? 248 : 128;
            gaugesHost.RowStyles[1].Height = dual ? 120 : 0;
            secondGaugePanel.Visible = dual;
            voltageGauge.Title = voltageGauge2.Title = "GERİLİM";
            currentGauge.Title = currentGauge2.Title = "AKIM";
        }
        private void AddAxis(FlowLayoutPanel parent, string title, ComboBox combo, bool optional, PlotQuantity selected, Action<PlotQuantity> change)
        {
            parent.Controls.Add(new Label { Text = title, Width = title == "X" ? 18 : 24, Height = 26, TextAlign = ContentAlignment.MiddleLeft, ForeColor = title == "Y2" ? ChartPanel.Y2Color : title == "Y1" ? ChartPanel.Y1Color : Muted, Margin = new Padding(0, 0, 3, 0), Font = new Font("Segoe UI", 9, FontStyle.Bold) });
            combo.DropDownStyle = ComboBoxStyle.DropDownList; combo.Width = 92; combo.Margin = new Padding(0, 2, 6, 0); combo.Font = new Font("Segoe UI", 9);
            PlotQuantity[] quantities = optional ? new[] { PlotQuantity.None, PlotQuantity.Time, PlotQuantity.Voltage, PlotQuantity.Current, PlotQuantity.Power, PlotQuantity.Resistance } : new[] { PlotQuantity.Time, PlotQuantity.Voltage, PlotQuantity.Current, PlotQuantity.Power, PlotQuantity.Resistance };
            combo.Items.AddRange(quantities.Select(q => MeasurementSample.Label(q)).ToArray());
            combo.SelectedIndex = Array.IndexOf(quantities, selected); combo.AccessibleName = title + " ekseni";
            axisChoices[combo] = quantities; combo.DropDownWidth = 185;
            combo.SelectedIndexChanged += (s, e) =>
            {
                if (localizing || combo.SelectedIndex < 0) return;
                PlotQuantity quantity = quantities[combo.SelectedIndex];
                change(quantity); chart.Invalidate();
            }; parent.Controls.Add(combo);
        }
        private int SelectedChannel { get { return Math.Max(0, channels.SelectedIndex) + 1; } }
        private void ChangeTestType()
        {
            foreach (KeyValuePair<int, ChannelTestPanel> entry in channelTests)
            {
                if (!testController.IsRunning(entry.Key) && (entry.Value.BatterySelected != batteryChoice.Checked || entry.Value.ListSelected!=listChoice.Checked)) history[entry.Key].Clear();
                entry.Value.SetBatterySelected(batteryChoice.Checked,listChoice.Checked);
            }
            SetDefaultAxes(); UpdateChartAndReadings(); UpdateTestPanel();
        }
        private void SetDefaultAxes()
        {
            TestPlan plan = channelTests[SelectedChannel].CurrentPlan;
            xAxis.SelectedItem = MeasurementSample.Label(plan.IsBattery || plan.Kind==TestKind.List ? PlotQuantity.Time : PlotQuantity.Current);
            y1Axis.SelectedItem = MeasurementSample.Label(PlotQuantity.Voltage);
        }
        private void UpdateTestPanel()
        {
            if (channelTests.Count == 0) return;
            foreach (KeyValuePair<int, ChannelTestPanel> editor in channelTests)
                {editor.Value.Dual=visibleChannelCount==2;editor.Value.RefreshState(testController.State(editor.Key), connection.IsOpen && editor.Key <= visibleChannelCount, busy || shuttingDown, connection.IsDemo);}
            bool anyEditable = Enumerable.Range(1, visibleChannelCount).Any(channel => !testController.IsRunning(channel));
            listChoice.Enabled=loadChoice.Enabled = batteryChoice.Enabled = anyEditable && !busy && !shuttingDown;
            channelStatus.Text = "";
            channelStatus.Visible = false;
            TableLayoutPanel footer = status.Parent as TableLayoutPanel;
            if (footer != null) { footer.ColumnStyles[0].Width = 100; footer.ColumnStyles[1].Width = 0; }
            hints.SetToolTip(channelStatus, "");
        }
        // The test settings always stay; the analog gauges give way when the window is too low for both.
        private void FitGauges()
        {
            if (sidebarContent == null || sidebarContent.Parent == null || gaugesHost == null) return;
            gaugesShown = sidebarContent.Parent.ClientSize.Height >= testLayout.Height + gaugesHost.Height;
            gaugesHost.Visible = gaugesShown;
            sidebarContent.Height = testLayout.Height + (gaugesShown ? gaugesHost.Height : 0);
        }
        private void ShowChannelLayout(int count)
        {
            visibleChannelCount = count; bool dual = count == 2;
            channelTests[2].Visible = dual; testLayout.RowStyles[3].Height = dual ? ChannelTestPanel.PanelHeight : 0;
            testLayout.Height = 56 + ChannelTestPanel.PanelHeight * count; ShowChannelGauges(count);
            secondMeasurements.Visible = dual; measurementsHost.RowStyles[1].Height = dual ? 64 : 0;
            measurementsHost.Height = count * 64; dashboard.RowStyles[1].Height = count * 64;
            int withoutGauges = 8 + 54 + 8 + 26 + count * 64 + 38 + testLayout.Height + CaptionHeight + 8;
            fullHeight = Math.Max(800, withoutGauges + gaugesHost.Height);
            MinimumSize = new Size(1100, Math.Max(600, withoutGauges));
            FitGauges();
        }
        private async Task ChangeTestAsync(int channel, bool start)
        {
            if (busy || shuttingDown || !connection.IsOpen) return;
            ChannelTestPanel editor = channelTests[channel]; busy = true; UpdateButtons();
            try
            {
                if (start)
                {
                    TestPlan plan = editor.CurrentPlan; plan.Validate(visibleChannelCount==2);
                    recording.Reset(visibleChannelCount); recordingRuns.Clear(); dataSave.Enabled = false;
                    for (int number = 1; number <= visibleChannelCount; number++) { LoadTestState active = testController.State(number); if (active != null && active.IsRunning) recordingRuns[number] = active.Id; }
                    history[channel].Clear(); timeOffsets[channel] = sessionClock.Elapsed.TotalSeconds; testTrace[channel] = true;
                    if (SelectedChannel == channel) { SetDefaultAxes(); chart.ResetView(); }
                    testController.Start(channel, plan);
                    if ((plan.Kind == TestKind.CurrentSweep || plan.Kind==TestKind.List) && SelectedChannel != channel)
                    {
                        channels.SelectedIndex = channel - 1;
                        chart.ResetView();
                    }
                    recordingRuns[channel] = testController.State(channel).Id;
                    AddLog("CH" + channel + " testi başlatıldı: " + plan.Kind);
                }
                else
                {
                    await testController.StopAsync(channel);
                    if (!shuttingDown && connection.IsOpen)
                    {
                        MeasurementSample stopped = await connection.ReadMeasurementAsync(channel, sessionClock.Elapsed.TotalSeconds - timeOffsets[channel], lifetime.Token);
                        if (!shuttingDown) { liveMeasurements[channel] = stopped; log.AppendMeasurement(channel, stopped, null); UpdateChartAndReadings(); }
                    }
                }
            }
            catch (Exception ex) { if (!shuttingDown && !IsDisposed) AddLog("Test: " + ex.Message, "ERR"); }
            finally { busy = false; if (!shuttingDown) UpdateButtons(); }
        }
        private void OnTestUpdate(object sender, TestUpdateEventArgs update)
        {
            if (shuttingDown || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(() =>
            {
                if (shuttingDown || IsDisposed) return;
                LoadTestState current = testController.State(update.Channel);
                if (current == null || current.Id != update.State.Id) return;
                if (update.Sample != null)
                {
                    log.AppendMeasurement(update.Channel, update.Sample, update.State.VerifiedA, LoadModes.Unit(update.State.Mode), LoadModes.DecimalPlaces(update.State.Mode));
                    RecordSample(update.Channel, update.Sample, update.State);
                    List<MeasurementSample> trace = history[update.Channel];
                    if (update.State.Kind != TestKind.ConstantCurrent && update.PlotSample &&
                        (update.State.Kind == TestKind.CurrentSweep || update.State.Kind==TestKind.List || trace.Count == 0 || update.Sample.TimeSeconds - trace[trace.Count - 1].TimeSeconds >= 1)) trace.Add(update.Sample);
                    liveMeasurements[update.Channel] = update.Sample;
                    if (history[update.Channel].Count > 3600) history[update.Channel].RemoveAt(0);
                }
                else if (!update.State.IsRunning)
                {
                    Guid recorded; if (recordingRuns.TryGetValue(update.Channel, out recorded) && recorded == update.State.Id) recordingRuns.Remove(update.Channel);
                    AddLog("CH" + update.Channel + " · " + update.State.StopReason + (update.State.Error == null ? "" : " · " + update.State.Error), update.State.Error == null ? "INFO" : "ERR");
                }
                UpdateChartAndReadings(); UpdateTestPanel();
            })); } catch (InvalidOperationException) { }
        }

        private Control BuildMeasurements()
        {
            measurementsHost = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            measurementsHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 64)); measurementsHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            measurementsHost.Controls.Add(BuildMeasurementRow(1, readings), 0, 0);
            secondMeasurements = BuildMeasurementRow(2, readings2); measurementsHost.Controls.Add(secondMeasurements, 0, 1); secondMeasurements.Visible = false;
            return measurementsHost;
        }
        private Control BuildMeasurementRow(int channel, Label[] channelReadings)
        {
            TableLayoutPanel values = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Margin = new Padding(0, 6, 0, 0) };
            string[] titles = { "GERİLİM", "AKIM", "GÜÇ", "DİRENÇ", "KAPASİTE", "TEST SÜRESİ" };
            string[] units = { "V", "A", "W", "Ω", "Ah", "s" };
            Color[] colors = { Accent, Color.FromArgb(0, 139, 116), Color.FromArgb(206, 93, 45), Color.FromArgb(119, 84, 184), Ink, Ink };
            for (int i = 0; i < 6; i++)
            {
                values.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6));
                Panel tile = Card(); tile.Margin = new Padding(0, 0, i == 5 ? 0 : 7, 0);
                Label title = LabelAt(titles[i] + " - CH" + channel, 8, 4, 145, 17, 7.5f, true, Muted); title.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
                title.Width = tile.Width - 16; title.AutoEllipsis = true; tile.Controls.Add(title);
                channelReadings[i] = LabelAt("— " + units[i], 8, 22, 150, 31, 18, true, colors[i]);
                channelReadings[i].Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
                channelReadings[i].Width = tile.Width - 16; channelReadings[i].AutoEllipsis = true;
                Label reading = channelReadings[i]; reading.Tag = I18n.Dynamic; reading.AccessibleName = titles[i] + " - CH" + channel;
                reading.Resize += (s, e) => FitReadingFont(reading); reading.TextChanged += (s, e) => FitReadingFont(reading);
                tile.Controls.Add(reading); values.Controls.Add(tile, i, 0);
            }
            return values;
        }

        private Panel BuildLog()
        {
            Panel panel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(10, 0, 0, 0), BackColor = UiTheme.Panel, Padding = new Padding(10) };
            TableLayoutPanel content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 35)); content.RowStyles.Add(new RowStyle(SizeType.Absolute, 28)); content.RowStyles.Add(new RowStyle(SizeType.Absolute, 28)); content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Panel top = new Panel { Dock = DockStyle.Fill };
            top.Controls.Add(LabelAt("Haberleşme Günlüğü", 0, 5, 165, 22, 9, true, Color.FromArgb(224, 233, 244)));
            StyleButton(logClear, "Temizle", 59, false); logClear.Size = new Size(59, 25); logClear.Font = new Font("Segoe UI", 8);
            logClear.BackColor = Color.FromArgb(39, 56, 77); logClear.ForeColor = Color.White; logClear.FlatAppearance.BorderSize = 0;
            logClear.Location = new Point(top.Width - 90, 1); logClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            logClear.Click += (s, e) => log.Clear(); top.Controls.Add(logClear);
            StyleButton(logClose, "×", 25, false); logClose.Size = new Size(25, 25); logClose.Font = new Font("Segoe UI", 12);
            logClose.BackColor = logClear.BackColor; logClose.ForeColor = Color.White; logClose.FlatAppearance.BorderSize = 0;
            logClose.Location = new Point(top.Width - 25, 1); logClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            logClose.Click += (s, e) => SetLogVisible(false); top.Controls.Add(logClose);
            log.Dock = DockStyle.Fill;
            log.BackColor = Color.FromArgb(12, 21, 34); log.ForeColor = Color.FromArgb(192, 209, 229);
            log.Font = new Font("Consolas", 9);
            FlowLayoutPanel filters = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), WrapContents = false };
            eventsView.Text = "Olaylar"; eventsView.Checked = true; rawView.Text = "Ham Veri";
            foreach (RadioButton radio in new[] { eventsView, rawView }) { radio.AutoSize = true; radio.ForeColor = Color.White; radio.Font = new Font("Segoe UI", 8.5f); filters.Controls.Add(radio); }
            rawView.CheckedChanged += (s, e) => { log.ShowRaw = rawView.Checked; };
            logFollow.Text = "Takip"; logFollow.Checked = true; logFollow.AutoSize = true; logFollow.ForeColor = Color.White; logFollow.Font = new Font("Segoe UI", 8.5f);
            logFollow.CheckedChanged += (s, e) => { log.AutoFollow = logFollow.Checked; }; filters.Controls.Add(logFollow);
            FlowLayoutPanel pauseControls = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), WrapContents = false };
            logPauseOnError.Text = "Hata Anında Dur"; logPauseOnError.AutoSize = true; logPauseOnError.Font = new Font("Segoe UI", 8.5f); logPauseOnError.ForeColor = Color.White;
            logPauseOnError.CheckedChanged += (s, e) => { log.PauseOnError = logPauseOnError.Checked; }; pauseControls.Controls.Add(logPauseOnError);
            StyleButton(logResume, "Devam Et", 84, false); logResume.Size = new Size(84, 23); logResume.Font = new Font("Segoe UI", 8.5f); logResume.Enabled = false;
            logResume.Click += (s, e) => log.Resume(); log.PausedChanged += (s, e) => { logResume.Enabled = log.IsPaused; }; pauseControls.Controls.Add(logResume);
            content.Controls.Add(top, 0, 0); content.Controls.Add(filters, 0, 1); content.Controls.Add(pauseControls, 0, 2); content.Controls.Add(log, 0, 3); panel.Controls.Add(content); return panel;
        }

        private Control BuildFooter()
        {
            Panel footer = new EdgePanel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0, 0, ResizeGrip.Side - 10, 0) };
            TableLayoutPanel lines = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            lines.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60)); lines.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            status.Dock = channelStatus.Dock = DockStyle.Fill; status.TextAlign = channelStatus.TextAlign = ContentAlignment.MiddleLeft;
            status.Font = channelStatus.Font = new Font("Segoe UI", 8.5f); status.ForeColor = channelStatus.ForeColor = Muted;
            status.AutoEllipsis = channelStatus.AutoEllipsis = true; status.Tag = channelStatus.Tag = I18n.Dynamic;
            status.MouseHover += (s, e) => hints.SetToolTip(status, status.Text);
            lines.Controls.Add(status, 0, 0); lines.Controls.Add(channelStatus, 1, 0); footer.Controls.Add(lines);
            StyleButton(logToggle, "☰", 32, false); logToggle.Dock = DockStyle.Right; logToggle.Width = 32; logToggle.Height = 25;
            hints.SetToolTip(logToggle, "Haberleşme Günlüğü"); logToggle.Click += (s, e) => SetLogVisible(!logPanel.Visible); footer.Controls.Add(logToggle); return footer;
        }
        private void StorePreferences()
        {
            try { preferences.Save(); } catch (IOException ex) { AddLog(ex.Message, "ERR"); } catch (UnauthorizedAccessException ex) { AddLog(ex.Message, "ERR"); }
        }
        private void RefreshConnectionText()
        {
            DeviceIdentity device = connection.Identity;
            status.Text = device == null ? I18n.Text("Bağlanmadı") : I18n.Text((connection.IsDemo ? "DEMO · " : "") + "Bağlandı | Model: " + device.Model + " | Seri: " + device.SerialNumber + " | " + device.Revision + " | " + connection.PortName + " / " + connection.BaudRate);
        }
        private void ApplyLanguage()
        {
            I18n.SetLanguage(preferences.English); localizing = true;
            try
            {
                I18n.Apply(this);
                foreach (KeyValuePair<ComboBox, PlotQuantity[]> pair in axisChoices)
                {
                    int selected = pair.Key.SelectedIndex; pair.Key.Items.Clear(); pair.Key.Items.AddRange(pair.Value.Select(q => MeasurementSample.Label(q)).ToArray()); pair.Key.SelectedIndex = Math.Max(0, selected);
                }
                chart.ApplyLanguage(); RefreshConnectionText(); UpdateTestPanel(); UpdateChartAndReadings();
                hints.SetToolTip(y1Axis, I18n.Text("Sol Y ekseni · mavi eğri")); hints.SetToolTip(y2Axis, I18n.Text("Sağ Y ekseni · turuncu eğri. Yok seçilirse kapanır."));
            }
            finally { localizing = false; }
            ApplyFrameTheme(); Invalidate(true);
        }
        private void ApplyAppearance()
        {
            UiTheme.Dark = preferences.Dark; UiTheme.Apply(this); ApplyFrameTheme(); UpdateButtons(); chart.ApplyLanguage(); chart.Invalidate();
        }
        private void OpenAuthorSite()
        {
            try { Process.Start(new ProcessStartInfo(AuthorUrl) { UseShellExecute = true }); }
            catch (Exception ex) { AddLog("Web sitesi açılamadı: " + ex.Message, "ERR"); }
        }
        private void SetLogVisible(bool visible)
        {
            body.ColumnStyles[1].Width = visible ? 296 : 0;
            logPanel.Visible = visible; logToggle.Text = visible ? "×" : "☰";
        }
        private string[] EnumeratePorts()
        {
            return portProvider().Distinct().OrderBy(n => { int number; return n.Length > 3 && Int32.TryParse(n.Substring(3), out number) ? number : Int32.MaxValue; }).ToArray();
        }
        private void RefreshPorts()
        {
            string selected = ports.SelectedItem as string;
            try
            {
                string[] names = EnumeratePorts();
                bool changed = !names.SequenceEqual(lastPorts); lastPorts = names;
                string[] choices = (names.Length == 0 ? new[] { "---" } : names).Concat(new[] { DemoPort.SingleName, DemoPort.DualName }).ToArray();
                if (!choices.SequenceEqual(ports.Items.Cast<string>()))
                {
                    refreshingPorts = true;
                    try
                    {
                        ports.Items.Clear(); ports.Items.AddRange(choices);
                        if (choices.Contains(preferences.Port)) ports.SelectedItem = preferences.Port;
                        else if (selected != null && choices.Contains(selected)) ports.SelectedItem = selected;
                        else ports.SelectedIndex = 0;
                    }
                    finally { refreshingPorts = false; }
                }
                if (changed) AddLog(names.Length == 0 ? "Kullanılabilir COM port yok." : "COM listesi: " + String.Join(", ", names));
            }
            catch (Exception ex) { AddLog("Port listeleme hatası: " + ex.Message, "ERR"); }
            UpdateButtons();
        }

        private async Task OpenPortAsync(bool search)
        {
            string name = ports.SelectedItem as string;
            if (busy || shuttingDown || connection.PortName != null || (!search && (String.IsNullOrEmpty(name) || name == "---"))) return;
            int baud = SerialConnection.RequiredBaudRate;
            busy = true; scanning = search; operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            CancellationToken token = operation.Token; UpdateButtons();
            status.Text = I18n.Text("Bağlanmadı | " + (search ? "COM portlar aranıyor…" : name + " cihaz kimliği sorgulanıyor…"));
            AddLog(search ? "Kullanıcı otomatik bağlantı başlattı: " + baud + " baud." : name + " / " + baud + " baud: bağlanılıyor.");
            try
            {
                bool cancelled = false;
                try
                {
                    bool found = true;
                    if (search)
                    {
                        RefreshPorts();
                        Progress<string> progress = new Progress<string>(message =>
                        {
                            if (shuttingDown || !busy || token.IsCancellationRequested) return;
                            status.Text = I18n.Text("Bağlanmadı | " + message); AddLog(message);
                        });
                        found = await connection.AutoConnectAsync(lastPorts, baud, progress, token);
                    }
                    else await connection.ConnectAsync(name, baud, token);
                    token.ThrowIfCancellationRequested();
                    if (shuttingDown) return;
                    if (found) { SetConnected(); AddLog("Connected | " + connection.Identity.Model + " | " + connection.Identity.SerialNumber); }
                    else
                    {
                        SetDisconnected(); status.Text = I18n.Text("Bağlanmadı | " + baud + " baud hızında desteklenen cihaz bulunamadı.");
                        AddLog("Arama tamamlandı: UTL8211+ / UTL8212+ bulunamadı.");
                    }
                }
                catch (OperationCanceledException) { cancelled = true; }
                catch (Exception ex)
                {
                    if (!shuttingDown)
                    {
                        SetDisconnected(); status.Text = I18n.Text("Bağlanmadı | " + ex.Message);
                        AddLog("Bağlantı hatası: " + ex.Message, "ERR");
                    }
                }
                if (cancelled)
                {
                    try { await connection.DisconnectAsync(); } catch (Exception) { }
                    if (!shuttingDown) { SetDisconnected(); status.Text = I18n.Text("Bağlanmadı | Arama iptal edildi."); AddLog("Bağlantı / arama iptal edildi."); }
                }
            }
            finally { busy = false; scanning = false; operation.Dispose(); operation = null; if (!shuttingDown) { RefreshPorts(); UpdateButtons(); } }
        }
        private async Task ClosePortAsync(bool lost)
        {
            if (busy || shuttingDown) return;
            busy = true; UpdateButtons(); string name = connection.PortName;
            try { await StopAndDisconnectAsync(); }
            catch (Exception ex) { AddLog("Port kapatma bilgisi: " + ex.Message, "ERR"); }
            finally
            {
                busy = false;
                if (!shuttingDown)
                {
                    SetDisconnected(); RefreshPorts();
                    status.Text = I18n.Text(lost ? "Bağlanmadı | Cihaz bağlantısı kayboldu. Kabloyu kontrol edin." : "Bağlanmadı | Bağlantı kesildi.");
                    AddLog((name ?? "Port") + (lost ? ": bağlantı kayboldu." : " kapatıldı.")); UpdateButtons();
                }
            }
        }
        private async Task MonitorAsync()
        {
            if (busy || checking || shuttingDown) return;
            checking = true; bool lost = false;
            DeviceIdentity device = connection.Identity;
            try
            {
                string[] names = EnumeratePorts();
                if (!names.SequenceEqual(lastPorts)) RefreshPorts();
                if (device == null) return; // Listing ports never starts a connection.
                if ((!connection.IsDemo && !names.Contains(connection.PortName)) || !connection.IsOpen) lost = true;
                else
                {
                    for (int channel = 1; channel <= device.ChannelCount; channel++)
                    {
                        if (busy || shuttingDown || connection.Identity != device) return;
                        if (testController.IsRunning(channel)) continue;
                        MeasurementSample sample = await connection.ReadMeasurementAsync(channel, sessionClock.Elapsed.TotalSeconds - timeOffsets[channel], lifetime.Token);
                        if (busy || shuttingDown || connection.Identity != device) return;
                        liveMeasurements[channel] = sample; log.AppendMeasurement(channel, sample, null);
                        // Idle samples refresh meters only. A test is the sole source of graph/CSV data.
                    }
                    heartbeatFailures = 0; UpdateChartAndReadings(); UpdateTestPanel();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!shuttingDown && !busy && device != null && connection.Identity == device)
                {
                    heartbeatFailures++; AddLog("Haberleşme denetimi " + heartbeatFailures + "/2: " + ex.Message, "ERR"); lost = heartbeatFailures >= 2;
                }
                else if (device == null) AddLog("Port denetimi: " + ex.Message, "ERR");
            }
            finally { checking = false; }
            if (lost && !shuttingDown && !busy) await ClosePortAsync(true);
        }
        private async void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (allowClose) return;
            e.Cancel = true; if (shuttingDown) return;
            shuttingDown = true; monitor.Stop(); lifetime.Cancel(); UpdateButtons();
            try { await StopAndDisconnectAsync(); }
            catch (Exception ex) { MessageBox.Show(this, I18n.Text(ex.Message), I18n.Text("Bağlantı kapatma bilgisi"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { allowClose = true; Close(); }
        }
        private async Task StopAndDisconnectAsync()
        {
            Exception stoppingError = null;
            try { await testController.StopAllAsync(); } catch (Exception ex) { stoppingError = ex; }
            await connection.DisconnectAsync();
            if (stoppingError != null) throw new IOException("Test durdurulurken hata oluştu: " + stoppingError.Message, stoppingError);
        }
        private void SetConnected()
        {
            DeviceIdentity device = connection.Identity;
            Text = ProgramTitle + " - Connected" + (connection.IsDemo ? " [DEMO]" : "");
            RefreshConnectionText();
            
            if (!ports.Items.Contains(connection.PortName)) ports.Items.Add(connection.PortName); ports.SelectedItem = connection.PortName;
            preferences.Port = connection.PortName; preferences.Baud = connection.BaudRate; StorePreferences();
            history[1].Clear(); history[2].Clear(); liveMeasurements.Clear(); timeOffsets[1] = timeOffsets[2] = 0; testTrace[1] = testTrace[2] = false; testController.ClearCompleted();
            recordingRuns.Clear();
            sessionClock.Restart(); chart.ResetView(); voltageGauge.ResetScale(); currentGauge.ResetScale(); voltageGauge2.ResetScale(); currentGauge2.ResetScale();
            ShowChannelLayout(device.ChannelCount);
            
            channels.SelectedIndex = 0; SetDefaultAxes(); channels.Enabled = device.ChannelCount == 2; heartbeatFailures = 0; UpdateChartAndReadings();
        }
        private void SetDisconnected()
        {
            Text = ProgramTitle + " - Disconnected";
            status.Text = I18n.Text("Bağlanmadı");
            sessionClock.Stop(); heartbeatFailures = 0;
            // Keep acquired traces available for inspection after disconnecting.
            channels.Enabled = visibleChannelCount == 2; UpdateChartAndReadings(); UpdateTestPanel();
        }
        private void UpdateGraph()
        {
            int channel = Math.Max(0, channels.SelectedIndex) + 1;
            LoadTestState graphState = testController.State(channel);
            chart.ExpectedCurrentMaximum = graphState != null && graphState.Kind == TestKind.CurrentSweep ? (double?)graphState.TargetA : null;
            List<MeasurementSample> samples = history[channel]; chart.PlotSuppressed = SuppressPlot(channel); chart.SetSamples(chart.PlotSuppressed ? Enumerable.Empty<MeasurementSample>() : samples);
        }
        private void UpdateChartAndReadings()
        {
            UpdateGraph();
            UpdateMeasurementRow(1, readings); UpdateMeasurementRow(2, readings2);
            MeasurementSample first, second; if (!liveMeasurements.TryGetValue(1, out first)) first = history[1].LastOrDefault(); if (!liveMeasurements.TryGetValue(2, out second)) second = history[2].LastOrDefault();
            UpdateGauges(1, voltageGauge, currentGauge, first); UpdateGauges(2, voltageGauge2, currentGauge2, second);
        }
        private void UpdateMeasurementRow(int channel, Label[] channelReadings)
        {
            if (channelReadings[0] == null) return;
            MeasurementSample last; if (!liveMeasurements.TryGetValue(channel, out last)) last = history[channel].LastOrDefault();
            LoadTestState state = testController.State(channel);
            double capacity = state == null ? Double.NaN : state.CapacityAh;
            double[] values = last == null ? new[] { Double.NaN, Double.NaN, Double.NaN, Double.NaN, capacity, state == null ? 0 : state.ElapsedSeconds } : new[] { last.Voltage, last.Current, last.Power, last.Resistance, capacity, state == null ? 0 : state.ElapsedSeconds };
            string[] units = { "V", "A", "W", "Ω", "Ah", "s" };
            for (int i = 0; i < channelReadings.Length; i++) channelReadings[i].Text = (MeasurementSample.IsFinite(values[i]) ? values[i].ToString(i == 5 ? "0.0" : i == 4 ? "0.000000" : Math.Abs(values[i]) >= 10000 ? "0.##E+0" : "0.000", I18n.Culture) : "—") + " " + units[i];
        }
        private bool SuppressPlot(int channel)
        {
            ChannelTestPanel editor = channelTests[channel];
            return !editor.BatterySelected && editor.CurrentPlan.Kind == TestKind.ConstantCurrent;
        }
        private void UpdateGauges(int channel, AnalogGauge voltage, AnalogGauge current, MeasurementSample sample)
        {
            voltage.SetTenStepScale(sample == null ? 0 : sample.Voltage);
            TestPlan plan = channelTests[channel].CurrentPlan;
            LoadTestState run = testController.State(channel);
            double target = run != null && run.IsRunning ? run.TargetA : plan.ActiveMode == LoadMode.CC ? (double)plan.CurrentA : sample == null ? 0 : sample.Current;
            if (run != null && run.IsRunning && run.Mode != LoadMode.CC) target = sample == null ? 0 : sample.Current;
            current.SetTenStepScale(target);
            voltage.SetMeasurement(sample == null ? Double.NaN : sample.Voltage); current.SetMeasurement(sample == null ? Double.NaN : sample.Current);
        }
        private void RecordSample(int channel, MeasurementSample sample, LoadTestState state)
        {
            Guid run; if (state == null || !recordingRuns.TryGetValue(channel, out run) || run != state.Id) return;
            try { recording.Append(channel, sample, state.CapacityAh, state.ElapsedSeconds); dataSave.Enabled = recording.HasData; }
            catch (IOException ex) { AddLog("Veri Kaydı: " + ex.Message, "ERR"); }
        }
        private SaveFileDialog CreateDataSaveDialog()
        {
            return new SaveFileDialog { Title = I18n.Text("Ölçüm Verilerini Kaydet"), Filter = I18n.Text("Excel Dosyası (*.xlsx)|*.xlsx"), DefaultExt = "xlsx", AddExtension = true, FileName = "UTL821x-Data-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") };
        }
        private void SaveData()
        {
            using (SaveFileDialog dialog = CreateDataSaveDialog())
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { recording.SaveTo(dialog.FileName); AddLog("Veriler Kaydedildi: " + dialog.FileName); }
                    catch (Exception ex) { MessageBox.Show(this, I18n.Text(ex.Message), I18n.Text("Veri Kaydedilemedi"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        private void UpdateButtons()
        {
            bool active = connection.PortName != null; ((ThemeComboBox)LanguagePicker).Waiting = busy && !scanning && !shuttingDown; LanguagePicker.Enabled = !busy && !shuttingDown;
            dataSave.Enabled = recording.HasData && !shuttingDown; StyleDataSave();
            ports.Enabled = !busy && !active && !shuttingDown;
            connect.Enabled = !busy && !active && ports.SelectedItem != null && (string)ports.SelectedItem != "---" && !shuttingDown;
            disconnect.Enabled = !busy && active && !shuttingDown;
            scan.Enabled = !busy && !active && lastPorts.Length > 0 && !DemoPort.IsDemoName(ports.SelectedItem as string) && !shuttingDown;
            cancel.Enabled = busy && scanning && operation != null && !operation.IsCancellationRequested && !shuttingDown;
            SetActionColor(connect, Color.FromArgb(21, 144, 87)); SetActionColor(disconnect, Color.FromArgb(207, 65, 65));
            SetActionColor(scan, Accent); SetActionColor(cancel, Color.FromArgb(190, 130, 29));
            status.ForeColor = connection.IsOpen ? UiTheme.Muted : Color.FromArgb(207, 65, 65);
            UpdateTestPanel();
        }
        private void StyleDataSave() { UiTheme.SetColors(dataSave, dataSave.Enabled ? UiTheme.Panel : UiTheme.Disabled, dataSave.Enabled ? UiTheme.Ink : UiTheme.Muted); }
        private static void SetActionColor(Button button, Color color)
        {
            UiTheme.SetColors(button, button.Enabled ? color : UiTheme.Disabled, button.Enabled ? Color.White : UiTheme.Muted); button.FlatAppearance.BorderSize = 0;
        }
        private void OnTraffic(object sender, TrafficEventArgs e)
        {
            if (shuttingDown || IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(() => { if (!shuttingDown && !IsDisposed) AddLog(e.Message, e.Direction); })); } catch (InvalidOperationException) { }
            }
            else AddLog(e.Message, e.Direction);
        }
        private void AddLog(string message, string direction = "INFO")
        {
            if (direction != "TX" && direction != "RX") message = I18n.Text(message);
            Color color = direction == "TX" ? Color.FromArgb(101, 185, 255) : direction == "RX" ? Color.FromArgb(111, 214, 166) : direction == "ERR" ? Color.FromArgb(255, 169, 116) : Color.FromArgb(181, 197, 218);
            log.AppendEntry("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + direction + "  " + message, color, direction == "TX" || direction == "RX", direction == "ERR");
        }
        private static void FitReadingFont(Label reading)
        {
            if (reading.Width < 20) return;
            float size = 18;
            while (size > 10)
            {
                using (Font font = new Font("Segoe UI", size, FontStyle.Bold))
                    if (TextRenderer.MeasureText(reading.Text, font).Width <= reading.Width) break;
                size--;
            }
            if (reading.Font.Size == size) return;
            Font previous = reading.Font; reading.Font = new Font("Segoe UI", size, FontStyle.Bold); previous.Dispose();
        }
        private static Image AssetImage(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("UniLoad.Assets." + name))
            using (Image original = Image.FromStream(stream)) return new Bitmap(original);
        }
        private static Panel Card() { return new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0) }; }
        private static Label LabelAt(string text, int x, int y, int w, int h, float size, bool bold, Color color)
        {
            return new Label { Text = text, Location = new Point(x, y), Size = new Size(w, h), Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color };
        }
        private static void StyleButton(Button button, string text, int width, bool primary)
        {
            button.Text = text; button.Size = new Size(width, 34); button.Margin = new Padding(0, 0, 8, 0);
            button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(211, 221, 231);
            button.BackColor = primary ? Accent : Color.FromArgb(246, 248, 251); button.ForeColor = primary ? Color.White : Ink;
            button.Font = new Font("Segoe UI", 9, FontStyle.Bold); button.Cursor = Cursors.Hand;
        }
    }
}



