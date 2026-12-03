using System;
using System.Globalization;

namespace TopiaForge.Mods.Testing
{
    internal sealed partial class FakeUiTreeCapture
    {
        private bool LogCanScroll => surface.Request.Kind is UiSurfaceKind.Window or UiSurfaceKind.FullscreenTool;
        private float LogFrame => 8f * layoutScale;
        private float LogGap => 8f * layoutScale;
        private float LogRowPadding => 4f * layoutScale;
        private float LogGutter => LogCanScroll ? 12f * layoutScale : 0f;

        private UiLayoutLeafMeasurement MeasureLog(UiLog log, UiLayoutConstraints limits)
        {
            var frame = LayoutLog(log);
            var width = Math.Max(frame.MinimumWidth, Math.Min(frame.Width, (float)(limits.MaxWidth * layoutScale)));
            var size = new UiLayoutExtent(ToReferenceUnits(width, limits.MaxWidth), ToReferenceUnits(frame.Height, limits.MaxHeight));
            return new UiLayoutLeafMeasurement(size, UiLayoutPaintKind.Protected, LogDecoration(size).ShadowOutsets);
        }

        private UiLayoutDecoration LogDecoration(UiLayoutExtent size) =>
            UiLayoutDecoration.ResolveComponent(theme.Descriptor, UiThemeTarget.Log, size, preferences.HighContrast);

        private LogFrameMetrics LayoutLog(UiLog log)
        {
            var first = LogCanScroll ? 0 : Math.Max(0, log.Entries.Count - log.VisibleRows);
            var timeWidth = 0f;
            var contentWidth = log.Entries.Count == 0 ? LogGap : 0f;
            var minimumWidth = contentWidth;
            var labelCue = LogCanScroll ? 0f : LogTextSize(Ellipsis, UiTextStyle.Label).Width;
            var bodyCue = LogCanScroll ? 0f : LogTextSize(Ellipsis, UiTextStyle.Body).Width;
            var rowHeight = Math.Max(ParticipantSwatch, Math.Max(LogTextSize("Mg", UiTextStyle.Label).Height,
                LogTextSize("Mg", UiTextStyle.Body).Height));
            for (var index = first; index < log.Entries.Count; index++)
            {
                var row = MeasureLogRow(log, index);
                timeWidth = Math.Max(timeWidth, row.TimeSize.Width);
                var fixedWidth = LogFixedWidth(row);
                var columns = row.Columns(0f);
                contentWidth = Math.Max(contentWidth, fixedWidth + columns.Total);
                if (!LogCanScroll)
                    minimumWidth = Math.Max(minimumWidth, fixedWidth +
                        columns.Minimum(labelCue, bodyCue, 2f * LogRowPadding).Total);
                var textHeight = Math.Max(row.TimeSize.Height, Math.Max(row.NameSize.Height,
                    Math.Max(row.NumberSize.Height, row.BodySize.Height)));
                rowHeight = Math.Max(rowHeight, Math.Max(textHeight, Math.Max(row.FirstTag.Height, row.SecondTag.Height)));
            }

            rowHeight = Math.Max(LogCanScroll ? ControlHeight : 0f, rowHeight + 2f * LogRowPadding);
            var fullLine = timeWidth + contentWidth;
            var frameWidth = 2f * LogFrame + LogGutter;
            var minimumLine = LogCanScroll ? ControlHeight : Math.Min(timeWidth, labelCue) + minimumWidth;
            var width = frameWidth + Math.Max(minimumLine, fullLine);
            return new LogFrameMetrics(width, 2f * LogFrame + rowHeight * log.VisibleRows, rowHeight,
                timeWidth, frameWidth + minimumLine, fullLine, labelCue, bodyCue);
        }

        private float LogFixedWidth(LogRowMetrics row) => LogGap + (row.Name.Length == 0 ? 0f : LogGap) +
            (row.Number.Length == 0 ? 0f : ParticipantSwatch + row.NumberSize.Width + 2f * LogRowPadding) +
            (row.FirstTag.Width == 0f ? 0f : LogGap) + (row.SecondTag.Width == 0f ? 0f : LogRowPadding);

        private LogRowMetrics MeasureLogRow(UiLog log, int index)
        {
            var entry = log.Entries[index];
            var identity = UiIdentityPresentation.Resolve(entry.Speaker?.Identity, theme.Descriptor);
            var number = identity?.Number.ToString(CultureInfo.InvariantCulture) ??
                (entry.Speaker?.Identity == null ? string.Empty : UiIdentityPresentation.UnknownNumber);
            var name = entry.Speaker is { } speaker ? speaker.Name + ":" : string.Empty;
            var time = log.ElapsedAt(index);
            return new LogRowMetrics(time, name, identity, number, LogTextSize(time, UiTextStyle.Label),
                LogTextSize(name, UiTextStyle.Label), LogTextSize(number, UiTextStyle.Label), LogTextSize(entry.Text, UiTextStyle.Body),
                entry.Tags.Count > 0 ? LogTagSize(entry.Tags[0]) : default,
                entry.Tags.Count > 1 ? LogTagSize(entry.Tags[1]) : default);
        }

