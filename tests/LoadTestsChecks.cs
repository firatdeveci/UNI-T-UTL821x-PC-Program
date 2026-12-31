using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UniLoad;

internal sealed class ProtocolPort : IPort
{
    public bool IsOpen { get; private set; }
    public readonly bool[] Input = new bool[3];
    public readonly double[] Reference = new double[3];
    public readonly int[] OnSamples = new int[3];
    public readonly List<string> Commands = new List<string>();
    public readonly List<double> References = new List<double>();
    public readonly List<long> ReferenceTimes = new List<long>();
    public readonly List<double> OnReferences = new List<double>();
    public bool LatchZeroOnEnable;
    private readonly bool[] zeroLatched = new bool[3];
    public double MeasuredFraction = 1;
    public Func<double,double> CurrentTransform;
    public string Model = "UTL8212+";
    public bool LowRange = true;
    public double LowCurrentClamp = Double.PositiveInfinity;
    public double WrongReferenceFrom = Double.PositiveInfinity;
    public bool FailOffAfterOn, EverOn;
    public string Mode = "CURR";
    public int MeasurementDelayMs;
    public int StaleSamplesPerChange;
    public int OvershootSamplesPerChange, MeasurementFailuresRemaining;
    public double PowerBias;
    private readonly int[] staleLeft = new int[3];
    private readonly int[] overshootLeft = new int[3];
    private readonly double[] previousReference = new double[3];
    public Func<int, double> Voltage;
    private int channel = 1;
    public void Open() { IsOpen = true; }
    public void Close() { IsOpen = false; }
    public void Dispose() { IsOpen = false; }
    public void WriteCommand(string command)
    {
        Commands.Add(channel + ":" + command);
        if (command.StartsWith("CURR:RANGE ")) { LowRange = command.EndsWith("MIN"); return; }
        if (command == SerialConnection.ShortcutOffCommand) return;
        if (command.StartsWith("CHANnel ")) { channel = Int32.Parse(command.Substring(8)); return; }
        if (command.StartsWith("CURR ") || command.StartsWith("VOLT ") || command.StartsWith("RES ") || command.StartsWith("POW "))
        {
            previousReference[channel] = Reference[channel]; staleLeft[channel] = StaleSamplesPerChange;
            overshootLeft[channel] = OvershootSamplesPerChange;
            Reference[channel] = Double.Parse(command.Substring(command.IndexOf(' ') + 1), CultureInfo.InvariantCulture);
            References.Add(Reference[channel]); ReferenceTimes.Add(Stopwatch.GetTimestamp()); return;
        }
        if (command == "INP 1") { Input[channel] = true; EverOn = true; OnReferences.Add(Reference[channel]); zeroLatched[channel] = LatchZeroOnEnable && Reference[channel] == 0; return; }
        if (command == "INP 0")
        {
            if (FailOffAfterOn && EverOn) throw new IOException("Simulated OFF failure");
            Input[channel] = false; return;
        }
        if (command.StartsWith("MODE ")) return;
        throw new Exception("Unexpected command " + command);
    }
    public string Query(string command, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); Commands.Add(channel + ":" + command);
        if (command == "*IDN?") return "UNI-TREND," + Model + ",PROTOCOL-TEST,V1.0";
        if (command == "MODE?") return Mode;
        if (command == "INP?") return Input[channel] ? "1" : "0";
        if (command == "CURR?" || command == "VOLT?" || command == "RES?" || command == "POW?") return (Reference[channel] + (Reference[channel] >= WrongReferenceFrom ? 0.05 : 0)).ToString("0.000", CultureInfo.InvariantCulture) + (command == "CURR?" ? "A" : command == "VOLT?" ? "V" : command == "RES?" ? "ohm" : "W");
        if (command == "MEAS:REAL?")
        {
            if (Input[channel] && MeasurementFailuresRemaining > 0) { MeasurementFailuresRemaining--; throw new TimeoutException("Simulated missing measurement"); }
            if (Input[channel] && MeasurementDelayMs > 0 && token.WaitHandle.WaitOne(MeasurementDelayMs)) token.ThrowIfCancellationRequested();
            if (Input[channel]) OnSamples[channel]++;
            double voltage = Voltage == null ? 12 : Voltage(channel);
            double measuredReference = Reference[channel];
            if (Input[channel] && staleLeft[channel] > 0) { measuredReference = previousReference[channel]; staleLeft[channel]--; }
            else if (Input[channel] && overshootLeft[channel] > 0) { measuredReference += Reference[channel]-previousReference[channel]; overshootLeft[channel]--; }
            double current = Input[channel] ? measuredReference * MeasuredFraction : 0;
            if (zeroLatched[channel]) current = 0;
            if (LowRange) current = Math.Min(current, LowCurrentClamp);
            if (Input[channel] && CurrentTransform != null) current = CurrentTransform(current);
            return String.Format(CultureInfo.InvariantCulture, "{0}V,{1}A,{2}W,{3}ohm", voltage, current, voltage * current + PowerBias, current > 0 ? voltage / current : 0);
        }
        throw new Exception("Unexpected query " + command);
    }
}
internal static class LoadTestsChecks
{
    private static int checks;
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    private static TestPlan Sweep(decimal target, decimal step, double cutoff = 5)
    { return new TestPlan { Kind = TestKind.CurrentSweep, CurrentA = target, StepA = step, CutoffV = cutoff }; }
    private static async Task<SerialConnection> Connect(ProtocolPort port)
    {
        SerialConnection connection = new SerialConnection((n, b) => port);
        await connection.ConnectAsync("COM99", 115200, CancellationToken.None); return connection;
    }
    public static async Task<int> RunAsync()
    {
        ProtocolPort port = new ProtocolPort { MeasuredFraction = 0.998 }; SerialConnection connection = await Connect(port);
        LoadTestController runner = new LoadTestController(connection); List<TestUpdateEventArgs> samples = new List<TestUpdateEventArgs>();
        runner.Updated += (s, e) => { if (e.Sample != null) samples.Add(e); };
        runner.Start(1, Sweep(0.25m, 0.1m)); await runner.Completion(1);
        Check(port.References.SequenceEqual(new[] { 0.0, 0.1, 0.2, 0.25 }), "Sweep starts at zero, follows steps and includes non-multiple final target");
        Check(samples.Count == 4 && Math.Abs(samples[1].Sample.Current - 0.0998) < 1e-9, "Plot samples use measured current rather than requested reference");
        Check(samples.All(s => Math.Abs(s.State.RequestedA - s.State.VerifiedA) <= 0.001), "Every plotted step has matching programmed-current readback");
        for (int i = 1; i < port.ReferenceTimes.Count; i++) Check((port.ReferenceTimes[i] - port.ReferenceTimes[i - 1]) * 1000.0 / Stopwatch.Frequency >= 95, "Sweep reference spacing targets 100ms without catch-up bursts");
        for (int i = 0; i < port.Commands.Count; i++)
            if (port.Commands[i].Contains(":CURR ")) Check(port.Commands[i + 1].EndsWith(":CURR?"), "Reference write immediately followed by readback before measurement");
        Check(runner.State(1).StopReason == "Hedef akıma ulaşıldı" && runner.State(1).OutputOffConfirmed && !port.Input[1], "Target reached shuts output down and confirms OFF");
        await connection.DisconnectAsync();

        port = new ProtocolPort { StaleSamplesPerChange = 2 }; connection = await Connect(port); runner = new LoadTestController(connection);
        samples.Clear(); runner.Updated += (s, e) => { if (e.Sample != null) samples.Add(e); };
        runner.Start(1, Sweep(0.3m, 0.1m)); await runner.Completion(1);
        Check(samples.Select(s => Math.Round(s.Sample.Current, 3)).SequenceEqual(new[] { 0.0, 0.1, 0.2, 0.3 }), "Old ADC readings are reread at the same setpoint so measured steps are not skipped");
        Check(port.OnSamples[1] == 9 && runner.State(1).Error == null && port.References.SequenceEqual(new[] {0.0,0.1,0.2,0.3}), "Two cached replies per step cause reads, never extra setpoint writes");
        await connection.DisconnectAsync();

        port = new ProtocolPort { MeasurementFailuresRemaining=3 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1,Sweep(0.3m,0.1m)); await runner.Completion(1);
        Check(runner.State(1).Error!=null && runner.State(1).OutputOffConfirmed && port.References.SequenceEqual(new[] {0.0,0.1}), "Three failed measurements shut down without sending the next current step");
        await connection.DisconnectAsync();

        port = new ProtocolPort { MeasuredFraction=0 }; port.Voltage = c=>port.OnSamples[c]>=3?4:12;
        connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1,Sweep(0.3m,0.1m)); await runner.Completion(1);
        Check(runner.State(1).Error==null && runner.State(1).StopReason=="Kesme gerilimi" && runner.State(1).OutputOffConfirmed && port.References.Count==2, "Voltage cutoff remains active while rereading an unmeasured current step");
        await connection.DisconnectAsync();

