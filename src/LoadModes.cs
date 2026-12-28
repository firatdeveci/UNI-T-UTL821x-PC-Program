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
        public static decimal EditorMaximum(LoadMode mode) { return mode == LoadMode.CC ? 40 : mode == LoadMode.CV ? 150 : 999999; }
        public static int DecimalPlaces(LoadMode mode) { return mode == LoadMode.CR || mode == LoadMode.CP ? 2 : 3; }
        public static decimal Quantize(LoadMode mode, decimal value) { return Decimal.Round(value, DecimalPlaces(mode), MidpointRounding.AwayFromZero); }
        public static string FormatReference(LoadMode mode, decimal value) { return Quantize(mode, value).ToString("F" + DecimalPlaces(mode), CultureInfo.InvariantCulture); }
        public static double ReadbackTolerance(LoadMode mode) { return Math.Pow(10, -DecimalPlaces(mode)) / 2 + 1e-8; }
    }
}
