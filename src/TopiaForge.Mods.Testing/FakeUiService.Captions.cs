using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService : IUiCaptions
    {
        private const int MaximumCaptionHistory = 256;
        private const int CaptionBurst = 8;
        private const int CaptionsPerSecond = 4;
        private static readonly UiCaptureViewport DefaultCaptionViewport = new UiCaptureViewport(1920, 1080);
        private static readonly OperationResult<bool> CaptionAdmitted = OperationResult<bool>.Success(true);
        private static readonly OperationResult<bool> CaptionStopped = OperationResult<bool>.Failure(
            ModErrorCode.Cancelled, "The fake caption viewer has ended.");
        private static readonly OperationResult<bool> CaptionRateLimited = OperationResult<bool>.Failure(
            ModErrorCode.RateLimited, "This viewer received too many captions.");
        private static readonly OperationResult<bool> CaptionIdentityMissing = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "The caption speaker's identity is absent from the selected theme.");
        private static readonly OperationResult<bool> CaptionLayoutUnavailable = OperationResult<bool>.Failure(
            ModErrorCode.Unavailable, "There is no readable caption area in this viewport.");

        private readonly List<FakeCaption> captionHistory = new List<FakeCaption>();
        private IReadOnlyList<FakeCaption>? captionHistoryView;
        private UiCaptionQueue<CaptionVisual>? captionQueue;
        private List<UiCaptionCue<CaptionVisual>>? captionCues;
        private CancellationTokenRegistration captionStop;
        private UiCaptureViewport captionViewport = DefaultCaptionViewport;
        private UiCaptureCamera? captionCamera;
        private FakeLocalPlayerService? captionPlayer;
        private bool captionBand = true;
        private bool captionBubbles = true;
        private bool captionLarge;
        private bool captionSpeakerNames = true;
        private bool captionLargeLayout;
        private double captionBodyWidth;
        private double captionTokens = CaptionBurst;
        private double captionRefillTime;
        private int captionScene;
        private object? targetedCaptionOwner;

        /// <summary>Gets the latest 256 captions shown to this viewer, oldest first.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<FakeCaption> Captions
        {
            get
            {
                gameThread.AssertCurrent();
                return captionHistoryView ??= captionHistory.AsReadOnly();
            }
        }

        IUiCaptions IUiService.Captions
        {
            get
            {
                gameThread.AssertCurrent();
                return this;
            }
        }

        OperationResult<bool> IUiCaptions.Show(UiCaptionRequest request) => AdmitCaption(request, null);

        internal OperationResult<bool> ShowTargetedCaption(UiCaptionRequest request, FakeUiService origin) =>
            AdmitCaption(request, origin);

        private OperationResult<bool> AdmitCaption(UiCaptionRequest request, FakeUiService? origin)
        {
            gameThread.AssertCurrent();
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (lifetime.IsStopping || markerViewer?.Retired == true) return CaptionStopped;
            var identityPalette = (origin ?? this).DeclaredTheme(null, null) ?? UiThemePackParser.Default;
            if (request.Kind == UiCaptionKind.Speech && request.Speaker?.Identity is { } identity &&
                !identityPalette.Identities.TryGet(identity.Id, out _)) return CaptionIdentityMissing;

            AdvanceCaptions();
            var now = ClockTime;
            var available = Math.Min(CaptionBurst, captionTokens + Math.Max(0d, now - captionRefillTime) * CaptionsPerSecond);
            if (available < 1d) return CaptionRateLimited;
            var scope = origin == null ? this : (targetedCaptionOwner ??= new object());
            var visual = new CaptionVisual(identityPalette, request.Speaker);
            var result = OfferCaption(scope, request, visual, now, out _);
            if (result.Succeeded)
            {
                captionTokens = available - 1d;
                captionRefillTime = now;
            }
            return result;
        }

        private OperationResult<bool> OfferCaption(object owner, UiCaptionRequest request, CaptionVisual visual, double now,
            out UiCaptionCue<CaptionVisual>? cue, object? replacementKey = null,
            UiCaptionVisualKind replacementKind = UiCaptionVisualKind.Line)
        {
            cue = null;
            var frame = CaptionFrame(captionViewport);
            if (!TryCaptionPages(request, frame, out var pages))
                return CaptionLayoutUnavailable;

            EnsureCaptionQueue(frame);

            cue = new UiCaptionCue<CaptionVisual>(owner, request, pages!, visual, replacementKey,
                holdForPlayback: visual.Kind != UiCaptionVisualKind.Line, replacementKind: replacementKind);
            captionQueue!.Enqueue(cue, now);
            captionCues!.Add(cue);
            RememberVisibleCaptions(frame);
            return CaptionAdmitted;
        }

        private void EnsureCaptionQueue(in UiCaptionViewport frame)
        {
            if (captionQueue != null) return;
            captionCues = new List<UiCaptionCue<CaptionVisual>>(UiCaptionQueue<CaptionVisual>.MaximumShown +
                UiCaptionQueue<CaptionVisual>.MaximumWaiting);
            captionQueue = new UiCaptionQueue<CaptionVisual>(ForgetCaptionCue);
            captionBodyWidth = frame.BodyWidth;
            captionLargeLayout = captionLarge;
            captionScene = scenes?.ActiveInstanceId ?? 0;
            captionStop = lifetime.StoppingToken.Register(ForgetCaptions);
        }

        private bool TryCaptionPages(UiCaptionRequest request, UiCaptionViewport frame, out UiCaptionPages? pages)
        {
            pages = null;
            if (!frame.IsUsable) return false;
            return UiCaptionPages.TryCreate(request, frame.BodyWidth,
                line => MeasureCaptionLine(line, CaptionBodyStyle, float.PositiveInfinity, wrap: false).Width, out pages);
        }

        private void AdvanceCaptions()
        {
            ObserveVoiceCaptionCapability();
            var queue = captionQueue;
            if (queue == null) return;
            if (lifetime.IsStopping || captionScene != (scenes?.ActiveInstanceId ?? 0))
            {
                ForgetCaptions();
                return;
            }

            var now = ClockTime;
            var frame = CaptionFrame(captionViewport);
            var reflow = frame.IsUsable && (captionLargeLayout != captionLarge || captionBodyWidth != frame.BodyWidth);
            if (reflow)
            {
                foreach (var cue in captionCues!)
                    if (TryCaptionPages(cue.Request, frame, out var pages)) queue.Reflow(cue, pages!, now);
                captionBodyWidth = frame.BodyWidth;
                captionLargeLayout = captionLarge;
            }

            ExpireCaptionControls(queue, now);
            queue.Advance(now);
            AdvancePrivateVoice(now, frame, reflow);
            RememberVisibleCaptions(frame);
        }

        private void RememberVisibleCaptions(UiCaptionViewport frame)
        {
            var queue = captionQueue!;
            for (var index = 0; index < queue.ShownCount; index++)
            {
                if (queue.GetShown(index).Cue.Presentation.Recorded) continue;
                var visible = VisitCaptionRows(frame);
                for (; index < queue.ShownCount; index++)
                    if ((visible & (1 << index)) != 0) RememberCaption(queue.GetShown(index));
                return;
            }
        }

        private void RememberCaption(UiCaptionDisplay<CaptionVisual> display)
        {
            var visual = display.Cue.Presentation;
            if (visual.Recorded) return;
            visual.Recorded = true;
            if (captionHistory.Count == MaximumCaptionHistory) captionHistory.RemoveAt(0);
            captionHistory.Add(new FakeCaption(display.Cue.Request, ClockTime));
        }

        private void ForgetCaptionCue(UiCaptionCue<CaptionVisual> cue) => captionCues!.Remove(cue);

        internal void ForgetTargetedCaptions()
        {
            if (targetedCaptionOwner != null) captionQueue?.RemoveOwner(targetedCaptionOwner, ClockTime);
        }

        internal void ForgetCaptions()
        {
            captionQueue?.Clear();
            privateVoice?.Clear();
            captionQueue = null;
            captionCues = null;
            captionStop.Dispose();
            captionStop = default;
            captionTokens = CaptionBurst;
            captionRefillTime = 0d;
        }

        /// <summary>Sets the process-local caption visibility, size and speaker-name preferences.</summary>
        /// <param name="captions">Whether to show the caption band.</param>
        /// <param name="bubbles">Whether to show projected speech bubbles.</param>
        /// <param name="large">Whether to use the larger caption text style.</param>
        /// <param name="speakerNames">Whether to show speaker names and their identity marks.</param>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public void SetCaptionSettings(bool captions = true, bool bubbles = true, bool large = false, bool speakerNames = true)
        {
            gameThread.AssertCurrent();
            captionBand = captions;
            captionBubbles = bubbles;
            captionLarge = large;
            captionSpeakerNames = speakerNames;
            AdvanceCaptions();
        }

        internal void ConfigureCaptionViewer(UiCaptureCamera? camera, bool captions, bool bubbles, bool large, bool speakerNames)
        {
            gameThread.AssertCurrent();
            captionCamera = camera;
            SetCaptionSettings(captions, bubbles, large, speakerNames);
        }

        internal void FollowCaptionPlayer(FakeLocalPlayerService player) => captionPlayer = player;

        internal Vec3? CaptionListenerPosition => captionPlayer?.Snapshot?.Position;

        private UiWorldMarkerCamera? CaptionCamera()
        {
            if (captionCamera is { } camera) return camera.Camera;
            if (captionPlayer?.Snapshot is not { } player) return null;
            var aim = player.AimRay;
            var direction = aim.Direction;
            if (direction.LengthSquared == 0f) return null;
            const double degrees = 180d / Math.PI;
            var yaw = (float)(Math.Atan2(direction.X, direction.Z) * degrees);
            var pitch = (float)(-Math.Asin(Math.Clamp(direction.Y, -1f, 1f)) * degrees);
            return new UiWorldMarkerCamera(aim.Origin, yaw, pitch);
        }

        private bool AnimateCaptions => !Accessibility.ReducedMotion && Accessibility.MotionIntensity > 0f;
        private UiTextStyle CaptionBodyStyle => captionLarge ? UiTextStyle.Title : UiTextStyle.Body;

        private UiCaptionViewport CaptionFrame(UiCaptureViewport viewport)
        {
            var physical = new UiLayoutRect(0d, 0d, viewport.Width, viewport.Height);
            return new UiCaptionViewport(physical, physical, viewport.Width, viewport.Height, 1f, Accessibility.UiScale);
        }

        private static FakeUiTreeCapture.Size MeasureCaptionLine(string value, UiTextStyle style, float width, bool wrap) =>
            FakeUiTreeCapture.MeasurePlainText(value, style, width, UiThemePackParser.Default, 1f, wrap, literal: true);

        private sealed class CaptionVisual
        {
            internal CaptionVisual(UiThemeDescriptor palette, UiSpeaker? speaker)
            {
                SpeakerLabel = speaker == null ? string.Empty : speaker.Name + ":";
                Identity = UiIdentityPresentation.Resolve(speaker?.Identity, palette);
                IdentityNumber = Identity?.Number.ToString(CultureInfo.InvariantCulture);
            }

            internal string SpeakerLabel { get; }
            internal UiIdentityEntry? Identity { get; }
            internal string? IdentityNumber { get; }
            internal UiCaptionVisualKind Kind { get; set; }
            internal UiThinkingOccurrences? Thinking { get; set; }
            internal bool Recorded { get; set; }
            internal volatile bool Ended;
        }
    }
}
