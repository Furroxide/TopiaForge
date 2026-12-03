using System;
using System.Globalization;

namespace TopiaForge.Mods
{
    internal static class UiIdentityPresentation
    {
        internal const float ParticipantPaddingX = 8f;
        internal const float ParticipantPaddingY = 4f;
        internal const float ParticipantGap = 4f;
        internal const float SwatchSize = 24f;
        internal const float StandaloneSwatchSize = 36f;
        internal const string UnknownIdentityLabel = "Unknown identity";
        internal static readonly UiLayoutLeafMeasurement StandaloneMeasurement = new UiLayoutLeafMeasurement(
            new UiLayoutExtent(StandaloneSwatchSize, StandaloneSwatchSize), UiLayoutPaintKind.Protected,
            localPaintBounds: new UiLayoutRect(0, 0, StandaloneSwatchSize, StandaloneSwatchSize));
        internal const float StateGlyphSize = 20f;
        internal const float SwatchRadius = 4f;
        internal const string UnknownNumber = "?";
        internal static readonly UiThemeColor UnknownColor = new UiThemeColor(127, 127, 127);

        internal static UiIdentityEntry? Resolve(UiIdentityRef? reference, UiThemeDescriptor descriptor) =>
            reference != null && descriptor.Identities.TryGet(reference.Id, out var identity) ? identity : (UiIdentityEntry?)null;

        internal static string? PatternName(UiIdentityEntry? identity) =>
            identity is { } entry ? UiThemePackParser.IdentityPatternName(entry.Pattern) : null;

        internal static string StandaloneNumber(UiIdentityEntry? identity) =>
            identity?.Number.ToString(CultureInfo.InvariantCulture) ?? UnknownNumber;

        internal static string StandaloneLabel(UiIdentityEntry? identity, string number) =>
            identity == null ? UnknownIdentityLabel : identity.Value.Name + ", " + number;

        internal static UiLayoutRect StandaloneNumberBadge(double readableScale)
        {
            // Reserve the outer identity edge. The badge is wide enough for two digits at the minimum UI scale.
            var width = Math.Min(29d, 26d * readableScale);
            const double height = 22d;
            return new UiLayoutRect((StandaloneSwatchSize - width) * .5d, StandaloneSwatchSize - 4d - height, width, height);
        }

        internal static float SwatchEdge(bool highContrast) => highContrast ? 3f : 2f;

        internal static UiLayoutRect ImageBadge(double width, double height, double readableScale)
        {
            var badgeWidth = 26d * readableScale;
            var badgeHeight = 24d * readableScale;
            return new UiLayoutRect(width - badgeWidth - readableScale, height - badgeHeight - readableScale, badgeWidth, badgeHeight);
        }

        internal static (UiGlyph Glyph, UiTone Tone) StateAppearance(UiParticipantTalkState state) => state switch
        {
            UiParticipantTalkState.Talking => (UiGlyph.Volume, UiTone.Success),
            UiParticipantTalkState.MutedByYou => (UiGlyph.Volume, UiTone.Warning),
            UiParticipantTalkState.MutedByHost => (UiGlyph.Lock, UiTone.Danger),
            UiParticipantTalkState.VoiceOff => (UiGlyph.MicrophoneOff, UiTone.Muted),
            UiParticipantTalkState.Left => (UiGlyph.Leave, UiTone.Muted),
            UiParticipantTalkState.Unknown => (UiGlyph.Info, UiTone.Neutral),
            _ => (UiGlyph.Player, UiTone.Muted),
        };
    }
}
