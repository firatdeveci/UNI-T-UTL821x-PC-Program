using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace UniLoad
{
    // Disk spool keeps long 10 Hz acquisitions out of application memory.
    public sealed class MeasurementRecording : IDisposable
    {
        private readonly object sync = new object();
        private readonly string folder, spool;
        private StreamWriter writer;
        private int channelCount = 1;
        public long Count { get; private set; }
        public int ChannelCount { get { return channelCount; } }
        public bool HasData { get { return Count > 0; } }
        public MeasurementRecording()
        {
            folder = Path.Combine(Path.GetTempPath(), "UniLoad-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder); spool = Path.Combine(folder, "measurements.tmp"); Reset();
        }
        public void Reset(int channels = 1)
        {
            if (channels < 1 || channels > 2) throw new ArgumentOutOfRangeException("channels");
            lock (sync)
            {
                if (writer != null) writer.Dispose();
                channelCount = channels;
                writer = new StreamWriter(spool, false, new UTF8Encoding(true)); Count = 0;
                string[] headers = new string[channelCount * 6];
                string[] names = { "Gerilim", "Akım", "Güç", "Direnç", "Kapasite", "Süre" }, units = { "V", "A", "W", "Ω", "Ah", "s" };
                for (int channel = 1; channel <= channelCount; channel++)
                    for (int i = 0; i < 6; i++) headers[(channel - 1) * 6 + i] = I18n.Text(names[i]) + " - CH" + channel + " [" + units[i] + "]";
                writer.WriteLine(String.Join(";", headers));
            }
        }
        private static string Number(double value, string format) { return MeasurementSample.IsFinite(value) ? value.ToString(format, I18n.CsvCulture) : ""; }
        public void Append(int channel, MeasurementSample sample, double capacityAh, double seconds)
        {
            lock (sync)
            {
                if (channel < 1 || channel > channelCount) throw new ArgumentOutOfRangeException("channel");
                string[] row = new string[channelCount * 6]; int offset = (channel - 1) * 6;
                row[offset] = Number(sample.Voltage, "0.000"); row[offset + 1] = Number(sample.Current, "0.000");
                row[offset + 2] = Number(sample.Power, "0.000"); row[offset + 3] = Number(sample.Resistance, "0.000");
                row[offset + 4] = Number(capacityAh, "0.000000"); row[offset + 5] = Number(seconds, "0.0");
                writer.WriteLine(String.Join(";", row));
                Count++; if (Count % 100 == 0) writer.Flush();
            }
        }
        public void SaveTo(string path)
        {
            lock (sync)
            {
                if (!HasData) throw new InvalidOperationException("Kaydedilecek Veri Yok."); writer.Flush();
                bool excel = String.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase);
                if (!excel) throw new NotSupportedException("Ölçüm kaydını .xlsx olarak kaydedin.");
                SpreadsheetExport.Save(path, spool, channelCount);
            }
        }
        public void Dispose()
        {
            lock (sync) { if (writer != null) { writer.Dispose(); writer = null; } }
            try { File.Delete(spool); Directory.Delete(folder); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
