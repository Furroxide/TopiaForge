using System;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    internal static partial class UiGalleryCaptureFixture
    {
        internal static bool MatchesCommittedIdentity(UiSurfaceRequest fixture, string? update, UiSurfaceRequest selected,
            UiThemeDescriptor? declared) => fixture.Id == IdentityGalleryPages.FallbackId
                ? MatchesIdentityFallbackStage(update ?? fixture.Body, declared)
                : MatchesCommittedBody(fixture, update, selected);

        private static bool MatchesIdentityFallbackStage(string body, UiThemeDescriptor? declared) =>
            body switch
            {
                IdentityGalleryPages.FallbackStart => declared?.Id == IdentityGalleryPages.SampleTheme.Id,
                IdentityGalleryPages.FallbackChanged => UsesKitIdentities(declared),
                _ => false,
            };

        private static bool UsesKitIdentities(UiThemeDescriptor? declared) =>
            declared == null || declared.Id == FoundationPages.SurvivalTheme.Id &&
                ReferenceEquals(declared.Identities, UiThemePackParser.Default.Identities);

        private static UiSurfaceRequest? MatchGalleryIdentity(string owner, UiWireEnvelope? envelope,
            UiSurfaceRequest request, UiThemeDescriptor? declared)
        {
            if (owner != Owner || envelope != null || request.Kind is not (UiSurfaceKind.Window or UiSurfaceKind.Hud)) return null;
            if (request.Id is not (IdentityGalleryPages.PaletteId or IdentityGalleryPages.ParticipantsId or IdentityGalleryPages.FallbackId))
                return null;
            var sample = Equals(request.Theme, IdentityGalleryPages.SampleTheme);
            if (request.Theme != null && !sample) return null;
            if (request.Id == IdentityGalleryPages.FallbackId)
            {
                if (request.Theme != null || request.Body != IdentityGalleryPages.FallbackStart ||
                    !MatchesIdentityFallbackStage(request.Body, declared) ||
                    request.Content is not UiColumn { Children.Count: 2 } fallback ||
                    fallback.Children[1] is not UiParticipant swatch) return null;
                return Match(IdentityGalleryPages.PaletteFallback(request.Kind, new ParticipantId(swatch.Participant)));
            }
            if (sample ? declared?.Id != IdentityGalleryPages.SampleTheme.Id : !UsesKitIdentities(declared)) return null;

            if (request.Id == IdentityGalleryPages.PaletteId)
            {
                if (request.Content is not UiColumn { Children.Count: 3 } palette ||
                    palette.Children[0] is not UiGrid grid || grid.Children.Count == 0 ||
                    grid.Children[0] is not UiColumn { Children.Count: 2 } tile ||
                    tile.Children[1] is not UiParticipant participant) return null;
                return Match(IdentityGalleryPages.Palette(request.Kind, sample, new ParticipantId(participant.Participant)));
            }

            if (request.Content is UiText)
                return Match(IdentityGalleryPages.Participants(request.Kind, sample, Array.Empty<ParticipantId>()));
            if (request.Content is not UiRow { Children.Count: 3 } styles ||
                styles.Children[0] is not UiExpanded { Child: UiColumn chips } ||
                chips.Children.Count < 2 || chips.Children.Count > IdentityGalleryPages.MaximumParticipants + 1) return null;
            var roster = new ParticipantId[chips.Children.Count - 1];
            for (var index = 0; index < roster.Length; index++)
            {
                if (chips.Children[index + 1] is not UiParticipant chip) return null;
                var id = new ParticipantId(chip.Participant);
                if (Array.IndexOf(roster, id, 0, index) >= 0) return null;
                roster[index] = id;
            }
            return Match(IdentityGalleryPages.Participants(request.Kind, sample, roster));

            UiSurfaceRequest? Match(UiSurfaceRequest expected) =>
                SameStatusSurface(request, expected, remote: false) && Equals(request.Theme, expected.Theme) &&
                SameNode(request.Content, expected.Content) ? expected : null;
        }

        private static UiSurfaceRequest? MatchParticipantPair(string owner, UiWireEnvelope? envelope, UiSurfaceRequest request)
        {
            var remote = envelope != null;
            if (remote)
            {
                if (request.Theme != null || !IsTransportId(request.Id, "remote-")) return null;
            }
            else if (owner != RemoteFixtureOwner || request.Id != ParticipantPairGallery.Id)
            {
                return null;
            }

            var theme = remote ? envelope!.ThemeId : request.Theme?.Id;
            if (theme != null && (theme != FoundationPages.TransportTheme.Id ||
                remote && !envelope!.DescriptorDigest.Span.SequenceEqual(Transport.Value.Digest.Span))) return null;
            if (request.Kind is not (UiSurfaceKind.Window or UiSurfaceKind.Hud) ||
                request.Content is not UiColumn { Children.Count: 2 } column ||
                column.Children[0] is not UiParticipant host || column.Children[1] is not UiParticipant guest ||
                string.Equals(host.Participant, guest.Participant, StringComparison.Ordinal)) return null;

            var variant = (request.Kind == UiSurfaceKind.Hud ? 1 : 0) + (theme != null ? 2 : 0);
            var fixture = ParticipantPairGallery.Create(new ParticipantId(host.Participant), new ParticipantId(guest.Participant), variant);
            return SameStatusSurface(request, fixture, remote) && SameNode(column, fixture.Content) ? fixture : null;
        }
    }
}
