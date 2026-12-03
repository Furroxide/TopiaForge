using System;
using System.Threading;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService : IInternalLocalCaptionInput
    {
        internal void ShowRobotCaption(UiCaptionRequest request, object replacementKey)
        {
            if (PrepareAutomaticCaption(request, replacementKey))
                OfferAutomaticCaption(request, replacementKey, UiCaptionVisualKind.Line, ClockTime);
        }

        internal IDisposable? BeginThinkingCaption(UiCaptionRequest request, object replacementKey)
        {
            if (!PrepareAutomaticCaption(request, replacementKey)) return null;
            var now = ClockTime;
            if (captionCues != null)
            {
                foreach (var retained in captionCues)
                    if (ReferenceEquals(retained.Owner, this) && ReferenceEquals(retained.ReplacementKey, replacementKey) &&
                        retained.Presentation.Thinking is { } active)
                        return active.Begin(now);
            }

            var occurrences = new UiThinkingOccurrences();
            var turn = occurrences.Begin(now);
            if (OfferAutomaticCaption(request, replacementKey, UiCaptionVisualKind.Thinking, now, occurrences) != null)
                return turn;
            turn.Dispose();
            return null;
        }

        IInternalListeningCaption? IInternalLocalCaptionInput.BeginListeningCaption()
        {
            var listening = UiPrivateVoiceCaptions.Listening;
            if (!PrepareAutomaticCaption(listening, listening)) return null;
            var cue = ReplacePrivateVoice(listening, UiCaptionVisualKind.Listening);
            return cue == null ? null : new CaptionHandle(this, cue);
        }

        private bool PrepareAutomaticCaption(UiCaptionRequest request, object replacementKey)
        {
            gameThread.AssertCurrent();
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (replacementKey == null) throw new ArgumentNullException(nameof(replacementKey));
            if (lifetime.IsStopping || markerViewer?.Retired == true) return false;

            AdvanceCaptions();
            return true;
        }

        private UiCaptionCue<CaptionVisual>? OfferAutomaticCaption(UiCaptionRequest request, object replacementKey,
            UiCaptionVisualKind kind, double now, UiThinkingOccurrences? thinking = null)
        {
            var palette = DeclaredTheme(null, null) ?? UiThemePackParser.Default;
            var visual = new CaptionVisual(palette, request.Speaker) { Kind = kind, Thinking = thinking };
            OfferCaption(this, request, visual, now, out var cue, replacementKey, kind);
            return cue;
        }

        private void CompleteListening(UiCaptionCue<CaptionVisual> cue, string? transcript)
        {
            AdvanceCaptions();
            if (privateVoice?.Contains(cue) != true || cue.Presentation.Kind != UiCaptionVisualKind.Listening) return;
            if (ReplacePrivateVoice(UiPrivateVoiceCaptions.Outcome(transcript), UiCaptionVisualKind.Line) == null)
                privateVoice.Clear();
        }

        private void ExpireCaptionControls(UiCaptionQueue<CaptionVisual> queue, double now)
        {
            var retained = captionCues!;
            for (var index = retained.Count - 1; index >= 0; index--)
            {
                if (index >= retained.Count) continue;
                var cue = retained[index];
                var visual = cue.Presentation;
                if (visual.Ended || (visual.Thinking is { } thinking &&
                    (cue.Request.Source is { IsAlive: false } || !thinking.IsActive(now))))
                    queue.Remove(cue, now);
            }

        }

        private sealed class CaptionHandle : IInternalListeningCaption
        {
            private FakeUiService? viewer;
            private readonly UiCaptionCue<CaptionVisual> cue;

            internal CaptionHandle(FakeUiService viewer, UiCaptionCue<CaptionVisual> cue)
            {
                this.viewer = viewer;
                this.cue = cue;
            }

            public void Complete(string? transcript) =>
                Interlocked.Exchange(ref viewer, null)?.CompleteListening(cue, transcript);

            public void Dispose()
            {
                // The viewer retires this exact capture on its next observation.
                if (Interlocked.Exchange(ref viewer, null) != null) cue.Presentation.Ended = true;
            }
        }
    }
}
