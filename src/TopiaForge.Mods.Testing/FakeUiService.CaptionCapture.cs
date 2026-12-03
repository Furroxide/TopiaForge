using System;
using System.Collections.Generic;
using System.Globalization;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        private const float CaptionPaddingY = 8f;
        private const float CaptionRowGap = 8f;
        private const float CaptionContentGap = 4f;
        private const float CaptionHeaderMinimum = 24f;
        private const float CaptionMarkSize = 20f;
        private const float CaptionTagInset = 4f;
        private const float CaptionHeadHeight = 1.8f;

        /// <summary>Captures the visible band, projected bubbles and waiting count at the fake clock time.</summary>
        /// <param name="viewport">The physical viewport used to measure and place the captions.</param>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionCapture CaptureCaptions(UiCaptureViewport viewport)
        {
            PrepareCaptionCapture(viewport);
            var band = new List<UiCapturedCaption>();
            var bubbles = new List<UiCapturedCaption>();
            VisitCaptionRows(CaptionFrame(viewport), band: band, bubbles: bubbles);
            return new UiCaptionCapture(band, bubbles, captionQueue?.WaitingCount ?? 0);
        }

        internal UiTreeCapture CaptureCaptionTree(UiCaptureViewport viewport)
        {
            PrepareCaptionCapture(viewport);
            var nodes = new List<UiCapturedNode>();
            VisitCaptionRows(CaptionFrame(viewport), nodes);
            return new UiTreeCapture(nodes, Accessibility.HighContrast);
        }

        private void PrepareCaptionCapture(UiCaptureViewport viewport)
        {
            gameThread.AssertCurrent();
            captionViewport = viewport ?? throw new ArgumentNullException(nameof(viewport));
            AdvanceCaptions();
        }

        private int VisitCaptionRows(UiCaptionViewport frame, List<UiCapturedNode>? nodes = null,
            List<UiCapturedCaption>? band = null, List<UiCapturedCaption>? bubbles = null)
        {
            if (!frame.IsUsable) return 0;
            var camera = CaptionCamera();
            var bandBounds = CaptionBandBounds(frame, camera, out var visible, nodes, band);
            var queue = captionQueue;
            if (!captionBubbles || queue == null || queue.ShownCount == 0 || camera is not { } view) return visible;
            var bandVisible = visible;
            Span<UiLayoutRect> bubbleBounds = stackalloc UiLayoutRect[UiCaptionQueue<CaptionVisual>.MaximumShown];
            Span<float> opacity = stackalloc float[UiCaptionQueue<CaptionVisual>.MaximumShown];
            bubbleBounds.Clear();
            UiLayoutRect previousBounds = default;
            string? previousSource = null;
            var (lineIndex, thinkingIndex) = FindThinkingBubble(queue);
            for (var index = queue.ShownCount - 1; index >= 0; index--)
            {
                if (index == thinkingIndex) continue;
                var display = queue.GetShown(index);
                if (display.Cue.Request.Source is not { IsAlive: true } source ||
                    string.Equals(source.Id, previousSource, StringComparison.Ordinal) ||
                    !TryCaptionAnchor(display.Cue.Request, frame, view, out var anchor, out var world) ||
                    !anchor.IsOnScreen(frame.Canvas) || anchor.Distance >= UiCaptionViewport.MaximumBubbleRange ||
                    MarkerViewer.Blocked?.Invoke(view.Position, world) == true) continue;

                var row = new CaptionRow(this, display, frame, UiCaptionBearing.None, withThinking: index == lineIndex);
                var bounds = PlaceCaptionBubble(frame, row.Height, anchor, bandBounds, previousBounds);
                var bubbleIndex = index;
                if (!bounds.HasArea && index == lineIndex)
                {
                    if ((bandVisible & (1 << index)) == 0)
                    {
                        row = new CaptionRow(this, display, frame, UiCaptionBearing.None);
                        bounds = PlaceCaptionBubble(frame, row.Height, anchor, bandBounds, previousBounds);
                    }
                    if (!bounds.HasArea)
                    {
                        bubbleIndex = thinkingIndex;
                        row = new CaptionRow(this, queue.GetShown(thinkingIndex), frame, UiCaptionBearing.None);
                        bounds = PlaceCaptionBubble(frame, row.Height, anchor, bandBounds, previousBounds);
                    }
                    lineIndex = -1;
                }
                if (!bounds.HasArea) continue;
                previousBounds = bubbleBounds[bubbleIndex] = bounds;
                previousSource = source.Id;
                visible |= 1 << bubbleIndex;
                if (index == lineIndex) visible |= 1 << thinkingIndex;
                opacity[bubbleIndex] = AnimateCaptions ? UiCaptionViewport.BubbleAlpha(anchor.Distance) : 1f;
            }

            if (bubbles != null || nodes != null)
            {
                for (var index = 0; index < queue.ShownCount; index++)
                {
                    if (!bubbleBounds[index].HasArea) continue;
                    var display = queue.GetShown(index);
                    var row = new CaptionRow(this, display, frame, UiCaptionBearing.None, withThinking: index == lineIndex);
                    bubbles?.Add(CaptureCaption(display, row));
                    if (nodes != null) PaintCaption(nodes, display, row, bubbleBounds[index], frame, "bubble", index, opacity[index]);
                }
            }

            return visible;
        }

        private static UiLayoutRect PlaceCaptionBubble(in UiCaptionViewport frame, float height,
            in UiWorldMarkerAnchor anchor, in UiLayoutRect band, in UiLayoutRect previous)
        {
            var bounds = frame.Bubble(height, anchor, band);
            return bounds.Intersects(previous) ? frame.Bubble(height, anchor, previous) : bounds;
        }

        private static (int Line, int Thinking) FindThinkingBubble(UiCaptionQueue<CaptionVisual> queue)
        {
            if (queue.ShownCount != 2) return (-1, -1);
            var first = queue.GetShown(0).Cue;
            var second = queue.GetShown(1).Cue;
            if (ShareThinkingBubble(first, second)) return (0, 1);
            if (ShareThinkingBubble(second, first)) return (1, 0);
            return (-1, -1);
        }

        private static bool ShareThinkingBubble(UiCaptionCue<CaptionVisual> line, UiCaptionCue<CaptionVisual> thinking) =>
            line.Presentation.Kind == UiCaptionVisualKind.Line &&
            thinking.Presentation.Kind == UiCaptionVisualKind.Thinking && line.Request.Source != null &&
            ReferenceEquals(line.Request.Source, thinking.Request.Source) && ReferenceEquals(line.Owner, thinking.Owner);

        internal UiLayoutRect CaptionHudReservation(UiCaptureViewport viewport)
        {
            if ((!ReservesVoiceCaption && captionQueue == null) || !captionBand) return default;
            captionViewport = viewport;
            AdvanceCaptions();
            var frame = CaptionFrame(viewport);
            return frame.IsUsable ? CaptionBandBounds(frame, CaptionCamera(), out _) : default;
        }

        internal void AddHudReservations(UiCaptureViewport viewport, List<UiLayoutRect> reservations)
        {
            UiHudViewport.AddGameHudReservations(new UiLayoutRect(0, 0, viewport.Width, viewport.Height), reservations);
            var caption = CaptionHudReservation(viewport);
            if (caption.HasArea) reservations.Add(caption);
        }

        private UiLayoutRect CaptionBandBounds(UiCaptionViewport frame, UiWorldMarkerCamera? camera, out int visible,
            List<UiCapturedNode>? nodes = null, List<UiCapturedCaption>? band = null)
        {
            visible = 0;
            if (!captionBand) return default;
            var voice = ReserveVoiceCaption(frame);
            var queue = captionQueue;
            if (queue == null || queue.ShownCount == 0)
            {
                CaptureVoiceCaption(frame, voice, nodes, band);
                return voice;
            }
            var bottom = voice.HasArea ? voice.Y - CaptionRowGap * frame.UnitsToPixels : frame.BandArea.Bottom;
            var bounds = voice;
            Span<UiLayoutRect> rows = stackalloc UiLayoutRect[UiCaptionQueue<CaptionVisual>.MaximumShown];
            rows.Clear();
            for (var index = queue.ShownCount - 1; index >= 0; index--)
            {
                var display = queue.GetShown(index);
                if (!TryBandRow(display, frame, camera, out var row)) continue;
                var rect = frame.BandRow(row.Height, bottom);
                if (!rect.HasArea) continue;
                visible |= 1 << index;
                rows[index] = rect;
                bounds = new UiLayoutRect(rect.X, rect.Y, rect.Width, frame.BandArea.Bottom - rect.Y);
                bottom = rect.Y - CaptionRowGap * frame.UnitsToPixels;
            }

            if (nodes != null || band != null)
            {
                for (var index = 0; index < queue.ShownCount; index++)
                {
                    if (!rows[index].HasArea) continue;
                    var display = queue.GetShown(index);
                    if (!TryBandRow(display, frame, camera, out var row)) continue;
                    band?.Add(CaptureCaption(display, row));
                    if (nodes != null) PaintCaption(nodes, display, row, rows[index], frame, "band", index, 1f);
                }
            }

            CaptureVoiceCaption(frame, voice, nodes, band);
            return bounds;
        }

        private bool TryBandRow(UiCaptionDisplay<CaptionVisual> display, UiCaptionViewport frame,
            UiWorldMarkerCamera? camera, out CaptionRow row)
        {
            var bearing = UiCaptionBearing.None;
            if (camera is { } view && TryCaptionAnchor(display.Cue.Request, frame, view, out var anchor, out _))
            {
                if (captionBubbles && display.Cue.Presentation.Kind == UiCaptionVisualKind.Thinking &&
                    anchor.IsOnScreen(frame.Canvas))
                {
                    row = default;
                    return false;
                }

                bearing = UiCaptionViewport.Direction(anchor, frame.Canvas);
            }

            row = new CaptionRow(this, display, frame, bearing);
            return true;
        }

        private bool TryCaptionAnchor(UiCaptionRequest request, UiCaptionViewport frame, UiWorldMarkerCamera camera,
            out UiWorldMarkerAnchor anchor, out Vec3 world)
        {
            anchor = default;
            world = default;
            if (request.Source is not { IsAlive: true } source || MarkerViewer.Scenes?.IsGameplay == false) return false;
            world = source is IRobotAgent robot ? robot.HeadPosition : source.Position + new Vec3(0f, CaptionHeadHeight, 0f);
            anchor = camera.Project(world, frame.Canvas);
            return true;
        }

        private static UiCapturedCaption CaptureCaption(UiCaptionDisplay<CaptionVisual> display, CaptionRow row, double? deadline = null)
        {
            var visual = display.Cue.Presentation;
            var hidesAt = deadline ?? visual.Thinking?.HidesAt ??
                (display.WaitingForPlayback ? double.PositiveInfinity : display.ReadingEndsAt);
            return new UiCapturedCaption(row.Speaker.Length == 0 ? null : display.Cue.Request.Speaker!.Name,
                row.Identity?.Id, display.Cue.Request.Kind, row.First, row.Second,
                display.PageIndex + 1, display.PageCount, display.Cue.Request.Tags, hidesAt,
                CaptionDirectionLabel(row.Direction), row.Thinking, row.Listening);
        }

        private static string? CaptionDirectionLabel(UiCaptionBearing direction) => direction switch
        {
            UiCaptionBearing.Left => "Left",
            UiCaptionBearing.Right => "Right",
            UiCaptionBearing.Behind => "Behind",
            _ => null,
        };

        private void PaintCaption(List<UiCapturedNode> nodes, UiCaptionDisplay<CaptionVisual> display,
            CaptionRow row, UiLayoutRect bounds, UiCaptionViewport frame, string placement, int index, float opacity,
            double? readingEndsAt = null)
        {
            var theme = UiThemePackParser.Default;
            var scheme = theme.SelectScheme(hud: true, Accessibility.HighContrast);
            var surface = scheme.GetPair(UiPaintRole.Surface);
            var tagPaint = scheme.GetPair(UiPaintRole.Raised);
            var scale = frame.UnitsToPixels;
            var panel = Rect(bounds);
            var paddingX = UiCaptionViewport.PaddingX * scale;
            var left = panel.X + paddingX;
            var top = panel.Y + CaptionPaddingY * scale;
            var gap = CaptionContentGap * scale;
            var mark = CaptionMarkSize * scale;
            var path = "/captions/" + placement + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            var speaker = row.Speaker;
            var panelLabel = speaker.Length == 0 ? row.First : speaker + " " + row.First;
            if (row.Second != null) panelLabel += " " + row.Second;
            nodes.Add(new UiCapturedNode(path, null, placement == "bubble" ? "CaptionBubble" : "CaptionBand", panel,
                new UiCaptureNodeContent(string.Empty, panelLabel, 0f, 0f, UiCaptureNodeFlags.RequiresLabel,
                    state: display.Cue.Request.Kind.ToString(), remainingSeconds: Math.Max(0d, (readingEndsAt ?? display.ReadingEndsAt) - ClockTime),
                    fraction: (float)(display.PageIndex + 1) / display.PageCount),
                new UiCaptureNodePaint(null, surface.Fill), theme.Id, false, true, false, false, fillOpacity: opacity));

            if (row.HeightOfHeader > 0f)
            {
                var x = left;
                if (row.Listening)
                {
                    AddMark("/microphone", "CaptionMicrophone", "Microphone", x, top);
                    x += mark + gap;
                }
                if (CaptionDirectionLabel(row.Direction) is { } direction)
                {
                    AddMark("/direction", "CaptionDirection", direction, x, top);
                    x += mark + gap;
                }

                if (row.Identity is { } identity)
                {
                    var number = row.IdentityNumber!;
                    var swatch = new UiCaptureRect(x, top, mark, mark);
                    nodes.Add(new UiCapturedNode(path + "/identity/swatch", null, "CaptionIdentitySwatch", swatch,
                        new UiCaptureNodeContent(string.Empty, string.Empty, 0f, 0f, UiCaptureNodeFlags.Decorative,
                            identity: identity.Id, identityNumber: identity.Number, identityPattern: identity.Pattern.ToString()),
                        new UiCaptureNodePaint(identity.PatternInk, identity.Color), theme.Id, false, true,
                        !panel.Contains(swatch), false, fillOpacity: opacity));
                    x += mark + gap;
                    var label = MeasureCaptionLine(number, UiTextStyle.Label, float.PositiveInfinity, wrap: false);
                    AddText("/identity", "CaptionIdentityNumber", number, x, top, label, UiTextStyle.Label,
                        surface, identity.Id, identity.Number);
                    x += label.Width * scale + gap;
                }

                if (speaker.Length != 0)
                    AddText("/speaker", "CaptionSpeaker", speaker, x, top, row.SpeakerSize, UiTextStyle.Label, surface);
                top += row.HeightOfHeader * scale + gap;
            }

            if (row.ThinkingStatus is { } status)
            {
                AddText("/thinking-status", "CaptionThinkingStatus", status, left, top, row.ThinkingStatusSize, UiTextStyle.Label, surface);
                if (row.ThinkingDots)
                    AddMark("/thinking", "CaptionThinkingDots", "Thinking", left + row.ThinkingStatusSize.Width * scale + gap, top);
                top += row.HeightOfStatus * scale + gap;
            }

            AddText("/text/0", "CaptionText", row.First, left, top, row.FirstLine, CaptionBodyStyle, surface);
            if (row.ThinkingDots && row.ThinkingStatus == null)
                AddMark("/thinking", "CaptionThinkingDots", "Thinking", left + row.FirstLine.Width * scale + gap, top);
            top += row.FirstLine.Height * scale;
            if (row.Second is { } second)
            {
                AddText("/text/1", "CaptionText", second, left, top, row.SecondLine, CaptionBodyStyle, surface);
                top += row.SecondLine.Height * scale;
            }

            for (var tagIndex = 0; tagIndex < display.Cue.Request.Tags.Count; tagIndex++)
            {
                var tag = display.Cue.Request.Tags[tagIndex];
                var tagSize = CaptionRow.MeasureTag(tag, frame);
                top += gap;
                var inset = CaptionTagInset * scale;
                var pill = new UiCaptureRect(left, top, tagSize.Width * scale + 2f * inset,
                    tagSize.Height * scale + 2f * inset);
                var key = "/tags/" + tagIndex.ToString(CultureInfo.InvariantCulture);
                nodes.Add(new UiCapturedNode(path + key, null, "CaptionTag", pill,
                    new UiCaptureNodeContent(string.Empty, tag, 0f, 0f, UiCaptureNodeFlags.RequiresLabel),
                    new UiCaptureNodePaint(null, tagPaint.Fill), theme.Id, false, true, !panel.Contains(pill),
                    false, fillOpacity: opacity));
                AddText(key + "/text", "CaptionTagText", tag, left + inset, top + inset, tagSize, UiTextStyle.Label, tagPaint);
                top += pill.Height;
            }

            void AddMark(string childPath, string kind, string label, float x, float y)
            {
                var rect = new UiCaptureRect(x, y, mark, mark);
                nodes.Add(new UiCapturedNode(path + childPath, null, kind, rect,
                    new UiCaptureNodeContent(string.Empty, label, 0f, 0f,
                        UiCaptureNodeFlags.SemanticMark | UiCaptureNodeFlags.RequiresLabel |
                        UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue,
                        state: label, stateText: label), new UiCaptureNodePaint(surface.On, surface.Fill),
                    theme.Id, false, true, !panel.Contains(rect), false, fillOpacity: opacity));
            }

            void AddText(string childPath, string kind, string value, float x, float y, FakeUiTreeCapture.Size size,
                UiTextStyle style, UiThemePair pair, string? identity = null, int? number = null)
            {
                var role = theme.GetText(style);
                var expected = role.ReferenceSize * scale;
                var realized = ResolveTextMetrics(theme, role.Font).PredictHeight(expected);
                var rect = new UiCaptureRect(x, y, size.Width * scale, size.Height * scale);
                nodes.Add(new UiCapturedNode(path + childPath, null, kind, rect,
                    new UiCaptureNodeContent(value, value, realized, expected, UiCaptureNodeFlags.RequiresLabel,
                        identity: identity, identityNumber: number), new UiCaptureNodePaint(pair.On, pair.Fill),
                    theme.Id, false, true, !panel.Contains(rect), false, fillOpacity: opacity));
            }
        }

        private static UiCaptureRect Rect(in UiLayoutRect value) =>
            new UiCaptureRect((float)value.X, (float)value.Y, (float)value.Width, (float)value.Height);

        private readonly struct CaptionRow
        {
            internal CaptionRow(FakeUiService viewer, UiCaptionDisplay<CaptionVisual> display,
                UiCaptionViewport frame, UiCaptionBearing direction, bool withThinking = false)
            {
                Direction = direction;
                var visual = display.Cue.Presentation;
                var standaloneThinking = visual.Kind == UiCaptionVisualKind.Thinking;
                Listening = visual.Kind == UiCaptionVisualKind.Listening;
                Thinking = standaloneThinking || withThinking;
                ThinkingDots = Thinking && viewer.AnimateCaptions;
                var thinkingText = ThinkingDots ? "Thinking" : "… Thinking";
                First = standaloneThinking ? thinkingText : display.Page.FirstLine;
                Second = standaloneThinking ? null : display.Page.SecondLine;
                ThinkingStatus = withThinking ? thinkingText : null;
                var names = viewer.captionSpeakerNames && display.Cue.Request.Kind == UiCaptionKind.Speech;
                Speaker = names ? visual.SpeakerLabel : string.Empty;
                Identity = names ? visual.Identity : null;
                IdentityNumber = names ? visual.IdentityNumber : null;
                var leading = direction == UiCaptionBearing.None ? 0f : CaptionMarkSize + CaptionContentGap;
                if (Listening) leading += CaptionMarkSize + CaptionContentGap;
                if (IdentityNumber is { } number)
                    leading += CaptionMarkSize + 2f * CaptionContentGap +
                        MeasureCaptionLine(number, UiTextStyle.Label, float.PositiveInfinity, wrap: false).Width;

                var width = (float)frame.BodyWidth;
                SpeakerSize = MeasureCaptionLine(Speaker, UiTextStyle.Label, Math.Max(0f, width - leading), wrap: true);
                HeightOfHeader = leading == 0f && Speaker.Length == 0 ? 0f : Math.Max(CaptionHeaderMinimum, SpeakerSize.Height);
                FirstLine = MeasureCaptionLine(First, viewer.CaptionBodyStyle, width, wrap: false);
                SecondLine = Second is { } second
                    ? MeasureCaptionLine(second, viewer.CaptionBodyStyle, width, wrap: false) : default;
                ThinkingStatusSize = ThinkingStatus is { } status
                    ? MeasureCaptionLine(status, UiTextStyle.Label, width, wrap: false) : default;
                HeightOfStatus = Math.Max(ThinkingStatusSize.Height, withThinking && ThinkingDots ? CaptionMarkSize : 0f);

                var height = 2f * CaptionPaddingY + FirstLine.Height + SecondLine.Height;
                if (HeightOfHeader > 0f) height += HeightOfHeader + CaptionContentGap;
                if (HeightOfStatus > 0f) height += HeightOfStatus + CaptionContentGap;
                var tags = display.Cue.Request.Tags;
                for (var index = 0; index < tags.Count; index++)
                    height += MeasureTag(tags[index], frame).Height + 2f * CaptionTagInset + CaptionContentGap;
                Height = height;
            }

            internal UiCaptionBearing Direction { get; }
            internal bool Listening { get; }
            internal bool Thinking { get; }
            internal bool ThinkingDots { get; }
            internal string? ThinkingStatus { get; }
            internal FakeUiTreeCapture.Size ThinkingStatusSize { get; }
            internal float HeightOfStatus { get; }
            internal string First { get; }
            internal string? Second { get; }
            internal string Speaker { get; }
            internal UiIdentityEntry? Identity { get; }
            internal string? IdentityNumber { get; }
            internal FakeUiTreeCapture.Size SpeakerSize { get; }
            internal FakeUiTreeCapture.Size FirstLine { get; }
            internal FakeUiTreeCapture.Size SecondLine { get; }
            internal float HeightOfHeader { get; }
            internal float Height { get; }

            internal static FakeUiTreeCapture.Size MeasureTag(string value, UiCaptionViewport frame) =>
                MeasureCaptionLine(value, UiTextStyle.Label, Math.Max(0f, (float)frame.BodyWidth - 2f * CaptionTagInset), wrap: true);
        }
    }
}
