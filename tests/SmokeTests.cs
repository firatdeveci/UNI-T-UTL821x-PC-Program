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
using UniLoad;

internal sealed class FakePort : IPort
{
    public bool IsOpen { get; private set; }
    public bool FailOpen, FailClose, FailQuery, WaitInQuery, Disposed;
    public string MeasurementResponse = "12.000V,0.500A,6.000W,24.000ohm";
    public string Identity = "UNI-TREND,UTL8211+,TEST-SN-001,V2.39";
    public readonly List<string> Commands = new List<string>();
    public ManualResetEventSlim Entered, Release;
    public void Open()
    {
        if (Entered != null) Entered.Set();
        if (Release != null && !Release.Wait(5000)) throw new Exception("Open wait timed out");
        if (FailOpen) throw new UnauthorizedAccessException("Simulated busy port");
        IsOpen = true;
    }
    public void Close() { if (FailClose) throw new IOException("Simulated unplug"); IsOpen = false; }
    public void WriteCommand(string command) { Commands.Add(command); }
    public string Query(string command, CancellationToken token)
    {
        Commands.Add(command);
        if (WaitInQuery)
        {
            if (Entered != null) Entered.Set();
            while (!token.WaitHandle.WaitOne(10)) { }
        }
        token.ThrowIfCancellationRequested();
        if (FailQuery) throw new TimeoutException("Simulated response timeout");
        return command == "*IDN?" ? Identity : command == "MEAS:REAL?" ? MeasurementResponse : "12.345";
    }
    public void Dispose() { Disposed = true; IsOpen = false; }
}

internal static class SmokeTests
{
    private static int assertions;
    private static readonly CancellationToken None = CancellationToken.None;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    private static async Task Reject<T>(Func<Task> action, string message) where T : Exception
    {
        bool rejected = false;
        try { await action(); } catch (T) { rejected = true; }
        Check(rejected, message);
    }
    private static async Task Lifecycle()
    {
        FakePort fake = new FakePort();
        SerialConnection connection = new SerialConnection((n, b) => fake);
        await Reject<ArgumentException>(() => connection.ConnectAsync("COM99", 57600, None), "Wrong baud rejected before opening or identifying");
        Check(!fake.IsOpen && fake.Commands.Count == 0, "Wrong baud sends no IDN or port commands");
        await connection.ConnectAsync("COM99", 115200, None);
        Check(connection.IsOpen && connection.PortName == "COM99" && connection.BaudRate == 115200, "Connected at required 115200 baud");
        Check(connection.Identity.Model == "UTL8211+" && connection.Identity.SerialNumber == "TEST-SN-001", "IDN identity");
        Check(fake.Commands.Count == 1 && fake.Commands[0] == "*IDN?", "Connect sends only identification query");
        await Reject<InvalidOperationException>(() => connection.ConnectAsync("COM98", 115200, None), "Duplicate rejected");
        await connection.VerifyAsync(None);
        fake.Identity = "UNI-TREND,UTL8211+,DIFFERENT-SN,V2.39";
        await Reject<IOException>(() => connection.VerifyAsync(None), "Heartbeat detects replaced instrument");
        await connection.DisconnectAsync();
        Check(!connection.IsOpen && connection.Identity == null && connection.PortName == null && fake.Disposed, "Disconnect cleanup");
        await connection.DisconnectAsync();
        Check(!connection.IsOpen, "Repeated disconnect");
        fake = new FakePort { FailOpen = true };
        await Reject<UnauthorizedAccessException>(() => connection.ConnectAsync("COM99", 115200, None), "Busy port failure");
        Check(fake.Disposed && !connection.IsOpen && connection.Identity == null, "Failed open disposes");
        fake = new FakePort { FailQuery = true };
        await Reject<TimeoutException>(() => connection.ConnectAsync("COM99", 115200, None), "No response rejected");
        Check(fake.Disposed && connection.PortName == null, "Timeout disposes");
        fake = new FakePort { Identity = "UNI-TREND,UTL9999+,TEST,V1.0" };
        await Reject<NotSupportedException>(() => connection.ConnectAsync("COM99", 115200, None), "Unsupported model rejected");
        Check(fake.Disposed && !connection.IsOpen, "Unsupported device port released");
        fake = new FakePort { Identity = "garbage" };
        await Reject<FormatException>(() => connection.ConnectAsync("COM99", 115200, None), "Malformed response rejected");
        Check(fake.Disposed && !connection.IsOpen, "Malformed response cleans up");
        fake = new FakePort();
        await connection.ConnectAsync("COM99", 115200, None);
        fake.FailClose = true;
        await Reject<IOException>(() => connection.DisconnectAsync(), "Close error surfaces");
        Check(fake.Disposed && !connection.IsOpen && connection.Identity == null, "Close failure cleans up");
        fake = new FakePort { Entered = new ManualResetEventSlim(false), Release = new ManualResetEventSlim(false) };
        Task opening = connection.ConnectAsync("COM99", 115200, None);
        Check(fake.Entered.Wait(5000), "Opening reached worker");
        Task closing = connection.DisconnectAsync();
        Check(!closing.IsCompleted, "Close waits for open");
        fake.Release.Set();
        await Task.WhenAll(opening, closing);
        Check(fake.Disposed && !connection.IsOpen, "Close during open cleans up");
        fake.Entered.Dispose(); fake.Release.Dispose();
        await Reject<ArgumentException>(() => connection.ConnectAsync(" ", 115200, None), "Empty port rejected");
        await Reject<ArgumentOutOfRangeException>(() => connection.ConnectAsync("COM99", 0, None), "Invalid baud rejected");
    }

    private static async Task Discovery()
    {
        List<FakePort> attempts = new List<FakePort>();
        List<int> bauds = new List<int>();
        SerialConnection connection = new SerialConnection((n, b) =>
        {
            bauds.Add(b);
            FakePort port = new FakePort();
            if (n == "COM1") port.FailOpen = true;
            if (n == "COM2") port.Identity = "OTHER,UTL8211+,SN,V1";
            if (n == "COM3") port.FailQuery = true;
            if (n == "COM4") port.Identity = "UNI-TREND,UTL8212+,TEST-SN-002,V1.68";
            attempts.Add(port); return port;
        });
        await Reject<ArgumentException>(async () => { await connection.AutoConnectAsync(new[] { "COM1" }, 19200, null, None); }, "Wrong baud rejected before discovery");
        Check(attempts.Count == 0, "Wrong-baud discovery never constructs a port");
        bool found = await connection.AutoConnectAsync(new[] { "COM1", "COM2", "COM3", "COM4", "COM5" }, 115200, null, None);
        Check(found && connection.PortName == "COM4" && connection.Identity.ChannelCount == 2, "Auto find supported device");
        Check(attempts.Count == 4 && attempts[0].Disposed && attempts[1].Disposed && attempts[2].Disposed && !attempts[3].Disposed, "Skip busy/foreign/silent ports, stop at match");
        Check(bauds.TrueForAll(b => b == 115200), "Scan uses required baud");
        await connection.DisconnectAsync();
        Check(!await connection.AutoConnectAsync(new string[0], 115200, null, None), "Empty discovery returns false");
        using (CancellationTokenSource source = new CancellationTokenSource())
        {
            FakePort waiting = new FakePort { WaitInQuery = true, Entered = new ManualResetEventSlim(false) };
            connection = new SerialConnection((n, b) => waiting);
            Task<bool> scan = connection.AutoConnectAsync(new[] { "COM9", "COM10" }, 115200, null, source.Token);
            Check(waiting.Entered.Wait(5000), "Scan query started");
            source.Cancel();
            await Reject<OperationCanceledException>(async () => { await scan; }, "Scan cancels");
            Check(waiting.Disposed && !connection.IsOpen, "Cancelled scan releases port");
            waiting.Entered.Dispose();
        }
    }

    private static async Task Routing()
    {
        FakePort fake = new FakePort();
        SerialConnection connection = new SerialConnection((n, b) => fake);
        await connection.ConnectAsync("COM99", 115200, None);
        fake.Commands.Clear();
        Check(await connection.QueryChannelAsync(1, "MEAS:VOLT?", None) == "12.345", "Read response");
        Check(fake.Commands.Count == 1 && fake.Commands[0] == "MEAS:VOLT?", "Single-channel has no CHANnel command");
        await Reject<ArgumentOutOfRangeException>(async () => { await connection.QueryChannelAsync(2, "MEAS:VOLT?", None); }, "Single-channel rejects CH2");
        await Reject<ArgumentException>(async () => { await connection.QueryChannelAsync(1, "INP 1", None); }, "Read interface rejects load activation");
        await connection.DisconnectAsync();
        fake = new FakePort { Identity = "UNI-TREND,UTL8212+,TEST-SN-002,V1.68" };
        await connection.ConnectAsync("COM99", 115200, None);
        Check(String.Join("|", fake.Commands) == "*IDN?|CHANnel:SHORtcut OFF", "Dual channel connect turns shortcut addressing off");
        fake.Commands.Clear();
        await Task.WhenAll(connection.QueryChannelAsync(1, "MEAS:VOLT?", None), connection.QueryChannelAsync(2, "MEAS:CURR?", None));
        Check(String.Join(";", fake.Commands) == "CHANnel 1;MEAS:VOLT?;CHANnel 2;MEAS:CURR?", "Dual channel selection and query remain atomic");
        fake.Commands.Clear();
        List<string> traffic = new List<string>();
        connection.Traffic += (s, e) => traffic.Add(e.Direction + " " + e.Message);
        MeasurementSample sample = await connection.ReadMeasurementAsync(2, 42, None);
        Check(sample.Voltage == 12 && sample.Current == 0.5 && sample.Power == 6 && sample.Resistance == 24 && sample.TimeSeconds == 42, "Measurement dataset parsed with timestamp");
        Check(String.Join(";", fake.Commands) == "CHANnel 2;MEAS:REAL?", "Measurement query routes to selected channel");
        Check(traffic[0] == "TX CHANnel 2" && traffic[1] == "TX MEAS:REAL?" && traffic[2].StartsWith("RX "), "Traffic preserves TX/RX order");
        fake.MeasurementResponse = "0.000V,0.000A,0.00W,0.00ohm;0.000V,0.000A,0.00W,0.00ohm";
        Check((await connection.ReadMeasurementAsync(1, 0, None)).Voltage == 0, "Real UTL8212+ dual response accepted");
        fake.MeasurementResponse = "12.000V,1.000A,12.00W,12.00ohm;5.000V,2.000A,10.00W,2.50ohm";
        Check((await connection.ReadMeasurementAsync(1, 0, None)).Voltage == 12 && (await connection.ReadMeasurementAsync(2, 0, None)).Voltage == 5, "Dual response routed to the requested channel");
        Check((await connection.ReadControlledFrameAsync(1, None)).Sample.Current == 1 && (await connection.ReadControlledFrameAsync(2, None)).Sample.Current == 2, "Test reads use the requested channel of a dual response");
        fake.MeasurementResponse = "bad data";
        await Reject<FormatException>(async () => { await connection.ReadMeasurementAsync(1, 43, None); }, "Malformed measurement rejected");
        await connection.DisconnectAsync();
    }