        port = new ProtocolPort { MeasuredFraction=0 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1,Sweep(0.3m,0.1m));
        Stopwatch waitForRetry=Stopwatch.StartNew(); while(port.OnSamples[1]<2 && waitForRetry.ElapsedMilliseconds<1000) await Task.Delay(10);
        Stopwatch cancelRetry=Stopwatch.StartNew(); await runner.StopAsync(1);
        Check(cancelRetry.ElapsedMilliseconds<500 && runner.State(1).Error==null && runner.State(1).OutputOffConfirmed && port.References.Count==2, "User stop interrupts the repeated-read wait immediately and confirms OFF");
        await connection.DisconnectAsync();

        port = new ProtocolPort { LatchZeroOnEnable = true }; connection = await Connect(port); runner = new LoadTestController(connection);
        samples.Clear(); runner.Updated += (s,e) => { if(e.Sample != null && e.PlotSample) samples.Add(e); };
        runner.Start(1, Sweep(0.3m,0.1m)); await runner.Completion(1);
        Check(port.OnReferences.SequenceEqual(new[] {0.1}), "Sweep enables input once, only after the first positive reference");
        Check(samples.Select(s=>Math.Round(s.Sample.Current,3)).SequenceEqual(new[] {0.0,0.1,0.2,0.3}), "Zero-enable device simulation retains the first 0.1A step and every subsequent real plot point");
        Check(runner.State(1).Error == null && runner.State(1).OutputOffConfirmed, "Positive-reference startup completes and confirms input OFF");
        await connection.DisconnectAsync();

