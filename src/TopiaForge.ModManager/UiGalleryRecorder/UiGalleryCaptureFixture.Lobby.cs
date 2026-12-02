using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TopiaForge.Mods;
using TopiaForge.Samples.Ui;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    internal static partial class UiGalleryCaptureFixture
    {
        private const int LobbyComparisonSeats = 8;
        private static readonly Lazy<UiThemeDescriptor> PairedLobbySound = new Lazy<UiThemeDescriptor>(LoadPairedLobbySound);

        internal static bool IsLobbyFixture(string id) => id == ExampleLobbyLayout.SurfaceId;

        private static UiSurfaceRequest? MatchLobby(string owner, UiWireEnvelope? envelope, UiSurfaceRequest request,
            UiThemeDescriptor? declared)
        {
            var remote = envelope != null;
            if (request.Title != ExampleLobbyLayout.Title || request.Body.Length != 0 ||
                request.Kind is not (UiSurfaceKind.Window or UiSurfaceKind.Overlay) ||
                request.Theme != null || request.ExplicitTransition != null ||
                request.Width != ExampleLobbyLayout.Width || request.Height != ExampleLobbyLayout.Height ||
                (remote ? !IsTransportId(request.Id, "remote-") : !IsLobbyFixture(request.Id)))
                return null;

            var themed = DeclaredThemeId(declared);
            if (themed != null && (themed != FoundationPages.SurvivalTheme.Id || !SameDescriptor(declared, UiGallerySurvivalTheme.Descriptor)) ||
                envelope != null && (envelope.ThemeId != themed ||
                    themed != null && !envelope.DescriptorDigest.Span.SequenceEqual(UiGallerySurvivalTheme.Descriptor.Digest.Span)))
                return null;

            var expected = MatchLobbyTree(request.Kind, request.Content, paired: owner != Owner, remote);
            return expected != null && expected.Dismissible == request.Dismissible ? expected : null;
        }

        internal static UiSurfaceRequest? MatchRetainedLobby(string owner, UiSurfaceRequest original, UiNode? content,
            string? body, UiThemeDescriptor? declared, UiThemeDescriptor? current, UiWireEnvelope? initial,
            UiWireEnvelope? latest)
        {
            if ((body != null && body != original.Body) || !MatchesPresentationTheme(declared, current, latest) ||
                !SameBallotEnvelope(initial, latest) ||
                !TryReadLobbySeats(original.Content, out var before) ||
                !TryReadLobbySeats(content, out var seats) || before.Length != seats.Length)
                return null;

            for (var index = 0; index < seats.Length; index++)
                if (before[index].Participant.Participant != seats[index].Participant.Participant)
                    return null;
            return MatchLobbyTree(original.Kind, content, paired: owner != Owner, remote: initial != null);
        }

        private static UiSurfaceRequest? MatchLobbyTree(UiSurfaceKind kind, UiNode? content, bool paired, bool remote)
        {
            if (!TryReadLobbySeats(content, out var seats) || paired && seats.Length != 2 ||
                LobbyNode<UiWrap>(content, "lobby.actions") is not { } actions || actions.Children.Count is < 2 or > 3 ||
                actions.Children[0] is not UiButton ready || ready.Label is not ("Ready" or "Not ready") ||
                paired && actions.Children.Count != (remote ? 2 : 3) ||
                LobbyNode<UiText>(content, "lobby.vote-status") is not { } status ||
                !TryReadLobbyCounts(content, paired ? 2 : LobbyComparisonSeats, status.Text, out var counts, out var voting))
                return null;

            var expectedActions = new List<UiButton>(3)
            {
                new UiButton(ExampleLobbyLayout.ToggleReady, ready.Label, Ignore),
                new UiButton(ExampleLobbyLayout.Leave, "Leave", Ignore, UiButtonStyle.Danger),
            };
            if (actions.Children.Count == 3)
                expectedActions.Add(new UiButton(ExampleLobbyLayout.OpenVote, "Open map vote", Ignore, UiButtonStyle.Secondary,
                    enabled: !voting));

            var pack = paired ? LobbyGalleryFixture.PairedSoundPack : LobbyGalleryFixture.LocalSoundPack;
            var cue = remote ? new UiSoundRef(pack, LobbyGalleryFixture.Feedback, PairedLobbySound.Value.Digest.Span) :
                new UiSoundRef(pack, LobbyGalleryFixture.Feedback);
            foreach (var seat in seats)
            {
                var source = LobbyNode<UiAnimatedSwitcher>(content, "lobby.ready." + seat.Suffix)?.Cue;
                if (source == null || !source.DescriptorDigest.Span.SequenceEqual(cue.DescriptorDigest.Span))
                    return null;
            }

            var expected = ExampleLobbyLayout.Request(kind, seats, counts, status.Text, expectedActions,
                LobbyGalleryFixture.Talk, LobbyGalleryFixture.Chat, cue);
            var projected = remote ? UiWireCodec.ProjectInputDefaults(expected.Content, LobbyGalleryFixture.Defaults) : expected.Content;
            return SameNode(content, projected) ? expected : null;
        }

        private static bool TryReadLobbySeats(UiNode? content, out ExampleLobbyLayout.SeatDisplay[] seats)
        {
            seats = Array.Empty<ExampleLobbyLayout.SeatDisplay>();
            if (LobbyNode<UiStaggered>(content, "lobby.players-entrance")?.Child is not UiColumn roster ||
                roster.Children.Count is < 2 or > LobbyComparisonSeats + 1)
                return false;

            var result = new ExampleLobbyLayout.SeatDisplay[roster.Children.Count - 1];
            for (var index = 0; index < result.Length; index++)
            {
                var suffix = (index + 1).ToString(CultureInfo.InvariantCulture);
                var identity = index < ExampleLobbyLayout.Identities.Length ? ExampleLobbyLayout.Identities[index] : null;
                if (roster.Children[index] is not UiCard { Child: UiRow row } || row.Children.Count != 2 ||
                    row.Children[0] is not UiExpanded { Child: UiParticipant participant } ||
                    participant.Id != "lobby.participant." + suffix || participant.Style != UiParticipantStyle.Row ||
                    !participant.ShowTalkState || !Equals(participant.Identity, identity) ||
                    row.Children[1] is not UiAnimatedSwitcher switcher || switcher.Key is not ("ready" or "waiting"))
                    return false;
                for (var prior = 0; prior < index; prior++)
                    if (participant.Participant == result[prior].Participant.Participant) return false;
                result[index] = new ExampleLobbyLayout.SeatDisplay(participant, suffix, switcher.Key == "ready");
            }

            seats = result;
            return true;
        }

        private static bool TryReadLobbyCounts(UiNode? content, int maximum, string status, out int[] counts, out bool voting)
        {
            counts = new int[ExampleLobbyLayout.Maps.Length];
            voting = false;
            var sum = 0;
            for (var index = 0; index < counts.Length; index++)
            {
                var map = ExampleLobbyLayout.Maps[index];
                var text = LobbyNode<UiText>(content, "lobby.map-count." + map.Id)?.Text;
                var count = 0;
                while (count <= maximum && text != ExampleLobbyLayout.CountLabel(count)) count++;
                if (count > maximum || (sum += count) > maximum) return false;
                counts[index] = count;
            }

            if (status == ExampleLobbyLayout.WaitingForVote) return sum == 0;
            if (status is ExampleLobbyLayout.SkippedVote or ExampleLobbyLayout.NoWinner) return true;
            foreach (var map in ExampleLobbyLayout.Maps)
                if (status == ExampleLobbyLayout.WinnerLabel(map.Label)) return true;
            for (var eligible = Math.Max(1, sum); eligible <= maximum; eligible++)
            {
                if (status != FormattableString.Invariant($"{sum} of {eligible} voted") &&
                    // Skip contributes to the recorded voter count without appearing in the map totals.
                    !IsLobbyVotedWithSkip(status, sum, eligible)) continue;
                voting = true;
                return true;
            }
            return false;
        }

        private static bool IsLobbyVotedWithSkip(string status, int mappedVotes, int eligible)
        {
            for (var votes = mappedVotes + 1; votes <= eligible; votes++)
                if (status == FormattableString.Invariant($"{votes} of {eligible} voted")) return true;
            return false;
        }

        private static T? LobbyNode<T>(UiNode? content, string id) where T : UiNode =>
            UiLayoutTree.TryFind(content, id, out var node, out _) ? node as T : null;

        private static UiThemeDescriptor LoadPairedLobbySound()
        {
            using var source = typeof(UiGalleryCaptureFixture).Assembly.GetManifestResourceStream("TopiaForge.UiGallery.LobbySound.json")
                ?? throw new InvalidOperationException("The packaged lobby cue definition is missing.");
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            var result = UiThemePackParser.Parse(bytes.ToArray(), packaged: true, expectedId: LobbyGalleryFixture.PairedSoundPack,
                fileHash: path => path switch
                {
                    "ui/audio/gallery-cues.bundle" => ReadFixtureBundleDigest("ecb4dde7a0d94373f77eb3d8bdba5c3fab49356cdb9f4c9bf979e4ee98171dc4"),
                    "ui/audio/wave-start.bundle" => ReadFixtureBundleDigest("396da3297a87db78e9983400e082a148f320839049197b17a9afc56b6801e269"),
                    _ => null,
                });
            return result.Value ?? throw new InvalidOperationException("The packaged lobby cue definition was refused.");
        }
    }
}