    private static void Configuration()
    {
        Type type = typeof(SerialConnection).Assembly.GetType("UniLoad.HardwarePort");
        using (IPort wrapper = (IPort)Activator.CreateInstance(type, new object[] { "COM99", 38400 }))
        {
            SerialPort port = (SerialPort)type.GetField("port", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(wrapper);
            Check(port.BaudRate == 38400 && port.DataBits == 8 && port.Parity == Parity.None && port.StopBits == StopBits.One, "Selected baud / 8N1");
            Check(port.Handshake == Handshake.None && !port.DtrEnable && !port.RtsEnable && port.NewLine == "\n", "LF / flow control settings");
            Check(!port.IsOpen && port.ReadTimeout <= 200, "No automatic open, bounded read for cancel");
        }
        Check(DeviceIdentity.Parse(" uni-trend , utl8212+ , SN123 , V2.39,\r\n").ChannelCount == 2, "IDN whitespace and trailing comma");
        bool rejected = false;
        try { DeviceIdentity.Parse("UNI-TREND,UTL8211+,,V2.39"); } catch (FormatException) { rejected = true; }
        Check(rejected, "Missing serial number rejected");
    }

    private static T Field<T>(MainForm form, string name)
    {
        FieldInfo field = typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return field != null ? (T)field.GetValue(form) : ChannelField<T>(form, 1, name);
    }
    private static T ChannelField<T>(MainForm form, int channel, string name)
    {
        ChannelTestPanel panel = Field<Dictionary<int, ChannelTestPanel>>(form, "channelTests")[channel];
        return (T)typeof(ChannelTestPanel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
    }
    private static void PumpUntil(Func<bool> condition, int timeoutMilliseconds = 5000)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.ElapsedMilliseconds > timeoutMilliseconds) throw new Exception("UI wait timed out");
            Application.DoEvents(); Thread.Sleep(10);
        }
    }
    private static void Save(MainForm form, string filename)
    {
        using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(filename);
        }
    }
    private static void Render(string folder, string model)
    {
        FakePort fake = new FakePort { Identity = "UNI-TREND," + model + ",TEST-SN-001,V2.39" };
        SerialConnection connection = new SerialConnection((n, b) => fake);
        if (model != null) Task.Run(() => connection.ConnectAsync("COM99", 115200, None)).GetAwaiter().GetResult();
        using (MainForm form = new MainForm(connection, () => new[] { "COM99" }))
        {
            Field<System.Windows.Forms.Timer>(form, "monitor").Stop();
            form.Show(); Application.DoEvents();
            Check(form.Icon != null, "Original icon loaded");
            Check(form.Text == MainForm.ProgramTitle + (model == null ? " - Disconnected" : " - Connected"), "Exact program title and state");
            using(SaveFileDialog dialog=(SaveFileDialog)typeof(MainForm).GetMethod("CreateDataSaveDialog",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null))
                Check(dialog.DefaultExt=="xlsx" && !dialog.Filter.Contains("csv"),"Save dialog is XLSX-only for all device models");
            Check(typeof(MainForm).GetField("baudRates", BindingFlags.Instance | BindingFlags.NonPublic) == null && SerialConnection.RequiredBaudRate == 115200, "Baud selector removed; transport is fixed at 115200");
            Check(Field<ComboBox>(form, "xAxis").Parent == Field<ComboBox>(form, "y2Axis").Parent && Field<ComboBox>(form, "xAxis").Top == Field<ComboBox>(form, "y2Axis").Top, "Graph settings share one toolbar row");
            if (model != null)
            {
                Check(Field<Label>(form, "status").Text.Contains(model) && Field<Label>(form, "status").Text.Contains("TEST-SN-001"), "Status contains model and serial");
                Check(!Field<ComboBox>(form, "ports").Enabled && Field<Button>(form, "disconnect").Enabled, "Connected controls locked");
                Check(!Field<Button>(form, "connect").Enabled && !Field<Button>(form, "scan").Enabled && !Field<Button>(form, "cancel").Enabled, "Only disconnect is active among connection actions");
                Check((string)Field<ComboBox>(form, "ports").SelectedItem == "COM99", "Connected COM port displayed");
                ChannelSwitch channels = Field<ChannelSwitch>(form,"channels");
                Check(channels.Enabled == (model == "UTL8212+") && channels.StateText == "CH1", "Model-specific channel count");
                if (model == "UTL8212+") { channels.Checked = true; Check(channels.StateText == "CH2" && ChannelField<GroupBox>(form, 1, "loadGroup").Text.Contains("CH1") && ChannelField<GroupBox>(form, 2, "loadGroup").Text.Contains("CH2"), "Both fixed channel editors remain correctly labeled when graph channel changes"); }
            }
            if (model != null)
            {
                var history = Field<Dictionary<int, List<MeasurementSample>>>(form, "history");
                for (int channel = 1; channel <= connection.Identity.ChannelCount; channel++)
                    for (int i = 0; i < 80; i++)
                        history[channel].Add(new MeasurementSample { TimeSeconds = i, Voltage = 12.6 + (channel - 1) * 2 - i * 0.008 + Math.Sin(i * 0.12) * 0.04, Current = 0.4 + (channel - 1) * 0.2 + i * 0.003, Power = 5 + (channel - 1) * 3 + i * 0.035, Resistance = 24 - i * 0.06 });
                typeof(MainForm).GetMethod("UpdateChartAndReadings", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
                Check(Math.Abs(Field<AnalogGauge>(form, "voltageGauge").Value - history[1][79].Voltage) < 0.01 && Math.Abs(Field<AnalogGauge>(form, "currentGauge").Value - history[1][79].Current) < 0.01, "CH1 analog gauges retain their own readings");
                Check(typeof(MainForm).GetField("powerGauge", BindingFlags.NonPublic | BindingFlags.Instance) == null, "Power analogs removed");
                if (model == "UTL8212+") Check(Math.Abs(Field<AnalogGauge>(form, "voltageGauge2").Value - history[2][79].Voltage) < 0.01 && Math.Abs(Field<AnalogGauge>(form, "currentGauge2").Value - history[2][79].Current) < 0.01, "CH2 has an independent visible gauge pair");
                Field<ComboBox>(form, "y2Axis").SelectedItem = "Güç [W]";
                Check(Field<ChartPanel>(form, "chart").Y2Quantity == PlotQuantity.Power, "Second Y selection");
            }
            Save(form, Path.Combine(folder, model == null ? "arayuz.png" : "connected-" + model + ".png"));
            Field<Button>(form, "logToggle").PerformClick(); Application.DoEvents();
            Save(form, Path.Combine(folder, model == null ? "gunluk.png" : "dual-axis-" + model + ".png"));
            form.Size = new Size(form.MinimumSize.Width, Field<int>(form, "fullHeight")); Application.DoEvents();
            Check(Field<TableLayoutPanel>(form, "gaugesHost").Visible, "Analog gauges are visible at the full layout height");
            foreach (string field in new[] { "loadGroup", "batteryGroup" })
            {
                GroupBox group = Field<GroupBox>(form, field);
                TableLayoutPanel table = (TableLayoutPanel)group.Controls[0];
                if (group.Visible) Check(table.GetControlFromPosition(1, 3).Bottom <= table.GetControlFromPosition(1, 4).Top, "Visible settings fit at minimum size");
                Check(group.Enabled && ChannelField<Button>(form, 1, "loadStart").Enabled == connection.IsOpen, "Test Start follows connection state while labels stay readable");
            }
            Check(Field<Button>(form, "cancel").Right + Field<Button>(form, "cancel").Parent.Left < form.ClientSize.Width - 22, "Connection toolbar fits");
            Check(Field<ComboBox>(form, "y2Axis").Right <= Field<ComboBox>(form, "y2Axis").Parent.ClientSize.Width, "Single-line graph toolbar fits at minimum width");
            Check(Field<AnalogGauge>(form, "voltageGauge").PointToScreen(Point.Empty).Y >= Field<TableLayoutPanel>(form, "testLayout").PointToScreen(new Point(0, Field<TableLayoutPanel>(form, "testLayout").Height)).Y, "V/A gauges sit in the right sidebar below test settings");
            Save(form, Path.Combine(folder, model == null ? "arayuz-kucuk.png" : "connected-small-" + model + ".png"));
            CompactWindow(form, Path.Combine(folder, (model ?? "bos") + "-en-kucuk.png"));
            form.Close(); PumpUntil(() => form.IsDisposed);
            Check(!connection.IsOpen && (model == null || fake.Disposed), "Closing UI releases device");
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    // Follows Windows' own rule: a window answering -1 (HTTRANSPARENT) passes the mouse to what lies beneath it.
    private static int MouseHit(MainForm form, Point client)
    {
        Point screen = form.PointToScreen(client); IntPtr where = new IntPtr((screen.Y << 16) | (screen.X & 0xffff));
        return HitIn(form, screen, where);
    }
    private static int HitIn(Control control, Point screen, IntPtr where)
    {
        foreach (Control child in control.Controls)
            if (child.Visible && child.RectangleToScreen(child.ClientRectangle).Contains(screen)) { int hit = HitIn(child, screen, where); if (hit != -1) return hit; }
        return SendMessage(control.Handle, 0x84, IntPtr.Zero, where).ToInt32();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetUpdateRect(IntPtr window, IntPtr area, bool erase);
    private static IEnumerable<Control> Everything(Control root) { yield return root; foreach (Control child in root.Controls) foreach (Control inner in Everything(child)) yield return inner; }
    // Without a new reading the ten-per-second refresh must not ask Windows to redraw anything.
    private static void QuietRefresh(MainForm form, string state)
    {
        Application.DoEvents(); form.Update();
        for (int i = 0; i < 3; i++) foreach (string step in new[] { "UpdateChartAndReadings", "UpdateTestPanel", "UpdateButtons" }) typeof(MainForm).GetMethod(step, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
        string dirty = String.Join(", ", Everything(form).Where(c => c.IsHandleCreated && c.Visible && GetUpdateRect(c.Handle, IntPtr.Zero, false)).Select(c => c.GetType().Name + " " + c.Text));
        Check(dirty.Length == 0, "Periodic refresh repaints nothing while values are unchanged, " + state + (dirty.Length == 0 ? "" : ": " + dirty));
    }
    private static void Pointer(Control target, bool enter) { typeof(Control).GetMethod(enter ? "OnMouseEnter" : "OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, new object[] { EventArgs.Empty }); }
    // Boxes that accept a value light up under the mouse; locked ones stay gray.
    private static void FieldLook(MainForm form, bool ready)
    {
        string state = ready ? "ready" : "locked"; ThemeComboBox mode = (ThemeComboBox)ChannelField<ComboBox>(form, 1, "loadMode");
        Color rest = UiTheme.Field(ready, false), lit = UiTheme.Field(ready, true);
        foreach (string name in new[] { "loadCurrent", "loadCutoff" })
        {
            FlexibleNumericUpDown field = ChannelField<FlexibleNumericUpDown>(form, 1, name); Control text = field.Controls.OfType<TextBoxBase>().Single();
            Check(field.BackColor == rest && text.BackColor == rest, name + " shows it is " + state);
            Pointer(text, true); Check(field.BackColor == lit && text.BackColor == lit, name + " under the mouse while " + state);
            typeof(MainForm).GetMethod("UpdateTestPanel", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
            Check(field.BackColor == lit, name + " keeps its mouse color through a periodic refresh while " + state);
            if (!field.ClientRectangle.Contains(field.PointToClient(Control.MousePosition))) { Pointer(text, false); Check(field.BackColor == rest, name + " returns to its normal color while " + state); }
        }
        Check(mode.FieldColor == rest, "Mode list shows it is " + state); Pointer(mode, true); Check(mode.FieldColor == lit, "Mode list under the mouse while " + state); Pointer(mode, false); Check(mode.FieldColor == rest, "Mode list returns to its normal color while " + state);
        if (!ready) return;
        ChannelTestPanel panel = Field<Dictionary<int, ChannelTestPanel>>(form, "channelTests")[1]; FlexibleNumericUpDown current = ChannelField<FlexibleNumericUpDown>(form, 1, "loadCurrent");
        panel.RefreshState(null, true, true, true); Check(!current.InputEnabled && !mode.Enabled && current.BackColor == rest && mode.FieldColor == rest, "Boxes are locked without flashing while a command is being sent");
        panel.RefreshState(null, true, false, true); Check(current.InputEnabled && mode.Enabled, "Boxes unlock after the command");
        Check(UiTheme.Field(true, true) != UiTheme.Field(true, false) && UiTheme.Field(false, true) == UiTheme.Field(false, false), "Only usable boxes have a mouse color");
    }
    private static void CompactWindow(MainForm form, string picture)
    {
        int w = form.ClientSize.Width, h = form.ClientSize.Height;
        Check(new[] { new Point(w - 2, h - 2), new Point(w - 12, h - 12), new Point(w - 24, h - 24), new Point(w - 24, h - 2), new Point(w - 2, h - 24) }.All(p => MouseHit(form, p) == 17), "Bottom-right grip resizes diagonally over a 24 pixel square");
        Check(MouseHit(form, new Point(w - 3, h / 2)) == 11 && MouseHit(form, new Point(2, h / 2)) == 10 && MouseHit(form, new Point(w / 2, h - 3)) == 15 && MouseHit(form, new Point(2, h - 3)) == 16, "Side and bottom edges are grabbable beyond the one pixel border");
        Button toggle = Field<Button>(form, "logToggle"); Rectangle area = form.RectangleToClient(toggle.RectangleToScreen(toggle.ClientRectangle));
        Check(area.Right <= w - 25 && MouseHit(form, new Point(area.Right - 2, area.Top + area.Height / 2)) == 1, "Log button stays clickable beside the grip");
        TableLayoutPanel gauges = Field<TableLayoutPanel>(form, "gaugesHost"), settings = Field<TableLayoutPanel>(form, "testLayout");
        int full = Field<int>(form, "fullHeight");
        form.Height = full - 40; Application.DoEvents(); Check(!gauges.Visible || gauges.PointToScreen(new Point(0, gauges.Height)).Y <= gauges.Parent.Parent.PointToScreen(new Point(0, gauges.Parent.Parent.ClientSize.Height)).Y, "Gauges are never shown cut off");
        form.Size = form.MinimumSize; Application.DoEvents();
        Control side = settings.Parent.Parent;
        Check(!gauges.Visible && form.Height < full && settings.PointToScreen(new Point(0, settings.Height)).Y <= side.PointToScreen(new Point(0, side.ClientSize.Height)).Y, "Smallest window hides the gauges and keeps every test setting");
        Check(Field<ChartPanel>(form, "chart").Height >= 200, "Graph stays usable in the smallest window"); Save(form, picture);
        form.Height = full; Application.DoEvents(); Check(gauges.Visible, "Gauges return when the window is enlarged");
        form.WindowState = FormWindowState.Maximized; Application.DoEvents();
        Check(gauges.Visible && MouseHit(form, new Point(form.ClientSize.Width - 12, form.ClientSize.Height - 12)) != 17 && !form.Controls.OfType<ResizeGrip>().Single().Visible, "Maximized window has no resize grip");
        form.WindowState = FormWindowState.Normal; Application.DoEvents();
        Check(gauges.Visible && form.Controls.OfType<ResizeGrip>().Single().Visible, "Restored window shows the grip again");
    }
    private static void Tick(MainForm form)
    {
        Task task = (Task)typeof(MainForm).GetMethod("MonitorAsync", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(form, null);
        PumpUntil(() => task.IsCompleted); task.GetAwaiter().GetResult();
    }

    private static void LogPauseChecks(string folder)
    {
        SerialConnection service = new SerialConnection();
        using (MainForm form = new MainForm(service, ()=>new string[0]))
        {
            Field<System.Windows.Forms.Timer>(form,"monitor").Stop(); form.Show(); Application.DoEvents();
            Field<ComboBox>(form,"ports").SelectedItem=DemoPort.DualName;
            Field<Button>(form,"connect").PerformClick(); WaitUi(form);
            Field<Button>(form,"logToggle").PerformClick();
            TrafficLog log=Field<TrafficLog>(form,"log"); CheckBox pause=Field<CheckBox>(form,"logPauseOnError"); Button resume=Field<Button>(form,"logResume");
            Check(!pause.Checked && !log.IsPaused && !resume.Enabled,"Pause on Error is an optional log-only setting");
            foreach(int channel in new[] {1,2}) { ChannelField<Button>(form,channel,"loadStart").PerformClick(); WaitUi(form); }
            using(SaveFileDialog dialog=(SaveFileDialog)typeof(MainForm).GetMethod("CreateDataSaveDialog",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null))
                Check(dialog.DefaultExt=="xlsx" && !dialog.Filter.Contains("csv"),"Dual-channel save dialog selects a two-sheet Excel file");
            LoadTestController controller=Field<LoadTestController>(form,"testController");
            MeasurementRecording data=Field<MeasurementRecording>(form,"recording");
            pause.Checked=true;
            Action<string> error = message=>typeof(MainForm).GetMethod("AddLog",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[] {message,"ERR"});
            error("TEST-PAUSE-ERROR"); string frozen=log.Text;
            Check(log.IsPaused && resume.Enabled && frozen.Contains("ERR  TEST-PAUSE-ERROR"),"The triggering error is retained before the log freezes");
            long before=data.Count; double first=controller.State(1).ElapsedSeconds, second=controller.State(2).ElapsedSeconds;
            PumpUntil(()=>controller.State(1).ElapsedSeconds>first+0.25 && controller.State(2).ElapsedSeconds>second+0.25);
            Check(service.IsOpen && controller.IsRunning(1) && controller.IsRunning(2) && data.Count>before && log.Text==frozen,"Both channel tests, communication and data recording continue while the log stays unchanged");
            Field<RadioButton>(form,"rawView").Checked=true;
            Check(log.IsPaused && log.Text==frozen && log.WrappedLineCount>0,"Switching to raw view preserves the frozen error context");
            Field<RadioButton>(form,"eventsView").Checked=true;
            resume.PerformClick(); Check(!log.IsPaused && !resume.Enabled && pause.Checked,"Resume restarts logging while keeping Pause on Error armed");
            PumpUntil(()=>log.Text!=frozen);
            error("SECOND-PAUSE"); Check(log.IsPaused && log.Text.Contains("SECOND-PAUSE"),"A later error can pause the log again");
            pause.Checked=false; error("NO-PAUSE");
            Check(!log.IsPaused && log.Text.Contains("NO-PAUSE"),"Disabling the option resumes the log and allows error messages to continue");
            pause.Checked=true; error("CLEAR-PAUSE"); Field<Button>(form,"logClear").PerformClick();
            Check(!log.IsPaused && !resume.Enabled && log.TextLength==0,"Clear also releases a paused log");
            error("PAUSED-FOR-INSPECTION");
            Check(pause.Right<=pause.Parent.ClientSize.Width && resume.Right<=resume.Parent.ClientSize.Width,"Log pause controls fit in the sidebar");
            Save(form,Path.Combine(folder,"gunluk-hatada-durdu.png"));
            FrameField<ThemeSwitch>(form,"ThemeToggle").Checked=true;
            FrameField<ComboBox>(form,"LanguagePicker").SelectedItem="EN";
            Check(pause.Text=="Pause on Error" && resume.Text=="Resume" && log.IsPaused && pause.ForeColor==UiTheme.Ink,"Pause controls remain readable and translate without resuming the log");
            Save(form,Path.Combine(folder,"log-paused-dark-en.png"));
            FrameField<ComboBox>(form,"LanguagePicker").SelectedItem="TR"; FrameField<ThemeSwitch>(form,"ThemeToggle").Checked=false;
            form.Close(); PumpUntil(()=>form.IsDisposed);
            Check(!service.IsOpen && controller.State(1).OutputOffConfirmed && controller.State(2).OutputOffConfirmed,"A paused log cannot prevent normal shutdown and OFF confirmation");
        }
    }
    private static void InteractiveFlows()
    {
        FakePort fake = new FakePort { Identity = "UNI-TREND,UTL8212+,TEST-AUTO,V2.39" };
        int opens = 0;
        string[] names = { "COM99" };
        SerialConnection service = new SerialConnection((n, b) => { opens++; return fake; });
        using (MainForm form = new MainForm(service, () => names))
        {
            Field<System.Windows.Forms.Timer>(form, "monitor").Stop();
            form.Show(); Application.DoEvents();
            Check(opens == 0 && form.Text.EndsWith(" - Disconnected"), "Startup never opens or probes a port");
            Check(Field<Label>(form, "status").Text == "Bağlanmadı | Baud hızı 115200 olmalı." && Field<Label>(form, "status").ForeColor == Color.FromArgb(207,65,65), "Disconnected state shows required baud in red");
            names = new[] { "COM99", "COM100" }; Tick(form);
            Check(opens == 0 && Field<ComboBox>(form, "ports").Items.Contains("COM100"), "Hotplug updates list without connecting");
            Check((string)Field<ComboBox>(form, "ports").SelectedItem == "COM99", "Hotplug preserves selected port");
            names = new[] { "COM100" }; Tick(form);
            Check(opens == 0 && !Field<ComboBox>(form, "ports").Items.Contains("COM99"), "Unplug updates list without connecting");
            Check(Field<Button>(form, "scan").Text == "Otomatik Bağlan", "Explicit auto-connect button");
            Field<Button>(form, "scan").PerformClick(); PumpUntil(() => !Field<bool>(form, "busy")); Application.DoEvents();
            Check(form.Text.EndsWith(" - Connected") && Field<Label>(form, "status").Text.StartsWith("Bağlandı |"), "Explicit auto-connect finishes Connected");
            Check(Field<Label>(form, "status").Text.Contains("TEST-AUTO"), "Discovered serial displayed");
            Check(service.BaudRate == SerialConnection.RequiredBaudRate, "UI auto-connect always uses 115200 without a baud selector");
            Check(!Field<Label>(form, "status").Text.Contains("olmalı") && Field<Label>(form, "status").ForeColor == UiTheme.Muted, "Successful connection removes the baud warning and red color");
            Tick(form);
            Check(Field<ChartPanel>(form, "chart").SampleCount == 0 && Field<MeasurementRecording>(form, "recording").Count == 0 && !Field<Button>(form, "dataSave").Enabled, "Idle measurements update both channels without plotting or recording CSV");
            Check(fake.Commands.Contains("CHANnel 1") && fake.Commands.Contains("CHANnel 2") && fake.Commands.Contains("MEAS:REAL?"), "Both channels sampled");
            int identityRequests = fake.Commands.FindAll(c => c == "*IDN?").Count;
            Stopwatch connectionClock = Field<Stopwatch>(form, "sessionClock");
            PumpUntil(() => connectionClock.ElapsedMilliseconds >= 5100, 7000);
            Tick(form);
            Check(fake.Commands.FindAll(c => c == "*IDN?").Count == identityRequests, "No periodic IDN requests beyond the former five-second interval");
            TrafficLog log = Field<TrafficLog>(form, "log");
            Check(log.Text.Contains("TX  *IDN?") && log.Text.Contains("RX  UNI-TREND") && log.Text.Contains("TX  MEAS:REAL?"), "Communication log includes TX/RX");
            Field<Button>(form, "logToggle").PerformClick(); Application.DoEvents();
            Check(Field<Panel>(form, "logPanel").Visible, "Log opens");
            Field<Button>(form, "logClear").PerformClick(); Check(log.TextLength == 0, "Log clears");
            Field<Button>(form, "logClose").PerformClick(); Check(!Field<Panel>(form, "logPanel").Visible, "Log closes");
            Field<Button>(form, "disconnect").PerformClick(); PumpUntil(() => !Field<bool>(form, "busy"));
            Check(form.Text.EndsWith(" - Disconnected") && fake.Disposed && Field<ComboBox>(form, "ports").Enabled, "Disconnect resets UI and releases port");
            int previousOpens = opens; Tick(form);
            Check(opens == previousOpens, "Disconnect never reconnects on next monitor tick");
            fake = new FakePort();
            int cancelActivations = 0;
            Field<Button>(form, "cancel").EnabledChanged += (s, e) => { if (Field<Button>(form, "cancel").Enabled) cancelActivations++; };
            Field<Button>(form, "connect").PerformClick(); PumpUntil(() => !Field<bool>(form, "busy"));
            Check(service.IsOpen && service.PortName == "COM100", "Manual connect uses selected COM port");
            Check(cancelActivations == 0, "Manual connect never flashes enabled Cancel");
            fake.FailQuery = true; Tick(form);
            Check(service.IsOpen, "One missed response tolerates transient failure");
            Tick(form); Check(!service.IsOpen && fake.Disposed, "Repeated communication failure disconnects");
            previousOpens = opens; Tick(form);
            Check(opens == previousOpens, "Lost connection never auto-reconnects");
            form.Close(); PumpUntil(() => form.IsDisposed);
        }

        foreach (bool closeDuringScan in new[] { false, true })
        {
            FakePort waiting = new FakePort { WaitInQuery = true, Entered = new ManualResetEventSlim(false) };
            service = new SerialConnection((n, b) => waiting);
            using (MainForm form = new MainForm(service, () => new[] { "COM99" }))
            {
                Field<System.Windows.Forms.Timer>(form, "monitor").Stop();
                form.Show(); Application.DoEvents();
                Field<Button>(form, "scan").PerformClick();
                PumpUntil(() => waiting.Entered.IsSet);
                Check(Field<Button>(form, "cancel").Enabled && !Field<ComboBox>(form, "ports").Enabled, "Scanning controls");
                if (closeDuringScan)
                {
                    form.Close(); PumpUntil(() => form.IsDisposed);
                    Check(waiting.Disposed && !service.IsOpen, "Close cancels active scan and releases hardware");
                }
                else
                {
                    Field<Button>(form, "cancel").PerformClick();
                    PumpUntil(() => !Field<bool>(form, "busy"));
                    Check(waiting.Disposed && !service.IsOpen && Field<Button>(form, "scan").Enabled, "Cancel button cleans up and allows retry");
                    Check(Field<Label>(form, "status").Text.Contains("iptal"), "Cancellation status");
                    form.Close(); PumpUntil(() => form.IsDisposed);
                }
            }
            waiting.Entered.Dispose();
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Lifecycle().GetAwaiter().GetResult();
            Discovery().GetAwaiter().GetResult();
            Routing().GetAwaiter().GetResult();
            Configuration();
            ChartNumbers();
            DemoEngine();
            DemoService().GetAwaiter().GetResult();
            ListFlow().GetAwaiter().GetResult();
            assertions += LoadTestsChecks.RunAsync().GetAwaiter().GetResult();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Control.CheckForIllegalCrossThreadCalls = true;
            string folder = args.Length > 0 ? args[0] : ".";
            Directory.CreateDirectory(folder);
            RecordingChecks(folder);
            assertions += ExportChecks.Run(folder);
            Exception uiError = null;
            using (Form host = new Form { ShowInTaskbar = false, Opacity = 0, WindowState = FormWindowState.Minimized })
            {
                host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        Render(folder, null);
                        Render(folder, "UTL8211+");
                        Render(folder, "UTL8212+");
                        InteractiveFlows();
                        LogPauseChecks(folder);
                        ChartRendering(folder);
                        ChartInteractions(folder);
                        DemoUi(folder);
                        DualChannelUi(folder);
                        GaugeAutoscale();
                        NumericInputs();
                        AxisDragging(folder);
                        PanAndHollowMarkers(folder);
                        PreferencesThemeAndLanguage(folder);
                        RecentUiRegressions(folder);
                    }
                    catch (Exception ex) { uiError = ex; }
                    finally { host.Close(); }
                }));
                Application.Run(host);
            }
            if (uiError != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(uiError).Throw();
            Console.WriteLine("PASS: " + assertions + " checks; IDN, discovery, cancellation, channel routing, failures, UI and resources.");
            Console.WriteLine("Hardware connections are not opened by these tests. Connected previews use TEST-SN identities.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static async Task ListFlow()
    {
        var service=new SerialConnection();
        var cmds=new List<string>();
        service.Traffic+=(s,e)=>{if(e.Direction=="TX")cmds.Add(e.Message);};
        await service.ConnectAsync(DemoPort.DualName,115200,None);
        var runner=new LoadTestController(service);
        var list=new StepList{Count=16,Mode=LoadMode.CP};
        var samples=new List<double>();
        runner.Updated+=(sender,e)=>{if(e.Sample!=null)samples.Add(e.Sample.TimeSeconds);};
        for(int i=0;i<16;i++){
            list.Rows[i].Milliseconds=i==0?1000:250;
            list.Rows[i].Value=1+i;
        }
        var plan=new TestPlan{Kind=TestKind.List,Steps=list};
        runner.Start(2,plan);await runner.Completion(2);
        var state=runner.State(2);
        Check(state.Error==null&&state.ListIndex==16&&state.OutputOffConfirmed,"List sequence: "+state.Error);
        Check(cmds.Count(c=>c=="INP 1")==1&&cmds.Count(c=>c=="INP 0")==2&&cmds.Count(c=>c.StartsWith("MODE "))==1&&cmds.Contains("MODE POW"),"Single mode without cycling");
        Check(samples.Count==19&&samples.Zip(samples.Skip(1),(x,y)=>y-x).All(dt=>dt>0.19),"List sampling 250ms");
        list.Count=1;
        list.Rows[0].Milliseconds=250;
        foreach(LoadMode mode in Enum.GetValues(typeof(LoadMode))){
            cmds.Clear();
            list.Mode=mode;
            runner.Start(2,plan); await runner.Completion(2);
            int range=cmds.IndexOf("CURR:RANGE MAX");
            Check(runner.State(2).Error==null && range>cmds.IndexOf("MODE?") && range<cmds.IndexOf("INP 1") &&
                  cmds.Count(c=>c.StartsWith("CURR:RANGE "))==1,"List high current range before ON: "+mode);
        }
        list.Count=2;list.Continuous=true;list.Mode=LoadMode.CC;list.Rows[0].Milliseconds=250;
        list.Rows[0].Value=0;cmds.Clear();
        runner.Start(2,plan);
        var wait=Stopwatch.StartNew();
        while(runner.State(2).ListCycle<2&&wait.ElapsedMilliseconds<3000)await Task.Delay(20);
        await runner.StopAsync(2);
        Check(runner.State(2).ListCycle>=2&&runner.State(2).OutputOffConfirmed&&cmds.Count(c=>c=="INP 1")==1&&cmds.Count(c=>c=="INP 0")==2,"Continuous with zero and manual stop");
        list.Rows[1].Cutoff=100;cmds.Clear();
        runner.Start(2,plan);await runner.Completion(2);
        state=runner.State(2);
        Check(state.StopReason.Contains("Kesme")&&state.OutputOffConfirmed&&!cmds.Contains("INP 1"),"Next step cutoff checked before loading");
        await service.DisconnectAsync();
    }
    private static void ChartNumbers()
    {
        MeasurementSample sample = MeasurementSample.Parse("1.25E+1,2.5E-1,3.125E+0,9.9E37", 10);
        Check(sample.Voltage == 12.5 && sample.Current == 0.25 && sample.Power == 3.125 && Double.IsNaN(sample.Resistance), "Scientific notation and overload sentinel");
        Check(sample.Value(PlotQuantity.Time) == 10 && sample.Value(PlotQuantity.Power) == 3.125, "Selectable axis quantities");
        sample = MeasurementSample.Parse("12.007V,0.000A,0.00W,0.00ohm", 0);
        Check(sample.Voltage == 12.007 && sample.Current == 0 && sample.Resistance == 0, "Actual UTL8211+ measurement response with units");
        sample = MeasurementSample.Parse("12 V, 0.5 A,6 w,24 Ω,", 1);
        Check(sample.Power == 6 && sample.Resistance == 24, "Spaced unit suffixes and trailing comma");
        PlotRange empty = PlotRange.Calculate(new[] { Double.NaN, Double.PositiveInfinity });
        Check(empty.Minimum == 0 && empty.Maximum == 1, "Invalid-only graph range");
        PlotRange flat = PlotRange.Calculate(new[] { 0.0, 0.0 });
        Check(flat.Maximum > flat.Minimum && flat.Minimum == 0, "Zero readings have a usable scale");
        PlotRange negative = PlotRange.Calculate(new[] { -4.0, -2.0, Double.NaN });
        Check(negative.Minimum < -4 && negative.Maximum > -2, "Negative values fit graph scale");
        PlotRange tenth = PlotRange.FromZero(new[] { 12.01 }, true), nextTenth = PlotRange.FromZero(new[] { 12.10 }, true);
        Check(Math.Abs(tenth.Maximum * 10 - Math.Round(tenth.Maximum * 10)) < 1e-8 && Math.Abs(nextTenth.Maximum - tenth.Maximum - 0.1) < 1e-8, "Voltage autoscale advances in tenth-unit limits");
        double[] ticks = ChartPanel.AxisTicks(new PlotRange { Minimum = 0, Maximum = 0.3 }, PlotQuantity.Current);
        Check(ticks.Length == 4 && ticks[1] == 0.1 && ticks[2] == 0.2 && ticks[3] == 0.3, "Small current ranges use tenth-unit ticks instead of sub-tenth divisions");
        HashSet<string> labels = new HashSet<string>(); foreach (double tick in ticks) labels.Add(ChartPanel.AxisLabel(tick, PlotQuantity.Current));
        Check(labels.Count == ticks.Length && ChartPanel.AxisLabel(12.345, PlotQuantity.Voltage) == 12.3.ToString("F1"), "Voltage/current tick labels have one decimal and remain distinct");
    }
    private static void ChartRendering(string folder)
    {
        using (ChartPanel chart = new ChartPanel { Size = new Size(600, 360), XQuantity = PlotQuantity.Current, Y1Quantity = PlotQuantity.Voltage, Y2Quantity = PlotQuantity.Power })
        {
            List<MeasurementSample> samples = new List<MeasurementSample>();
            for (int i = 0; i < 60; i++) samples.Add(new MeasurementSample { Current = i * 0.01, Voltage = 12 - i * 0.005, Power = i == 30 ? Double.NaN : 1 + i * 0.12 });
            chart.SetSamples(samples);
            PlotRange volts = chart.RangeFor(PlotQuantity.Voltage), watts = chart.RangeFor(PlotQuantity.Power);
            Check(volts.Minimum == 0 && watts.Minimum == 0 && volts.Maximum >= 12 && watts.Maximum > 5, "Automatic graph ranges start at zero and cover each quantity");
            using (Bitmap bitmap = new Bitmap(chart.Width, chart.Height))
            {
                chart.DrawToBitmap(bitmap, new Rectangle(Point.Empty, chart.Size));
                int blue = 0, orange = 0;
                for (int y = 50; y < chart.Height - 65; y++) for (int x = 80; x < chart.Width - 80; x++)
                {
                    Color pixel = bitmap.GetPixel(x, y);
                    if (pixel.B - pixel.R > 50 && pixel.B - pixel.G > 20) blue++;
                    if (pixel.R - pixel.B > 70 && pixel.R - pixel.G > 40) orange++;
                }
                Check(blue > 50 && orange > 50, "Both data curves rendered inside plot, including missing-value gap");
                bitmap.Save(Path.Combine(folder, "grafik-akim-gerilim-guc.png"));
            }
            chart.Y2Quantity = PlotQuantity.None;
            using (Bitmap bitmap = new Bitmap(chart.Width, chart.Height))
            {
                chart.DrawToBitmap(bitmap, new Rectangle(Point.Empty, chart.Size));
                int orange = 0;
                for (int y = 0; y < bitmap.Height; y++) for (int x = 0; x < bitmap.Width; x++) if (bitmap.GetPixel(x, y).ToArgb() == ChartPanel.Y2Color.ToArgb()) orange++;
                Check(orange == 0, "Y2 None removes right axis and second curve");
            }
        }
    }
    private static void ChartInteractions(string folder)
    {
        using (ChartPanel chart = new ChartPanel { Size = new Size(600, 360), XQuantity = PlotQuantity.Current, Y1Quantity = PlotQuantity.Voltage, Y2Quantity = PlotQuantity.Power })
        {
            MeasurementSample sample = new MeasurementSample { TimeSeconds = 20, Current = 0.5, Voltage = 5, Power = 10 };
            chart.SetSamples(new[] { sample });
            Check(chart.VisibleY1Range.Minimum == 0 && chart.VisibleY2Range.Minimum == 0, "Both Y axes start at zero for positive data");
            Point point = Point.Round(chart.PointFor(sample, false).Value);
            GraphHit hit = chart.HitTest(new Point(point.X + 4, point.Y));
            Check(hit != null && hit.Sample == sample && !hit.Secondary, "Point values available within five pixels on an XY graph");
            Check(chart.HitTest(new Point(point.X + 6, point.Y)) == null, "Point tooltip excludes points beyond five pixels");
            Point secondary = Point.Round(chart.PointFor(sample, true).Value);
            Check(chart.HitTest(secondary).Secondary, "Y2 points can be inspected independently");
            PlotRange full = chart.VisibleXRange;
            Point center = new Point(chart.PlotBounds.Left + chart.PlotBounds.Width / 2, chart.PlotBounds.Top + chart.PlotBounds.Height / 2);
            typeof(ChartPanel).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(chart, new object[] { new MouseEventArgs(MouseButtons.None, 0, center.X, center.Y, 120) });
            Check(chart.IsZoomed && chart.VisibleXRange.Maximum - chart.VisibleXRange.Minimum < full.Maximum - full.Minimum, "Mouse wheel zooms the X range");
            double yBefore = chart.VisibleY1Range.Maximum;
            chart.ZoomAt(center, 120, true);
            Check(chart.VisibleY1Range.Maximum < yBefore && chart.VisibleY1Range.Minimum == 0 && chart.VisibleY2Range.Minimum == 0, "Vertical zoom preserves zero baselines");
            Check(chart.ContextMenuStrip.Items[0].Text == "Sıfırla" && chart.ContextMenuStrip.Items[1].Text.StartsWith("Kaydet"), "Right-click actions exist");
            ((ToolStripMenuItem)chart.ContextMenuStrip.Items[0]).PerformClick();
            Check(!chart.IsZoomed && chart.VisibleXRange.Minimum == full.Minimum && chart.VisibleXRange.Maximum == full.Maximum && chart.VisibleY1Range.Maximum == yBefore, "Right-click Reset restores original ranges");
            string png = Path.Combine(folder, "grafik-kayit.png"), jpg = Path.Combine(folder, "grafik-kayit.jpg");
            chart.SaveImage(png); chart.SaveImage(jpg);
            using (Image saved = Image.FromFile(png)) Check(saved.Width == chart.Width && saved.Height == chart.Height && saved.RawFormat.Guid == System.Drawing.Imaging.ImageFormat.Png.Guid, "PNG graph export dimensions and format");
            using (Image saved = Image.FromFile(jpg)) Check(saved.RawFormat.Guid == System.Drawing.Imaging.ImageFormat.Jpeg.Guid, "JPEG graph export format");
            sample.Voltage = 0; sample.Power = 0;
            chart.SetSamples(new[] { sample });
            Point zero = Point.Round(chart.PointFor(sample, false).Value);
            Check(chart.HitTest(zero) != null && zero.Y == chart.PlotBounds.Bottom, "Zero-value points on baseline remain inspectable");
            sample.Voltage = Double.NaN; sample.Power = Double.NaN; chart.SetSamples(new[] { sample });
            Check(chart.HitTest(zero) == null, "Missing values do not create fake hover points");
        }
        using (AnalogGauge gauge = new AnalogGauge("GERİLİM", "V", 20))
        {
            gauge.SetMeasurement(70); Check(gauge.Maximum >= 70 && gauge.Value == 70, "Analog scale expands for larger readings");
            gauge.SetMeasurement(Double.NaN); Check(Double.IsNaN(gauge.Value), "Analog gauge retains unavailable state");
        }
    }
    private static void RecordingChecks(string folder)
    {
        string path = Path.Combine(folder, "recording-check.xlsx");
        using (MeasurementRecording recording = new MeasurementRecording())
        {
            bool rejected = false; try { recording.SaveTo(path); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected && !recording.HasData, "Empty recording cannot be saved");
            for (int i = 0; i < 10000; i++) recording.Append(1, new MeasurementSample { Voltage = 12, Current = 1, Power = 12, Resistance = 12 }, Double.NaN, i * 0.1);
            recording.SaveTo(path);
            Check(recording.Count == 10000 && ExportChecks.RowCount(path,1) == 10001, "Disk recording exports all test measurements beyond chart history limit");
            Check(ExportChecks.Headers(path,1).SequenceEqual(new[] {"Gerilim - CH1 [V]","Akım - CH1 [A]","Güç - CH1 [W]","Direnç - CH1 [Ω]","Kapasite - CH1 [Ah]","Süre - CH1 [s]"}), "Single-channel XLSX contains exactly the six displayed measurement fields");
            Check(ExportChecks.Cell(path,1,"A2")=="12" && ExportChecks.Cell(path,1,"E2")=="" && ExportChecks.Cell(path,1,"F2")=="0", "XLSX values are numeric with empty unavailable capacity");
            recording.Reset(2); Check(!recording.HasData && recording.Count == 0, "Starting a new recording clears all previous measurements");
            recording.Append(2, new MeasurementSample { Voltage = 24, Current = 2, Power = 48, Resistance = 12 }, 0.1234, 0.3);
            string dual=Path.Combine(folder,"recording-dual.xlsx"); recording.SaveTo(dual);
            Check(ExportChecks.RowCount(dual,1)==1 && ExportChecks.RowCount(dual,2)==2 && ExportChecks.Cell(dual,2,"A2")=="24", "Dual-channel export uses separate sheets without duplicating the other channel");
        }
        File.Delete(path);
    }
    private static void AxisDragging(string folder)
    {
        using (ChartPanel chart = new ChartPanel { Size = new Size(600, 360), Y2Quantity = PlotQuantity.Power })
        {
            chart.CreateControl();
            Action<string, MouseEventArgs> mouse = (method, args) => typeof(ChartPanel).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(chart, new object[] { args });
            MeasurementSample sample = new MeasurementSample { Current = 1, Voltage = 5, Power = 10 };
            chart.SetSamples(new[] { sample }); Rectangle plot = chart.PlotBounds;
            double y1 = chart.VisibleY1Range.Maximum, y2 = chart.VisibleY2Range.Maximum;
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Left, plot.Top, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Left, plot.Top + 120, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Left, plot.Top + 120, 0));
            Check(chart.IsYAxisFixed(false) && Math.Abs(chart.VisibleY1Range.Maximum - (y1 + 3.0)) < 1e-8, "Dragging the upper Y1 handle adjusts and fixes its maximum");
            Check(!chart.IsYAxisFixed(true) && chart.VisibleY2Range.Maximum == y2 && !chart.Capture, "Y2 stays automatic and pointer capture is released");
            sample.Voltage = 8; sample.Power = 100; chart.SetSamples(new[] { sample });
            Check(chart.VisibleY1Range.Maximum == (y1 + 3.0) && chart.VisibleY2Range.Maximum > y2, "Live data preserves fixed Y1 while automatic Y2 changes");
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Right, plot.Top, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Right, plot.Top - 60, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Right, plot.Top - 60, 0));
            Check(chart.IsYAxisFixed(true) && chart.VisibleY2Range.Maximum < 150 && chart.VisibleY1Range.Maximum == (y1 + 3.0), "Y2 handle adjusts independently of fixed Y1");
            double fixedY2 = chart.VisibleY2Range.Maximum;
            chart.SaveImage(Path.Combine(folder, "grafik-sabit-y-eksenleri.png"));
            mouse("OnMouseDoubleClick", new MouseEventArgs(MouseButtons.Left, 2, plot.Left - 20, plot.Top, 0));
            Check(!chart.IsYAxisFixed(false) && chart.IsYAxisFixed(true), "Double-clicking Y1 upper label restores only Y1 automatic mode");
            sample.Voltage = 40; sample.Power = 200; chart.SetSamples(new[] { sample }); chart.ResetDataView();
            Check(chart.VisibleY1Range.Maximum >= 40 && chart.VisibleY2Range.Maximum == fixedY2, "Data reset preserves the manually fixed other axis");
            chart.Y1Quantity = PlotQuantity.Current; Check(chart.VisibleY2Range.Maximum == fixedY2, "Changing Y1 quantity preserves manual Y2");
            chart.Y2Quantity = PlotQuantity.Resistance; Check(!chart.IsYAxisFixed(true), "Changing an axis quantity resets its old unit-specific limit");
            chart.SetYMaximum(false, 20); chart.SetYMaximum(true, 100);
            ((ToolStripMenuItem)chart.ContextMenuStrip.Items[0]).PerformClick();
            Check(!chart.IsYAxisFixed(false) && !chart.IsYAxisFixed(true) && chart.VisibleY1Range.Minimum == 0, "Full reset restores automatic Y scales with zero baselines");
            chart.SetYMaximum(false, 20); PlotRange originalX = chart.VisibleXRange;
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Right, plot.Bottom, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Right + 120, plot.Bottom, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Right + 120, plot.Bottom, 0));
            Check(chart.IsXAxisFixed && chart.VisibleXRange.Maximum > originalX.Maximum && chart.VisibleY1Range.Maximum == 20, "Dragging X upper endpoint changes X range without changing Y");
            PlotRange fixedX = chart.VisibleXRange; sample.Current = 5; chart.SetSamples(new[] { sample }); chart.ResetDataView();
            Check(chart.VisibleXRange.Minimum == fixedX.Minimum && chart.VisibleXRange.Maximum == fixedX.Maximum, "Dragged X bounds remain fixed through new data and test-view resets");
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Left, plot.Bottom, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Left + 120, plot.Bottom, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Left + 120, plot.Bottom, 0));
            Check(chart.VisibleXRange.Minimum > fixedX.Minimum && chart.VisibleXRange.Maximum == fixedX.Maximum && !chart.Capture, "X lower endpoint adjusts independently and releases mouse capture");
            sample.Current = (chart.VisibleXRange.Minimum + chart.VisibleXRange.Maximum) / 2; sample.Voltage = 12; sample.Resistance = 10; chart.SetSamples(new[] { sample });
            chart.SaveImage(Path.Combine(folder, "grafik-x-ekseni.png"));
            mouse("OnMouseDoubleClick", new MouseEventArgs(MouseButtons.Left, 2, plot.Right, plot.Bottom, 0));
            Check(!chart.IsXAxisFixed && chart.VisibleY1Range.Maximum == 20, "Double-clicking X handle restores automatic X without changing fixed Y");

        }
    }
    private static void PanAndHollowMarkers(string folder)
    {
        using (ChartPanel chart = new ChartPanel { Size = new Size(640, 400), Y2Quantity = PlotQuantity.Power, LineThickness = 4 })
        {
            chart.CreateControl(); MeasurementSample sample = new MeasurementSample { Current = 1, Voltage = 5, Power = 10 };
            chart.SetSamples(new[] { sample });
            using (Bitmap bitmap = new Bitmap(chart.Width, chart.Height))
            {
                chart.DrawToBitmap(bitmap, new Rectangle(Point.Empty, chart.Size));
                Point circle = Point.Round(chart.PointFor(sample, false).Value), triangle = Point.Round(chart.PointFor(sample, true).Value);
                Check(bitmap.GetPixel(circle.X, circle.Y).ToArgb() == UiTheme.Plot.ToArgb() && bitmap.GetPixel(triangle.X, triangle.Y).ToArgb() == UiTheme.Plot.ToArgb(), "Both thick-line marker shapes have empty centers");
                bitmap.Save(Path.Combine(folder, "grafik-bos-isaretciler.png"));
            }
            Action<string, MouseEventArgs> mouse = (method, args) => typeof(ChartPanel).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(chart, new object[] { args });
            Rectangle plot = chart.PlotBounds; Point center = new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2); PlotRange x = chart.VisibleXRange;
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Right, 1, center.X, center.Y, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Right, 0, center.X + 40, center.Y + 30, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, center.X + 40, center.Y + 30, 0));
            Check(chart.VisibleXRange.Minimum < x.Minimum && chart.VisibleY1Range.Minimum > 0 && chart.VisibleY2Range.Minimum > 0 && !chart.Capture, "Right-button drag pans X and both Y ranges and releases capture");
            System.ComponentModel.CancelEventArgs opening = new System.ComponentModel.CancelEventArgs();
            typeof(ContextMenuStrip).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(chart.ContextMenuStrip, new object[] { opening });
            Check(opening.Cancel, "Dragging suppresses the right-click menu");
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Right, 1, center.X, center.Y, 0)); mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, center.X, center.Y, 0));
            opening = new System.ComponentModel.CancelEventArgs(); typeof(ContextMenuStrip).GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(chart.ContextMenuStrip, new object[] { opening });
            Check(!opening.Cancel, "A stationary right click still opens the graph menu");
            ((ToolStripMenuItem)chart.ContextMenuStrip.Items[0]).PerformClick();
            Check(!chart.IsXAxisFixed && chart.VisibleY1Range.Minimum == 0 && chart.VisibleY2Range.Minimum == 0, "Reset restores automatic axes and zero Y origins after pan");
        }
    }
    private static T FrameField<T>(MainForm form, string name) { return (T)typeof(WindowFrame).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form); }
    private static void PreferencesThemeAndLanguage(string folder)
    {
        string path = Path.Combine(folder, "preferences-check.ini");
        UserPreferences preferences = new UserPreferences(path) { Port = DemoPort.DualName, Baud = 57600, Dark = false, English = false }; preferences.Save();
        try
        {
            SerialConnection service = new SerialConnection();
            using (MainForm form = new MainForm(service, () => new string[0], new UserPreferences(path)))
            {
                Field<System.Windows.Forms.Timer>(form, "monitor").Stop(); form.Show(); Application.DoEvents();
                Check(!service.IsOpen && (string)Field<ComboBox>(form, "ports").SelectedItem == DemoPort.DualName, "Saved device is restored without connecting despite the stale saved baud");
                ThemeSwitch toggle = FrameField<ThemeSwitch>(form, "ThemeToggle");
                Action<string, MouseEventArgs> mouse = (method, args) => typeof(ThemeSwitch).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(toggle, new object[] { args });
                mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 7, 12, 0)); mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 45, 12, 0)); mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 45, 12, 0));
                Check(toggle.Checked && UiTheme.Dark && Field<ChartPanel>(form, "chart").BackColor.R < 50, "Caption slider switches the whole graph to dark theme");
                FrameField<ComboBox>(form, "LanguagePicker").SelectedItem = "EN";
                Check(Field<Button>(form, "connect").Text == "Connect" && ChannelField<Button>(form, 1, "loadStart").Text == "Start" && ChannelField<GroupBox>(form, 1, "loadGroup").Text == "Classical Tests · CH1", "English translates connection controls and test editors");
                Check(Field<ComboBox>(form, "xAxis").SelectedItem.ToString() == "Current [A]" && Field<ChartPanel>(form, "chart").ContextMenuStrip.Items[0].Text == "Reset", "English also translates plot quantities and graph menu");
                Check(Field<Label>(form, "status").Text.Contains("Baud rate must be 115200.") && Field<Label>(form, "status").ForeColor == Color.FromArgb(207,65,65), "Baud warning remains red and translates in dark English UI");
                Field<Button>(form, "connect").PerformClick(); WaitUi(form); Tick(form);
                Label status = Field<Label>(form, "status"), channels = Field<Label>(form, "channelStatus");
                Check(status.Parent == channels.Parent && !channels.Visible && channels.Text == "" && !status.Text.Contains("UNI-TREND") && !status.Text.Contains("DC elektronik"), "Idle ready messages are absent and connection text has no redundant type/manufacturer");
                Field<RadioButton>(form, "batteryChoice").Checked = true;
                foreach (string quantity in new[] { "Time [s]", "Voltage [V]", "Current [A]", "Power [W]" })
                {
                    Field<ComboBox>(form, "xAxis").SelectedItem = quantity; Field<ComboBox>(form, "y1Axis").SelectedItem = quantity; Tick(form);
                    Check(Field<ChartPanel>(form, "chart").SampleCount == 0 && !Field<MeasurementRecording>(form, "recording").HasData, "No quantity can create plot/CSV data before Start");
                }
                Field<RadioButton>(form, "loadChoice").Checked = true; ChannelField<RadioButton>(form, 1, "sweepChoice").Checked = true;
                ChannelField<NumericUpDown>(form, 1, "loadCurrent").Value = 0.5m; ChannelField<NumericUpDown>(form, 1, "loadStep").Value = 0.1m;
                ChannelField<Button>(form, 1, "loadStart").PerformClick(); WaitUi(form);
                LoadTestController controller = Field<LoadTestController>(form, "testController"); PumpUntil(() => controller.Completion(1).IsCompleted); Application.DoEvents();
                Check(controller.State(1).CapacityAh > 0 && !Field<Label[]>(form, "readings")[4].Text.Contains("—"), "Classical sweep capacity is populated in meters");
                Check(Field<Button>(form, "dataSave").Enabled && Field<Button>(form, "dataSave").ForeColor == UiTheme.Ink, "Available CSV export is visibly enabled in dark theme");
                string book = Path.Combine(folder, "demo-dark-en-data.xlsx"); Field<MeasurementRecording>(form, "recording").SaveTo(book); int last=ExportChecks.RowCount(book,1);
                Check(Double.Parse(ExportChecks.Cell(book,1,"E"+last),System.Globalization.CultureInfo.InvariantCulture)>0 && Double.Parse(ExportChecks.Cell(book,1,"F"+last),System.Globalization.CultureInfo.InvariantCulture)>0, "English UI exports numeric capacity and elapsed time in the correct channel sheet");
                form.ClientSize = new Size(1340, 950); Save(form, Path.Combine(folder, "arayuz-dark-en.png"));
                FrameField<ComboBox>(form, "LanguagePicker").SelectedItem = "TR"; toggle.Checked = false; Application.DoEvents();
                Check(Field<Button>(form, "connect").Text == "Bağlan" && !UiTheme.Dark, "Language and theme can switch back immediately");
                Save(form, Path.Combine(folder, "arayuz-light-tr.png"));
                toggle.Checked = true; FrameField<ComboBox>(form, "LanguagePicker").SelectedItem = "EN";
                form.Close(); PumpUntil(() => form.IsDisposed);
            }
            UserPreferences restored = new UserPreferences(path);
            Check(restored.Dark && restored.English && restored.Port == DemoPort.DualName && restored.Baud == 115200, "Theme, language, selected device and required baud persist to disk");
            using (MainForm form = new MainForm(new SerialConnection(), () => new string[0], restored))
            {
                Field<System.Windows.Forms.Timer>(form, "monitor").Stop(); form.Show(); Application.DoEvents();
                Check(FrameField<ThemeSwitch>(form, "ThemeToggle").Checked && FrameField<ComboBox>(form, "LanguagePicker").SelectedItem.ToString() == "EN" && Field<Button>(form, "connect").Enabled && form.Text.EndsWith("Disconnected"), "Reopening restores preferences while staying disconnected");
                form.Close(); PumpUntil(() => form.IsDisposed);
            }
        }
        finally { I18n.SetLanguage(false); UiTheme.Dark = false; File.Delete(path); }
    }
    private static void RecentUiRegressions(string folder)
    {
        foreach (decimal step in new[] { 0.01m, 0.1m, 0.2m })
        {
            ProtocolPort port = new ProtocolPort { StaleSamplesPerChange=2, OvershootSamplesPerChange=1, MeasurementFailuresRemaining=2, PowerBias=0.137 };
            SerialConnection cachedService = new SerialConnection((n,b)=>port);
            using (MainForm form = new MainForm(cachedService, ()=>new[] {"COM99"}))
            {
                Field<System.Windows.Forms.Timer>(form,"monitor").Stop(); form.Show(); Application.DoEvents();
                Field<ComboBox>(form,"ports").SelectedItem="COM99";
                Field<Button>(form,"connect").PerformClick(); WaitUi(form);
                LoadTestController controller = Field<LoadTestController>(form,"testController");
                foreach (int channel in new[] {1,2})
                {
                    Field<ChannelSwitch>(form,"channels").SelectedIndex=channel-1;
                    ChannelField<RadioButton>(form,channel,"sweepChoice").Checked=true;
                    ChannelField<NumericUpDown>(form,channel,"loadCurrent").Value=step*5;
                    ChannelField<NumericUpDown>(form,channel,"loadStep").Value=step;
                    Field<ComboBox>(form,"y2Axis").SelectedItem="Güç [W]";
                    ChannelField<Button>(form,channel,"loadStart").PerformClick(); WaitUi(form);
                    PumpUntil(()=>controller.Completion(channel).IsCompleted); Application.DoEvents();
                    List<MeasurementSample> trace=Field<Dictionary<int,List<MeasurementSample>>>(form,"history")[channel];
                    ChartPanel graph=Field<ChartPanel>(form,"chart");
                    double[] expected=Enumerable.Range(0,6).Select(i=>(double)(step*i)).ToArray();
                    Check(controller.State(channel).Error==null && trace.Count==6 && trace.Select(t=>t.Current).SequenceEqual(expected), "CH"+channel+" records actual "+step+"A steps without missing points after old, overshot and timed-out responses");
                    Check(graph.XQuantity==PlotQuantity.Current && graph.Y2Quantity==PlotQuantity.Power && port.OnSamples[channel]==20, "X current and Y2 power stay measured; each step is reread in place rather than advanced prematurely");
                    float[] positions=trace.Select(t=>graph.PointFor(t,false).Value.X).ToArray();
                    double spacing=positions[1]-positions[0];
                    Check(positions.Zip(positions.Skip(1),(c,d)=>Math.Abs((d-c)-spacing)).All(d=>d<0.01), "Measured-current graph retains the missing second step on CH"+channel);
                    Check(trace.Select(t=>t.Power).Zip(expected,(w,c)=>Math.Abs(w-(12*c+0.137))).All(d=>d<1e-8), "Y2 retains the device power offset without calculating voltage times current");
                    Check(graph.HitTest(Point.Round(graph.PointFor(trace[2],true).Value)).Secondary, "Actual Y2 power point can be inspected");
                    foreach (ComboBox axis in new[] {Field<ComboBox>(form,"xAxis"),Field<ComboBox>(form,"y1Axis"),Field<ComboBox>(form,"y2Axis")})
                        Check(!axis.Items.Cast<string>().Any(t=>t.Contains("Referans") || t.Contains("Ölçülen")), "All reference and duplicate measured-power choices are removed");
                    string book=Path.Combine(folder,"measured-step-"+step.ToString(System.Globalization.CultureInfo.InvariantCulture)+"-ch"+channel+".xlsx");
                    Field<MeasurementRecording>(form,"recording").SaveTo(book);
                    Check(ExportChecks.RowCount(book,channel)==7 && Double.Parse(ExportChecks.Cell(book,channel,"B4"),System.Globalization.CultureInfo.InvariantCulture)==(double)(step*2) && Math.Abs(Double.Parse(ExportChecks.Cell(book,channel,"C4"),System.Globalization.CultureInfo.InvariantCulture)-(12*(double)(step*2)+0.137))<1e-8, "Each channel sheet stores accepted real current and raw power without reference replacements");
                    Save(form,Path.Combine(folder,"yukleme-gercek-"+step.ToString(System.Globalization.CultureInfo.InvariantCulture)+"-ch"+channel+".png"));
                }
                form.Close(); PumpUntil(()=>form.IsDisposed);
            }
        }
        using (ChartPanel axisChart = new ChartPanel { Size = new Size(640,400) })
        {
            Point center = new Point(axisChart.PlotBounds.Left+100,axisChart.PlotBounds.Top+100);
            foreach (PlotQuantity quantity in new[] { PlotQuantity.Voltage,PlotQuantity.Current,PlotQuantity.Power,PlotQuantity.Resistance,PlotQuantity.Time })
            {
                axisChart.XQuantity=quantity; axisChart.Y1Quantity=quantity; axisChart.Y2Quantity=quantity;
                axisChart.SetXRange(0,10); axisChart.SetYMaximum(false,20); axisChart.SetYMaximum(true,30);
                axisChart.ZoomAt(center,120,false); axisChart.ZoomAt(center,120,true);
                Check(Math.Abs((axisChart.VisibleXRange.Maximum-axisChart.VisibleXRange.Minimum)-9.9)<1e-8 && Math.Abs(axisChart.VisibleY1Range.Maximum-19.9)<1e-8 && Math.Abs(axisChart.VisibleY2Range.Maximum-29.9)<1e-8, "Wheel edits X/Y in tenths for " + quantity);
            }
            axisChart.XQuantity=PlotQuantity.Current; axisChart.Y1Quantity=PlotQuantity.Voltage; axisChart.Y2Quantity=PlotQuantity.None;
            axisChart.ResetView(); axisChart.ExpectedCurrentMaximum=1.22;
            axisChart.SetSamples(new[]{new MeasurementSample{Current=0,Voltage=12}}); double planned=axisChart.VisibleXRange.Maximum;
            var early = new MeasurementSample{Current=1.05,Voltage=12}; axisChart.SetSamples(new[]{early}); float pixel=axisChart.PointFor(early,false).Value.X;
            axisChart.SetSamples(new[]{early,new MeasurementSample{Current=1.21,Voltage=12}});
            Check(axisChart.VisibleXRange.Maximum==planned && axisChart.PointFor(early,false).Value.X==pixel, "Fine-step updates do not rescale or move previous current points");
            axisChart.SetXRange(0,2); axisChart.SetSamples(new[]{early}); Check(axisChart.VisibleXRange.Maximum==2, "Manual scale overrides planned sweep scale");
            axisChart.ResetXAxis(); Check(axisChart.VisibleXRange.Maximum==planned, "Automatic reset restores target-based current scale");
        }
        using (ThemeRadioButton radio = new ThemeRadioButton { Size = new Size(140, 24), Text = "Classical Tests" })
        using (Bitmap dirty = new Bitmap(140, 24))
        using (Bitmap clean = new Bitmap(140, 24))
        {
            MethodInfo paint = typeof(ThemeRadioButton).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (bool dark in new[] { false, true })
            {
                UiTheme.Dark = dark;
                using (Graphics g = Graphics.FromImage(dirty))
                {
                    g.Clear(Color.Magenta);
                    foreach (string label in new[] { "Classical Tests", "Klasik Testler", "Battery Test", "Batarya Testi" })
                    {
                        radio.Text = label; paint.Invoke(radio, new object[] { new PaintEventArgs(g, radio.ClientRectangle) });
                    }
                }
                using (Graphics g = Graphics.FromImage(clean))
                {
                    g.Clear(Color.Lime); paint.Invoke(radio, new object[] { new PaintEventArgs(g, radio.ClientRectangle) });
                }
                bool identical = true;
                for (int x = 0; x < 140; x++) for (int y = 0; y < 24; y++) if (dirty.GetPixel(x, y) != clean.GetPixel(x, y)) identical = false;
                Check(identical, "Repeated radio label painting clears all previous text in both themes");
            }
            UiTheme.Dark = false;
        }
        using (ChartPanel chart = new ChartPanel { Size = new Size(640, 400), XQuantity = PlotQuantity.Power, Y1Quantity = PlotQuantity.Time, Y2Quantity = PlotQuantity.Resistance })
        {
            chart.CreateControl(); chart.SetXRange(0, 1000); chart.SetYMaximum(false, 200); chart.SetYMaximum(true, 300);
            Rectangle plot = chart.PlotBounds;
            Action<string, MouseEventArgs> mouse = (method, args) => typeof(ChartPanel).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(chart, new object[] { args });
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Left, plot.Top, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Left, plot.Top + 4, 0));
            Check(Math.Abs(chart.VisibleY1Range.Maximum - 200.1) < 1e-8, "Large Y scales advance exactly 0.1 per drag step");
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Left, plot.Top + 8, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Left, plot.Top + 8, 0));
            Check(Math.Abs(chart.VisibleY1Range.Maximum - 200.2) < 1e-8, "Successive Y drag steps do not accelerate with scale size");
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Right, plot.Top, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Right, plot.Top - 4, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Right, plot.Top - 4, 0));
            Check(Math.Abs(chart.VisibleY2Range.Maximum - 299.9) < 1e-8, "Secondary Y drag decreases by exactly 0.1");
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Right, plot.Bottom, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Right + 4, plot.Bottom, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Right + 4, plot.Bottom, 0));
            Check(Math.Abs(chart.VisibleXRange.Maximum - 1000.1) < 1e-8, "Large X scales advance exactly 0.1 per drag step");
            mouse("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, plot.Left, plot.Bottom, 0));
            mouse("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, plot.Left + 4, plot.Bottom, 0));
            mouse("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, plot.Left + 4, plot.Bottom, 0));
            Check(Math.Abs(chart.VisibleXRange.Minimum - 0.1) < 1e-8, "X minimum also advances in tenth-unit steps");
        }
        SerialConnection service = new SerialConnection();
        using (MainForm form = new MainForm(service, () => new string[0]))
        {
            Field<System.Windows.Forms.Timer>(form, "monitor").Stop(); form.Show(); Application.DoEvents();
            ThemeSwitch toggle = FrameField<ThemeSwitch>(form, "ThemeToggle");
            Check(toggle.StateText == "Açık", "Light theme switch uses a text label rather than a sun icon");
            Check(Field<Label>(form, "channelStatus").Text == "" && Field<Label[]>(form, "readings")[5].Text == "0,0 s", "Startup has neither ready status nor running test time");
            GroupBox idleGroup = ChannelField<GroupBox>(form, 1, "loadGroup");
            Check(idleGroup.Enabled && !ChannelField<Button>(form, 1, "loadStart").Enabled && !ChannelField<FlexibleNumericUpDown>(form, 1, "loadCurrent").InputEnabled, "Disconnected labels stay enabled and readable while editing and Start remain locked"); FieldLook(form, false);
            Check(idleGroup.PointToScreen(new Point(0, idleGroup.Height)).Y <= Field<AnalogGauge>(form, "voltageGauge").PointToScreen(Point.Empty).Y, "Startup frame fits above gauges without clipping");
            Check(((ThemeComboBox)ChannelField<ComboBox>(form, 1, "loadMode")).AlignRight && ChannelField<NumericUpDown>(form, 1, "stepMilliseconds").Minimum == 50, "Mode text is right aligned and step editor starts at 50ms");
            Field<Button>(form, "logToggle").PerformClick();
            Check(Field<TrafficLog>(form, "log").BackColor == UiTheme.Plot && Field<Panel>(form, "logPanel").BackColor == UiTheme.Panel, "Light communication log follows theme colors");
            Save(form, Path.Combine(folder, "acilis-acik-duzeltilmis.png"));
            toggle.Checked = true;
            Check(Field<TrafficLog>(form, "log").BackColor == UiTheme.Plot && idleGroup.Enabled && idleGroup.ForeColor == UiTheme.Ink, "Dark disconnected group and log use readable theme colors");
            Check(Field<Label>(form, "status").ForeColor == Color.FromArgb(207,65,65) && Field<Label>(form, "status").Text.Contains("115200"), "Dark theme preserves the disconnected baud warning");
            Save(form, Path.Combine(folder, "acilis-koyu-duzeltilmis.png"));
            toggle.Checked = false; Field<Button>(form, "logToggle").PerformClick();
            Field<ComboBox>(form, "ports").SelectedItem = DemoPort.SingleName; Field<Button>(form, "connect").PerformClick(); WaitUi(form); Tick(form); Tick(form);
            Check(Field<Label[]>(form, "readings")[5].Text == "0,0 s", "Idle connection polling never starts the test timer");
            toggle.Checked = true; Check(toggle.StateText == "Koyu", "Dark theme switch uses Koyu text");
            ChannelField<Button>(form, 1, "loadStart").PerformClick(); WaitUi(form);
            LoadTestController controller = Field<LoadTestController>(form, "testController"); PumpUntil(() => controller.State(1).ElapsedSeconds >= 0.2);
            RadioButton radio = ChannelField<RadioButton>(form, 1, "constantChoice");
            using (Bitmap bitmap = new Bitmap(radio.Width, radio.Height))
            {
                radio.DrawToBitmap(bitmap, new Rectangle(Point.Empty, radio.Size)); int visible = 0;
                for (int y = 0; y < bitmap.Height; y++) for (int x = 18; x < bitmap.Width; x++) { Color color = bitmap.GetPixel(x, y); if (color.R > 110 && color.G > 110 && color.B > 110) visible++; }
                Check(!radio.Enabled && visible > 10, "Disabled radio text remains readable in dark running-test view");
            }
            FlexibleNumericUpDown level = ChannelField<FlexibleNumericUpDown>(form, 1, "loadCurrent"); decimal reference = level.Value;
            level.UpButton(); level.DownButton();
            Check(level.ReadOnly && level.Value == reference && level.ForeColor == UiTheme.LockedInk && level.BackColor == UiTheme.Disabled, "Locked numeric controls are readable and cannot change via spinner");
            Save(form, Path.Combine(folder, "duzeltme-koyu-calisiyor.png"));
            ChannelField<Button>(form, 1, "loadStop").PerformClick(); WaitUi(form); string duration = Field<Label[]>(form, "readings")[5].Text; Tick(form); Tick(form);
            Check(duration != "0,0 s" && Field<Label[]>(form, "readings")[5].Text == duration, "Test time starts with the test and freezes on stop");
            ChannelField<RadioButton>(form, 1, "sweepChoice").Checked = true; ChannelField<NumericUpDown>(form, 1, "loadCurrent").Value = 0.3m;
            ChartPanel graph = Field<ChartPanel>(form, "chart"); graph.SetXRange(2, 3); graph.SetYMaximum(false, 100);
            ChannelField<Button>(form, 1, "loadStart").PerformClick(); WaitUi(form);
            Check(!graph.IsXAxisFixed && !graph.IsYAxisFixed(false) && graph.VisibleXRange.Minimum == 0 && graph.VisibleY1Range.Minimum == 0, "New test clears old manual views and starts axes from zero");
            PumpUntil(() => controller.Completion(1).IsCompleted); Application.DoEvents();
            MeasurementSample first = Field<Dictionary<int, List<MeasurementSample>>>(form, "history")[1][0];
            Check(first.Current == 0 && first.Power == 0 && first.Voltage > 0, "Sweep starts at zero actual current while retaining real source voltage");
            List<MeasurementSample> startupTrace = Field<Dictionary<int, List<MeasurementSample>>>(form, "history")[1];
            Check(startupTrace.Select(t=>t.Current).SequenceEqual(new[] {0.0,0.1,0.2,0.3}), "UI graph retains every actual 0.1A step including 0.2A");
            Check(graph.XQuantity == PlotQuantity.Current && Field<ComboBox>(form, "xAxis").SelectedItem.ToString() == "Akım [A]", "Sweep X uses only measured current");
            foreach (PlotQuantity quantity in new[] { PlotQuantity.Time, PlotQuantity.Current, PlotQuantity.Voltage, PlotQuantity.Power, PlotQuantity.Resistance })
                Check(graph.RangeFor(quantity).Minimum == 0, "Automatic " + quantity + " axis starts from zero");
            Button maximum = FrameField<Button>(form, "maximize"), minimum = FrameField<Button>(form, "minimize");
            maximum.PerformClick(); Application.DoEvents(); Check(form.WindowState == FormWindowState.Maximized, "Caption maximize action works");
            maximum.PerformClick(); Application.DoEvents(); Check(form.WindowState == FormWindowState.Normal, "Caption restore action works");
            minimum.PerformClick(); Application.DoEvents(); Check(form.WindowState == FormWindowState.Minimized, "Caption minimize action works");
            form.WindowState = FormWindowState.Normal; Application.DoEvents(); Check(form.Visible && maximum.Right <= maximum.Parent.ClientSize.Width, "Restored caption buttons stay inside their header");
            Save(form, Path.Combine(folder, "duzeltme-koyu-testsonu.png"));
            toggle.Checked = false; Save(form, Path.Combine(folder, "duzeltme-acik.png"));
            form.Close(); PumpUntil(() => form.IsDisposed);
        }
    }
    private static void NumericInputs()
    {
        System.Globalization.CultureInfo previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            foreach (string name in new[] { "tr-TR", "en-US" })
            {
                Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(name);
                using (FlexibleNumericUpDown numeric = new FlexibleNumericUpDown { Maximum = 100000, DecimalPlaces = 2, Increment = 0.01m })
                {
                    foreach (string text in new[] { "12,34", "12.34" })
                    {
                        numeric.Text = text;
                        Check(numeric.Value == 12.34m, name + " accepts comma and dot as decimal, never thousands");
                    }
                    numeric.Text = "1.234"; Check(numeric.Value == 1.23m, "CR/CP input rounds to hundredths");
                    numeric.Text = "12.34"; numeric.UpButton(); Check(numeric.Value == 12.35m, "Spinner parses dot before incrementing in either locale");
                    numeric.Text = "12,34"; numeric.DownButton(); Check(numeric.Value == 12.33m, "Spinner parses comma before decrementing in either locale");
                    numeric.Text = "1,234.56"; Check(numeric.Value == 12.33m, "Ambiguous mixed separators never become a different setpoint");
                    numeric.DecimalPlaces = 3; numeric.Text = "1,234"; Check(numeric.Value == 1.234m, "CC/CV keeps millesimal values");
                }
            }
        }
        finally { Thread.CurrentThread.CurrentCulture = previous; }
    }
    private static void GaugeAutoscale()
    {
        using (AnalogGauge voltage = new AnalogGauge("V", "V", 20, 150))
        using (AnalogGauge current = new AnalogGauge("A", "A", 5, 40))
        {
            voltage.SetMeasurement(150); current.SetMeasurement(40);
            Check(voltage.Maximum == 150 && current.Maximum == 40, "Analog scales cover supplied 150V and 40A ranges");
            for (int i = 0; i < 4; i++) { voltage.SetMeasurement(1); current.SetMeasurement(0.05); }
            Check(voltage.Maximum < 10 && current.Maximum < 1, "Legacy adaptive API remains available");
            voltage.SetTenStepScale(5); Check(voltage.Maximum == 10, "5V uses 0-10V");
            voltage.SetTenStepScale(12); Check(voltage.Maximum == 20, "12V uses 0-20V");
            voltage.SetMeasurement(12.01); Check(voltage.Maximum == 20, "Minor voltage variation does not change scale");
            current.SetTenStepScale(21); current.SetMeasurement(0.1); Check(current.Maximum == 30, "21A target uses 0-30A despite low measured current");
        }
    }
    private static void DemoEngine()
    {
        double time = 0;
        using (DemoPort demo = new DemoPort(DemoPort.DualName, () => time))
        {
            demo.Open();
            Check(DeviceIdentity.Parse(demo.Query("*IDN?", None)).ChannelCount == 2, "Dual demo identity matches supported device protocol");
            DemoTestSettings load = new DemoTestSettings { CurrentA = 1, CutoffV = 5, DurationSeconds = 600 };
            DemoTestSettings battery = new DemoTestSettings { CurrentA = 0.5, CutoffV = 18, DurationSeconds = 600 };
            demo.StartTest(1, DemoTestMode.Load, load); demo.StartTest(2, DemoTestMode.Battery, battery);
            demo.WriteCommand("CHANnel 2");
            double initialV = MeasurementSample.Parse(demo.Query("MEAS:REAL?", None), time).Voltage;
            time = 20;
            MeasurementSample sample = MeasurementSample.Parse(demo.Query("MEAS:REAL?", None), time);
            Check(sample.Current == 0.5 && sample.Voltage < initialV && Math.Abs(sample.Power - sample.Voltage * sample.Current) < 1e-5, "Battery demo discharges with consistent V/A/W");
            Check(Math.Abs(demo.GetState(2).CapacityAh - 0.5 * 20 / 3600) < 1e-8, "Battery capacity integrates current over elapsed time");
            demo.StopTest(1);
            Check(!demo.GetState(1).IsRunning && demo.GetState(2).IsRunning, "Stopping load on CH1 leaves CH2 battery running");
            demo.WriteCommand("CHANnel 1");
            Check(MeasurementSample.Parse(demo.Query("MEAS:REAL?", None), time).Current == 0, "Stopped demo load has no current");
            time = 250;
            Check(!demo.GetState(2).IsRunning && demo.GetState(2).StopReason == "Kesme gerilimi", "Battery stops at voltage cutoff");
            double delivered = demo.GetState(2).CapacityAh;
            time = 400; Check(demo.GetState(2).CapacityAh == delivered, "Stopped battery capacity remains fixed");
            demo.StartTest(1, DemoTestMode.Load, new DemoTestSettings { CurrentA = 2, CutoffV = 1, DurationSeconds = 10 });
            time = 415;
            Check(!demo.GetState(1).IsRunning && demo.GetState(1).ElapsedSeconds == 10 && demo.GetState(1).StopReason == "Süre sınırı", "Load demo stops exactly at duration");
            demo.StartTest(2, DemoTestMode.Battery, new DemoTestSettings { CurrentA = 1, CutoffV = 0, DurationSeconds = 4 });
            time = 425;
            Check(Math.Abs(demo.GetState(2).CapacityAh - 4.0 / 3600) < 1e-8 && demo.GetState(2).StopReason == "Süre sınırı", "Battery capacity only integrates until time cutoff");
            bool rejected = false;
            try { demo.StartTest(1, DemoTestMode.Load, new DemoTestSettings { CurrentA = 41, CutoffV = 0, DurationSeconds = 10 }); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "Demo current validation");
            demo.Close(); Check(!demo.IsOpen, "Demo disconnect releases state");
        }
    }
    private static async Task DemoService()
    {
        SerialConnection connection = new SerialConnection();
        await connection.ConnectAsync(DemoPort.SingleName, 115200, None);
        Check(connection.IsDemo && connection.Identity.Model == "UTL8211+", "Production service connects to built-in single demo without a COM driver");
        await connection.StartDemoTestAsync(1, DemoTestMode.Load, DemoTestSettings.Default(1, DemoTestMode.Load));
        Check((await connection.ReadMeasurementAsync(1, 0, None)).Current > 0, "Production demo sends measurement data through normal read path");
        await connection.StopDemoTestAsync(1);
        Check((await connection.ReadMeasurementAsync(1, 1, None)).Current == 0, "Production demo stop updates measurement");
        await Reject<ArgumentOutOfRangeException>(async () => { await connection.ReadMeasurementAsync(2, 0, None); }, "Single demo rejects channel two");
        await connection.DisconnectAsync(); Check(!connection.IsDemo && !connection.IsOpen, "Demo connection clears cleanly");
        int factories = 0;
        connection = new SerialConnection((n, b) => { factories++; return new FakePort(); });
        Check(!await connection.AutoConnectAsync(new[] { "---", DemoPort.SingleName, DemoPort.DualName }, 115200, null, None) && factories == 0, "Automatic COM scanning excludes placeholder and demos");
        await connection.ConnectAsync("COM99", 115200, None);
        await Reject<InvalidOperationException>(() => connection.StartDemoTestAsync(1, DemoTestMode.Load, DemoTestSettings.Default(1, DemoTestMode.Load)), "Demo test controls cannot affect hardware transport");
        await connection.DisconnectAsync();
    }
    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control control in parent.Controls) { yield return control; foreach (Control nested in Descendants(control)) yield return nested; }
    }
    private static void WaitUi(MainForm form) { PumpUntil(() => !Field<bool>(form, "busy") && !Field<bool>(form, "checking")); Application.DoEvents(); }
    private static DemoTestState DemoState(SerialConnection connection, int channel)
    {
        Task<DemoTestState> task = connection.DemoStateAsync(channel); PumpUntil(() => task.IsCompleted); return task.GetAwaiter().GetResult();
    }
    private static void DualChannelUi(string folder)
    {
        SerialConnection service = new SerialConnection();
        using (MainForm form = new MainForm(service, () => new string[0]))
        {
            Field<System.Windows.Forms.Timer>(form, "monitor").Stop(); form.Show(); Application.DoEvents();
            Field<ComboBox>(form, "ports").SelectedItem = DemoPort.DualName; Field<Button>(form, "connect").PerformClick(); WaitUi(form); Check(form.Size == new Size(1100, 728), "Window opens compact at 1100 x 728 and stays there when a two-channel device connects");
            Dictionary<int, ChannelTestPanel> panels = Field<Dictionary<int, ChannelTestPanel>>(form, "channelTests");
            Check(panels[1].Visible && panels[2].Visible && ChannelField<GroupBox>(form, 1, "loadGroup").Visible && ChannelField<GroupBox>(form, 2, "loadGroup").Visible, "Both channel settings are visible together for a dual-channel device");
            Check(Field<Control>(form, "secondMeasurements").Visible && Field<TableLayoutPanel>(form, "dashboard").RowStyles[1].Height == 128, "Dual device exposes two digital measurement rows");
            ChannelField<RadioButton>(form, 1, "sweepChoice").Checked = true;
            ChannelField<NumericUpDown>(form, 1, "loadCurrent").Value = 0.5m; ChannelField<NumericUpDown>(form, 1, "loadStep").Value = 0.1m;
            ChannelField<NumericUpDown>(form, 2, "loadCurrent").Value = 0.4m; ChannelField<NumericUpDown>(form, 2, "loadCutoff").Value = 18;
            ChannelSwitch graphChannel = Field<ChannelSwitch>(form,"channels"); graphChannel.SelectedIndex = 1;
            LoadTestController controller = Field<LoadTestController>(form, "testController");
            ChannelField<Button>(form, 1, "loadStart").PerformClick(); WaitUi(form);
            Check(controller.IsRunning(1) && !controller.IsRunning(2) && graphChannel.SelectedIndex == 0, "CH1 sweep selects CH1");
            ChannelField<Button>(form, 2, "loadStart").PerformClick(); WaitUi(form);
            PumpUntil(() => controller.Completion(1).IsCompleted && controller.State(2).ElapsedSeconds >= 0.2);
            Tick(form); Application.DoEvents();
            Check(controller.State(1).OutputOffConfirmed && controller.IsRunning(2), "CH1 sweep completes without stopping CH2 constant load");
            Check(!Field<Label>(form, "channelStatus").Visible && Field<Label>(form, "channelStatus").Text == "", "Channel completion messages are absent from footer");
            MeasurementRecording csv = Field<MeasurementRecording>(form, "recording"); long runningCount = csv.Count;
            PumpUntil(() => csv.Count > runningCount);
            string dualBook = Path.Combine(folder, "demo-cift-kanal-data.xlsx"); csv.SaveTo(dualBook);
            int ch1Rows=ExportChecks.RowCount(dualBook,1), ch2Rows=ExportChecks.RowCount(dualBook,2); long snapshot=csv.Count;
            PumpUntil(()=>csv.Count>snapshot+1); csv.SaveTo(dualBook);
            Check(ExportChecks.RowCount(dualBook,1)==ch1Rows && ExportChecks.RowCount(dualBook,2)>ch2Rows, "After CH1 completes, only the CH2 worksheet continues growing");
            Label[] row1 = Field<Label[]>(form, "readings"), row2 = Field<Label[]>(form, "readings2");
            Check(row1[0].AccessibleName == "GERİLİM - CH1" && row2[0].AccessibleName == "GERİLİM - CH2" && row1[0].Text != row2[0].Text, "Digital rows are distinctly labeled and retain each channel's voltage");
            Check(row1[1].Text == 0.0.ToString("0.000") + " A" && row2[1].Text == 0.4.ToString("0.000") + " A", "Both channels show their live current simultaneously");
            string v1 = row1[0].Text, a1 = row1[1].Text, v2 = row2[0].Text, a2 = row2[1].Text;
            Guid id1 = controller.State(1).Id, id2 = controller.State(2).Id;
            graphChannel.SelectedIndex = 0;
            Check(Field<ChartPanel>(form, "chart").SampleCount == 6, "Graph selector shows the selected channel's six sweep samples");
            Check(row1[0].Text == v1 && row1[1].Text == a1 && row2[0].Text == v2 && row2[1].Text == a2, "Changing graph channel never swaps the measurement rows");
            Check(ChannelField<NumericUpDown>(form, 1, "loadCurrent").Value == 0.5m && ChannelField<NumericUpDown>(form, 2, "loadCurrent").Value == 0.4m && ChannelField<NumericUpDown>(form, 2, "loadCutoff").Value == 18, "Graph selector never changes independent channel settings");
            Check(controller.State(1).Id == id1 && controller.State(2).Id == id2 && controller.IsRunning(2), "Graph selection cannot start, stop or replace a test");
            ChannelField<Button>(form, 2, "loadStop").PerformClick(); WaitUi(form);
            Check(controller.State(2).OutputOffConfirmed && controller.State(1).Id == id1 && graphChannel.SelectedIndex == 0, "CH2 Stop operates CH2 while graph stays on CH1");
            long stoppedCount = csv.Count; Tick(form); Tick(form);
            Check(csv.Count == stoppedCount && Field<Button>(form, "dataSave").Enabled, "All completed tests stop CSV growth while retaining exportable data");
            ChannelField<RadioButton>(form,2,"sweepChoice").Checked=true;
            foreach(int ch in new[]{2,1})
            {
                ChannelField<Button>(form,ch,"loadStart").PerformClick();
                Check(graphChannel.StateText=="CH"+ch,"Graph follows the latest sweep start");
                PumpUntil(()=>controller.Completion(ch).IsCompleted); Application.DoEvents();
            }
            ChannelField<RadioButton>(form,2,"constantChoice").Checked=true;
            Field<ComboBox>(form, "y2Axis").SelectedItem = "Güç [W]";
            form.ClientSize = new Size(1340, 1040); Application.DoEvents(); Save(form, Path.Combine(folder, "demo-cift-kanal-ayarlar.png"));
            Field<Button>(form, "logToggle").PerformClick(); form.Size = new Size(form.MinimumSize.Width, Field<int>(form, "fullHeight")); Application.DoEvents();
            ScrollableControl sidebar = (ScrollableControl)Field<Panel>(form, "sidebarContent").Parent;
            Panel secondGauge = Field<Panel>(form, "secondGaugePanel");
            Check(!sidebar.AutoScroll && !sidebar.VerticalScroll.Visible && secondGauge.PointToScreen(new Point(0, secondGauge.Height)).Y <= sidebar.PointToScreen(new Point(0, sidebar.ClientSize.Height)).Y, "Full layout height fits both channels' indicators without sidebar scrolling"); Save(form, Path.Combine(folder, "demo-cift-kanal-kucuk.png"));
            Field<RadioButton>(form, "batteryChoice").Checked = true;
            Check(panels[1].BatterySelected && panels[2].BatterySelected && ChannelField<GroupBox>(form, 1, "batteryGroup").Visible && ChannelField<GroupBox>(form, 2, "batteryGroup").Visible, "Battery view exposes both idle channel editors");
            ChannelField<NumericUpDown>(form, 1, "batteryCurrent").Value = 0.6m; ChannelField<NumericUpDown>(form, 2, "batteryCurrent").Value = 0.8m;
            ChannelField<RadioButton>(form, 1, "timeCutoffChoice").Checked = true; ChannelField<RadioButton>(form, 2, "timeCutoffChoice").Checked = true;
            ChannelField<Button>(form, 2, "batteryStart").PerformClick(); WaitUi(form);
            Check(controller.IsRunning(2) && !controller.IsRunning(1) && panels[1].CurrentPlan.CurrentA == 0.6m && panels[2].CurrentPlan.CurrentA == 0.8m, "Battery parameters and Start are independent per channel");
            ChannelField<Button>(form, 1, "batteryStart").PerformClick(); WaitUi(form);
            PumpUntil(() => controller.State(1).ElapsedSeconds >= 0.2 && controller.State(2).ElapsedSeconds >= 0.2);
            ChannelField<Button>(form, 1, "batteryStop").PerformClick(); WaitUi(form);
            Check(controller.State(1).OutputOffConfirmed && controller.IsRunning(2), "Stopping CH1 battery leaves CH2 battery running");
            ChannelField<Button>(form, 2, "batteryStop").PerformClick(); WaitUi(form);
            Check(controller.State(2).OutputOffConfirmed, "CH2 battery Stop confirms its own output OFF");
            Field<Button>(form, "disconnect").PerformClick(); WaitUi(form);
            Field<ComboBox>(form, "ports").SelectedItem = DemoPort.SingleName; Field<Button>(form, "connect").PerformClick(); WaitUi(form);
            Check(!panels[2].Visible && !Field<Control>(form, "secondMeasurements").Visible && !graphChannel.Enabled && graphChannel.StateText == "CH1", "Single-channel identity hides the second editor and second measurement row");
            string[] currentBoxes = { "loadCurrent", "loadStep", "batteryCurrent" };
            Check(currentBoxes.All(n => ChannelField<NumericUpDown>(form, 1, n).Maximum == 40), "UTL8211+ current boxes allow 40 A");
            ChannelField<RadioButton>(form, 1, "constantChoice").Checked = true;
            ComboBox singleMode = ChannelField<ComboBox>(form, 1, "loadMode");
            singleMode.SelectedItem = LoadMode.CP; Check(ChannelField<NumericUpDown>(form, 1, "loadCurrent").Maximum == 400, "UTL8211+ power box allows 400 W");
            ChannelField<NumericUpDown>(form, 1, "loadCurrent").Value = 300; singleMode.SelectedItem = LoadMode.CC;
            foreach (string n in currentBoxes) ChannelField<NumericUpDown>(form, 1, n).Value = 30;
            Field<Button>(form, "disconnect").PerformClick(); WaitUi(form);
            Field<ComboBox>(form, "ports").SelectedItem = DemoPort.DualName; Field<Button>(form, "connect").PerformClick(); WaitUi(form);
            Check(new[] { 1, 2 }.All(ch => currentBoxes.All(n => ChannelField<NumericUpDown>(form, ch, n).Maximum == 20)), "UTL8212+ current boxes stop at 20 A on both channels");
            Check(currentBoxes.All(n => ChannelField<NumericUpDown>(form, 1, n).Value == 20) && panels[1].CurrentPlan.CurrentA == 20, "A 30 A setting drops to 20 A when a UTL8212+ connects");
            ComboBox modeBox = ChannelField<ComboBox>(form, 1, "loadMode");
            modeBox.SelectedItem = LoadMode.CV; Check(ChannelField<NumericUpDown>(form, 1, "loadCurrent").Maximum == 150, "The 20 A limit does not affect CV");
            modeBox.SelectedItem = LoadMode.CP; Check(ChannelField<NumericUpDown>(form, 1, "loadCurrent").Maximum == 200 && ChannelField<NumericUpDown>(form, 1, "loadCurrent").Value == 200, "UTL8212+ power box stops at 200 W and lowers a 300 W setting");
            modeBox.SelectedItem = LoadMode.CR; Check(ChannelField<NumericUpDown>(form, 1, "loadCurrent").Minimum == 0.05m && ChannelField<NumericUpDown>(form, 1, "loadCurrent").Maximum == 7500, "Resistance box follows the 0.05-7500 ohm range");
            modeBox.SelectedItem = LoadMode.CC; Check(ChannelField<NumericUpDown>(form, 1, "loadCurrent").Maximum == 20, "Returning to CC keeps the 20 A limit");
            QuietRefresh(form, "two channels idle"); FieldLook(form, true);
            // A window the user shrank stays shrunk when the two-channel device reconnects.
            form.Size = form.MinimumSize; Application.DoEvents();
            Field<Button>(form, "disconnect").PerformClick(); WaitUi(form); Field<Button>(form, "connect").PerformClick(); WaitUi(form);
            Check(form.Size == form.MinimumSize && !Field<TableLayoutPanel>(form, "gaugesHost").Visible, "Reconnecting keeps the compact window without gauges");
            form.Close(); PumpUntil(() => form.IsDisposed);
        }
    }
    private static void DemoUi(string folder)
    {
        SerialConnection service = new SerialConnection();
        using (MainForm form = new MainForm(service, () => new string[0]))
        {
            Field<System.Windows.Forms.Timer>(form, "monitor").Stop(); form.Show(); Application.DoEvents();
            ComboBox choices = Field<ComboBox>(form, "ports");
            Check((string)choices.SelectedItem == "---" && choices.Items.Contains(DemoPort.SingleName) && choices.Items.Contains(DemoPort.DualName), "Placeholder and both demo choices");
            Check(Field<ChartPanel>(form, "chart").XQuantity == PlotQuantity.Current && Field<ComboBox>(form, "y1Axis").SelectedItem.ToString() == "Gerilim [V]", "Default X current and Y1 voltage");
            Check(Field<PictureBox>(form, "brandLogo").Image.Width == 353, "New user-supplied logo embedded");
            Check(Field<System.Windows.Forms.Timer>(form, "monitor").Interval == 100 && !Field<Button>(form, "dataSave").Enabled, "100ms idle sampling and save disabled without measurements");
            Check(Field<ChartPanel>(form, "chart").ShowSymbols, "Points enabled by default");
            choices.SelectedItem = DemoPort.SingleName; Field<Button>(form, "connect").PerformClick(); WaitUi(form); Tick(form);
            LoadTestController controller = Field<LoadTestController>(form, "testController");
            Check(service.IsDemo && form.Text.Contains("[DEMO]") && Field<Button>(form, "disconnect").BackColor.R > Field<Button>(form, "disconnect").BackColor.G, "Demo connected with red disconnect button");
            double beforeIdle = Field<Dictionary<int, MeasurementSample>>(form, "liveMeasurements")[1].TimeSeconds;
            Stopwatch idleClock = Stopwatch.StartNew(); Field<System.Windows.Forms.Timer>(form, "monitor").Start();
            PumpUntil(() => Field<Dictionary<int, MeasurementSample>>(form, "liveMeasurements")[1].TimeSeconds >= beforeIdle + 0.35, 1500); Field<System.Windows.Forms.Timer>(form, "monitor").Stop();
            Check(idleClock.ElapsedMilliseconds < 1000 && !Field<MeasurementRecording>(form, "recording").HasData, "Idle measurement polling remains fast while CSV recording is stopped");
            Field<RadioButton>(form, "batteryChoice").Checked = true;
            Field<RadioButton>(form, "timeCutoffChoice").Checked = true;
            Check(Field<ChartPanel>(form, "chart").XQuantity == PlotQuantity.Time && Field<ChartPanel>(form, "chart").Y1Quantity == PlotQuantity.Voltage, "Battery defaults to time and voltage");
            Check(Field<FlexibleNumericUpDown>(form, "batteryMinutes").InputEnabled && !Field<FlexibleNumericUpDown>(form, "batteryCutoff").InputEnabled, "Battery time cutoff controls");
            Field<RadioButton>(form, "voltageCutoffChoice").Checked = true;
            Check(!Field<FlexibleNumericUpDown>(form, "batteryMinutes").InputEnabled && Field<FlexibleNumericUpDown>(form, "batteryCutoff").InputEnabled, "Battery voltage cutoff controls");
            using (Label unit = new Label { Text = "min", Font = new Font("Segoe UI", 9, FontStyle.Bold), UseCompatibleTextRendering = true })
                Check(unit.PreferredWidth <= Field<NumericUpDown>(form, "batteryMinutes").Parent.Controls.OfType<Label>().Single().Width, "English minute unit fits on one line");
            Field<Button>(form, "batteryStart").PerformClick(); WaitUi(form);
            PumpUntil(() => Field<ChartPanel>(form, "chart").SampleCount >= 3);
            Check(controller.IsRunning(1) && controller.State(1).CapacityAh > 0, "Unified battery run and capacity through UI");
            List<MeasurementSample> batteryTrace = Field<Dictionary<int, List<MeasurementSample>>>(form, "history")[1];
            Check(batteryTrace.Zip(batteryTrace.Skip(1), (a, b) => b.TimeSeconds - a.TimeSeconds).All(dt => dt >= 1) && Field<MeasurementRecording>(form, "recording").Count > batteryTrace.Count, "Battery plot uses one-second points while acquisition retains 100ms readings");
            Save(form, Path.Combine(folder, "demo-utl8211-batarya.png"));
            Field<Button>(form, "batteryStop").PerformClick(); WaitUi(form);
            MeasurementRecording recording = Field<MeasurementRecording>(form, "recording");
            Check(recording.Count >= 3 && Field<Button>(form, "dataSave").Enabled, "Battery data enables save");
            long savedCount = recording.Count; Tick(form); Tick(form);
            Check(recording.Count == savedCount, "Idle polling after battery stop never appends CSV measurements");
            recording.SaveTo(Path.Combine(folder, "demo-measurements.xlsx"));
            Check(ExportChecks.Headers(Path.Combine(folder,"demo-measurements.xlsx"),1).Take(3).SequenceEqual(new[] {"Gerilim - CH1 [V]","Akım - CH1 [A]","Güç - CH1 [W]"}), "XLSX contains only the requested measurement fields");
            Field<RadioButton>(form, "loadChoice").Checked = true;
            foreach (LoadMode mode in new[] { LoadMode.CC, LoadMode.CV, LoadMode.CR, LoadMode.CP })
            {
                Field<ComboBox>(form, "loadMode").SelectedItem = mode;
                Check(Field<NumericUpDown>(form, "loadCurrent").DecimalPlaces == LoadModes.DecimalPlaces(mode), mode + " editor displays mode-specific decimals");
                Field<NumericUpDown>(form, "loadCurrent").Value = mode == LoadMode.CV ? 12 : mode == LoadMode.CR ? 20 : mode == LoadMode.CP ? 10 : 1;
                Field<Button>(form, "loadStart").PerformClick(); WaitUi(form);
                Check(recording.Count == 0 && !Field<Button>(form, "dataSave").Enabled, "Each test resets recording before first sample");
                PumpUntil(() => recording.Count >= 2 || controller.Completion(1).IsCompleted);
                Check(controller.State(1).Mode == mode && controller.State(1).Error == null && recording.Count >= 2 && Field<ChartPanel>(form, "chart").SampleCount == 0, "Constant " + mode + " records without plotting");
                Save(form, Path.Combine(folder, "demo-sabit-" + mode + ".png"));
                Field<Button>(form, "loadStop").PerformClick(); WaitUi(form);
                Check(controller.State(1).OutputOffConfirmed, "Constant " + mode + " stops with OFF confirmation");
            }
            Check(!controller.IsRunning(1) && controller.State(1).OutputOffConfirmed, "Battery stop confirms output off");
            Field<Button>(form, "disconnect").PerformClick(); WaitUi(form);
            choices.SelectedItem = DemoPort.DualName; Field<Button>(form, "connect").PerformClick(); WaitUi(form); Tick(form);
            form.Height = Field<int>(form, "fullHeight"); Application.DoEvents(); Check(Field<Panel>(form, "secondGaugePanel").Visible, "Dual channel gauge pairs");
            Field<RadioButton>(form, "loadChoice").Checked = true;
            Check(Field<ChartPanel>(form, "chart").XQuantity == PlotQuantity.Current && Field<ChartPanel>(form, "chart").Y1Quantity == PlotQuantity.Voltage, "Classical defaults restored to current and voltage");
            Field<RadioButton>(form, "sweepChoice").Checked = true;
            Field<NumericUpDown>(form, "loadCurrent").Value = 1;
            Field<NumericUpDown>(form, "loadStep").Value = 0.1m;
            Check(Field<NumericUpDown>(form, "loadStep").Enabled, "Sweep step enabled");
            Field<Button>(form, "loadStart").PerformClick(); WaitUi(form);
            PumpUntil(() => Field<AnalogGauge>(form, "currentGauge").IsScaleLocked);
            double frozenA = Field<AnalogGauge>(form, "currentGauge").Maximum;
            Field<ChannelSwitch>(form,"channels").SelectedIndex = 1;
            Field<RadioButton>(form, "batteryChoice").Checked = true;
            ChannelField<RadioButton>(form, 2, "timeCutoffChoice").Checked = true;
            ChannelField<Button>(form, 2, "batteryStart").PerformClick(); WaitUi(form);
            PumpUntil(() => controller.Completion(1).IsCompleted);
            Application.DoEvents();
            Check(controller.State(1).StopReason == "Hedef akıma ulaşıldı" && controller.IsRunning(2), "Sweep completes independently while second battery channel runs");
            Field<ChannelSwitch>(form,"channels").SelectedIndex = 0;
            Check(Field<RadioButton>(form, "sweepChoice").Checked, "Sweep editor remembered per channel");
            ChartPanel chart = Field<ChartPanel>(form, "chart");
            int points = chart.SampleCount; Tick(form);
            Check(chart.SampleCount == points && points == 11, "Sweep trace retains all 0.0 through 1.0 references without idle return-to-zero data");
            Check(Field<AnalogGauge>(form, "currentGauge").Maximum == frozenA && frozenA == 10, "Sweep current range follows target in 10A steps");
            Field<ComboBox>(form, "y2Axis").SelectedItem = "Güç [W]";
            Save(form, Path.Combine(folder, "demo-yukleme-testi.png"));
            Field<Button>(form, "logToggle").PerformClick(); form.Size = form.MinimumSize; Application.DoEvents();
            Field<ChannelSwitch>(form,"channels").SelectedIndex = 1;
            ChannelField<Button>(form, 2, "batteryStop").PerformClick(); WaitUi(form);
            Field<ChannelSwitch>(form,"channels").SelectedIndex = 0;
            Check(Field<AnalogGauge>(form, "currentGauge2").Value == 0, "Stopping a channel immediately refreshes analog current to measured OFF value");
            TrafficLog log = Field<TrafficLog>(form, "log");
            string full = "[20:33:26] RX  12.005V,0.000A,0.00W,0.000000ohm";
            Field<RadioButton>(form, "rawView").Checked = true;
            log.Clear(); log.AppendEntry(full, Color.Cyan, true); Application.DoEvents();
            Check(log.WrappedLineCount > 1 && log.WrappedLineCount <= 3 && !log.HorizontalScroll.Visible && log.Text == full, "Long RX data wraps intact using available width without horizontal scrolling");
            Field<RadioButton>(form, "eventsView").Checked = true;
            Check(log.WrappedLineCount == 0 && log.Text == full, "Events view hides raw traffic while preserving raw data buffer");
            log.Clear();
            foreach (double reference in new[] { 0.1, 0.2, 0.3 }) log.AppendMeasurement(1, new MeasurementSample { Voltage = 12.005, Current = reference, Power = 12.005 * reference, Resistance = 12.005 / reference }, reference);
            Check(log.WrappedLineCount == 12, "Readable measurement records have separate header and V/A/W/ohm rows");
            Field<CheckBox>(form, "logFollow").Checked = false; Check(!log.AutoFollow, "Log following can be paused for reading");
            Save(form, Path.Combine(folder, "demo-yukleme-kucuk.png"));
            Field<ChannelSwitch>(form,"channels").SelectedIndex = 1;
            ChannelField<Button>(form, 2, "batteryStop").PerformClick(); WaitUi(form);
            Check(controller.State(2).OutputOffConfirmed, "Second channel independently stops with OFF acknowledgement");
            Field<Button>(form, "disconnect").PerformClick(); WaitUi(form);
            Field<ComboBox>(form, "ports").SelectedItem = DemoPort.DualName;
            Field<Button>(form, "connect").PerformClick(); WaitUi(form);
            Field<RadioButton>(form, "loadChoice").Checked = true;
            Field<RadioButton>(form, "batteryChoice").Checked = true;
            for (int channel = 1; channel <= 2; channel++)
            {
                ChannelField<RadioButton>(form, channel, "timeCutoffChoice").Checked = true;
                ChannelField<NumericUpDown>(form, channel, "batteryMinutes").Value = 10;
                ChannelField<NumericUpDown>(form, channel, "batteryCurrent").Value = 0.1m;
                ChannelField<Button>(form, channel, "batteryStart").PerformClick(); WaitUi(form);
            }
            PumpUntil(() => controller.State(1).ElapsedSeconds >= 0.2 && controller.State(2).ElapsedSeconds >= 0.2);
            Check(controller.IsRunning(1) && controller.IsRunning(2), "Both tests running before window close");
            form.Close(); PumpUntil(() => form.IsDisposed); Check(!service.IsOpen, "Closing demo closes transport");
            Check(controller.State(1).OutputOffConfirmed && controller.State(2).OutputOffConfirmed && !controller.IsRunning(1) && !controller.IsRunning(2), "Window close cancels both tests and confirms OFF before releasing transport");
        }
    }
}


