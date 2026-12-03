using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;
using TopiaForge.Samples.Ui;
using TopiaForge.Ui.Ballot;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    internal static partial class UiGalleryCaptureFixture
    {
        private const string GalleryBallotId = "gallery-ballot";
        private const string GalleryBallotTitle = "Choose a route";
        private static readonly string[] RouteLabels = { "North gate", "Service road", "Loading dock" };
        private static readonly UiIdentityRef[] RouteIdentities = { new UiIdentityRef("sky"), new UiIdentityRef("blue") };

        internal static bool IsBallotFixture(string id) => id == GalleryBallotId || id == ExampleLobbyLayout.VoteId;

        private static UiSurfaceRequest? MatchBallot(string owner, UiWireEnvelope? envelope, UiSurfaceRequest request,
            UiThemeDescriptor? declared)
        {
            var maps = request.Title == ExampleLobbyLayout.VoteTitle;
            var id = maps ? ExampleLobbyLayout.VoteId : GalleryBallotId;
            var kind = request.Kind;
            var themed = DeclaredThemeId(declared);
            if (!maps && request.Title != GalleryBallotTitle || request.Theme != null ||
                request.Body.Length != 0 || request.ExplicitTransition != null ||
                kind is not (UiSurfaceKind.Window or UiSurfaceKind.Overlay or UiSurfaceKind.Hud) ||
                kind == UiSurfaceKind.Hud && (maps || owner == Owner) ||
                (envelope == null ? request.Id != id : !IsTransportId(request.Id, "remote-")) ||
                envelope != null && (envelope.ThemeId != themed ||
                    themed != null && !envelope.DescriptorDigest.Span.SequenceEqual(declared!.Digest.Span)))
                return null;

            if (themed != null)
            {
                var descriptor = owner == Owner || maps ? UiGallerySurvivalTheme.Descriptor : Transport.Value;
                if (!SameDescriptor(declared, descriptor)) return null;
            }

            var expected = MatchBallotTree(id, kind, owner != Owner, request.Content);
            return expected != null && request.Title == expected.Title && request.Width == expected.Width &&
                request.Height == expected.Height && request.HudVisibility == expected.HudVisibility &&
                request.HudAnchor == expected.HudAnchor && request.Dismissible == expected.Dismissible ? expected : null;
        }

        internal static UiSurfaceRequest? MatchRetainedBallot(string owner, UiSurfaceRequest original, UiNode? content,
            string? body, UiThemeDescriptor? declared, UiThemeDescriptor? current, UiWireEnvelope? initial, UiWireEnvelope? latest)
        {
            if ((body != null && body != original.Body) || !MatchesPresentationTheme(declared, current, latest) ||
                !SameBallotEnvelope(initial, latest) ||
                LobbyNode<UiCountdown>(original.Content, "ballot.countdown")?.EndsAt !=
                    LobbyNode<UiCountdown>(content, "ballot.countdown")?.EndsAt)
                return null;
            return MatchBallotTree(original.Id, original.Kind, owner != Owner, content);
        }

        private static bool SameBallotEnvelope(UiWireEnvelope? first, UiWireEnvelope? second) =>
            first == null ? second == null : second != null && first.OwnerPackageId == second.OwnerPackageId &&
                first.Generation == second.Generation && first.ThemeId == second.ThemeId &&
                first.PackageDigest.Span.SequenceEqual(second.PackageDigest.Span) &&
                first.DescriptorDigest.Span.SequenceEqual(second.DescriptorDigest.Span);

        private static UiSurfaceRequest? MatchBallotTree(string id, UiSurfaceKind kind, bool paired, UiNode? tree)
        {
            var maps = id == ExampleLobbyLayout.VoteId;
            var hud = kind == UiSurfaceKind.Hud;
            var maximumPlayers = paired ? 2 : 1;
            var skipLabel = maps ? ExampleLobbyLayout.VoteSkipLabel : "Skip";
            if (LobbyNode<UiGrid>(tree, "ballot.options") is not { Children.Count: 3 } grid ||
                LobbyNode<UiCountdown>(tree, "ballot.countdown") is not { } timer ||
                LobbyNode<UiText>(tree, "ballot.participation") is not { } participation ||
                !TryBallotParticipation(participation.Text, maximumPlayers, out var voted, out var eligible))
                return null;

            var submitted = LobbyNode<UiText>(tree, "ballot.count.0") != null;
            if (hud && !submitted || paired && !maps && submitted != hud) return null;
            var cards = new UiNode[grid.Children.Count];
            var selected = 0;
            var total = 0;
            for (var index = 0; index < cards.Length; index++)
            {
                var ordinal = index.ToString(CultureInfo.InvariantCulture);
                if (grid.Children[index] is not UiCard actual ||
                    !ReadBallotCount(tree, "ballot.count." + ordinal, submitted, voted, out var count))
                    return null;
                var image = !paired && !maps && index == 1 ? new UiImageRef("preview-art", "card") : null;
                var identity = !maps && index < RouteIdentities.Length ? RouteIdentities[index] : null;
                cards[index] = BallotViewLayout.Card(maps ? ExampleLobbyLayout.Maps[index].Label : RouteLabels[index],
                    null, image, identity, index, hud, actual.Selected, submitted ? count : (int?)null, Ignore);
                if (actual.Selected) selected++;
                total += count;
            }

            if (!ReadBallotCount(tree, "ballot.skip.count", submitted, voted, out var skipped) ||
                submitted && total + skipped != voted)
                return null;
            var actions = new List<UiNode>(3);
            UiRow? lockedSkip = null;
            if (hud)
                lockedSkip = new UiRow(new UiText(skipLabel, UiTextStyle.Label), BallotViewLayout.CountLabel(skipped, "ballot.skip.count"));
            else
            {
                var skipSelected = LobbyNode<UiButton>(tree, "ballot.skip")?.Style == UiButtonStyle.Primary;
                if (skipSelected) selected++;
                actions.Add(new UiButton("ballot.skip", skipLabel, Ignore, skipSelected ? UiButtonStyle.Primary : UiButtonStyle.Secondary));
                if (submitted) actions.Add(BallotViewLayout.CountLabel(skipped, "ballot.skip.count"));
                if (!maps)
                {
                    var confirm = LobbyNode<UiButton>(tree, "ballot.confirm");
                    if (confirm == null || !submitted && confirm.Enabled != (selected == 1)) return null;
                    actions.Add(new UiButton("ballot.confirm", "Confirm vote", Ignore, enabled: confirm.Enabled));
                }
            }
            if (selected > 1) return null;

            var countdown = UiCountdown.WithFormat(timer.EndsAt, "closes in", UiCountdownFormat.MinutesSeconds, id: "ballot.countdown");
            var content = BallotViewLayout.Content(countdown, voted, eligible, cards, !maps, hud, null, actions, lockedSkip);
            return SameNode(tree, content)
                ? BallotViewLayout.Request(id, maps ? ExampleLobbyLayout.VoteTitle : GalleryBallotTitle, kind, content)
                : null;
        }

        private static bool TryBallotParticipation(string label, int maximum, out int voted, out int eligible)
        {
            for (eligible = 1; eligible <= maximum; eligible++)
                for (voted = 0; voted <= eligible; voted++)
                    if (label == FormattableString.Invariant($"{voted} of {eligible} voted ·")) return true;
            voted = eligible = 0;
            return false;
        }

        private static bool ReadBallotCount(UiNode? tree, string id, bool expected, int maximum, out int count)
        {
            var text = LobbyNode<UiText>(tree, id);
            count = 0;
            if (!expected) return text == null;
            if (text == null) return false;
            for (; count <= maximum; count++)
                if (text.Text == BallotViewLayout.CountLabel(count, id).Text) return true;
            return false;
        }
    }
}
