using System;
using System.Globalization;

namespace UniLoad
{
    public enum LoadMode { CC, CV, CR, CP }
    public static class LoadModes
    {
        public static string Command(LoadMode mode)
        {
            switch (mode) { case LoadMode.CV: return "VOLT"; case LoadMode.CR: return "RES"; case LoadMode.CP: return "POW"; default: return "CURR"; }
        }
        public static string Unit(LoadMode mode)
        {
            switch (mode) { case LoadMode.CV: return "V"; case LoadMode.CR: return "Ω"; case LoadMode.CP: return "W"; default: return "A"; }
        }
        public static bool Matches(LoadMode mode, string response)
        {
            string text = response.Trim().Trim('"').ToUpperInvariant();
            return text == mode.ToString() || text == Command(mode) || text == (mode == LoadMode.CC ? "CURRENT" : mode == LoadMode.CV ? "VOLTAGE" : mode == LoadMode.CR ? "RESISTANCE" : "POWER");
        }
        // Data sheet: 150 V and 0.05-7500 ohm on both; UTL8211+ 40 A / 400 W, UTL8212+ 20 A / 200 W per channel.
        public static decimal Maximum(LoadMode mode, bool dual)
        {
            switch (mode) { case LoadMode.CV: return 150; case LoadMode.CR: return 7500; case LoadMode.CP: return dual ? 200 : 400; default: return dual ? 20 : 40; }
        }
        public static decimal Minimum(LoadMode mode) { return mode == LoadMode.CR ? 0.05m : 0; }
        // CP is already limited by its setpoint; 2% margin keeps measurement noise from ending a test at the rated power.
        public static double PowerLimit(LoadMode mode, bool dual) { return (double)Maximum(LoadMode.CP, dual) * (mode == LoadMode.CP ? 1.02 : 1); }
        public static string PowerStop(double power, bool dual) { return String.Format(CultureInfo.CurrentCulture, "Güç sınırı aşıldı: {0:0.00} W > {1} W", power, Maximum(LoadMode.CP, dual)); }
        public static int DecimalPlaces(LoadMode mode) { return mode == LoadMode.CR || mode == LoadMode.CP ? 2 : 3; }
        public static decimal Quantize(LoadMode mode, decimal value) { return Decimal.Round(value, DecimalPlaces(mode), MidpointRounding.AwayFromZero); }
        public static string FormatReference(LoadMode mode, decimal value) { return Quantize(mode, value).ToString("F" + DecimalPlaces(mode), CultureInfo.InvariantCulture); }
        public static double ReadbackTolerance(LoadMode mode) { return Math.Pow(10, -DecimalPlaces(mode)) / 2 + 1e-8; }
    }
}
