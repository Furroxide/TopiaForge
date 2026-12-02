using System;

namespace TopiaForge.Mods
{
    /// <summary>Viewer-independent step marks and the shared countdown readout rules.</summary>
    internal readonly struct UiStepPresentation
    {
        private static readonly string[] Numbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12" };

        private UiStepPresentation(string word, UiTone tone, string? number = null, UiGlyph? glyph = null,
            bool dash = false, bool active = false)
        {
            Word = word;
            Tone = tone;
            Number = number;
            Glyph = glyph;
            Dash = dash;
            Active = active;
        }

        internal string Word { get; }
        internal UiTone Tone { get; }
        internal string? Number { get; }
        internal UiGlyph? Glyph { get; }
        internal bool Dash { get; }
        internal bool Active { get; }

        internal static UiStepPresentation For(UiStepStatus status, int ordinal) => status switch
        {
            UiStepStatus.Pending => new UiStepPresentation("Pending", UiTone.Muted, number: Numbers[ordinal]),
            UiStepStatus.Active => new UiStepPresentation("Active", UiTone.Primary, number: Numbers[ordinal], active: true),
            UiStepStatus.Done => new UiStepPresentation("Done", UiTone.Success, glyph: UiGlyph.Check),
            UiStepStatus.Failed => new UiStepPresentation("Failed", UiTone.Danger, glyph: UiGlyph.Cross),
            UiStepStatus.Skipped => new UiStepPresentation("Skipped", UiTone.Muted, dash: true),
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

        internal static string CountdownLabel(UiCountdown countdown) => UiPlainText.Sanitize(countdown.Label, 256);

        internal static double Remaining(UiCountdown countdown, double clock, string epoch) =>
            countdown.ClockEpoch == null || StringComparer.Ordinal.Equals(countdown.ClockEpoch, epoch)
                ? countdown.RemainingTime(clock) : 0d;

        /// <summary>Breathes within the marker without reducing its ink contrast or changing layout.</summary>
        internal static double RingStroke(double time, double motion, bool highContrast, double geometryScale)
        {
            if (motion <= 0d) return 0d;
            const double period = 1.5d;
            var breath = (1d - Math.Cos(2d * Math.PI * (time % period) / period)) * 0.5d;
            return ((highContrast ? 3d : 2d) + breath * motion) * geometryScale;
        }
    }
}