        private Size LogTagSize(UiLogTag tag)
        {
            var text = LogTextSize(tag.Label, UiTextStyle.Label);
            return new Size(text.Width + 2f * LogRowPadding, text.Height + 2f * LogRowPadding);
        }

        private Size LogTextSize(string text, UiTextStyle style) =>
            MeasureText(text, style, float.PositiveInfinity, wrap: false, literal: true);

        private void PaintLog(UiLog log, string path, UiCaptureRect bounds, UiCaptureRect clip)
        {
            var metrics = LayoutLog(log);
            var decoration = LogDecoration(new UiLayoutExtent(bounds.Width / layoutScale, bounds.Height / layoutScale));
            var pair = scheme.GetPair(decoration.Fill);
            var stroke = (float)decoration.BorderWidth * layoutScale;
            Add(path, log.Id, nameof(UiLog), bounds, clip,
                new UiCaptureNodeContent("", "Log", 0, 0, ArtFlags(false)), DecorationPaint(decoration, null, pair.Fill, stroke));
            if (stroke > 0f)
                Add(path + "/edge", null, "LogBoundary", bounds, clip, MeaningfulEdge,
                    DecorationPaint(decoration, scheme.ResolveBoundary(backdrop), scheme.GetPair(backdrop).Fill, stroke));

            var viewport = bounds.Inset(LogFrame, LogFrame, LogFrame + LogGutter, LogFrame);
            var rowClip = viewport.Intersect(clip);
            var rowWidth = LogCanScroll ? Math.Max(viewport.Width, metrics.FullLineWidth) : viewport.Width;
            var horizontalExtent = rowWidth - viewport.Width;
            var horizontal = LogCanScroll ? (float)surface.LogHorizontalPosition(log, path) * horizontalExtent : 0f;
            var edgesReachable = horizontalExtent > .001f &&
                rowClip.X <= viewport.X + .001f && rowClip.Right >= viewport.Right - .001f;
            if (LogCanScroll)
            {
                var active = horizontalExtent > .001f || log.Entries.Count > log.VisibleRows;
                var flags = ArtFlags(false) | (active ? UiCaptureNodeFlags.HitTarget : UiCaptureNodeFlags.None);
                Add(path + "/viewport", null, "LogViewport", viewport, clip,
                    new UiCaptureNodeContent("", "Scroll log", 0, 0, flags), default);
            }

            var offset = LogCanScroll ? surface.LogRowOffset(log, path) : UiLogScroll.NewestOffset(log);
            var (first, count) = UiLogScroll.Visible(log, offset, hud: !LogCanScroll);
            for (var visual = first; visual < first + count; visual++)
            {
                var index = UiLogScroll.EntryIndex(log, visual);
                var row = MeasureLogRow(log, index);
                var width = LogCanScroll ? Math.Max(viewport.Width, LogFixedWidth(row) + row.Columns(metrics.TimeWidth).Total) : viewport.Width;
                var boundsOfRow = new UiCaptureRect(viewport.X - horizontal, viewport.Y + (float)(visual - offset) * metrics.RowHeight,
                    width, metrics.RowHeight);
                PaintLogRow(log.Entries[index], row, ChildPath(path, visual),
                    boundsOfRow, rowClip, pair, decoration.Fill, metrics, edgesReachable);
            }
        }

