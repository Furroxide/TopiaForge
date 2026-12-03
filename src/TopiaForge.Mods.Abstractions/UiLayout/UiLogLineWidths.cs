using System;

namespace TopiaForge.Mods
{
    // One line always gives each authored field room for either its text or its ellipsis.
    internal readonly struct UiLogLineWidths
    {
        internal UiLogLineWidths(float time, float speaker, float text, float firstTag, float secondTag)
        {
            Time = time;
            Speaker = speaker;
            Text = text;
            FirstTag = firstTag;
            SecondTag = secondTag;
        }

        internal float Time { get; }
        internal float Speaker { get; }
        internal float Text { get; }
        internal float FirstTag { get; }
        internal float SecondTag { get; }
        internal float Total => Time + Speaker + Text + FirstTag + SecondTag;

        internal UiLogLineWidths Minimum(float labelCue, float bodyCue, float tagPadding) => new UiLogLineWidths(
            Math.Min(Time, labelCue), Math.Min(Speaker, labelCue), Math.Min(Text, bodyCue),
            Math.Min(FirstTag, labelCue + tagPadding), Math.Min(SecondTag, labelCue + tagPadding));

        internal UiLogLineWidths Fit(float width, UiLogLineWidths minimum)
        {
            var preferred = Total;
            if (width >= preferred) return this;
            var floor = minimum.Total;
            if (width <= floor) return minimum;
            var fraction = (width - floor) / (preferred - floor);
            return new UiLogLineWidths(
                Retain(Time, minimum.Time, fraction), Retain(Speaker, minimum.Speaker, fraction),
                Retain(Text, minimum.Text, fraction), Retain(FirstTag, minimum.FirstTag, fraction),
                Retain(SecondTag, minimum.SecondTag, fraction));
        }

        private static float Retain(float preferred, float minimum, float fraction) =>
            minimum + (preferred - minimum) * fraction;
    }
}
