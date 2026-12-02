using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.Mods.UnityUi
{
    internal sealed partial class TopiaForgeLogView
    {
        private const float RowPadding = (float)TopiaForgeGap.Xs;
        private const float Gap = (float)TopiaForgeGap.Sm;
        private const float TagPadding = (float)TopiaForgeGap.Xs;
        private const float SwatchSize = TopiaForgeParticipantView.SwatchSize;

        private Metrics GetMetrics()
        {
            var theme = ResolvedTheme;
            var scale = Host.EffectiveUiScale;
            if (measured is { } cached && ReferenceEquals(cached.Theme, theme) && cached.Scale == scale) return cached;

            var descriptor = theme.Descriptor ?? UiThemePackParser.Default;
            var scheme = descriptor.SelectScheme(Scheme == TopiaForgeScheme.Hud, theme.HighContrast);
            ApplyTypography(labelProbe, theme, TopiaForgeTextStyle.Label, scale);
            ApplyTypography(bodyProbe, theme, TopiaForgeTextStyle.Body, scale);

            // Window rows must fit even while out of view. A HUD can only reveal the current newest rows.
            var authorFirst = hud ? Math.Max(0, Content.Entries.Count - Content.VisibleRows) : 0;
            var layouts = new RowMetrics[Content.Entries.Count - authorFirst];
            var timeColumn = 0f;
            var contentWidth = layouts.Length == 0 ? Gap : 0f;
            var swatchSize = SwatchSize * (Math.Max(1f, scale) / scale);
            var labelCue = hud ? Measure(labelProbe, "…").x : 0f;
            var bodyCue = hud ? Measure(bodyProbe, "…").x : 0f;
            var minimumWidth = contentWidth;
            var rowHeight = Math.Max(swatchSize, Math.Max(Measure(labelProbe, "Mg").y, Measure(bodyProbe, "Mg").y));
            for (var index = 0; index < layouts.Length; index++)
            {
                var author = authorFirst + index;
                var entry = Content.Entries[author];
                var time = Content.ElapsedAt(author);
                var timeSize = Measure(labelProbe, time);
                var name = entry.Speaker is { } speaker ? speaker.Name + ":" : string.Empty;
                var nameSize = Measure(labelProbe, name);
                var identity = entry.Speaker?.Identity is { } reference && descriptor.Identities.TryGet(reference.Id, out var match)
                    ? match : (UiIdentityEntry?)null;
                var number = identity is { } assigned ? assigned.Number.ToString(CultureInfo.InvariantCulture)
                    : entry.Speaker?.Identity != null ? "?" : string.Empty;
                var numberSize = Measure(labelProbe, number);
                var bodySize = Measure(bodyProbe, entry.Text);
                var tag1 = entry.Tags.Count > 0 ? MeasureTag(entry.Tags[0]) : default;
                var tag2 = entry.Tags.Count > 1 ? MeasureTag(entry.Tags[1]) : default;
                var row = new RowMetrics(time, timeSize, name, nameSize, identity, number, numberSize, bodySize, tag1, tag2);
                layouts[index] = row;
                timeColumn = Math.Max(timeColumn, timeSize.x);
                var fixedWidth = row.FixedWidth(swatchSize);
                var columns = row.Columns(0f);
                contentWidth = Math.Max(contentWidth, fixedWidth + columns.Total);
                if (hud)
                    minimumWidth = Math.Max(minimumWidth, fixedWidth + columns.Minimum(labelCue, bodyCue, 2f * TagPadding).Total);
                rowHeight = Math.Max(rowHeight, Math.Max(timeSize.y, Math.Max(nameSize.y, Math.Max(numberSize.y, bodySize.y))));
                rowHeight = Math.Max(rowHeight, Math.Max(tag1.y, tag2.y));
            }

            rowHeight = MathF.Ceiling(Math.Max(hud ? 0f : MinimumHitSize, rowHeight + 2f * RowPadding));
            var fullLine = timeColumn + contentWidth;
            var frameWidth = 2f * FramePadding + (hud ? 0f : TopiaForgeTokens.ScrollGutter);
            var minimumLine = hud ? Math.Min(timeColumn, labelCue) + minimumWidth : MinimumHitSize;
            var width = frameWidth + Math.Max(minimumLine, fullLine);
            var height = 2f * FramePadding + rowHeight * Content.VisibleRows;
            measured = new Metrics(theme, scale, scheme, layouts, authorFirst, new UiLayoutExtent(width, height),
                frameWidth + minimumLine, fullLine, rowHeight, timeColumn, swatchSize, labelCue, bodyCue);
            return measured;
        }

        private Vector2 MeasureTag(UiLogTag tag)
        {
            var text = Measure(labelProbe, tag.Label);
            return new Vector2(text.x + 2f * TagPadding, text.y + 2f * RowPadding);
        }

        private static Vector2 Measure(TMP_Text label, string text)
        {
            if (text.Length == 0) return default;
            var size = label.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity);
            return new Vector2(MathF.Ceiling(size.x), MathF.Ceiling(size.y));
        }

        private static TextMeshProUGUI Label(TopiaForgeContainer parent, string name)
        {
            var label = TopiaForgeTmp.Create(parent.CreateChildGameObject(name));
            label.raycastTarget = false;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            return label;
        }

        private static void ApplyTypography(TMP_Text label, TopiaForgeResolvedTheme theme, TopiaForgeTextStyle style, float scale)
        {
            label.fontSize = TopiaForgeTokens.SizeOf(style) * (Math.Max(1f, scale) / scale);
            if (TopiaForgeFonts.For(style) is { } fallback) label.font = fallback;
            label.fontStyle = TopiaForgeFonts.UseFauxBold ? FontStyles.Bold : FontStyles.Normal;
            // Log text is literal even when the active theme requests uppercase in a type role.
            TopiaForgeTypography.Apply(label, theme, style, scale);
        }

        private static Color ColorOf(UiThemeColor color) => new Color32(color.R, color.G, color.B, 255);

        private readonly record struct RowMetrics(string Time, Vector2 TimeSize, string Name, Vector2 NameSize,
            UiIdentityEntry? Identity, string Number, Vector2 NumberSize, Vector2 BodySize, Vector2 Tag1, Vector2 Tag2)
        {
            internal UiLogLineWidths Columns(float time) => new UiLogLineWidths(time, NameSize.x, BodySize.x, Tag1.x, Tag2.x);

            internal float FixedWidth(float swatch) => Gap + (Name.Length == 0 ? 0f : Gap) +
                (Number.Length == 0 ? 0f : swatch + NumberSize.x + 2f * RowPadding) +
                (Tag1.x == 0f ? 0f : Gap) + (Tag2.x == 0f ? 0f : RowPadding);
        }

        private sealed class Metrics
        {
            private readonly RowMetrics[] rows;
            private readonly int authorFirst;

            internal Metrics(TopiaForgeResolvedTheme theme, float scale, UiThemeScheme scheme, RowMetrics[] rows,
                int authorFirst, UiLayoutExtent size, float minimumWidth, float fullLineWidth, float rowHeight,
                float timeWidth, float swatchSize, float labelCue, float bodyCue)
            {
                Theme = theme;
                Scale = scale;
                Scheme = scheme;
                this.rows = rows;
                this.authorFirst = authorFirst;
                Size = size;
                MinimumWidth = minimumWidth;
                FullLineWidth = fullLineWidth;
                RowHeight = rowHeight;
                TimeWidth = timeWidth;
                SwatchSize = swatchSize;
                LabelCue = labelCue;
                BodyCue = bodyCue;
            }

            internal TopiaForgeResolvedTheme Theme { get; }
            internal float Scale { get; }
            internal UiThemeScheme Scheme { get; }
            internal UiLayoutExtent Size { get; }
            internal float MinimumWidth { get; }
            internal float FullLineWidth { get; }
            internal float LabelCue { get; }
            internal float BodyCue { get; }
            internal float RowHeight { get; }
            internal float TimeWidth { get; }
            internal float SwatchSize { get; }
            internal RowMetrics Row(int author) => rows[author - authorFirst];
        }

        private sealed class RowView
        {
            private readonly TextMeshProUGUI time;
            private readonly TopiaForgeIdentitySwatch swatch;
            private readonly TextMeshProUGUI number;
            private readonly TextMeshProUGUI name;
            private readonly TextMeshProUGUI body;
            private readonly TagView first;
            private readonly TagView second;
            private Metrics? painted;
            private int author = -1;

            internal RowView(TopiaForgeContainer parent)
            {
                Root = parent.CreateChild("Log row");
                time = Label(Root, "Log time");
                swatch = new TopiaForgeIdentitySwatch(Root);
                number = Label(Root, "Identity number");
                name = Label(Root, "Log speaker");
                body = Label(Root, "Log text");
                first = new TagView(Root);
                second = new TagView(Root);
            }

            internal TopiaForgeContainer Root { get; }

            internal void Paint(int index, float y, float width, RowMetrics row, UiLogEntry entry, Metrics metrics, bool hud)
            {
                Root.SetShown(true);
                if (author == index && ReferenceEquals(painted, metrics) && Root.Rect.sizeDelta.x == width &&
                    Root.Rect.anchoredPosition.y == -y) return;
                author = index;
                if (!ReferenceEquals(painted, metrics)) PaintTypography(metrics);
                painted = metrics;

                var height = metrics.RowHeight;
                TopiaForgeAnchors.Place(Root.Rect, 0f, y, width, height);
                var ink = ColorOf(metrics.Scheme.GetPair(UiPaintRole.Surface).On);
                var columns = row.Columns(metrics.TimeWidth);
                if (hud)
                    columns = columns.Fit(width - row.FixedWidth(metrics.SwatchSize),
                        columns.Minimum(metrics.LabelCue, metrics.BodyCue, 2f * TagPadding));

                Place(time, row.Time, row.TimeSize, columns.Time, ink, 0f, height);
                var x = columns.Time + Gap;
                swatch.SetShown(row.Number.Length != 0);
                if (row.Number.Length != 0)
                {
                    swatch.Paint(row.Identity, ink, metrics.Theme.HighContrast);
                    Place(swatch.Rect, new Vector2(metrics.SwatchSize, metrics.SwatchSize), x, height);
                    x += metrics.SwatchSize + RowPadding;
                }

                Place(number, row.Number, row.NumberSize, row.NumberSize.x, ink, x, height);
                if (row.Number.Length != 0) x += row.NumberSize.x + RowPadding;
                Place(name, row.Name, row.NameSize, columns.Speaker, ink, x, height);
                if (row.Name.Length != 0) x += columns.Speaker + Gap;
                Place(body, entry.Text, row.BodySize, columns.Text,
                    ColorOf(metrics.Scheme.ResolveForeground(entry.Tone, UiPaintRole.Surface)), x, height);
                first.Paint(entry.Tags.Count > 0 ? entry.Tags[0] : null, row.Tag1, columns.FirstTag,
                    width - columns.FirstTag - (columns.SecondTag == 0f ? 0f : columns.SecondTag + RowPadding), metrics);
                second.Paint(entry.Tags.Count > 1 ? entry.Tags[1] : null, row.Tag2, columns.SecondTag,
                    width - columns.SecondTag, metrics);
            }

            private void PaintTypography(Metrics metrics)
            {
                ApplyTypography(time, metrics.Theme, TopiaForgeTextStyle.Label, metrics.Scale);
                ApplyTypography(number, metrics.Theme, TopiaForgeTextStyle.Label, metrics.Scale);
                ApplyTypography(name, metrics.Theme, TopiaForgeTextStyle.Label, metrics.Scale);
                ApplyTypography(body, metrics.Theme, TopiaForgeTextStyle.Body, metrics.Scale);
                first.ApplyTypography(metrics);
                second.ApplyTypography(metrics);
            }
        }

        private sealed class TagView
        {
            private readonly TopiaForgeContainer root;
            private readonly TopiaForgeRoundedImage plate;
            private readonly TextMeshProUGUI label;

            internal TagView(TopiaForgeContainer parent)
            {
                root = parent.CreateChild("Log tag");
                plate = root.CreateChildGameObject("Log tag fill").AddComponent<TopiaForgeRoundedImage>();
                plate.raycastTarget = false;
                TopiaForgeAnchors.Stretch(plate.rectTransform);
                label = Label(root, "Log tag label");
            }

            internal void ApplyTypography(Metrics metrics) =>
                TopiaForgeLogView.ApplyTypography(label, metrics.Theme, TopiaForgeTextStyle.Label, metrics.Scale);

            internal void Paint(UiLogTag? tag, Vector2 size, float width, float x, Metrics metrics)
            {
                root.SetShown(tag != null);
                if (tag == null) return;
                var pair = metrics.Scheme.GetPair(tag.Role);
                plate.color = ColorOf(pair.Fill);
                var descriptor = metrics.Theme.Descriptor ?? UiThemePackParser.Default;
                plate.SetShape(Math.Min(descriptor.Shape.Small, size.y / 2f));
                Place(root.Rect, new Vector2(width, size.y), x, metrics.RowHeight);
                Place(label, tag.Label, new Vector2(size.x - 2f * TagPadding, size.y - 2f * RowPadding),
                    width - 2f * TagPadding, ColorOf(pair.On), TagPadding, size.y);
            }
        }

        private static void Place(TMP_Text label, string text, Vector2 size, float available, Color color, float x, float height)
        {
            var shown = text.Length != 0;
            if (label.gameObject.activeSelf != shown) label.gameObject.SetActive(shown);
            if (!shown) return;
            label.text = text;
            label.color = color;
            var width = Math.Min(size.x, available);
            label.overflowMode = width < size.x - .001f ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
            Place(label.rectTransform, new Vector2(width, size.y), x, height);
        }

        private static void Place(RectTransform rect, Vector2 size, float x, float height) =>
            TopiaForgeAnchors.Place(rect, x, (height - size.y) / 2f, size.x, size.y);
    }
}
