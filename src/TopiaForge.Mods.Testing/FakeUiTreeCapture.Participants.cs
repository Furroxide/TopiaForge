using System;
using System.Globalization;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    internal sealed partial class FakeUiTreeCapture
    {
        private const string Ellipsis = "…";
        private float ParticipantGap => UiIdentityPresentation.ParticipantGap * readableScale;
        private float ParticipantPaddingX => UiIdentityPresentation.ParticipantPaddingX * readableScale;
        private float ParticipantSwatch => UiIdentityPresentation.SwatchSize * readableScale;
        private float ParticipantGlyph => UiIdentityPresentation.StateGlyphSize * readableScale;

        private UiLayoutLeafMeasurement MeasureParticipant(UiParticipant participant, UiLayoutConstraints limits)
        {
            var readout = service.ReadParticipant(participant);
            var identity = UiIdentityPresentation.Resolve(participant.Identity, theme.Descriptor);
            var parts = MeasureParticipantParts(participant, readout, identity);
            var minimum = parts.FixedWidth + Math.Min(parts.NameSize.Width, parts.EllipsisWidth);
            var width = Math.Max(minimum, Math.Min((float)(limits.MaxWidth * layoutScale), parts.FixedWidth + parts.NameSize.Width));
            var size = new UiLayoutExtent(ToReferenceUnits(width, limits.MaxWidth), ToReferenceUnits(parts.Height, limits.MaxHeight));
            return new UiLayoutLeafMeasurement(size, UiLayoutPaintKind.Protected, ParticipantDecoration(size).ShadowOutsets);
        }

        private UiLayoutDecoration ParticipantDecoration(UiLayoutExtent size) =>
            UiLayoutDecoration.ResolveComponent(theme.Descriptor, UiThemeTarget.Participant, size, preferences.HighContrast);

        private ParticipantParts MeasureParticipantParts(UiParticipant node, UiParticipantReadout readout, UiIdentityEntry? identity)
        {
            var number = identity?.Number.ToString(CultureInfo.InvariantCulture) ??
                (node.Identity == null ? string.Empty : UiIdentityPresentation.UnknownNumber);
            var state = readout.State == UiParticipantTalkState.Unknown ? readout.Name : readout.StateLabel ?? string.Empty;
            var name = node.Style == UiParticipantStyle.Compact || readout.State == UiParticipantTalkState.Unknown
                ? string.Empty : readout.Name;
            var self = name.Length != 0 && node.Style == UiParticipantStyle.Chip && readout.IsLocal ? "(you)" : string.Empty;
            var numberSize = ParticipantTextSize(number);
            var nameSize = ParticipantTextSize(name);
            var selfSize = ParticipantTextSize(self);
            var stateSize = ParticipantTextSize(state);
            var parts = (number.Length != 0 ? 2 : 0) + (name.Length != 0 ? 1 : 0) +
                (self.Length != 0 ? 1 : 0) + (state.Length != 0 ? 2 : 0);
            var fixedWidth = 2f * ParticipantPaddingX + Math.Max(0, parts - 1) * ParticipantGap +
                numberSize.Width + selfSize.Width + stateSize.Width +
                (number.Length != 0 ? ParticipantSwatch : 0f) + (state.Length != 0 ? ParticipantGlyph : 0f);
            var height = 2f * UiIdentityPresentation.ParticipantPaddingY * readableScale +
                Math.Max(ParticipantSwatch, Math.Max(Math.Max(numberSize.Height, nameSize.Height), Math.Max(selfSize.Height, stateSize.Height)));
            return new ParticipantParts(number, name, self, state, numberSize, nameSize, selfSize, stateSize, fixedWidth, height,
                name.Length == 0 ? 0f : ParticipantTextSize(Ellipsis).Width);
        }

        private void PaintParticipant(UiParticipant node, string path, UiCaptureRect bounds, UiCaptureRect clip)
        {
            var readout = service.ReadParticipant(node);
            var identity = UiIdentityPresentation.Resolve(node.Identity, theme.Descriptor);
            var fallback = node.Identity != null && identity == null;
            var parts = MeasureParticipantParts(node, readout, identity);
            var decoration = ParticipantDecoration(new UiLayoutExtent(bounds.Width / layoutScale, bounds.Height / layoutScale));
            var pair = scheme.GetPair(UiPaintRole.Surface);
            var stroke = (float)decoration.BorderWidth * layoutScale;
            var flags = ArtFlags(false);
            if (parts.Number.Length != 0 || parts.State.Length != 0)
                flags |= UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue;
            Add(path, node.Id, nameof(UiParticipant), bounds, clip,
                new UiCaptureNodeContent(string.Empty, readout.DisplayName, 0f, 0f, flags, state: readout.State.ToString(),
                    stateText: parts.State.Length == 0 ? null : parts.State, identity: node.Identity?.Id,
                    identityNumber: identity?.Number, identityPattern: UiIdentityPresentation.PatternName(identity)),
                DecorationPaint(decoration, null, pair.Fill, stroke), usedFallback: fallback);
            if (stroke > 0f)
            {
                Add(path + "/edge", null, "ParticipantBoundary", bounds, clip, MeaningfulEdge,
                    DecorationPaint(decoration, scheme.ResolveBoundary(backdrop), scheme.GetPair(backdrop).Fill, stroke));
            }

            var x = bounds.X + ParticipantPaddingX;
            if (parts.Number.Length != 0)
            {
                var swatch = Centered(bounds, x, ParticipantSwatch, ParticipantSwatch);
                PaintParticipantSwatch(path, swatch, clip, identity, pair, fallback);
                x += ParticipantSwatch + ParticipantGap;
                PaintLabel("IdentityNumber", "/number", parts.Number, parts.Number, parts.NumberSize, pair.On);
            }
            if (parts.Name.Length != 0)
            {
                var available = Math.Max(0, bounds.Width - parts.FixedWidth);
                var used = node.Style == UiParticipantStyle.Row ? available : Math.Min(available, parts.NameSize.Width);
                PaintLabel("ParticipantName", "/name", FitSingleLine(parts.Name, used, UiTextStyle.Label), parts.Name,
                    new Size(used, parts.NameSize.Height), pair.On);
            }
            if (parts.Self.Length != 0)
                PaintLabel("ParticipantSelf", "/self", parts.Self, parts.Self, parts.SelfSize, pair.On);
            if (parts.State.Length == 0) return;

            var (glyph, tone) = UiIdentityPresentation.StateAppearance(readout.State);
            var ink = scheme.ResolveForeground(tone, UiPaintRole.Surface);
            var glyphName = readout.State == UiParticipantTalkState.MutedByYou ? "CrossedVolume" : glyph.ToString();
            Add(path + "/state-glyph:" + glyphName, null, "ParticipantStateGlyph",
                Centered(bounds, x, ParticipantGlyph, ParticipantGlyph), clip, ReadableMark, new UiCaptureNodePaint(ink, pair.Fill));
            x += ParticipantGlyph + ParticipantGap;
            PaintLabel("ParticipantState", "/state", parts.State, parts.State, parts.StateSize, ink);

            void PaintLabel(string kind, string suffix, string value, string semantic, Size size, UiThemeColor inkColor)
            {
                var rect = Centered(bounds, x, size.Width, size.Height);
                Add(path + suffix, null, kind, rect, clip,
                    TextContent(value, UiTextStyle.Label, ArtFlags(false), semantic, literal: true),
                    new UiCaptureNodePaint(inkColor, pair.Fill), usedFallback: fallback);
                x += size.Width + ParticipantGap;
            }
        }

        private void PaintParticipantSwatch(string path, UiCaptureRect bounds, UiCaptureRect clip, UiIdentityEntry? identity,
            UiThemePair backdropPair, bool fallback)
        {
            var fill = identity?.Color ?? UiIdentityPresentation.UnknownColor;
            var stroke = UiIdentityPresentation.SwatchEdge(preferences.HighContrast) * layoutScale;
            var radius = UiIdentityPresentation.SwatchRadius * layoutScale;
            var pathOfSwatch = path + "/swatch";
            Add(pathOfSwatch, null, "IdentitySwatch", bounds, clip, DecorativeArt,
                new UiCaptureNodePaint(null, fill, radius), usedFallback: fallback);
            if (identity is { Pattern: not UiIdentityPattern.Solid } marked)
            {
                var gutter = stroke + layoutScale;
                Add(pathOfSwatch + "/pattern", null, "IdentityPattern", bounds.Inset(gutter, gutter, gutter, gutter), clip,
                    ReadableMark, new UiCaptureNodePaint(marked.PatternInk, fill), usedFallback: fallback);
            }
            Add(pathOfSwatch + "/edge", null, "IdentityBoundary", bounds, clip, MeaningfulEdge,
                new UiCaptureNodePaint(backdropPair.On, backdropPair.Fill, radius, stroke), usedFallback: fallback);
        }

        private void PaintIdentityImageBadge(string path, UiCaptureRect bounds, UiCaptureRect clip, UiIdentityEntry? identity, bool fallback)
        {
            var badgeBounds = UiIdentityPresentation.ImageBadge(bounds.Width, bounds.Height, readableScale);
            var badge = new UiCaptureRect(bounds.X + (float)badgeBounds.X, bounds.Y + (float)badgeBounds.Y,
                (float)badgeBounds.Width, (float)badgeBounds.Height);
            var pair = scheme.GetPair(UiPaintRole.Surface);
            var label = identity?.Number.ToString(CultureInfo.InvariantCulture) ?? UiIdentityPresentation.UnknownNumber;
            var badgePath = path + "/badge";
            Add(badgePath, null, "IdentityImageBadge", badge, clip, DecorativeArt,
                new UiCaptureNodePaint(null, pair.Fill, 4f * readableScale), usedFallback: fallback);
            var size = UiThemePackParser.Default.GetText(UiTextStyle.Label).ReferenceSize * readableScale;
            Add(badgePath + "/number", null, "IdentityNumber", badge, clip,
                new UiCaptureNodeContent(label, label, size, size, ArtFlags(false)),
                new UiCaptureNodePaint(pair.On, pair.Fill), usedFallback: fallback);
        }

        private Size ParticipantTextSize(string value) => MeasureText(value, UiTextStyle.Label, float.PositiveInfinity,
            wrap: false, literal: true);

        private string FitSingleLine(string value, float width, UiTextStyle style)
        {
            if (Width(value) <= width + 0.001f) return value;
            var clusters = StringInfo.ParseCombiningCharacters(value);
            var low = 0;
            var high = clusters.Length - 1;
            var fit = Ellipsis;
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                var candidate = value.Substring(0, clusters[middle]) + Ellipsis;
                if (Width(candidate) <= width + 0.001f)
                {
                    low = middle;
                    fit = candidate;
                }
                else high = middle - 1;
            }
            return fit;

            float Width(string text) => MeasureText(text, style, float.PositiveInfinity, wrap: false, literal: true).Width;
        }

        private static UiCaptureRect Centered(UiCaptureRect bounds, float left, float width, float height) =>
            new UiCaptureRect(left, bounds.Y + (bounds.Height - height) / 2f, width, height);

        private readonly struct ParticipantParts
        {
            internal ParticipantParts(string number, string name, string self, string state, Size numberSize, Size nameSize,
                Size selfSize, Size stateSize, float fixedWidth, float height, float ellipsisWidth)
            {
                Number = number;
                Name = name;
                Self = self;
                State = state;
                NumberSize = numberSize;
                NameSize = nameSize;
                SelfSize = selfSize;
                StateSize = stateSize;
                FixedWidth = fixedWidth;
                Height = height;
                EllipsisWidth = ellipsisWidth;
            }

            internal string Number { get; }
            internal string Name { get; }
            internal string Self { get; }
            internal string State { get; }
            internal Size NumberSize { get; }
            internal Size NameSize { get; }
            internal Size SelfSize { get; }
            internal Size StateSize { get; }
            internal float FixedWidth { get; }
            internal float Height { get; }
            internal float EllipsisWidth { get; }
        }
    }
}
