using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace UniLoad
{
    public enum TestKind { ConstantCurrent, CurrentSweep, BatteryVoltage, BatteryTime, List }
    public sealed class TestPlan
    {
        public TestKind Kind { get; set; }
        public decimal CurrentA { get; set; }
        public decimal StepA { get; set; }
        public int StepMilliseconds { get; set; }
        public TestPlan() { StepMilliseconds = 100; }
        public double CutoffV { get; set; }
        public double DurationSeconds { get; set; }
        public LoadMode Mode { get; set; }
        public decimal Level { get; set; }
        public LoadMode ActiveMode { get { return Kind == TestKind.ConstantCurrent ? Mode : LoadMode.CC; } }
        public decimal Reference { get { return LoadModes.Quantize(ActiveMode, ActiveMode == LoadMode.CC ? CurrentA : Level); } }
        public bool IsBattery { get { return Kind == TestKind.BatteryVoltage || Kind == TestKind.BatteryTime; } }
        public StepList Steps; public TestPlan Copy() { var p=(TestPlan)MemberwiseClone(); if(Steps!=null)p.Steps=Steps.Copy(); return p; }
        public void Validate(bool dual = false)
        {
            if(Kind==TestKind.List){Steps.Validate(dual);return;}
            if (ActiveMode == LoadMode.CC && dual && CurrentA > LoadModes.Maximum(LoadMode.CC, true)) throw new ArgumentException("UTL8212+ için akım kanal başına en fazla 20 A olabilir.");
            if (Kind == TestKind.CurrentSweep && (StepA < 0.01m || CurrentA < 0.01m)) throw new ArgumentException("Yükleme testinde akım adımı ve hedef akım en az 0,010 A olmalı.");
            if (Kind == TestKind.CurrentSweep && (StepMilliseconds < 50 || StepMilliseconds > 50000)) throw new ArgumentException("Adım Süresi 50–50000 ms olmalı.");
            if (ActiveMode == LoadMode.CR && (Level < LoadModes.Minimum(LoadMode.CR) || Level > LoadModes.Maximum(LoadMode.CR, dual))) throw new ArgumentException("Yük direnci 0,05–7500 Ω olmalı.");
            if (ActiveMode == LoadMode.CP && Level > LoadModes.Maximum(LoadMode.CP, dual)) throw new ArgumentException(dual ? "UTL8212+ için güç kanal başına en fazla 200 W olabilir." : "UTL8211+ için güç en fazla 400 W olabilir.");
            if (Reference <= 0 || (ActiveMode == LoadMode.CC ? CurrentA <= 0 || CurrentA > 40 : Level <= 0 || Level > LoadModes.Maximum(ActiveMode, dual)) || StepA <= 0 || !MeasurementSample.IsFinite(CutoffV) || CutoffV < 0 || CutoffV > 150 ||
                (Kind == TestKind.BatteryTime && (!MeasurementSample.IsFinite(DurationSeconds) || DurationSeconds <= 0 || DurationSeconds > 86400)))
                throw new ArgumentException("Akım, adım, kesme gerilimi ve süre değerlerini kontrol edin.");
        }
    }
    public sealed class ControlledFrame
    {
        public MeasurementSample Sample { get; internal set; }
        public double ReadbackA { get; internal set; }
        public long TickTimestamp { get; internal set; }
        public long MeasurementTimestamp { get; internal set; }
    }
    public sealed class LoadTestState
    {
        public Guid Id { get; internal set; }
        public TestKind Kind { get; internal set; }
        public bool IsRunning { get; internal set; }
        public double ElapsedSeconds { get; internal set; }
        public double CapacityAh { get; internal set; }
        public double RequestedA { get; internal set; }
        public double VerifiedA { get; internal set; }
        public string StopReason { get; internal set; }
        public bool OutputOffConfirmed { get; internal set; }
        public string Error { get; internal set; }
        public double BaselineVoltage { get; internal set; }
        public double TargetA { get; internal set; }
        public int ListIndex,ListCycle; public LoadMode Mode { get; internal set; }
        internal LoadTestState Copy() { return (LoadTestState)MemberwiseClone(); }
    }
    public sealed class TestUpdateEventArgs : EventArgs
    {
        public bool PlotSample { get; internal set; }
        public int Channel { get; internal set; }
        public LoadTestState State { get; internal set; }
        public MeasurementSample Sample { get; internal set; }
    }
    public sealed partial class LoadTestController
    {
        private sealed class Run
        {
            public readonly object Sync = new object();
            public CancellationTokenSource Cancel = new CancellationTokenSource();
            public LoadTestState State;
            public Task Completion;
        }
        private readonly object sync = new object();
        private readonly Dictionary<int, Run> runs = new Dictionary<int, Run>();
        private readonly SerialConnection connection;
        public event EventHandler<TestUpdateEventArgs> Updated;
        public LoadTestController(SerialConnection service) { connection = service; }
        public LoadTestState State(int channel)
        {
            Run run; lock (sync) if (!runs.TryGetValue(channel, out run)) return null;
            lock (run.Sync) return run.State.Copy();
        }
        public bool IsRunning(int channel) { LoadTestState state = State(channel); return state != null && state.IsRunning; }
        public void ClearCompleted()
        {
            lock (sync)
            {
                if (runs.Values.Any(r => !r.Completion.IsCompleted)) throw new InvalidOperationException("Önce çalışan testleri durdurun.");
                foreach (Run run in runs.Values) run.Cancel.Dispose(); runs.Clear();
            }
        }
        public Task Completion(int channel) { lock (sync) { Run run; return runs.TryGetValue(channel, out run) ? run.Completion : Task.FromResult(0); } }
        public void Start(int channel, TestPlan configuration)
        {
            TestPlan plan = configuration.Copy(); plan.Validate(connection.IsDual);
            if (!connection.IsOpen || channel < 1 || channel > connection.Identity.ChannelCount) throw new InvalidOperationException("Önce uygun cihaza bağlanın.");
            lock (sync)
            {
                Run previous;
                if (runs.TryGetValue(channel, out previous) && !previous.Completion.IsCompleted) throw new InvalidOperationException("Bu kanaldaki test henüz tamamlanmadı.");
                Run run = new Run { State = new LoadTestState { Id = Guid.NewGuid(), Kind = plan.Kind, Mode = plan.ActiveMode, TargetA = plan.ActiveMode == LoadMode.CC ? (double)plan.CurrentA : 0, IsRunning = true, StopReason = "Çalışıyor" } };
                runs[channel] = run; run.Completion = Task.Run(() => plan.Kind==TestKind.List?ExecuteList(channel,plan.Steps,run):ExecuteAsync(channel, plan, run));
            }
        }
        public async Task StopAsync(int channel)
        {
            Run run; lock (sync) { if (!runs.TryGetValue(channel, out run)) return; run.Cancel.Cancel(); }
            await run.Completion;
        }
        public async Task StopAllAsync()
        {
            Task[] pending;
            lock (sync) { foreach (Run run in runs.Values) run.Cancel.Cancel(); pending = runs.Values.Select(r => r.Completion).ToArray(); }
            await Task.WhenAll(pending);
        }
        private void Publish(int channel, Run run, MeasurementSample sample, bool plot = true)
        {
            EventHandler<TestUpdateEventArgs> handler = Updated;
            if (handler != null) { LoadTestState snapshot; lock (run.Sync) snapshot = run.State.Copy(); handler(this, new TestUpdateEventArgs { Channel = channel, State = snapshot, Sample = sample, PlotSample = plot }); }
        }
        private async Task<ControlledFrame> ReadSweepStepAsync(int channel, ControlledFrame frame, decimal reference, decimal increment, double cutoff, double powerLimit, CancellationToken token)
        {
            // A successful serial response can still contain the previous ADC sample.
            // Keep this setpoint unchanged until a real reading belongs to this step.
            double tolerance = Math.Max(0.001, (double)increment * 0.45);
            double verified = frame.ReadbackA; long written = frame.TickTimestamp;
            Stopwatch waiting = Stopwatch.StartNew();
            while (Math.Abs(frame.Sample.Current - (double)reference) > tolerance)
            {
                token.ThrowIfCancellationRequested();
                if (cutoff > 0 && frame.Sample.Voltage <= cutoff) return frame;
                if (frame.Sample.Power > powerLimit) return frame;
                if (waiting.ElapsedMilliseconds >= 1500)
                    throw new TimeoutException(String.Format(CultureInfo.CurrentCulture, "Akım adımı okunamadı: ayar {0:0.000} A, son ölçüm {1:0.000} A. Sonraki adıma geçilmedi.", reference, frame.Sample.Current));
                await Task.Delay(10, token);
                frame = await connection.ReadControlledFrameWithRetryAsync(channel, token);
                frame.ReadbackA = verified; frame.TickTimestamp = written;
            }
            return frame;
        }
        private async Task ExecuteAsync(int channel, TestPlan plan, Run run)
        {
            CancellationToken token = run.Cancel.Token;
            string reason = "Tamamlandı", error = null;
            Stopwatch clock = new Stopwatch();
            CancellationTokenSource deadline = null;
            double previousSeconds = 0, previousCurrent = 0;
            bool dual = connection.IsDual; double powerLimit = LoadModes.PowerLimit(plan.ActiveMode, dual);
            try
            {
                await connection.PrepareTestAsync(channel, plan.IsBattery, token, plan.ActiveMode, plan.ActiveMode == LoadMode.CC ? (decimal?)plan.CurrentA : null);
                ControlledFrame baseline = await connection.ReadControlledFrameAsync(channel, token);
                if (!MeasurementSample.IsFinite(baseline.Sample.Voltage)) throw new InvalidOperationException("Başlangıç gerilimi okunamadı.");
                lock (run.Sync) run.State.BaselineVoltage = baseline.Sample.Voltage;
                Publish(channel, run, null);
                bool voltageCutoffEnabled = plan.Kind != TestKind.CurrentSweep || plan.CutoffV > 0;
                bool canRun = plan.Kind == TestKind.BatteryTime || !voltageCutoffEnabled || baseline.Sample.Voltage > plan.CutoffV;
                if (!canRun) reason = "Kesme gerilimi";
                clock.Start();
                if (plan.Kind == TestKind.BatteryTime)
                {
                    deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(plan.DurationSeconds)); token = deadline.Token;
                }
                decimal reference = plan.Kind == TestKind.CurrentSweep ? 0 : plan.Reference;
                bool first = true;
                bool inputEnabled = false;
                decimal appliedReference = -1; long stepStarted = 0; double verifiedReference = 0;
                while (canRun)
                {
                    token.ThrowIfCancellationRequested();
                    if (plan.Kind == TestKind.BatteryTime && clock.Elapsed.TotalSeconds >= plan.DurationSeconds) { reason = "Süre sınırı"; break; }
                    bool applying = first || (plan.Kind == TestKind.CurrentSweep && reference != appliedReference);
                    // Keep the zero-current plot baseline OFF. Open the load only after
                    // writing and verifying the first positive sweep reference.
                    bool enableInput = applying && !inputEnabled && (plan.Kind != TestKind.CurrentSweep || reference > 0);
                    ControlledFrame frame = applying
                        ? await connection.ApplyReferenceAndMeasureAsync(channel, (double)reference, enableInput, token, plan.ActiveMode, plan.Kind == TestKind.CurrentSweep ? Math.Min(100, plan.StepMilliseconds) : 100, plan.Kind == TestKind.CurrentSweep)
                        : plan.Kind == TestKind.CurrentSweep ? await connection.ReadControlledFrameWithRetryAsync(channel, token) : await connection.ReadControlledFrameAsync(channel, token);
                    if (enableInput) inputEnabled = true;
                    token.ThrowIfCancellationRequested();
                    if (plan.Kind == TestKind.CurrentSweep && applying && reference > 0)
                        frame = await ReadSweepStepAsync(channel, frame, reference, reference - appliedReference, plan.CutoffV, powerLimit, token);
                    if (applying) { appliedReference = reference; stepStarted = frame.TickTimestamp; verifiedReference = frame.ReadbackA; }
                    double seconds = clock.Elapsed.TotalSeconds;
                    frame.Sample.TimeSeconds = seconds;
                    if (!MeasurementSample.IsFinite(frame.Sample.Voltage) || !MeasurementSample.IsFinite(frame.Sample.Current) || !MeasurementSample.IsFinite(frame.Sample.Power))
                        throw new InvalidOperationException("Geçerli gerilim/akım/güç ölçümü alınamadı.");
                    double current = Math.Max(0, frame.Sample.Current);
                    lock (run.Sync)
                    {
                        run.State.ElapsedSeconds = seconds; run.State.RequestedA = (double)reference;
                        if (applying) run.State.VerifiedA = verifiedReference;
                        run.State.CapacityAh += (first ? current : (previousCurrent + current) / 2) * Math.Max(0, seconds - previousSeconds) / 3600;
                    }
                    previousSeconds = seconds; previousCurrent = current;
                    Publish(channel, run, frame.Sample, plan.Kind != TestKind.CurrentSweep || applying);
                    if (frame.Sample.Power > powerLimit) { reason = LoadModes.PowerStop(frame.Sample.Power, dual); break; }
                    if (plan.Kind != TestKind.BatteryTime && voltageCutoffEnabled && frame.Sample.Voltage <= plan.CutoffV) { reason = "Kesme gerilimi"; break; }
                    if (plan.Kind == TestKind.CurrentSweep && reference >= plan.CurrentA) { reason = "Hedef akıma ulaşıldı"; break; }
                    first = false;
                    double elapsedMs = (Stopwatch.GetTimestamp() - frame.MeasurementTimestamp) * 1000.0 / Stopwatch.Frequency;
                    double delay = Math.Max(0, 100 - elapsedMs);
                    if (plan.Kind == TestKind.CurrentSweep) delay = Math.Min(delay, Math.Max(0, plan.StepMilliseconds - (Stopwatch.GetTimestamp() - stepStarted) * 1000.0 / Stopwatch.Frequency));
                    if (plan.Kind == TestKind.BatteryTime) delay = Math.Min(delay, Math.Max(0, (plan.DurationSeconds - clock.Elapsed.TotalSeconds) * 1000));
                    if (delay > 0) await Task.Delay((int)Math.Ceiling(delay), token);
                    if (plan.Kind == TestKind.CurrentSweep && (Stopwatch.GetTimestamp() - stepStarted) * 1000.0 / Stopwatch.Frequency >= plan.StepMilliseconds) reference = Math.Min(plan.CurrentA, reference + plan.StepA);
                }
            }
            catch (OperationCanceledException) { reason = !run.Cancel.IsCancellationRequested && plan.Kind == TestKind.BatteryTime ? "Süre sınırı" : "Kullanıcı durdurdu"; }
            catch (Exception ex) { reason = "Test hatası"; error = ex.Message; }
            if (error == null)
            {
                double end = reason == "Süre sınırı" ? plan.DurationSeconds : reason == "Kullanıcı durdurdu" ? clock.Elapsed.TotalSeconds : previousSeconds;
                lock (run.Sync) { if (previousSeconds > 0) run.State.CapacityAh += previousCurrent * Math.Max(0, end - previousSeconds) / 3600; run.State.ElapsedSeconds = end; }
            }
            bool off = false;
            try { await connection.StopControlledChannelAsync(channel); off = true; }
            catch (Exception ex) { error = (error == null ? "" : error + " | ") + "Yükün kapandığı doğrulanamadı: " + ex.Message; reason = "OFF doğrulanamadı"; }
            if (deadline != null) deadline.Dispose();
            lock (run.Sync) { run.State.IsRunning = false; run.State.StopReason = reason; run.State.Error = error; run.State.OutputOffConfirmed = off; }
            Publish(channel, run, null);
        }
    }
}
