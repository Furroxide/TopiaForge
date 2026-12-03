using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TMPro;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UnityCaptionHub
    {
        private UiHost? renderer;
        private TopiaForgeContainer? bandLayer;
        private TopiaForgeContainer? bubbleLayer;
        private Canvas? bandCanvas;
        private Canvas? bubbleCanvas;
        private TopiaForgeCaptionView[] bandViews = Array.Empty<TopiaForgeCaptionView>();
        private TopiaForgeCaptionView[] bubbleViews = Array.Empty<TopiaForgeCaptionView>();
        private readonly CaptionSource[] sources = new CaptionSource[UiCaptionQueue<UnityCaptionPaint>.MaximumShown];
        private TMP_Text? measure;
        private Func<string, double>? measureLine;
        private float measureRatio;
        private bool measureLarge;

        internal void Render()
        {
            if (IsDisposed || bandLayer == null) return;
            var now = Now;
            ExpireControls(now);
            queue.Advance(now);
            AdvanceVoice(now);
            if (queue.WaitingCount == 0) reportedOverflow = false;
            if (queue.ShownCount == 0 && !voice.IsOccupied && !voiceAvailable)
            {
                ClearViews();
                return;
            }

            var viewport = ReadViewport(bandCanvas);
            var profile = renderer!.EffectiveAccessibility;
            var local = settings.Current;
            ResizePages(viewport, local.Large, now);
            if (!viewport.IsUsable || (!local.Captions && !local.Bubbles))
            {
                ClearViews();
                return;
            }

            var hasCamera = camera.TryRead(out var frame);
            for (var index = 0; index < queue.ShownCount; index++)
                sources[index] = ReadSource(queue.GetShown(index).Cue.Presentation, frame, hasCamera, local.Bubbles);

            var animate = !profile.ReducedMotion && profile.MotionIntensity > 0f;
            var reservation = PresentBand(viewport, local, profile.HighContrast, animate, now, out var bandRows);
            hud.SetCaptionReservation(reservation);
            PresentBubbles(ReadViewport(bubbleCanvas), reservation, bandRows, local, profile.HighContrast, animate, now);
        }

        private UiLayoutRect PresentBand(in UiCaptionViewport viewport, UiCaptionViewerSettings local,
            bool high, bool animate, double now, out int bandRows)
        {
            bandRows = 0;
            var voiceBounds = PresentVoice(viewport, local, high, animate, now);
            var bottom = voiceBounds.HasArea ? voiceBounds.Y - UiHudViewport.SlotGap * viewport.UnitsToPixels : viewport.BandArea.Bottom;
            var shown = 0;
            for (var index = queue.ShownCount - 1; index >= 0 && local.Captions; index--)
            {
                var display = queue.GetShown(index);
                var paint = display.Cue.Presentation;
                var source = sources[index];
                if (paint.Kind == UiCaptionVisualKind.Thinking && local.Bubbles && source.OnScreen) continue;

                var view = bandViews[shown];
                view.Configure(viewport.NativePerUnit, local.Large, high);
                var content = paint.Content(display, local.SpeakerNames, source.Bearing, animate);
                var height = view.Prepare(content, viewport.LogicalWidth);
                var row = viewport.BandRow(height, bottom);
                if (!row.HasArea) break;
                view.Present(row, viewport.Canvas, viewport.CanvasScale, Entrance(display.ShownAt, animate, now), now);
                bottom = row.Y - UiHudViewport.SlotGap * viewport.UnitsToPixels;
                bandRows |= 1 << index;
                shown++;
            }
            for (var index = shown; index < bandViews.Length; index++) bandViews[index].Clear();
            if (shown == 0) return voiceBounds;

            var top = bottom + UiHudViewport.SlotGap * viewport.UnitsToPixels;
            var left = viewport.BandArea.X + (viewport.BandArea.Width - viewport.Width) * .5d;
            return new UiLayoutRect(left, top, viewport.Width, viewport.BandArea.Bottom - top);
        }

        private void PresentBubbles(in UiCaptionViewport viewport, in UiLayoutRect aboveBand, int bandRows,
            UiCaptionViewerSettings local, bool high, bool animate, double now)
        {
            UnityWorldMarkerTarget previous = default;
            UiLayoutRect previousBounds = default;
            var attempted = 0;
            var shown = 0;
            for (var index = queue.ShownCount - 1; index >= 0 && local.Bubbles && viewport.IsUsable; index--)
            {
                var display = queue.GetShown(index);
                var paint = display.Cue.Presentation;
                var source = sources[index];
                if (!source.Bubble || SameSource(paint.Source, previous)) continue;
                var shownAt = display.ShownAt;
                var lineIndex = index;
                var thinkingIndex = index;
                var companionIndex = paint.Kind is UiCaptionVisualKind.Line or UiCaptionVisualKind.Thinking
                    ? FindBubbleCompanion(index, paint) : -1;
                if (companionIndex >= 0)
                {
                    var companion = queue.GetShown(companionIndex);
                    shownAt = Math.Min(shownAt, companion.ShownAt);
                    if (paint.Kind == UiCaptionVisualKind.Thinking)
                    {
                        lineIndex = companionIndex;
                        display = companion;
                        paint = display.Cue.Presentation;
                    }
                    else thinkingIndex = companionIndex;
                }

                var view = bubbleViews[shown];
                attempted = shown + 1;
                view.Configure(viewport.NativePerUnit, local.Large, high);
                var content = paint.Content(display, local.SpeakerNames, UiCaptionBearing.None, animate);
                var width = viewport.LogicalWidth;
                var height = companionIndex >= 0 ? view.MeasureWithThinking(content, width, animate) : view.Prepare(content, width);
                var row = PlaceBubble(viewport, source.Anchor, aboveBand, previousBounds, height);
                if (companionIndex >= 0)
                {
                    if (row.HasArea) view.Prepare(content.WithThinkingStatus(animate), width);
                    else
                    {
                        // Give the line its only readable placement before trying the shorter status.
                        if ((bandRows & (1 << lineIndex)) == 0)
                        {
                            row = PlaceBubble(viewport, source.Anchor, aboveBand, previousBounds, view.MeasureLine(content, width));
                            if (row.HasArea) view.Prepare(content, width);
                        }
                        if (!row.HasArea)
                        {
                            display = queue.GetShown(thinkingIndex);
                            paint = display.Cue.Presentation;
                            content = paint.Content(display, local.SpeakerNames, UiCaptionBearing.None, animate);
                            row = PlaceBubble(viewport, source.Anchor, aboveBand, previousBounds, view.Prepare(content, width));
                        }
                        shownAt = display.ShownAt;
                    }
                }
                if (!row.HasArea) continue;
                var alpha = animate ? UiCaptionViewport.BubbleAlpha(source.Anchor.Distance) * Entrance(shownAt, true, now) : 1f;
                view.Present(row, viewport.Canvas, viewport.CanvasScale, alpha, now);
                previous = paint.Source;
                previousBounds = row;
                shown++;
            }
            for (var index = shown; index < bubbleViews.Length; index++)
            {
                // Keep the active row's measurements at a stable but unusable anchor.
                if (index < attempted) bubbleViews[index].Hide();
                else bubbleViews[index].Clear();
            }
        }

        private static UiLayoutRect PlaceBubble(in UiCaptionViewport viewport, in UiWorldMarkerAnchor anchor,
            in UiLayoutRect aboveBand, in UiLayoutRect previous, double height)
        {
            var row = viewport.Bubble(height, anchor, aboveBand);
            return row.Intersects(previous) ? viewport.Bubble(height, anchor, previous) : row;
        }

        private int FindBubbleCompanion(int current, UnityCaptionPaint paint)
        {
            var kind = paint.Kind == UiCaptionVisualKind.Thinking ? UiCaptionVisualKind.Line : UiCaptionVisualKind.Thinking;
            for (var index = queue.ShownCount - 1; index >= 0; index--)
            {
                if (index == current || !sources[index].Bubble) continue;
                var candidate = queue.GetShown(index);
                var other = candidate.Cue.Presentation;
                if (other.Kind != kind || !ReferenceEquals(paint.Owner, other.Owner) ||
                    !SameSource(paint.Source, other.Source)) continue;
                return index;
            }
            return -1;
        }

        private CaptionSource ReadSource(UnityCaptionPaint paint, in UnityWorldMarkerFrame frame, bool hasCamera, bool bubbles)
        {
            if (!hasCamera || paint.Source.Entity == null || !paint.Source.IsAlive ||
                !world.TryAnchor(paint.Source, out var head, out var ownCollider, out _)) return default;

            var anchor = frame.Project(head);
            if (!float.IsFinite(anchor.Distance)) return default;
            var bearing = UiCaptionViewport.Direction(anchor, frame.Viewport);
            if (bearing != UiCaptionBearing.None) return new CaptionSource(anchor, false, false, bearing);

            var bubble = bubbles && anchor.Distance < UiCaptionViewport.MaximumBubbleRange &&
                !world.IsBlocked(frame.Position, head, ownCollider);
            return new CaptionSource(anchor, true, bubble, UiCaptionBearing.None);
        }

        private UiCaptionViewport ReadViewport(Canvas? canvas)
        {
            if (canvas == null) return default;
            return new UiCaptionViewport(UnityWorldMarkerCamera.Pixels(canvas.pixelRect),
                UnityWorldMarkerCamera.Pixels(Screen.safeArea), Screen.width, Screen.height, canvas.scaleFactor,
                renderer!.EffectiveUiScale);
        }

        private void ConfigureMeasure(bool large, float ratio)
        {
            if (measure == null || (measureRatio == ratio && measureLarge == large)) return;
            measureRatio = ratio;
            measureLarge = large;
            TopiaForgeCaptionView.SetType(measure, large ? TopiaForgeTextStyle.Title : TopiaForgeTextStyle.Body, ratio);
        }

        private double MeasureLine(string text) =>
            measure!.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x / measureRatio;

        private static bool SameSource(in UnityWorldMarkerTarget left, in UnityWorldMarkerTarget right) =>
            right.Entity != null && (ReferenceEquals(left.Entity, right.Entity) ||
                left.Native != null && left.Native == right.Native);

        private static float Entrance(double shownAt, bool animate, double now)
        {
            var length = UiThemePackParser.Default.Motion.FastMs * .001d;
            return animate && length > 0d ? (float)Math.Clamp((now - shownAt) / length, 0d, 1d) : 1f;
        }

        private void ClearViews()
        {
            foreach (var view in bandViews) view.Clear();
            foreach (var view in bubbleViews) view.Clear();
            voiceView?.Clear();
            hud.SetCaptionReservation(default);
        }

        private void EnsureCaptionLayers()
        {
            if (renderer == null)
            {
                renderer = TopiaForgeUi.Create(new TopiaForgeUiOptions { OwnerId = "topiaforge.captions" });
                renderer.LayerLost += CaptionLayerLost;
                measureLine = MeasureLine;
            }
            if (bandLayer == null || bandLayer.Go == null)
            {
                bandLayer = renderer.KitLayer("caption-band", TopiaForgeLayerPriority.Captions, TopiaForgeScheme.Hud,
                    interactive: false, persistent: true);
                bandCanvas = bandLayer.Go.GetComponent<Canvas>();
                bandViews = CreateViews(bandLayer, "Caption");
                var ruler = bandLayer.CreateChildGameObject("Caption measurement");
                measure = TopiaForgeCaptionView.MakeLabel(ruler, TopiaForgeTextStyle.Body);
                ruler.SetActive(false);
                measureRatio = 0f;
                bandLayer.Go.AddComponent<UnityCaptionDriver>().Hub = this;
            }
            if (bubbleLayer == null || bubbleLayer.Go == null)
            {
                bubbleLayer = renderer.KitLayer("speech-bubbles", TopiaForgeLayerPriority.WorldMarkers, TopiaForgeScheme.Hud,
                    interactive: false, persistent: true);
                bubbleCanvas = bubbleLayer.Go.GetComponent<Canvas>();
                bubbleViews = CreateViews(bubbleLayer, "Speech bubble");
            }
        }

        private static TopiaForgeCaptionView[] CreateViews(TopiaForgeContainer layer, string name) =>
            new[] { new TopiaForgeCaptionView(layer, name), new TopiaForgeCaptionView(layer, name) };

        private void CaptionLayerLost(GameObject lost)
        {
            if (ReferenceEquals(lost, bandLayer?.Go))
            {
                bandLayer = null;
                bandCanvas = null;
                bandViews = Array.Empty<TopiaForgeCaptionView>();
                voiceView = null;
                voiceHeight = 0d;
                hud.SetCaptionReservation(default);
            }
            else if (ReferenceEquals(lost, bubbleLayer?.Go))
            {
                bubbleLayer = null;
                bubbleCanvas = null;
                bubbleViews = Array.Empty<TopiaForgeCaptionView>();
            }
            else return;

            if (IsDisposed || (entries.Count == 0 && !voiceAvailable && !voice.IsOccupied)) return;
            try { EnsureCaptionLayers(); }
            catch (Exception)
            {
                queue.Clear();
                voice.Clear();
                ClearViews();
            }
        }

        private void DestroyCaptionLayers()
        {
            var host = renderer;
            renderer = null;
            bandLayer = bubbleLayer = null;
            bandCanvas = bubbleCanvas = null;
            bandViews = bubbleViews = Array.Empty<TopiaForgeCaptionView>();
            voiceView = null;
            measure = null;
            measureLine = null;
            if (host == null) return;
            host.LayerLost -= CaptionLayerLost;
            host.Dispose();
        }

        private readonly struct CaptionSource
        {
            internal CaptionSource(UiWorldMarkerAnchor anchor, bool onScreen, bool bubble, UiCaptionBearing bearing)
            {
                Anchor = anchor;
                OnScreen = onScreen;
                Bubble = bubble;
                Bearing = bearing;
            }

            internal UiWorldMarkerAnchor Anchor { get; }
            internal bool OnScreen { get; }
            internal bool Bubble { get; }
            internal UiCaptionBearing Bearing { get; }
        }
    }

    [DefaultExecutionOrder(10000)]
    internal sealed class UnityCaptionDriver : MonoBehaviour
    {
        internal UnityCaptionHub? Hub { get; set; }
        private void LateUpdate() => Hub?.Render();
        private void OnDestroy() => Hub = null;
    }
}
