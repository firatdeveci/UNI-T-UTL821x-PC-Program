using System;
using System.Globalization;

namespace UniLoad
{
    public enum PlotQuantity { Time, Voltage, Current, Power, Resistance, None }

    public sealed class MeasurementSample
    {
        public double TimeSeconds { get; set; }
        public double Voltage { get; set; }
        public double Current { get; set; }
        public double Power { get; set; }
        public double Resistance { get; set; }
        public double Value(PlotQuantity quantity)
        {
            switch (quantity)
            {
                case PlotQuantity.Time: return TimeSeconds;
                case PlotQuantity.Voltage: return Voltage;
                case PlotQuantity.Current: return Current;
                case PlotQuantity.Power: return Power;
                case PlotQuantity.Resistance: return Resistance;
                default: return Double.NaN;
            }
        }
        // A dual-channel load in shortcut mode answers for both channels: "CH1 values;CH2 values".
        public static string SelectChannel(string response, int channel)
        {
            string[] parts = response.Trim().TrimEnd(';').Split(';');
            return parts.Length == 2 && channel >= 1 && channel <= 2 ? parts[channel - 1] : response;
        }
        public static MeasurementSample Parse(string response, double seconds)
        {
            string[] fields = response.Trim().Split(',');
            if (fields.Length != 4 && !(fields.Length == 5 && String.IsNullOrWhiteSpace(fields[4])))
                throw new FormatException("Ölçüm yanıtında gerilim, akım, güç ve direnç bekleniyor: " + response);
            double[] values = new double[4];
            string[] units = { "V", "A", "W", "ohm" };
            for (int i = 0; i < 4; i++)
            {
                string number = fields[i].Trim().Trim('"').Trim();
                if (number.EndsWith(units[i], StringComparison.OrdinalIgnoreCase)) number = number.Substring(0, number.Length - units[i].Length).Trim();
                else if (i == 3 && number.EndsWith("Ω")) number = number.Substring(0, number.Length - 1).Trim();
                if (!Double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                    throw new FormatException("Ölçüm değeri sayıya çevrilemedi: " + fields[i]);
                // SCPI overload/open-circuit sentinels must not flatten the graph scale.
                if (!IsFinite(values[i]) || Math.Abs(values[i]) >= 1e30) values[i] = Double.NaN;
            }
            return new MeasurementSample { TimeSeconds = seconds, Voltage = values[0], Current = values[1], Power = values[2], Resistance = values[3] };
        }
        public static bool IsFinite(double value) { return !Double.IsNaN(value) && !Double.IsInfinity(value); }
        public static string Label(PlotQuantity quantity)
        {
            switch (quantity)
            {
                case PlotQuantity.Time: return I18n.Text("Zaman [s]");
                case PlotQuantity.Voltage: return I18n.Text("Gerilim [V]");
                case PlotQuantity.Current: return I18n.Text("Akım [A]");
                case PlotQuantity.Power: return I18n.Text("Güç [W]");
                case PlotQuantity.Resistance: return I18n.Text("Direnç [Ω]");
                default: return I18n.Text("Yok");
            }
        }
    }
}
