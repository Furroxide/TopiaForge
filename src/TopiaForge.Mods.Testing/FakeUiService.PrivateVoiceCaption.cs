using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        private UiPrivateVoiceCaption<CaptionVisual>? privateVoice;
        private FakeExtensionService? voiceCaptionExtensions;
        private bool observedVoiceCaptionAvailable;
        private (double Width, bool Large) measuredVoice;
        private double voiceReserveHeight;

        internal void FollowVoiceCaptionCapability(FakeExtensionService extensions) => voiceCaptionExtensions = extensions;

        private void ObserveVoiceCaptionCapability()
        {
            var available = VoiceCaptionAvailable;
            if (available == observedVoiceCaptionAvailable) return;
            observedVoiceCaptionAvailable = available;
            if (!available) privateVoice?.Clear();
        }

        private bool VoiceCaptionAvailable => !lifetime.IsStopping && voiceCaptionExtensions?.IsVoiceCaptionAvailable() == true;
        private bool ReservesVoiceCaption => privateVoice?.IsOccupied == true ||
            (VoiceCaptionAvailable && scenes?.IsGameplay != false);

        private UiCaptionCue<CaptionVisual>? ReplacePrivateVoice(UiCaptionRequest request, UiCaptionVisualKind kind)
        {
            var now = ClockTime;
            var frame = CaptionFrame(captionViewport);
            if (!TryCaptionPages(request, frame, out var pages)) return null;
            EnsureCaptionQueue(frame);
            var visual = new CaptionVisual(UiThemePackParser.Default, request.Speaker) { Kind = kind };
            var cue = new UiCaptionCue<CaptionVisual>(this, request, pages!, visual,
                holdForPlayback: kind == UiCaptionVisualKind.Listening, replacementKind: UiCaptionVisualKind.Listening);
            privateVoice ??= new UiPrivateVoiceCaption<CaptionVisual>();
            privateVoice.Replace(cue, now, request.Kind == UiCaptionKind.Sound ? UiPrivateVoiceCaptions.MissedSeconds : (double?)null);
            RememberVoiceCaption(frame);
            return cue;
        }

        private void AdvancePrivateVoice(double now, UiCaptionViewport frame, bool reflow)
        {
            var voice = privateVoice;
            if (voice == null || !voice.TryGet(out var retained)) return;
            if (retained.Cue.Presentation.Ended)
            {
                voice.Clear();
                return;
            }
            if (reflow && TryCaptionPages(retained.Cue.Request, frame, out var pages))
                voice.Reflow(pages!, now);
            voice.Advance(now);
            RememberVoiceCaption(frame);
        }

        private void RememberVoiceCaption(UiCaptionViewport frame)
        {
            if (!captionBand || !frame.IsUsable || privateVoice?.TryGet(out var display) != true || display.Cue.Presentation.Recorded)
                return;
            var reserve = ReserveVoiceCaption(frame);
            if (TryVoiceCaptionRow(frame, reserve, display, out _, out _)) RememberCaption(display);
        }

        private UiLayoutRect ReserveVoiceCaption(in UiCaptionViewport frame)
        {
            if (!ReservesVoiceCaption || !frame.IsUsable) return default;
            var measure = (frame.BodyWidth, captionLarge);
            if (measuredVoice != measure || voiceReserveHeight <= 0d)
            {
                var width = (float)frame.BodyWidth;
                var header = Math.Max(CaptionHeaderMinimum, MeasureCaptionLine(UiPrivateVoiceCaptions.SpeakerLabel,
                    UiTextStyle.Label, Math.Max(0f, width - CaptionMarkSize - CaptionContentGap), wrap: true).Height);
                var body = MeasureCaptionLine(UiPrivateVoiceCaptions.ReserveLine, CaptionBodyStyle, width, wrap: false).Height;
                var tag = CaptionRow.MeasureTag(UiPrivateVoiceCaptions.HeardTag[0], frame).Height;
                voiceReserveHeight = 2d * CaptionPaddingY + header + CaptionContentGap + 2d * body +
                    tag + 2d * CaptionTagInset + CaptionContentGap + UiPrivateVoiceCaptions.ReserveSlack;
                measuredVoice = measure;
            }
            return frame.BandRow(voiceReserveHeight, frame.BandArea.Bottom);
        }

        private bool TryVoiceCaptionRow(in UiCaptionViewport frame, in UiLayoutRect reserve,
            in UiCaptionDisplay<CaptionVisual> display, out CaptionRow row, out UiLayoutRect visible)
        {
            row = reserve.HasArea ? new CaptionRow(this, display, frame, UiCaptionBearing.None) : default;
            visible = reserve.HasArea ? frame.BandRow(row.Height, reserve.Bottom) : default;
            return visible.HasArea && visible.Y >= reserve.Y;
        }

        private void CaptureVoiceCaption(in UiCaptionViewport frame, in UiLayoutRect reserve,
            List<UiCapturedNode>? nodes, List<UiCapturedCaption>? band)
        {
            if ((nodes == null && band == null) || privateVoice?.TryGet(out var display) != true ||
                !TryVoiceCaptionRow(frame, reserve, display, out var row, out var visible)) return;
            var deadline = privateVoice.Deadline;
            band?.Add(CaptureCaption(display, row, deadline));
            if (nodes != null) PaintCaption(nodes, display, row, visible, frame, "voice", 0, 1f, deadline);
        }
    }
}