        port = new ProtocolPort { MeasuredFraction = 0.5 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, Sweep(0.3m, 0.1m)); await runner.Completion(1);
        Check(runner.State(1).Error != null && runner.State(1).OutputOffConfirmed && port.References.SequenceEqual(new[] {0.0,0.1}), "Unreached current step stops safely without advancing to the next reference");
        await connection.DisconnectAsync();

        port = new ProtocolPort(); port.Voltage = c => port.Input[c] && port.Reference[c] >= 0.2 ? 4 : 12;
        connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, Sweep(0.5m, 0.1m)); await runner.Completion(1);
        Check(port.References.SequenceEqual(new[] { 0.0, 0.1, 0.2 }) && runner.State(1).StopReason == "Kesme gerilimi" && !port.Input[1], "Voltage cutoff stops sweep before target");
        await connection.DisconnectAsync();

        foreach (bool startsAtZero in new[] {false,true})
        foreach (int channel in new[] {1,2})
        {
            port = new ProtocolPort { StaleSamplesPerChange=2 };
            port.Voltage = c => startsAtZero || (port.Input[c] && port.Reference[c]>=0.2) ? 0 : 12;
            connection = await Connect(port); runner = new LoadTestController(connection);
            var zeroCutoffPoints = new List<TestUpdateEventArgs>();
            runner.Updated += (s,e)=> { if(e.Sample!=null && e.PlotSample) zeroCutoffPoints.Add(e); };
            runner.Start(channel,Sweep(0.3m,0.1m,0)); await runner.Completion(channel);
            Check(runner.State(channel).Error==null && runner.State(channel).StopReason=="Hedef akıma ulaşıldı" && runner.State(channel).OutputOffConfirmed, "Zero-volt sweep cutoff is disabled through baseline, rereads and completion on CH"+channel);
            Check(port.References.SequenceEqual(new[] {0.0,0.1,0.2,0.3}) && zeroCutoffPoints.Select(e=>e.Sample.Current).SequenceEqual(new[] {0.0,0.1,0.2,0.3}) && zeroCutoffPoints.Last().Sample.Voltage==0, "Actual zero voltage does not stop the real measured current sequence");
            await connection.DisconnectAsync();
        }

        port = new ProtocolPort { WrongReferenceFrom = 0.15 }; connection = await Connect(port); runner = new LoadTestController(connection);
        samples.Clear(); runner.Updated += (s, e) => { if (e.Sample != null) samples.Add(e); };
        runner.Start(1, Sweep(0.5m, 0.1m)); await runner.Completion(1);
        Check(samples.Count == 2 && runner.State(1).Error.Contains("referansı doğrulanamadı") && !port.Input[1], "Wrong reference readback is never plotted and shuts output off");
        await connection.DisconnectAsync();

        port = new ProtocolPort(); port.Voltage = c => port.Input[c] && port.OnSamples[c] >= 3 ? 4 : 12;
        connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, new TestPlan { Kind = TestKind.ConstantCurrent, CurrentA = 1, StepA = 0.1m, CutoffV = 5 }); await runner.Completion(1);
        Check(port.References.Count == 1 && port.OnSamples[1] == 3 && runner.State(1).StopReason == "Kesme gerilimi", "Constant load keeps one reference until voltage cutoff");
        Check(runner.State(1).CapacityAh > 0, "Constant load also integrates measured-current capacity");
        await connection.DisconnectAsync();

        port = new ProtocolPort { MeasuredFraction = 0.8 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, new TestPlan { Kind = TestKind.BatteryTime, CurrentA = 0.6m, StepA = 0.1m, DurationSeconds = 0.26 }); await runner.Completion(1);
        Check(runner.State(1).StopReason == "Süre sınırı" && Math.Abs(runner.State(1).ElapsedSeconds - 0.26) < 0.001 && !port.Input[1], "Battery time cutoff stops at configured duration");
        Check(Math.Abs(runner.State(1).CapacityAh - 0.48 * 0.26 / 3600) < 1e-8, "Battery capacity integrates measured current through time cutoff");
        await connection.DisconnectAsync();

        port = new ProtocolPort { MeasurementDelayMs = 160 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, new TestPlan { Kind = TestKind.BatteryTime, CurrentA = 0.5m, StepA = 0.1m, DurationSeconds = 0.25 }); await runner.Completion(1);
        Check(runner.State(1).StopReason == "Süre sınırı" && runner.State(1).Error == null && !port.Input[1], "Battery deadline cancels a delayed measurement and turns input off");
        await connection.DisconnectAsync();

        port = new ProtocolPort { Voltage = c => 3 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, Sweep(1, 0.1m)); await runner.Completion(1);
        Check(!port.EverOn && runner.State(1).StopReason == "Kesme gerilimi", "Low initial voltage never energizes input");
        await connection.DisconnectAsync();

        port = new ProtocolPort { Mode = "VOLT" }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, Sweep(1, 0.1m)); await runner.Completion(1);
        Check(!port.EverOn && runner.State(1).Error.Contains("CC modu"), "Unexpected mode fails before load enable"); await connection.DisconnectAsync();

        port = new ProtocolPort(); connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, Sweep(3, 0.1m)); runner.Start(2, new TestPlan { Kind = TestKind.BatteryTime, CurrentA = 0.5m, StepA = 0.1m, DurationSeconds = 0.4 });
        await Task.Delay(160); await runner.StopAsync(1);
        Check(!port.Input[1] && runner.State(1).StopReason == "Kullanıcı durdurdu", "User stop cancels active sweep and confirms output OFF");
        await runner.Completion(2); Check(runner.State(2).StopReason == "Süre sınırı", "Stopping CH1 leaves CH2 time test independent");
        await connection.DisconnectAsync();

        port = new ProtocolPort { FailOffAfterOn = true }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1, Sweep(0.1m, 0.1m)); await runner.Completion(1);
        Check(!runner.State(1).OutputOffConfirmed && runner.State(1).Error.Contains("kapandığı doğrulanamadı"), "OFF verification failure is explicitly reported");
        bool rejected = false; try { await connection.DisconnectAsync(); } catch (IOException) { rejected = true; }
        Check(rejected && !port.IsOpen, "Disconnect retries OFF and still releases transport on failure");
        foreach (LoadMode mode in new[] { LoadMode.CV, LoadMode.CR, LoadMode.CP })
        {
            port = new ProtocolPort { Mode = LoadModes.Command(mode) }; port.Voltage = c => port.Input[c] && port.OnSamples[c] >= 3 ? 4 : 12;
            connection = await Connect(port); runner = new LoadTestController(connection);
            runner.Start(1, new TestPlan { Kind = TestKind.ConstantCurrent, Mode = mode, Level = 10, StepA = 0.1m, CutoffV = 5 }); await runner.Completion(1);
            string command = LoadModes.Command(mode);
            int setIndex = port.Commands.IndexOf("1:" + command + " " + LoadModes.FormatReference(mode, 10));
            Check(setIndex >= 0 && port.Commands[setIndex + 1] == "1:" + command + "?" && port.Commands.Contains("1:MODE " + command), mode + " uses its own mode, setpoint and verification query");
            Check(runner.State(1).Mode == mode && runner.State(1).VerifiedA == 10 && runner.State(1).OutputOffConfirmed && runner.State(1).StopReason == "Kesme gerilimi", mode + " stays constant until cutoff and confirms OFF");
            await connection.DisconnectAsync();
            port = new ProtocolPort { Mode = command, WrongReferenceFrom = 0 }; connection = await Connect(port); runner = new LoadTestController(connection);
            runner.Start(1, new TestPlan { Kind = TestKind.ConstantCurrent, Mode = mode, Level = 10, StepA = 0.1m, CutoffV = 5 }); await runner.Completion(1);
            Check(!port.EverOn && runner.State(1).Error.Contains("referansı doğrulanamadı"), mode + " readback mismatch never enables load");
            await connection.DisconnectAsync();
        }
        foreach (LoadMode mode in new[] { LoadMode.CC, LoadMode.CV, LoadMode.CR, LoadMode.CP })
        {
            port = new ProtocolPort { Mode = LoadModes.Command(mode) }; connection = await Connect(port);
            await connection.PrepareTestAsync(1, false, CancellationToken.None, mode);
            ControlledFrame frame = await connection.ApplyReferenceAndMeasureAsync(1, 1.234, true, CancellationToken.None, mode);
            string expected = mode == LoadMode.CR || mode == LoadMode.CP ? "1.23" : "1.234";
            Check(port.Commands.Contains("1:" + LoadModes.Command(mode) + " " + expected), mode + " reference uses supported decimal precision");
            Check(Math.Abs(frame.ReadbackA - Double.Parse(expected, CultureInfo.InvariantCulture)) < 1e-8, mode + " verifies the quantized reference");
            await connection.StopControlledChannelAsync(1); await connection.DisconnectAsync();
        }
        port = new ProtocolPort(); connection = await Connect(port); runner = new LoadTestController(connection);
        TestPlan slow = Sweep(0.2m, 0.1m); slow.StepMilliseconds = 450;
        int plotted = 0, acquired = 0;
        runner.Updated += (s, e) => { if (e.Sample != null) { acquired++; if (e.PlotSample) plotted++; } };
        runner.Start(1, slow); await runner.Completion(1);
        Check(port.References.SequenceEqual(new[] { 0.0, 0.1, 0.2 }) && plotted == 3 && acquired > plotted, "Slow sweep plots each reference once while continuing live readings");
        Check(port.ReferenceTimes.Zip(port.ReferenceTimes.Skip(1), (a, b) => (b - a) * 1000.0 / Stopwatch.Frequency).All(ms => ms >= 445), "Configured 450ms step duration is respected including the zero baseline");
        await connection.DisconnectAsync();
        port = new ProtocolPort(); int cutoffReadings = 0; port.Voltage = c => ++cutoffReadings >= 4 ? 4 : 12;
        connection = await Connect(port); runner = new LoadTestController(connection);
        slow = Sweep(1m, 0.1m); slow.StepMilliseconds = 50000;
        Stopwatch cutoffClock = Stopwatch.StartNew(); runner.Start(1, slow); await runner.Completion(1);
        Check(cutoffClock.ElapsedMilliseconds < 1500 && port.References.Count == 1 && runner.State(1).StopReason == "Kesme gerilimi" && runner.State(1).OutputOffConfirmed, "Long zero-baseline hold still detects cutoff without waiting for the next reference");
        await connection.DisconnectAsync();
        foreach (int invalid in new[] { 49, 50001 })
        {
            slow.StepMilliseconds = invalid; bool invalidDurationRejected = false;
            try { slow.Validate(); } catch (ArgumentException) { invalidDurationRejected = true; }
            Check(invalidDurationRejected, "Step duration rejects out-of-range values");
        }
        port = new ProtocolPort(); connection = await Connect(port); runner = new LoadTestController(connection);
        TestPlan fast = Sweep(0.2m, 0.1m); fast.StepMilliseconds = 50;
        runner.Start(1, fast); await runner.Completion(1);
        Check(port.References.SequenceEqual(new[] { 0.0, 0.1, 0.2 }) && runner.State(1).OutputOffConfirmed && runner.State(1).Error == null, "50ms sweep retains verified references and OFF confirmation");
        Check(port.ReferenceTimes.Zip(port.ReferenceTimes.Skip(1), (a, b) => (b - a) * 1000.0 / Stopwatch.Frequency).All(ms => ms >= 49 && ms < 145), "50ms setting removes the previous hardcoded 100ms dwell");
        await connection.DisconnectAsync();
        port = new ProtocolPort { Model = "UTL8211+", LowCurrentClamp = 4.311 }; connection = await Connect(port);
        await connection.PrepareTestAsync(1, false, CancellationToken.None);
        ControlledFrame clipped = await connection.ApplyReferenceAndMeasureAsync(1, 5, true, CancellationToken.None);
        Check(clipped.ReadbackA == 5 && clipped.Sample.Current == 4.311, "Reproduces 5A reference with 4.311A actual current in leftover low range");
        await connection.StopControlledChannelAsync(1);
        runner = new LoadTestController(connection);
        var firstSample = new TaskCompletionSource<MeasurementSample>();
        runner.Updated += (s,e) => { if(e.Sample != null) firstSample.TrySetResult(e.Sample); };
        runner.Start(1,new TestPlan { Kind = TestKind.ConstantCurrent, CurrentA = 5, StepA = 0.1m, CutoffV = 0 });
        Task sampleResult = await Task.WhenAny(firstSample.Task,Task.Delay(3000));
        await runner.StopAsync(1);
        Check(sampleResult == firstSample.Task && firstSample.Task.Result.Current == 5 && !port.LowRange && runner.State(1).OutputOffConfirmed, "Constant CC selects high range before 5A load and restores full requested current");
        runner.Start(1,Sweep(5m,1m)); await runner.Completion(1);
        Check(runner.State(1).Error == null && runner.State(1).VerifiedA == 5 && !port.LowRange && runner.State(1).OutputOffConfirmed, "Sweep also passes beyond 4.3A with target-selected high range");
        await connection.DisconnectAsync();
        foreach(string model in new[] {"UTL8211+","UTL8212+"})
        {
            decimal most = model == "UTL8211+" ? 40m : 20m;
            // 6 V keeps the full rated current inside the 400 W / 200 W rating.
            port = new ProtocolPort { Model = model, Voltage = c => 6 }; connection = await Connect(port); runner = new LoadTestController(connection);
            foreach(TestKind kind in new[] {TestKind.ConstantCurrent,TestKind.CurrentSweep,TestKind.BatteryVoltage,TestKind.BatteryTime})
            {
                bool refused = false;
                try { runner.Start(1,new TestPlan { Kind = kind, CurrentA = most + 0.001m, StepA = most, CutoffV = 5, DurationSeconds = 60 }); } catch(ArgumentException) { refused = true; }
                Check(refused && !port.EverOn && port.References.Count == 0, model + " refuses more than its rated current: " + kind);
            }
            runner.Start(1,Sweep(most,most)); await runner.Completion(1);
            Check(runner.State(1).Error == null && runner.State(1).VerifiedA == (double)most && runner.State(1).OutputOffConfirmed, model + " accepts its full rated current");
            await connection.PrepareTestAsync(1,false,CancellationToken.None);
            bool blocked = false;
            try { await connection.ApplyReferenceAndMeasureAsync(1,(double)most+0.001,false,CancellationToken.None); } catch(ArgumentOutOfRangeException) { blocked = true; }
            Check(blocked, model + " connection layer blocks excess current");
            decimal watts = model == "UTL8211+" ? 400m : 200m;
            foreach(var limit in new[] { new { Mode = LoadMode.CR, Low = 0.05m, High = 7500m }, new { Mode = LoadMode.CP, Low = 0.01m, High = watts } })
            {
                foreach(decimal bad in new[] { limit.Low - 0.01m, limit.High + 0.01m })
                {
                    int sent = port.References.Count; bool refused = false, listRefused = false, wireRefused = false;
                    try { runner.Start(1,new TestPlan { Kind = TestKind.ConstantCurrent, Mode = limit.Mode, CurrentA = 1, Level = bad, StepA = 0.1m, CutoffV = 5 }); } catch(ArgumentException) { refused = true; }
                    var steps = new StepList { Mode = limit.Mode, Count = 1 }; steps.Rows[0].Value = bad;
                    try { steps.Validate(model == "UTL8212+"); } catch(ArgumentException) { listRefused = true; }
                    if(bad == 0) wireRefused = true;
                    else try { await connection.ApplyReferenceAndMeasureAsync(1,(double)bad,false,CancellationToken.None,limit.Mode); } catch(ArgumentOutOfRangeException) { wireRefused = true; }
                    Check(refused && listRefused && wireRefused && port.References.Count == sent, model + " refuses " + limit.Mode + " " + bad);
                }
                foreach(decimal good in new[] { limit.Low, limit.High })
                {
                    new TestPlan { Kind = TestKind.ConstantCurrent, Mode = limit.Mode, CurrentA = 1, Level = good, StepA = 0.1m, CutoffV = 5 }.Validate(model == "UTL8212+");
                    var steps = new StepList { Mode = limit.Mode, Count = 1 }; steps.Rows[0].Value = good; steps.Validate(model == "UTL8212+");
                    ControlledFrame applied = await connection.ApplyReferenceAndMeasureAsync(1,(double)good,false,CancellationToken.None,limit.Mode);
                    Check(applied.ReadbackA == (double)good, model + " accepts " + limit.Mode + " " + good);
                }
            }
            await connection.DisconnectAsync();
        }
        foreach(string model in new[] {"UTL8211+","UTL8212+"})
        {
            bool dual = model == "UTL8212+"; int ch = dual ? 2 : 1; double rated = dual ? 200 : 400;
            // The simulated current equals the reference, so the voltage sets the power.
            var over = new List<TestPlan>();
            foreach(LoadMode mode in new[] {LoadMode.CC,LoadMode.CV,LoadMode.CR}) over.Add(new TestPlan { Kind = TestKind.ConstantCurrent, Mode = mode, CurrentA = 10, Level = 10, StepA = 0.1m });
            over.Add(Sweep(12,2,0));
            over.Add(new TestPlan { Kind = TestKind.BatteryVoltage, CurrentA = 10, StepA = 0.1m, CutoffV = 5 });
            over.Add(new TestPlan { Kind = TestKind.BatteryTime, CurrentA = 10, StepA = 0.1m, DurationSeconds = 30 });
            foreach(LoadMode mode in new[] {LoadMode.CC,LoadMode.CV,LoadMode.CR}) { var steps = new StepList { Mode = mode, Count = 2 }; steps.Rows[0].Value = 1; steps.Rows[0].Milliseconds = 250; steps.Rows[1].Value = 10; steps.Rows[1].Milliseconds = 30000; over.Add(new TestPlan { Kind = TestKind.List, Steps = steps }); }
            foreach(TestPlan plan in over)
            {
                LoadMode mode = plan.Kind == TestKind.List ? plan.Steps.Mode : plan.ActiveMode; string name = model + " " + plan.Kind + " " + mode;
                port = new ProtocolPort { Model = model, Mode = LoadModes.Command(mode), Voltage = c => rated / 10 + 0.01 }; connection = await Connect(port); runner = new LoadTestController(connection);
                runner.Start(ch,plan); await Task.WhenAny(runner.Completion(ch),Task.Delay(4000)); bool ended = !runner.IsRunning(ch); await runner.StopAsync(ch);
                LoadTestState state = runner.State(ch);
                Check(ended && state.Error == null && state.StopReason.StartsWith("Güç sınırı aşıldı") && state.OutputOffConfirmed && !port.Input[ch] && port.References.Last() == 10, name + " above rated power turns the load off: " + state.StopReason);
                await connection.DisconnectAsync();
            }
            foreach(var hold in new[] { new { Mode = LoadMode.CC, Level = 10m, Bias = 0.0, Stops = false }, new { Mode = LoadMode.CP, Level = (decimal)rated, Bias = rated * 0.015, Stops = false }, new { Mode = LoadMode.CP, Level = (decimal)rated, Bias = rated * 0.025, Stops = true } })
            {
                // CC runs exactly at the rating; CP reports the rating plus a measurement error.
                port = new ProtocolPort { Model = model, Mode = LoadModes.Command(hold.Mode), PowerBias = hold.Bias, Voltage = c => hold.Mode == LoadMode.CP ? 1 : rated / 10 }; connection = await Connect(port); runner = new LoadTestController(connection);
                runner.Start(ch,new TestPlan { Kind = TestKind.ConstantCurrent, Mode = hold.Mode, CurrentA = 10, Level = hold.Level, StepA = 0.1m });
                await Task.WhenAny(runner.Completion(ch),Task.Delay(700)); bool ended = !runner.IsRunning(ch); await runner.StopAsync(ch);
                Check(port.EverOn && ended == hold.Stops && runner.State(ch).OutputOffConfirmed && runner.State(ch).StopReason.StartsWith("Güç sınırı") == hold.Stops, model + " " + hold.Mode + " at rated power, bias " + hold.Bias + " W");
                await connection.DisconnectAsync();
            }
        }
        port = new ProtocolPort { Voltage = c => c == 2 ? 30 : 12 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1,new TestPlan { Kind = TestKind.ConstantCurrent, CurrentA = 1, StepA = 0.1m }); runner.Start(2,new TestPlan { Kind = TestKind.ConstantCurrent, CurrentA = 10, StepA = 0.1m });
        await Task.WhenAny(runner.Completion(2),Task.Delay(4000));
        Check(!runner.IsRunning(2) && !port.Input[2] && runner.IsRunning(1) && port.Input[1], "CH2 power stop leaves CH1 running");
        await runner.StopAsync(1); await connection.DisconnectAsync();
        port = new ProtocolPort { MeasuredFraction = 0.5, Voltage = c => 60 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1,Sweep(10,10,0)); await runner.Completion(1);
        Check(runner.State(1).Error == null && runner.State(1).StopReason.StartsWith("Güç sınırı aşıldı") && runner.State(1).OutputOffConfirmed, "Power limit also acts while a sweep step is being reread");
        await connection.DisconnectAsync();
        I18n.SetLanguage(true); string english = I18n.Text(LoadModes.PowerStop(228,true)); I18n.SetLanguage(false);
        Check(english == "Power limit exceeded: 228.00 W > 200 W", "Power stop is translated: " + english);
        foreach(string model in new[] {"UTL8211+","UTL8212+"})
        foreach(bool low in new[] {true,false})
        {
            decimal limit = model == "UTL8211+" ? 4m : 2m;
            decimal target = low ? limit : limit + 0.1m;
            port = new ProtocolPort { Model = model }; connection = await Connect(port);
            await connection.PrepareTestAsync(1,false,CancellationToken.None,LoadMode.CC,target);
            string range = "1:CURR:RANGE " + (low ? "MIN" : "MAX");
            Check(port.Commands.Contains(range) && port.Commands.IndexOf("1:INP 0") < port.Commands.IndexOf(range) && !port.EverOn, "Range selected from model/target while input remains OFF");
            await connection.DisconnectAsync();
        }
        foreach (decimal smallStep in new[] { 0.01m, 0.05m, 0.099m, 0.2m, 0.5m })
        {
            port = new ProtocolPort { StaleSamplesPerChange = 2 }; connection = await Connect(port); runner = new LoadTestController(connection);
            var rawPoints = new List<TestUpdateEventArgs>();
            runner.Updated += (s,e) => { if(e.Sample != null && e.PlotSample) rawPoints.Add(e); };
            runner.Start(1,Sweep(smallStep*3,smallStep)); await runner.Completion(1);
            Check(runner.State(1).Error == null && runner.State(1).OutputOffConfirmed && rawPoints.Count == 4 && rawPoints.Select(e=>Math.Round(e.Sample.Current,3)).SequenceEqual(new[] {0.0,(double)smallStep,(double)(smallStep*2),(double)(smallStep*3)}) && port.OnSamples[1]==9, "All step sizes retain every real measured step after cached replies: " + smallStep);
            await connection.DisconnectAsync();
        }
        port = new ProtocolPort { MeasuredFraction = 0 }; connection = await Connect(port); runner = new LoadTestController(connection);
        runner.Start(1,Sweep(0.3m,0.1m)); await runner.Completion(1);
        Check(runner.State(1).Error != null && runner.State(1).OutputOffConfirmed && port.References.Count==2, "Permanent zero measurement cannot silently skip a 100mA step");
        await connection.DisconnectAsync();
        port = new ProtocolPort(); connection = await Connect(port); runner = new LoadTestController(connection);
        var finePoints = new List<TestUpdateEventArgs>();
        runner.Updated += (s,e) => { if(e.Sample != null && e.PlotSample) finePoints.Add(e); };
        TestPlan fine = Sweep(1.22m,0.01m); fine.StepMilliseconds = 50;
        runner.Start(1,fine); await runner.Completion(1);
        Check(port.References.Count == 123 && port.References[105] == 1.05 && port.References[106] == 1.06 && port.References[121] == 1.21, "10mA sequence includes 1.050, 1.060 through 1.210 without skips");
        Check(finePoints.Count == 123 && finePoints.Select(e=>e.State.VerifiedA).SequenceEqual(port.References) && finePoints.All(e=>Math.Abs(e.Sample.Current-e.State.VerifiedA)<1e-9), "Fine-step plot data retains every measured sample in reference order");
        await connection.DisconnectAsync();
        foreach(bool reportedJump in new[] {false,true})
        {
            port = new ProtocolPort();
            if(reportedJump) port.CurrentTransform = a => a == 0.010 ? 0.020 : a;
            connection = await Connect(port); runner = new LoadTestController(connection);
            var milliPoints = new List<TestUpdateEventArgs>();
            runner.Updated += (s,e) => { if(e.Sample != null && e.PlotSample) milliPoints.Add(e); };
            TestPlan milli = Sweep(0.12m,0.01m); milli.StepMilliseconds = 50;
            runner.Start(1,milli); await runner.Completion(1);
            if(!reportedJump)
            {
                Check(milliPoints.Count == 13 && port.References.SequenceEqual(Enumerable.Range(0,13).Select(n=>n/100.0)) && milliPoints[1].Sample.Current == 0.010, "10mA minimum sequence starts at 0 then 0.010, 0.020 through 0.120");
                Check(milliPoints.All(e=>Math.Abs(e.Sample.Current-e.State.VerifiedA)<1e-8), "Every fine-step graph point comes from its real measured current");
            }
            else Check(milliPoints.Count==1 && runner.State(1).Error!=null && port.References.SequenceEqual(new[] {0.0,0.010}), "Permanent 20mA response for a 10mA step stops instead of fabricating or skipping that step");
            await connection.DisconnectAsync();
        }
        foreach(decimal tooSmall in new[] {0.001m,0.009m})
        {
            bool badStep=false,badTarget=false;
            try{Sweep(1m,tooSmall).Validate();}catch(ArgumentException){badStep=true;}
            try{Sweep(tooSmall,0.01m).Validate();}catch(ArgumentException){badTarget=true;}
            Check(badStep,"Below 10mA sweep step is rejected");
            Check(badTarget,"Below 10mA sweep target is rejected");
        }
        return checks;
    }
}
