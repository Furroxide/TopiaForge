using System;
using System.Globalization;

namespace TopiaForge.Mods
{
    /// <summary>Caches the displayed distance within its current whole-metre or tenth-kilometre band.</summary>
    internal struct UiWorldMarkerDistanceText
    {
        private double value;
        private bool kilometres;
        private bool uppercase;
        private string? text;

        internal string Format(float meters, bool upperCase)
        {
            if (!float.IsFinite(meters) || meters < 0f) return string.Empty;
            var km = meters >= 1000f;
            var rounded = Math.Round(km ? meters / 100d : meters, MidpointRounding.AwayFromZero);
            if (!km) rounded = Math.Min(999d, rounded);
            if (text != null && value == rounded && kilometres == km && uppercase == upperCase) return text;

            value = rounded;
            kilometres = km;
            uppercase = upperCase;
            text = km
                ? (rounded / 10d).ToString("0.0", CultureInfo.InvariantCulture) + (upperCase ? " KM" : " km")
                : rounded.ToString("0", CultureInfo.InvariantCulture) + (upperCase ? " M" : " m");
            return text;
        }
    }
}
