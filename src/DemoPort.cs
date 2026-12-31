using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace UniLoad
{
    public enum DemoTestMode { Load, Battery }
    public sealed class DemoTestSettings
    {
        public double CurrentA { get; set; }
        public double CutoffV { get; set; }
        public double DurationSeconds { get; set; }
        public DemoTestSettings Copy() { return new DemoTestSettings { CurrentA = CurrentA, CutoffV = CutoffV, DurationSeconds = DurationSeconds }; }
        public static DemoTestSettings Default(int channel, DemoTestMode mode)
        {
            return new DemoTestSettings { CurrentA = channel == 1 ? 1 : 0.6, CutoffV = mode == DemoTestMode.Battery ? (channel == 1 ? 9 : 18) : 5, DurationSeconds = 60 };
        }
    }
    public sealed class DemoTestState
    {
        public DemoTestMode Mode { get; internal set; }
        public bool IsRunning { get; internal set; }
        public double ElapsedSeconds { get; internal set; }
        public double CapacityAh { get; internal set; }
        public string StopReason { get; internal set; }
    }
    // In-memory device transport. No SerialPort or hardware driver is created here.
    public sealed class DemoPort : IPort
    {
        public const string SingleName = "UTL8211+ Demo";
        public const string DualName = "UTL8212+ Demo";
        private sealed class Channel
        {
            public DemoTestMode Mode;
            public bool Running;
            public double LastUpdate, Elapsed, Capacity;
            public string StopReason = "Hazır";
            public DemoTestSettings Settings;
            public bool ProtocolDriven;
            public LoadMode LoadMode;
            public double[] Levels=new double[4]; public double Level {get{return Levels[(int)LoadMode];}}
        }
        private readonly Channel[] channels;
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Func<double> seconds;
        private int selected = 1;
        public bool IsOpen { get; private set; }
        public int ChannelCount { get { return channels.Length; } }
        public DemoPort(string name) : this(name, null) { }
        public DemoPort(string name, Func<double> timeProvider)
        {
            if (!IsDemoName(name)) throw new ArgumentException("Demo modeli tanınmadı.");
            channels = new Channel[name == DualName ? 2 : 1];
            for (int i = 0; i < channels.Length; i++) channels[i] = new Channel { Settings = DemoTestSettings.Default(i + 1, DemoTestMode.Load) };
            seconds = timeProvider ?? (() => clock.Elapsed.TotalSeconds);
        }
        public static bool IsDemoName(string name) { return name == SingleName || name == DualName; }
        public void Open()
        {
            clock.Restart(); IsOpen = true;
            foreach (Channel channel in channels) channel.LastUpdate = seconds();
        }
        public void Close() { foreach (Channel channel in channels) channel.Running = false; IsOpen = false; clock.Stop(); }
        public void Dispose() { Close(); }
        private Channel GetChannel(int channel)
        {
            if (!IsOpen) throw new InvalidOperationException("Demo bağlantısı kapalı.");
            if (channel < 1 || channel > channels.Length) throw new ArgumentOutOfRangeException("channel");
            return channels[channel - 1];
        }
        public void StartTest(int channel, DemoTestMode mode, DemoTestSettings settings)
        {
            Channel state = GetChannel(channel);
            if (state.Running) throw new InvalidOperationException("Bu kanalda test zaten çalışıyor.");
            if (settings == null || !MeasurementSample.IsFinite(settings.CurrentA) || settings.CurrentA <= 0 || settings.CurrentA > 40 ||
                !MeasurementSample.IsFinite(settings.CutoffV) || settings.CutoffV < 0 || settings.CutoffV > 150 ||
                !MeasurementSample.IsFinite(settings.DurationSeconds) || settings.DurationSeconds <= 0)
                throw new ArgumentException("Demo test değerlerini kontrol edin.");
            state.Settings = settings.Copy(); state.Mode = mode; state.Running = true;
            state.ProtocolDriven = false;
            state.Elapsed = state.Capacity = 0; state.LastUpdate = seconds(); state.StopReason = "Çalışıyor";
        }
        public void StopTest(int channel)
        {
            Channel state = GetChannel(channel); Update(channel);
            if (state.Running) { state.Running = false; state.StopReason = "Kullanıcı durdurdu"; }
        }
        public DemoTestState GetState(int channel)
        {
            Channel state = GetChannel(channel); Update(channel);
            return new DemoTestState { Mode = state.Mode, IsRunning = state.Running, CapacityAh = state.Capacity, ElapsedSeconds = state.Elapsed, StopReason = state.StopReason };
        }
        private double BaseVoltage(int channel) { return channel == 1 ? 12.6 : 24.8; }
        private double BatteryCapacity(int channel) { return channel == 1 ? 0.02 : 0.03; }
        public void PrepareProtocolScenario(int channel, bool battery)
        {
            Channel state = GetChannel(channel); state.ProtocolDriven = true; state.Running = false;
            state.Mode = battery ? DemoTestMode.Battery : DemoTestMode.Load; state.Elapsed = state.Capacity = 0;
            state.Settings = new DemoTestSettings { CurrentA = 0, CutoffV = 0, DurationSeconds = Double.MaxValue };
            state.LastUpdate = seconds();
        }
        private void Update(int channel)
        {
            Channel state = GetChannel(channel);
            double now = seconds(), delta = Math.Max(0, now - state.LastUpdate); state.LastUpdate = now;
            if (!state.Running) return;
            if (state.ProtocolDriven) { state.Elapsed += delta; state.Capacity += state.Settings.CurrentA * delta / 3600; return; }
            double remaining = Math.Max(0, state.Settings.DurationSeconds - state.Elapsed);
            double used = Math.Min(delta, remaining);
            double cutoffCapacity = Double.PositiveInfinity;
            if (state.Mode == DemoTestMode.Battery)
            {
                double baseV = BaseVoltage(channel), nominal = BatteryCapacity(channel);
                double cutoffFraction = Math.Max(0, Math.Min(1, (baseV - 0.015 * state.Settings.CurrentA - state.Settings.CutoffV) / (baseV * 0.30)));
                cutoffCapacity = nominal * cutoffFraction;
                double untilCutoff = Math.Max(0, cutoffCapacity - state.Capacity) * 3600 / state.Settings.CurrentA;
                used = Math.Min(used, untilCutoff);
            }
            else if (state.Settings.CutoffV >= BaseVoltage(channel) - 0.035 * state.Settings.CurrentA) used = 0;
            state.Elapsed += used; state.Capacity += state.Settings.CurrentA * used / 3600;
            if (state.Mode == DemoTestMode.Battery && state.Capacity >= cutoffCapacity - 1e-9) { state.Running = false; state.StopReason = cutoffCapacity >= BatteryCapacity(channel) - 1e-9 ? "Demo batarya boşaldı" : "Kesme gerilimi"; }
            else if (used + 1e-7 < Math.Min(delta, remaining)) { state.Running = false; state.StopReason = "Kesme gerilimi"; }
            else if (state.Elapsed + 1e-7 >= state.Settings.DurationSeconds) { state.Running = false; state.StopReason = "Süre sınırı"; }
            else if (state.Mode == DemoTestMode.Battery && state.Capacity >= BatteryCapacity(channel) - 1e-9) { state.Running = false; state.StopReason = "Demo batarya boşaldı"; }
        }
        private MeasurementSample Read(int channel)
        {
            Channel state = GetChannel(channel); Update(channel);
            double time = seconds();
            double current = state.Running ? state.Settings.CurrentA : 0;
            double voltage = BaseVoltage(channel);
            if (state.Mode == DemoTestMode.Battery) voltage *= 1 - 0.30 * Math.Min(1, state.Capacity / BatteryCapacity(channel));
            if (state.ProtocolDriven && state.Running && state.LoadMode != LoadMode.CC)
            {
                if (state.LoadMode == LoadMode.CV) current = Math.Max(0, Math.Min(40, (voltage - state.Level) / 0.25));
                else if (state.LoadMode == LoadMode.CR) current = Math.Min(40, voltage / (state.Level + 0.035));
                else current = Math.Min(40, (voltage - Math.Sqrt(Math.Max(0, voltage * voltage - 4 * 0.035 * state.Level))) / (2 * 0.035));
                state.Settings.CurrentA = current;
                if (state.LoadMode == LoadMode.CV && current > 0) voltage = state.Level;
            }
            if (!state.ProtocolDriven || state.LoadMode != LoadMode.CV) voltage -= current * (state.Mode == DemoTestMode.Battery ? 0.015 : 0.035);
            if (state.Running && state.Mode == DemoTestMode.Load)
            {
                voltage += 0.015 * Math.Sin(time * 0.25 + channel);
            }
            else voltage += 0.006 * Math.Sin(time * 0.4 + channel);
            return new MeasurementSample { Voltage = voltage, Current = current, Power = voltage * current, Resistance = current > 1e-9 ? voltage / current : 0, TimeSeconds = time };
        }
        public void WriteCommand(string command)
        {
            if (command.StartsWith("CURR:RANGE ", StringComparison.OrdinalIgnoreCase) || command == SerialConnection.ShortcutOffCommand) { GetChannel(selected); return; }
            string[] parts = command.Trim().Split(' ');
            if (parts.Length == 2 && parts[0].Equals("MODE", StringComparison.OrdinalIgnoreCase))
            {
                foreach (LoadMode mode in Enum.GetValues(typeof(LoadMode))) if (LoadModes.Matches(mode, parts[1])) { var selectedState=GetChannel(selected); selectedState.LoadMode = mode; if(mode==LoadMode.CC)selectedState.Settings.CurrentA=selectedState.Level; return; }
                throw new NotSupportedException("Demo yük modu tanınmadı.");
            }
            if (parts.Length == 2 && (parts[0] == "CURR" || parts[0] == "VOLT" || parts[0] == "RES" || parts[0] == "POW"))
            {
                Channel state = GetChannel(selected); Update(selected);
                double current = Double.Parse(parts[1], CultureInfo.InvariantCulture);
                if (current < 0) throw new ArgumentOutOfRangeException("current");
                state.Levels[parts[0]=="CURR"?0:parts[0]=="VOLT"?1:parts[0]=="RES"?2:3]=current;
                if (parts[0] == "CURR" && state.LoadMode==LoadMode.CC) state.Settings.CurrentA = current; return;
            }
            if (parts.Length == 2 && parts[0].Equals("INP", StringComparison.OrdinalIgnoreCase))
            {
                Channel state = GetChannel(selected); Update(selected);
                if (parts[1] != "0" && parts[1] != "1") throw new ArgumentException("INP değeri tanınmadı.");
                state.Running = parts[1] == "1"; state.LastUpdate = seconds(); return;
            }
            int channel;
            if (parts.Length != 2 || !parts[0].Equals("CHANnel", StringComparison.OrdinalIgnoreCase) || !Int32.TryParse(parts[1], out channel))
                throw new NotSupportedException("Demo kanal komutu tanınmadı.");
            GetChannel(channel); selected = channel;
        }
        public string Query(string command, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); GetChannel(selected);
            if (command == "*IDN?") return "UNI-TREND,UTL821" + (ChannelCount == 1 ? "1" : "2") + "+,DEMO-821" + (ChannelCount == 1 ? "1" : "2") + "-001,DEMO1.0";
            MeasurementSample sample = Read(selected);
            switch (command)
            {
                case "MEAS:REAL?": return Number(sample.Voltage) + "V," + Number(sample.Current) + "A," + Number(sample.Power) + "W," + Number(sample.Resistance) + "ohm";
                case "MEAS:VOLT?": return Number(sample.Voltage);
                case "MEAS:CURR?": return Number(sample.Current);
                case "MEAS:POW?": return Number(sample.Power);
                case "MEAS:RES?": return Number(sample.Resistance);
                case "INP?": return channels[selected - 1].Running ? "1" : "0";
                case "MODE?": return LoadModes.Command(channels[selected - 1].LoadMode);
                case "CURR?": return Number(channels[selected - 1].Levels[0]) + "A";
                case "VOLT?": return Number(channels[selected - 1].Levels[1]) + "V";
                case "RES?": return Number(channels[selected - 1].Levels[2]) + "ohm";
                case "POW?": return Number(channels[selected - 1].Levels[3]) + "W";
                default: throw new NotSupportedException("Demo sorgusu tanınmadı: " + command);
            }
        }
        private static string Number(double value) { return value.ToString("0.000000", CultureInfo.InvariantCulture); }
    }
}
