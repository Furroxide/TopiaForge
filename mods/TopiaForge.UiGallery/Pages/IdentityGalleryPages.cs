using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>Identity and participant compositions shared with the headless and receiving fixtures.</summary>
    internal static class IdentityGalleryPages
    {
        internal const int MaximumParticipants = 7;
        internal const string PaletteId = "gallery-identity-palette";
        internal const string ParticipantsId = "gallery-participants";
        internal const string FallbackId = "gallery-identity-fallback";
        internal const string MaskId = "identity-mask";
        internal const string FallbackSwatchId = "identity-fallback-swatch";
        internal const string FallbackStart = "Survival palette. F8 switches to the kit palette.";
        internal const string FallbackChanged = "Kit palette. F8 returns to the Gallery.";
        internal static readonly UiThemeRef SampleTheme = new UiThemeRef("survival-identities");
        internal static readonly ParticipantId PaletteReference = new ParticipantId("gallery-palette-reference");
        private static readonly UiFlexLayout Column = new UiFlexLayout(UiSpace.Sm,
            crossAxisAlignment: UiCrossAxisAlignment.Start);
        private static readonly UiParticipantStyle[] Styles =
            { UiParticipantStyle.Chip, UiParticipantStyle.Row, UiParticipantStyle.Compact };

        internal static UiSurfaceRequest Palette(UiSurfaceKind kind, bool sample, ParticipantId participant,
            UiThemeRef? theme = null, UiImageRef? mark = null)
        {
            var facts = IdentityGalleryPalette.For(sample);
            var swatches = new UiNode[facts.Entries.Count];
            for (var index = 0; index < swatches.Length; index++)
            {
                var entry = facts.Entries[index];
                swatches[index] = new UiColumn(new UiNode[]
                {
                    new UiText(entry.Name, UiTextStyle.Label),
                    UiParticipants.For(participant, new UiIdentityRef(entry.Id), UiParticipantStyle.Compact,
                        showTalkState: false, id: "palette-" + entry.Id),
                }, Column);
            }

            var reference = new UiIdentityRef(facts.Entries[0].Id);
            var content = new UiColumn(new UiNode[]
            {
                // The player roster is optional, so each cell must fit the unknown state beside its numbered swatch.
                new UiGrid(swatches, minimumCellWidth: 224f, maximumColumns: 4,
                    runSpacing: UiSpace.Md, id: "identity-swatches"),
                new UiDivider(UiLineStyle.Solid),
                new UiRow(
                    UiImage.IdentityTinted(mark ?? FoundationArtPages.Mark, "Route marker", reference,
                        width: 64f, height: 64f, id: MaskId),
                    new UiText("Route marker", UiTextStyle.Label)),
            }, Column);
            return Surface(PaletteId, "Identity swatches", kind, content, theme ?? (sample ? SampleTheme : null));
        }

        internal static UiSurfaceRequest Participants(UiSurfaceKind kind, bool sample,
            IReadOnlyList<ParticipantId> participants, UiThemeRef? theme = null)
        {
            var count = Math.Min(participants.Count, MaximumParticipants);
            if (count == 0)
            {
                return Surface(ParticipantsId, "Participants", kind,
                    new UiText("Join a session to preview participant readouts.", UiTextStyle.Body),
                    theme ?? (sample ? SampleTheme : null));
            }

            var entries = IdentityGalleryPalette.For(sample).Entries;
            var columns = new UiNode[Styles.Length];
            for (var column = 0; column < Styles.Length; column++)
            {
                var style = Styles[column];
                var items = new UiNode[count + 1];
                items[0] = new UiText(style.ToString(), UiTextStyle.Heading);
                for (var index = 0; index < count; index++)
                {
                    var identity = new UiIdentityRef(entries[index % entries.Count].Id);
                    items[index + 1] = UiParticipants.For(participants[index], identity, style,
                        id: ParticipantIdFor(style, index));
                }
                columns[column] = new UiExpanded(new UiColumn(items, Column));
            }

            var content = new UiRow(columns, new UiFlexLayout(UiSpace.Md,
                crossAxisAlignment: UiCrossAxisAlignment.Start), id: "participant-styles");
            return Surface(ParticipantsId, "Participants", kind, content, theme ?? (sample ? SampleTheme : null), width: 900f);
        }

        internal static UiSurfaceRequest PaletteFallback(UiSurfaceKind kind, ParticipantId participant, UiThemeRef? theme = null) =>
            Surface(FallbackId, "Palette change", kind,
                new UiColumn(
                    new UiText("Mist", UiTextStyle.Label),
                    UiParticipants.For(participant, new UiIdentityRef("mist"), UiParticipantStyle.Compact,
                        showTalkState: false, id: FallbackSwatchId)),
                theme, body: FallbackStart, width: 430f, height: 240f);

        internal static string ParticipantIdFor(UiParticipantStyle style, int ordinal) =>
            "participant-" + style.ToString().ToLowerInvariant() + "-" + ordinal.ToString(CultureInfo.InvariantCulture);

        private static UiSurfaceRequest Surface(string id, string title, UiSurfaceKind kind, UiNode content, UiThemeRef? theme,
            string body = "", float width = 820f, float height = 460f)
        {
            var request = new UiSurfaceRequest(id, title, body, kind, width, height, content);
            if (kind == UiSurfaceKind.Hud)
                request = request.WithHudAnchor(UiHudAnchor.Left).WithHudVisibility(UiHudVisibility.Always);
            return theme == null ? request : request.WithTheme(theme);
        }
    }
}
