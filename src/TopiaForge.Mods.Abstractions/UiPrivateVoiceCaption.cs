using System;

namespace TopiaForge.Mods
{
    internal static class UiPrivateVoiceCaptions
    {
        internal const string SpeakerLabel = "You:";
        internal const string ReserveLine = "Mgj Á界";
        internal const double ReserveSlack = 8d;
        internal const double MissedSeconds = 2d;
        internal static readonly UiSpeaker Speaker = new UiSpeaker("You");
        internal static readonly UiCaptionRequest Listening = new UiCaptionRequest("Listening", Speaker);
        internal static readonly string[] HeardTag = { "heard" };
        private static readonly UiCaptionRequest Missed = new UiCaptionRequest("Didn't catch that", kind: UiCaptionKind.Sound);

        internal static UiCaptionRequest Outcome(string? transcript)
        {
            var text = UiPlainText.Sanitize(transcript, UiCaptionRequest.MaximumTextLength);
            return text.Length == 0 ? Missed : new UiCaptionRequest(text, Speaker).WithTags(HeardTag);
        }
    }

    /// <summary>One viewer-only caption, with the same page clock and no waiting queue.</summary>
    internal sealed class UiPrivateVoiceCaption<T> where T : notnull
    {
        private readonly UiCaptionQueue<T> pages = new UiCaptionQueue<T>();
        internal double? Deadline { get; private set; }

        internal bool IsOccupied => pages.ShownCount != 0;

        internal bool TryGet(out UiCaptionDisplay<T> display)
        {
            display = IsOccupied ? pages.GetShown(0) : default;
            return IsOccupied;
        }

        internal bool Contains(UiCaptionCue<T> cue) => TryGet(out var current) && ReferenceEquals(current.Cue, cue);

        internal void Replace(UiCaptionCue<T> cue, double now, double? visibleSeconds = null)
        {
            pages.Clear();
            pages.Enqueue(cue, now);
            Deadline = visibleSeconds.HasValue ? now + visibleSeconds.Value : null;
        }

        internal void Reflow(UiCaptionPages next, double now)
        {
            if (TryGet(out var current)) pages.Reflow(current.Cue, next, now);
        }

        internal void Advance(double now)
        {
            if (!IsOccupied) return;
            if (Deadline is double until && now >= until) Clear();
            else pages.Advance(now);
        }

        internal void Clear()
        {
            pages.Clear();
            Deadline = null;
        }
    }
}