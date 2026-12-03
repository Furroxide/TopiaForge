using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class UnityCaptionHub
    {
        private static readonly TopiaForgeCaptionContent VoiceOutcomeMeasure = new TopiaForgeCaptionContent(
            UiPrivateVoiceCaptions.ReserveLine, UiPrivateVoiceCaptions.ReserveLine, UiPrivateVoiceCaptions.SpeakerLabel,
            null, null, UiPrivateVoiceCaptions.HeardTag, UiCaptionVisualKind.Line, UiCaptionBearing.None, false);
        private static readonly TopiaForgeCaptionContent VoiceListeningMeasure = new TopiaForgeCaptionContent(
            UiPrivateVoiceCaptions.Listening.Text, null, UiPrivateVoiceCaptions.SpeakerLabel, null, null,
            Array.Empty<string>(), UiCaptionVisualKind.Listening, UiCaptionBearing.None, false);

        private readonly UiPrivateVoiceCaption<UnityCaptionPaint> voice = new UiPrivateVoiceCaption<UnityCaptionPaint>();
        private bool voiceAvailable;
        private int? voiceScene;
        private TopiaForgeCaptionView? voiceView;
        private (float Ratio, double Width, bool Large, bool High) measuredVoice;
        private double voiceHeight;

        internal void ObserveVoiceEnvironment(bool available, int? gameplayScene)
        {
            if (IsDisposed) return;
            if (voiceScene != gameplayScene)
            {
                voiceScene = gameplayScene;
                voice.Clear();
            }
            if (voiceAvailable == available) return;
            voiceAvailable = available;
            if (!available)
            {
                voice.Clear();
                return;
            }

            // The empty slot must already reserve space before the local player presses Push to Talk.
            try { EnsureCaptionLayers(); }
            catch (Exception) { hud.SetCaptionReservation(default); }
        }

        internal UnityCaptionHandle? BeginListening(UnityCaptionScope owner)
        {
            UnityMainThreadGuard.AssertCurrent();
            var cue = ReplaceVoice(owner, UiPrivateVoiceCaptions.Listening, UiCaptionVisualKind.Listening);
            return cue == null ? null : new UnityCaptionHandle(this, cue);
        }

        internal void CompleteListening(UiCaptionCue<UnityCaptionPaint> cue, string? transcript)
        {
            if (IsDisposed || !voice.Contains(cue)) return;
            var result = UiPrivateVoiceCaptions.Outcome(transcript);
            if (ReplaceVoice(cue.Presentation.Owner, result, UiCaptionVisualKind.Line) == null) voice.Clear();
        }

        private UiCaptionCue<UnityCaptionPaint>? ReplaceVoice(UnityCaptionScope owner, UiCaptionRequest request, UiCaptionVisualKind kind)
        {
            if (!owner.IsAlive) return null;
            try
            {
                EnsureCaptionLayers();
                var now = Now;
                var local = settings.Current;
                ResizePages(ReadViewport(bandCanvas), local.Large, now);
                if (!UiCaptionPages.TryCreate(request, lastWidth, measureLine!, out var pages)) return null;
                var paint = new UnityCaptionPaint(owner, request, kind, default, UiThemePackParser.Default, true, null);
                var cue = new UiCaptionCue<UnityCaptionPaint>(owner, request, pages, paint,
                    holdForPlayback: kind == UiCaptionVisualKind.Listening, replacementKind: UiCaptionVisualKind.Listening);
                voice.Replace(cue, now, request.Kind == UiCaptionKind.Sound ? UiPrivateVoiceCaptions.MissedSeconds : (double?)null);
                return cue;
            }
            catch (Exception)
            {
                // The private transcript is never reported to diagnostics.
                return null;
            }
        }

        private void AdvanceVoice(double now)
        {
            if (voice.TryGet(out var display) && !display.Cue.Presentation.Owner.IsAlive) voice.Clear();
            voice.Advance(now);
        }

        private UiLayoutRect PresentVoice(in UiCaptionViewport viewport, UiCaptionViewerSettings local,
            bool high, bool animate, double now)
        {
            if (!local.Captions || (!voiceAvailable && !voice.IsOccupied))
            {
                voiceView?.Clear();
                return default;
            }

            voiceView ??= new TopiaForgeCaptionView(bandLayer!, "Private voice caption");
            var view = voiceView;
            var measure = (viewport.NativePerUnit, viewport.LogicalWidth, local.Large, high);
            view.Configure(measure.NativePerUnit, local.Large, high);
            if (measuredVoice != measure || voiceHeight <= 0d)
            {
                var outcome = view.Prepare(VoiceOutcomeMeasure, measure.LogicalWidth);
                var listening = view.Prepare(VoiceListeningMeasure, measure.LogicalWidth);
                voiceHeight = Math.Max(outcome, listening) + UiPrivateVoiceCaptions.ReserveSlack;
                measuredVoice = measure;
            }

            var reserved = viewport.BandRow(voiceHeight, viewport.BandArea.Bottom);
            if (!reserved.HasArea || !voice.TryGet(out var display))
            {
                view.Clear();
                return reserved;
            }

            var content = display.Cue.Presentation.Content(display, local.SpeakerNames, UiCaptionBearing.None, animate);
            var height = view.Prepare(content, measure.LogicalWidth);
            var visible = viewport.BandRow(height, reserved.Bottom);
            if (visible.HasArea && visible.Y >= reserved.Y)
                view.Present(visible, viewport.Canvas, viewport.CanvasScale, Entrance(display.ShownAt, animate, now), now);
            else view.Hide();
            return reserved;
        }
    }
}