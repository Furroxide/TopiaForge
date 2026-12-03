using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.Samples.Ui;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        private static void LobbyNativeFixture()
        {
            var package = new AcceptanceGalleryPackage();
            using var players = new FakePlayerDirectory();
            var host = players.Local!;
            var guest = players.Add(new ParticipantId("fixture-guest"), "Guest");
            var other = players.Add(new ParticipantId("fixture-other"), "Other");
            var publisher = UiGalleryCaptureFixture.RemoteFixtureOwner;
            var receiver = UiPresentationTheme.ReceiverOwner;

            foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Overlay })
                foreach (var palette in new UiThemeDescriptor?[] { null, package.SurvivalDescriptor })
                {
                    var owner = new UiWireEnvelope(publisher, new byte[32], 9, palette?.Id,
                        palette == null ? new byte[32] : palette.Digest.Span);
                    var local = Build(kind, pairedGuest: false, ready: false, host, package.SoundDescriptor.Digest.Span);
                    var first = Build(kind, pairedGuest: true, ready: false, host, package.SoundDescriptor.Digest.Span);
                    var admitted = UiGalleryCaptureFixture.Match(receiver, true, owner, first, palette);
                    Check(UiGalleryCaptureFixture.Match(publisher, false, null, local, palette) != null && admitted != null,
                        "The native recorder admits the exact authored Lobby for both paired viewers.");
                    var next = Build(kind, pairedGuest: true, ready: true, host, package.SoundDescriptor.Digest.Span);
                    Check(UiGalleryCaptureFixture.MatchRetainedLobby(receiver, admitted!, next.Content, null, palette, palette, owner, owner) != null,
                        "An authenticated Ready revision retains the native Lobby recorder.");
                    var won = Build(kind, pairedGuest: true, ready: true, host, package.SoundDescriptor.Digest.Span, winner: 0);
                    Check(UiGalleryCaptureFixture.MatchRetainedLobby(receiver, admitted!, won.Content, null, palette, palette, owner, owner) != null,
                        "A completed map vote keeps the exact winner label in the retained native Lobby capture.");
                    var edited = Build(kind, pairedGuest: true, ready: true, other, package.SoundDescriptor.Digest.Span);
                    var changedDigest = package.SoundDescriptor.Digest.ToArray();
                    changedDigest[0] ^= 1;
                    var wrongCue = Build(kind, pairedGuest: true, ready: false, host, changedDigest);
                    var wrongOrigin = new UiWireEnvelope(publisher, new byte[32], 10, palette?.Id,
                        palette == null ? new byte[32] : palette.Digest.Span);
                    Check(UiGalleryCaptureFixture.Match(receiver, true, owner, wrongCue, palette) == null &&
                        UiGalleryCaptureFixture.Match(receiver, true, null, first, palette) == null,
                        "The Lobby recorder refuses an unbound route or another cue digest.");
                    Check(UiGalleryCaptureFixture.MatchRetainedLobby(receiver, admitted!, edited.Content, null, palette, palette, owner, owner) == null &&
                        UiGalleryCaptureFixture.MatchRetainedLobby(receiver, admitted!, next.Content, "Other text", palette, palette, owner, owner) == null &&
                        UiGalleryCaptureFixture.MatchRetainedLobby(receiver, admitted!, next.Content, null, palette, palette, owner, wrongOrigin) == null,
                        "Retained Lobby capture rejects a different roster, arbitrary text and a replacement route.");
                }

            UiSurfaceRequest Build(UiSurfaceKind kind, bool pairedGuest, bool ready, IPlayer first, ReadOnlySpan<byte> digest,
                int? winner = null)
            {
                var seats = new[]
                {
                    new ExampleLobbyLayout.SeatDisplay(
                        UiParticipants.For(first, ExampleLobbyLayout.Identities[0], UiParticipantStyle.Row,
                            showTalkState: true, id: "lobby.participant.1"), "1", ready: false),
                    new ExampleLobbyLayout.SeatDisplay(
                        UiParticipants.For(guest, ExampleLobbyLayout.Identities[1], UiParticipantStyle.Row,
                            showTalkState: true, id: "lobby.participant.2"), "2", ready),
                };
                var toggle = new UiButton(ExampleLobbyLayout.ToggleReady, ready ? "Not ready" : "Ready", Ignore);
                var leave = new UiButton(ExampleLobbyLayout.Leave, "Leave", Ignore, UiButtonStyle.Danger);
                var actions = pairedGuest ? new[] { toggle, leave } : new[] { toggle, leave,
                    new UiButton(ExampleLobbyLayout.OpenVote, "Open map vote", Ignore, UiButtonStyle.Secondary) };
                var cue = pairedGuest ? new UiSoundRef(LobbyGalleryFixture.PairedSoundPack, LobbyGalleryFixture.Feedback, digest) :
                    new UiSoundRef(LobbyGalleryFixture.PairedSoundPack, LobbyGalleryFixture.Feedback);
                var counts = new int[ExampleLobbyLayout.Maps.Length];
                var status = ExampleLobbyLayout.WaitingForVote;
                if (winner is int index)
                {
                    counts[index] = 2;
                    status = ExampleLobbyLayout.WinnerLabel(ExampleLobbyLayout.Maps[index].Label);
                }
                var authored = ExampleLobbyLayout.Request(kind, seats, counts, status, actions,
                    LobbyGalleryFixture.Talk, LobbyGalleryFixture.Chat, cue);
                if (!pairedGuest) return authored;
                var projected = UiWireCodec.ProjectInputDefaults(authored.Content, LobbyGalleryFixture.Defaults);
                return new UiSurfaceRequest("remote-17", authored.Title, authored.Body, kind, authored.Width, authored.Height, projected);
            }

            static void Ignore() { }
        }
    }
}
