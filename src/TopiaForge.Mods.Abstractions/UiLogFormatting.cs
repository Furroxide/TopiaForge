using System;
using System.Globalization;
using System.Numerics;

namespace TopiaForge.Mods
{
    internal static class UiLogFormatting
    {
        internal static string Elapsed(double at, double origin)
        {
            if (at <= origin) return "0:00";

            var atWhole = Math.Truncate(at);
            var originWhole = Math.Truncate(origin);
            var borrow = at - atWhole < origin - originWhole ? 1 : 0;
            var difference = atWhole - originWhole;
            if (difference <= int.MaxValue)
            {
                var seconds = (int)difference - borrow;
                if (seconds == 0) return "0:00";
                return UiCountdownFormatting.Digits(seconds,
                    seconds < 3600 ? UiCountdownFormat.MinutesSeconds : UiCountdownFormat.HoursMinutesSeconds);
            }

            // Keep the low digits even when subtracting huge doubles has rounded or overflowed.
            var wholeSeconds = new BigInteger(atWhole) - new BigInteger(originWhole) - borrow;
            var hours = BigInteger.DivRem(wholeSeconds, 3600, out var remainder);
            var remainderSeconds = (int)remainder;
            var culture = CultureInfo.InvariantCulture;
            return hours.ToString(culture) + ":" + (remainderSeconds / 60).ToString("D2", culture) +
                ":" + (remainderSeconds % 60).ToString("D2", culture);
        }
    }
}
