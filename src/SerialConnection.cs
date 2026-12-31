using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace UniLoad
{
    public sealed class TrafficEventArgs : EventArgs
    {
        public string Direction { get; private set; }
        public string Message { get; private set; }
        public TrafficEventArgs(string direction, string message) { Direction = direction; Message = message; }
    }
    public sealed class DeviceIdentity
    {
        public string Manufacturer { get; private set; }
        public string Model { get; private set; }
        public string SerialNumber { get; private set; }
        public string Revision { get; private set; }
        public int ChannelCount { get { return Model == "UTL8212+" ? 2 : 1; } }
        public static DeviceIdentity Parse(string response)
        {
            if (String.IsNullOrWhiteSpace(response)) throw new FormatException("Cihaz kimlik yanıtı boş.");
            string[] parts = response.Trim().Split(',');
            if (parts.Length != 4 && !(parts.Length == 5 && String.IsNullOrWhiteSpace(parts[4])))
                throw new FormatException("Cihazın kimlik yanıtı tanınmadı: " + response);
            for (int i = 0; i < 4; i++)
            {
                parts[i] = parts[i].Trim().Trim('"');
                if (parts[i].Length == 0 || parts[i].Length > 100)
                    throw new FormatException("Cihaz kimlik alanları eksik veya geçersiz.");
                foreach (char c in parts[i])
                    if (c < 32 || c > 126) throw new FormatException("Cihaz kimliğinde geçersiz karakter var.");
            }
            if (!parts[0].Equals("UNI-TREND", StringComparison.OrdinalIgnoreCase) && !parts[0].Equals("UNI-T", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Desteklenmeyen üretici: " + parts[0]);
            string model = parts[1].ToUpperInvariant();
            if (model != "UTL8211+" && model != "UTL8212+")
                throw new NotSupportedException("Desteklenmeyen model: " + parts[1]);
            return new DeviceIdentity { Manufacturer = parts[0], Model = model, SerialNumber = parts[2], Revision = parts[3] };
        }
    }

    public interface IPort : IDisposable
    {
        bool IsOpen { get; }
        void Open();
        void Close();
        void WriteCommand(string command);
        string Query(string command, CancellationToken token);
    }

    internal sealed class HardwarePort : IPort
    {
        private readonly SerialPort port;
        public HardwarePort(string name, int baud)
        {
            port = new SerialPort(name, baud, Parity.None, 8, StopBits.One);
            port.Handshake = Handshake.None;
            port.DtrEnable = false;
            port.RtsEnable = false;
            port.Encoding = Encoding.ASCII;
            port.NewLine = "\n";
            port.ReadTimeout = 150;
            port.WriteTimeout = 1000;
        }
        public bool IsOpen { get { return port.IsOpen; } }
        public void Open() { port.Open(); }
        public void Close() { port.Close(); }
        public void WriteCommand(string command) { port.WriteLine(command); }
        public string Query(string command, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            port.DiscardInBuffer();
            WriteCommand(command);
            Stopwatch clock = Stopwatch.StartNew();
            StringBuilder line = new StringBuilder();
            while (clock.ElapsedMilliseconds < 1800)
            {
                token.ThrowIfCancellationRequested();
                int value;
                try { value = port.ReadChar(); }
                catch (TimeoutException) { continue; }
                if (value < 0) throw new IOException("Seri bağlantı kapandı.");
                if (value == '\n')
                {
                    string response = line.ToString().Trim(); line.Clear();
                    if (response.Length == 0 || response.Equals(command, StringComparison.OrdinalIgnoreCase)) continue;
                    return response;
                }
                line.Append((char)value);
                if (line.Length > 1024) throw new InvalidDataException("Cihaz yanıtı beklenen uzunluğu aşıyor.");
            }
            throw new TimeoutException("Cihaz yanıt vermedi. Baud hızını, kabloyu ve cihazın iletişim ayarını kontrol edin.");
        }
        public void Dispose() { port.Dispose(); }
    }

    public sealed partial class SerialConnection
    {
        public const int RequiredBaudRate = 115200;
        public const string ShortcutOffCommand = "CHANnel:SHORtcut OFF";
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly Func<string, int, IPort> factory;
        private IPort port;
        private readonly HashSet<int> controlledChannels = new HashSet<int>();
        public event EventHandler<TrafficEventArgs> Traffic;
        public string PortName { get; private set; }
        public int BaudRate { get; private set; }
        public DeviceIdentity Identity { get; private set; }
        public bool IsOpen { get { return port != null && port.IsOpen && Identity != null; } }
        public bool IsDual { get { DeviceIdentity device = Identity; return device != null && device.ChannelCount == 2; } }
        public bool IsDemo { get { return port is DemoPort; } }
        public SerialConnection() : this((name, baud) => DemoPort.IsDemoName(name) ? (IPort)new DemoPort(name) : new HardwarePort(name, baud)) { }
        public SerialConnection(Func<string, int, IPort> portFactory) { factory = portFactory; }

        public async Task ConnectAsync(string name, int baud, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("Bir COM port seçin.");
            if (baud <= 0) throw new ArgumentOutOfRangeException("baud");
            if (baud != RequiredBaudRate) throw new ArgumentException("Baud hızı 115200 olmalı.");
            await gate.WaitAsync(token);
            try
            {
                if (port != null) throw new InvalidOperationException("Önce mevcut bağlantıyı kesin.");
                await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    IPort candidate = factory(name, baud);
                    try
                    {
                        candidate.Open();
                        token.ThrowIfCancellationRequested();
                        DeviceIdentity identity = DeviceIdentity.Parse(QueryCore(candidate, "*IDN?", token));
                        token.ThrowIfCancellationRequested();
                        if (identity.ChannelCount == 2)
                        {
                            // Other PC programs may leave shortcut addressing ON (until power-off). In that mode
                            // queries answer "CH1;CH2" and commands need a CHx parameter; this program uses CHANnel n.
                            Emit("TX", ShortcutOffCommand);
                            candidate.WriteCommand(ShortcutOffCommand);
                        }
                        port = candidate; PortName = name; BaudRate = baud; Identity = identity;
                    }
                    catch { try { candidate.Dispose(); } catch { } throw; }
                });
            }
            finally { gate.Release(); }
        }

        public async Task<bool> AutoConnectAsync(IEnumerable<string> names, int baud, IProgress<string> progress, CancellationToken token)
        {
            if (baud != RequiredBaudRate) throw new ArgumentException("Baud hızı 115200 olmalı.");
            if (PortName != null) throw new InvalidOperationException("Önce mevcut bağlantıyı kesin.");
            foreach (string name in names)
            {
                if (DemoPort.IsDemoName(name) || name == "---") continue;
                token.ThrowIfCancellationRequested();
                if (progress != null) progress.Report(name + " / " + baud + " baud: kimlik sorgulanıyor…");
                Exception error = null;
                try { await ConnectAsync(name, baud, token); }
                catch (OperationCanceledException) { throw; }
                catch (UnauthorizedAccessException ex) { error = ex; }
                catch (IOException ex) { error = ex; }
                catch (TimeoutException ex) { error = ex; }
                catch (FormatException ex) { error = ex; }
                catch (NotSupportedException ex) { error = ex; }
                catch (InvalidOperationException ex) { error = ex; }
                if (error == null) return true;
                if (progress != null) progress.Report(name + ": " + error.Message);
            }
            return false;
        }

        public async Task VerifyAsync(CancellationToken token)
        {
            await gate.WaitAsync(token);
            try
            {
                if (!IsOpen) throw new IOException("Cihaz bağlantısı kapalı.");
                DeviceIdentity found = await Task.Run(() => DeviceIdentity.Parse(QueryCore(port, "*IDN?", token)));
                if (found.Model != Identity.Model || found.SerialNumber != Identity.SerialNumber)
                    throw new IOException("Porttaki cihaz kimliği değişti. Yeniden bağlanın.");
            }
            finally { gate.Release(); }
        }

        // Channel selection and query share the lock so CH1/CH2 cannot interleave.
        public async Task<string> QueryChannelAsync(int channel, string command, CancellationToken token)
        {
            string[] allowed = { "MEAS:REAL?", "MEAS:VOLT?", "MEAS:CURR?", "MEAS:POW?", "MEAS:RES?", "INP?", "MODE?" };
            if (Array.IndexOf(allowed, command) < 0) throw new ArgumentException("Desteklenmeyen okuma sorgusu.");
            await gate.WaitAsync(token);
            try
            {
                if (!IsOpen) throw new IOException("Önce cihaza bağlanın.");
                if (channel < 1 || channel > Identity.ChannelCount) throw new ArgumentOutOfRangeException("channel");
                return await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    if (Identity.ChannelCount == 2)
                    {
                        Emit("TX", "CHANnel " + channel);
                        port.WriteCommand("CHANnel " + channel);
                    }
                    return QueryCore(port, command, token);
                });
            }
            finally { gate.Release(); }
        }

        public async Task DisconnectAsync()
        {
            await gate.WaitAsync();
            try
            {
                IPort current = port;
                try
                {
                    if (current != null) await Task.Run(() =>
                    {
                        Exception failure = null;
                        foreach (int channel in new List<int>(controlledChannels))
                            try { StopChannelCore(channel); } catch (Exception ex) { failure = ex; }
                        try { current.Close(); } finally { current.Dispose(); }
                        if (failure != null) throw new IOException("Bağlantı kapatıldı; yükün OFF durumu doğrulanamadı.", failure);
                    });
                }
                finally { port = null; PortName = null; Identity = null; BaudRate = 0; controlledChannels.Clear(); }
            }
            finally { gate.Release(); }
        }

        public async Task<MeasurementSample> ReadMeasurementAsync(int channel, double seconds, CancellationToken token)
        {
            return MeasurementSample.Parse(MeasurementSample.SelectChannel(await QueryChannelAsync(channel, "MEAS:REAL?", token), channel), seconds);
        }
        public async Task PrepareTestAsync(int channel, bool battery, CancellationToken token, LoadMode loadMode = LoadMode.CC, decimal? targetCurrentA = null, bool listRange=false)
        {
            await gate.WaitAsync(token);
            try
            {
                await Task.Run(() =>
                {
                    SelectTestChannel(channel); controlledChannels.Add(channel);
                    WriteCore("INP 0"); RequireInput(false, token);
                    DemoPort demo = port as DemoPort; if (demo != null) demo.PrepareProtocolScenario(channel, battery);
                    WriteCore("MODE " + LoadModes.Command(loadMode));
                    string mode = QueryCore(port, "MODE?", token).Trim().Trim('"').ToUpperInvariant();
                    if (!LoadModes.Matches(loadMode, mode)) throw new IOException(loadMode + " modu doğrulanamadı: " + mode);
                    if (listRange)
                    {
                        token.ThrowIfCancellationRequested();
                        WriteCore("CURR:RANGE MAX");
                        if (token.WaitHandle.WaitOne(100)) token.ThrowIfCancellationRequested();
                    }
                    else if (loadMode == LoadMode.CC && targetCurrentA.HasValue)
                    {
                        decimal lowRangeLimit = Identity.ChannelCount == 2 ? 2m : 4m;
                        WriteCore("CURR:RANGE " + (targetCurrentA.Value <= lowRangeLimit ? "MIN" : "MAX"));
                    }
                });
            }
            finally { gate.Release(); }
        }
        public async Task<ControlledFrame> ApplyReferenceAndMeasureAsync(int channel, double amperes, bool enableInput, CancellationToken token, LoadMode mode = LoadMode.CC, int settleMilliseconds = 100, bool retryMeasurement = false)
        {
            if (settleMilliseconds < 10 || settleMilliseconds > 100) throw new ArgumentOutOfRangeException("settleMilliseconds");
            var setting=await SetReferenceAsync(channel,amperes,enableInput,token,mode);
            long written=setting.TickTimestamp;double verified=setting.ReadbackA;
            // Let the device measurement update after the acknowledged reference.
            // The serial gate is free during this dwell, so the other channel can progress.
            double remaining = settleMilliseconds - (Stopwatch.GetTimestamp() - written) * 1000.0 / Stopwatch.Frequency;
            if (remaining > 0) await Task.Delay((int)Math.Ceiling(remaining), token);
            ControlledFrame frame = retryMeasurement ? await ReadControlledFrameWithRetryAsync(channel, token) : await ReadControlledFrameAsync(channel, token);
            frame.ReadbackA = verified; frame.TickTimestamp = written; return frame;
        }
        internal async Task<ControlledFrame> SetReferenceAsync(int channel,double amperes,bool enableInput,CancellationToken token,LoadMode mode)
        {
            if (!MeasurementSample.IsFinite(amperes) || amperes < (double)LoadModes.Minimum(mode) || amperes > (double)LoadModes.Maximum(mode, IsDual)) throw new ArgumentOutOfRangeException("amperes");
            amperes = (double)LoadModes.Quantize(mode, (decimal)amperes);
            long written = 0; double verified = 0;
            await gate.WaitAsync(token);
            try
            {
                await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested(); SelectTestChannel(channel);
                    if (!controlledChannels.Contains(channel)) throw new InvalidOperationException("Test hazırlığı yapılmadı.");
                    string command = LoadModes.Command(mode);
                    WriteCore(command + " " + LoadModes.FormatReference(mode, (decimal)amperes));
                    verified = ParseReference(QueryCore(port, command + "?", token));
                    if (Math.Abs(verified - amperes) > LoadModes.ReadbackTolerance(mode))
                        throw new IOException(String.Format(CultureInfo.CurrentCulture, "{0} referansı doğrulanamadı: istenen {1:0.000}, okunan {2:0.000} {3}.", mode, amperes, verified, LoadModes.Unit(mode)));
                    if (enableInput) { token.ThrowIfCancellationRequested(); WriteCore("INP 1"); RequireInput(true, token); }
                    written = Stopwatch.GetTimestamp();
                });
            }
            finally { gate.Release(); }
            return new ControlledFrame{TickTimestamp=written,ReadbackA=verified};
        }
        public async Task<ControlledFrame> ReadControlledFrameWithRetryAsync(int channel, CancellationToken token)
        {
            Exception failure = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    ControlledFrame frame = await ReadControlledFrameAsync(channel, token);
                    if (!MeasurementSample.IsFinite(frame.Sample.Voltage) || !MeasurementSample.IsFinite(frame.Sample.Current) || !MeasurementSample.IsFinite(frame.Sample.Power))
                        throw new FormatException("Geçerli gerilim/akım/güç ölçümü alınamadı.");
                    return frame;
                }
                catch (TimeoutException ex) { failure = ex; }
                catch (FormatException ex) { failure = ex; }
                if (attempt < 2) await Task.Delay(10, token);
            }
            throw new IOException("Ölçüm üç denemede okunamadı; sonraki akım adımı gönderilmedi.", failure);
        }
        public async Task<ControlledFrame> ReadControlledFrameAsync(int channel, CancellationToken token)
        {
            await gate.WaitAsync(token);
            try
            {
                return await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested(); SelectTestChannel(channel);
                    long timestamp = Stopwatch.GetTimestamp();
                    return new ControlledFrame { Sample = MeasurementSample.Parse(MeasurementSample.SelectChannel(QueryCore(port, "MEAS:REAL?", token), channel), 0), TickTimestamp = timestamp, MeasurementTimestamp = timestamp };
                });
            }
            finally { gate.Release(); }
        }
        public async Task StopControlledChannelAsync(int channel)
        {
            await gate.WaitAsync();
            try { if (controlledChannels.Contains(channel)) await Task.Run(() => StopChannelCore(channel)); }
            finally { gate.Release(); }
        }
        private void StopChannelCore(int channel)
        {
            SelectTestChannel(channel); WriteCore("INP 0"); RequireInput(false, CancellationToken.None); controlledChannels.Remove(channel);
        }
        private void SelectTestChannel(int channel)
        {
            if (!IsOpen) throw new IOException("Cihaz bağlantısı kapalı.");
            if (channel < 1 || channel > Identity.ChannelCount) throw new ArgumentOutOfRangeException("channel");
            if (Identity.ChannelCount == 2) WriteCore("CHANnel " + channel);
        }
        private void RequireInput(bool on, CancellationToken token)
        {
            string value = QueryCore(port, "INP?", token).Trim().Trim('"').ToUpperInvariant();
            if (on ? value != "1" && value != "ON" : value != "0" && value != "OFF") throw new IOException("Yük " + (on ? "ON" : "OFF") + " durumu doğrulanamadı: " + value);
        }
        public static double ParseCurrentReference(string response)
        { return ParseReference(response); }
        public static double ParseReference(string response)
        {
            string value = response.Trim().Trim('"').Trim();
            foreach (string unit in new[] { "ohm", "Ω", "A", "V", "W" })
                if (value.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) { value = value.Substring(0, value.Length - unit.Length).Trim(); break; }
            double result;
            if (!Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) || !MeasurementSample.IsFinite(result)) throw new FormatException("Referans okunamadı: " + response);
            return result;
        }
        private void WriteCore(string command) { Emit("TX", command); port.WriteCommand(command); }
        public async Task<DemoTestState> DemoStateAsync(int channel)
        {
            await gate.WaitAsync();
            try { return RequireDemo().GetState(channel); }
            finally { gate.Release(); }
        }
        public async Task StartDemoTestAsync(int channel, DemoTestMode mode, DemoTestSettings settings)
        {
            await gate.WaitAsync();
            try { RequireDemo().StartTest(channel, mode, settings); Emit("DEMO", "CH" + channel + " " + mode + " testi başlatıldı."); }
            finally { gate.Release(); }
        }
        public async Task StopDemoTestAsync(int channel)
        {
            await gate.WaitAsync();
            try { RequireDemo().StopTest(channel); Emit("DEMO", "CH" + channel + " testi durduruldu."); }
            finally { gate.Release(); }
        }
        private DemoPort RequireDemo()
        {
            DemoPort demo = port as DemoPort;
            if (demo == null || !IsOpen) throw new InvalidOperationException("Bu test kontrolü yalnızca bağlı demo cihazda kullanılabilir.");
            return demo;
        }
        private string QueryCore(IPort target, string command, CancellationToken token)
        {
            Emit("TX", command);
            string response = target.Query(command, token);
            Emit("RX", response);
            return response;
        }
        private void Emit(string direction, string message)
        {
            EventHandler<TrafficEventArgs> handler = Traffic;
            if (handler != null) handler(this, new TrafficEventArgs(direction, message));
        }
    }
}