        private void PaintLogRow(UiLogEntry entry, LogRowMetrics row, string path, UiCaptureRect bounds, UiCaptureRect clip,
            UiThemePair pair, UiPaintRole role, LogFrameMetrics metrics, bool horizontalScroll)
        {
            var fallback = entry.Speaker?.Identity != null && row.Identity == null;
            var flags = ArtFlags(false);
            if (row.Number.Length != 0) flags |= UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue;
            Add(path, entry.Id, nameof(UiLogEntry), bounds, clip,
                new UiCaptureNodeContent("", entry.Text, 0, 0, flags, identity: entry.Speaker?.Identity?.Id,
                    identityNumber: row.Identity?.Number, identityPattern: UiIdentityPresentation.PatternName(row.Identity)), default,
                usedFallback: fallback, allowHorizontalClip: horizontalScroll);

            var columns = row.Columns(metrics.TimeWidth);
            if (!LogCanScroll)
                columns = columns.Fit(bounds.Width - LogFixedWidth(row),
                    columns.Minimum(metrics.LabelCue, metrics.BodyCue, 2f * LogRowPadding));

            var x = bounds.X;
            PaintText("/time", "LogTime", row.Time, UiTextStyle.Label, row.TimeSize, columns.Time, pair.On);
            x += columns.Time + LogGap;
            if (row.Number.Length != 0)
            {
                PaintParticipantSwatch(path, Centered(bounds, x, ParticipantSwatch, ParticipantSwatch), clip, row.Identity, pair, fallback);
                x += ParticipantSwatch + LogRowPadding;
                PaintText("/number", "IdentityNumber", row.Number, UiTextStyle.Label, row.NumberSize, row.NumberSize.Width, pair.On);
                x += row.NumberSize.Width + LogRowPadding;
            }
            if (row.Name.Length != 0)
            {
                PaintText("/speaker", "LogSpeaker", row.Name, UiTextStyle.Label, row.NameSize, columns.Speaker, pair.On);
                x += columns.Speaker + LogGap;
            }
            PaintText("/text", "LogText", entry.Text, UiTextStyle.Body, row.BodySize, columns.Text,
                scheme.ResolveForeground(entry.Tone, role));
            x += columns.Text + LogGap;
            if (entry.Tags.Count > 0) PaintTag(entry.Tags[0], row.FirstTag, columns.FirstTag, "/tag-1");
            if (entry.Tags.Count > 1) PaintTag(entry.Tags[1], row.SecondTag, columns.SecondTag, "/tag-2");

            void PaintText(string suffix, string kind, string text, UiTextStyle style, Size size, float available, UiThemeColor ink)
            {
                var width = Math.Min(size.Width, available);
                var visible = width + .001f >= size.Width ? text : FitSingleLine(text, width, style);
                Add(path + suffix, null, kind, Centered(bounds, x, width, size.Height), clip,
                    TextContent(visible, style, ArtFlags(false), accessibleLabel: text, literal: true),
                    new UiCaptureNodePaint(ink, pair.Fill), allowHorizontalClip: horizontalScroll);
            }

            void PaintTag(UiLogTag tag, Size size, float width, string suffix)
            {
                var colors = scheme.GetPair(tag.Role);
                var box = Centered(bounds, x, width, size.Height);
                var label = box.Inset(LogRowPadding, LogRowPadding, LogRowPadding, LogRowPadding);
                var visible = width + .001f >= size.Width ? tag.Label : FitSingleLine(tag.Label, label.Width, UiTextStyle.Label);
                Add(path + suffix, null, "LogTag", label, clip,
                    TextContent(visible, UiTextStyle.Label, ArtFlags(false), accessibleLabel: tag.Label, literal: true),
                    new UiCaptureNodePaint(colors.On, colors.Fill), allowHorizontalClip: horizontalScroll);
                x += width + LogRowPadding;
            }
        }

        private readonly struct LogFrameMetrics
        {
            internal LogFrameMetrics(float width, float height, float rowHeight, float timeWidth, float minimumWidth,
                float fullLineWidth, float labelCue, float bodyCue)
            {
                Width = width;
                Height = height;
                RowHeight = rowHeight;
                TimeWidth = timeWidth;
                MinimumWidth = minimumWidth;
                FullLineWidth = fullLineWidth;
                LabelCue = labelCue;
                BodyCue = bodyCue;
            }

            internal float Width { get; }
            internal float Height { get; }
            internal float RowHeight { get; }
            internal float TimeWidth { get; }
            internal float MinimumWidth { get; }
            internal float FullLineWidth { get; }
            internal float LabelCue { get; }
            internal float BodyCue { get; }
        }

        private readonly struct LogRowMetrics
        {
            internal LogRowMetrics(string time, string name, UiIdentityEntry? identity, string number,
                Size timeSize, Size nameSize, Size numberSize, Size bodySize, Size firstTag, Size secondTag)
            {
                Time = time;
                Name = name;
                Identity = identity;
                Number = number;
                TimeSize = timeSize;
                NameSize = nameSize;
                NumberSize = numberSize;
                BodySize = bodySize;
                FirstTag = firstTag;
                SecondTag = secondTag;
            }

            internal string Time { get; }
            internal string Name { get; }
            internal UiIdentityEntry? Identity { get; }
            internal string Number { get; }
            internal Size TimeSize { get; }
            internal Size NameSize { get; }
            internal Size NumberSize { get; }
            internal Size BodySize { get; }
            internal Size FirstTag { get; }
            internal Size SecondTag { get; }

            internal UiLogLineWidths Columns(float time) =>
                new UiLogLineWidths(time, NameSize.Width, BodySize.Width, FirstTag.Width, SecondTag.Width);
        }
    }
}
