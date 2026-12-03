using System;
using System.IO;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        private static void ParticipantVisualFixtures()
        {
            CheckLocalIdentityGalleryPolicy();
            using var rig = MultiplayerTestRig.CreateListenServer();
            using var players = new FakePlayerDirectory();
            using var author = new FakeModContext();
            var session = rig.Server.Session;
            author.Extensions.Register(GalleryPreviewSessionProxy.Wrap(session, players));
            using (var selection = new FakeModContext())
            {
                Check(selection.Files.WriteDataTextAsync(GalleryRemotePreview.ParticipantsOnlyOptInFile, string.Empty)
                    .GetAwaiter().GetResult().Succeeded, "Select the participants-only Gallery cycle.");
                using var unarmed = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(selection);
                unarmed.Load();
                Check(selection.Input.ActiveActionCount == 0, "Selecting a rotation alone does not arm F7 publication.");
                unarmed.Unload();
            }

            foreach (var marker in new[] { GalleryRemotePreview.OptInFile, GalleryRemotePreview.ParticipantsOnlyOptInFile })
                Check(author.Files.WriteDataTextAsync(marker, string.Empty).GetAwaiter().GetResult().Succeeded,
                    "Explicitly arm the Gallery publication input and select the participants cycle.");
            var package = new AcceptanceGalleryPackage();
            package.Install(author.Ui);
            using var runner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(author);
            runner.Load();
            PressGallery(author);
            Check(author.Ui.Surfaces.Count == 0, "A host alone cannot open the paired participant fixture.");

            var guest = rig.AddRemoteClient("participant-gallery-guest");
            rig.Advance(8);
            var hostId = session.Snapshot.LocalParticipantId!.Value;
            var guestId = guest.ParticipantId!.Value;
            players.Add(guestId, "Gallery guest");
            var target = players.State(guestId).Ui;
            package.Install(target);
            const string hostName = "Map host";
            const string guestName = "<b>Scout</b>";
            author.Ui.SetParticipant(hostId, hostName, isLocal: true, isHost: true);
            author.Ui.SetParticipant(guestId, guestName);
            author.Ui.SetHeard(guestId, true);
            target.SetParticipant(hostId, hostName, isHost: true);
            target.SetParticipant(guestId, guestName, isLocal: true);
            target.SetHeard(hostId, true);
            target.SetMutedByYou(hostId, true);

            for (var variant = 0; variant < ParticipantPairGallery.VariantCount; variant++)
            {
                PressGallery(author);
                var local = author.Ui.Surfaces.Single();
                var remote = target.Surfaces.Single();
                var expected = ParticipantPairGallery.Create(hostId, guestId, variant);
                Check(local.Id == expected.Id && remote.Id == expected.Id &&
                    local.Request.Kind == expected.Kind && remote.Request.Kind == expected.Kind &&
                    local.Request.Theme?.Id == expected.Theme?.Id && remote.Request.Theme?.Id == expected.Theme?.Id &&
                    ReferenceEquals(local.Content, remote.Content),
                    "Each paired rotation sends the same authored tree through local and addressed surface services.");
                CheckParticipantFixturePolicy(local.Request, package.Descriptor);
                if (local.Request.Kind != UiSurfaceKind.Window) continue;

                author.Ui.CompletePendingThemeRegistrations();
                target.CompletePendingThemeRegistrations();
                var viewport = new UiCaptureViewport(1920, 1080);
                var hostCapture = local.Capture(viewport);
                var guestCapture = remote.Capture(viewport);
                var hostObserved = hostCapture.Nodes.Single(node => node.Id == "pair-guest");
                var guestObserved = guestCapture.Nodes.Single(node => node.Id == "pair-guest");
                Check(hostObserved is { SemanticLabel: guestName, StateText: "Talking", IdentityNumber: 2, IsRendered: true } &&
                    guestObserved is { SemanticLabel: guestName + " (you)", StateText: null, IdentityNumber: 2, IsRendered: true } &&
                    guestCapture.Nodes.Single(node => node.Id == "pair-host").StateText == "Muted" &&
                    !hostCapture.Nodes.Concat(guestCapture.Nodes).Any(node =>
                        node.SemanticLabel.Contains(guestId.Value, StringComparison.Ordinal) ||
                        node.Path.Contains(guestId.Value, StringComparison.Ordinal)) &&
                    hostCapture.CheckAccessibility().Count == 0 && guestCapture.CheckAccessibility().Count == 0,
                    "The exact pair paints distinct viewer-local talk states and plain names with no participant IDs or accessibility issues.");
            }

            PressGallery(author);
            Check(author.Ui.Surfaces.Single().Request is { Theme: null, Kind: UiSurfaceKind.Window },
                "The four-step rotation wraps to kit Paper.");
            rig.StartNewSession("session:participant-gallery-replacement");
            rig.Advance(8);
            Check(author.Ui.Surfaces.Count == 0 && target.Surfaces.Count == 0,
                "A session replacement retires both participant surfaces.");
            runner.Unload();
            author.AssertNoLeaks();
            Console.WriteLine("Gallery participant fixtures passed four paired variants, viewer-local capture and exact recorder admission.");
        }

        private static void CheckLocalIdentityGalleryPolicy()
        {
            const string owner = UiGalleryCaptureFixture.Owner;
            var root = Program.FindRepoRoot();
            var sample = UiThemePackParser.Parse(File.ReadAllBytes(Path.Combine(root, "mods", "TopiaForge.UiGallery",
                "ui", "themes", "survival-identities.json"))).Value!;
            var player = new ParticipantId("fixture-private-roster");
            var kit = IdentityGalleryPages.Palette(UiSurfaceKind.Window, false, player);
            var themed = IdentityGalleryPages.Palette(UiSurfaceKind.Hud, true, player);
            var roster = IdentityGalleryPages.Participants(UiSurfaceKind.Window, false,
                new[] { player, new ParticipantId("fixture-other-private-roster") });
            var empty = IdentityGalleryPages.Participants(UiSurfaceKind.Window, false, Array.Empty<ParticipantId>());
            var fallback = IdentityGalleryPages.PaletteFallback(UiSurfaceKind.Hud, player);
            Check(UiGalleryCaptureFixture.Match(owner, false, null, kit)?.Id == IdentityGalleryPages.PaletteId &&
                UiGalleryCaptureFixture.Match(owner, false, null, themed, sample)?.Id == IdentityGalleryPages.PaletteId &&
                UiGalleryCaptureFixture.Match(owner, false, null, roster)?.Id == IdentityGalleryPages.ParticipantsId &&
                UiGalleryCaptureFixture.Match(owner, false, null, empty)?.Id == IdentityGalleryPages.ParticipantsId &&
                UiGalleryCaptureFixture.Match(owner, false, null, fallback, sample)?.Id == IdentityGalleryPages.FallbackId &&
                UiGalleryCaptureFixture.Match(owner, false, null, themed) == null &&
                UiGalleryCaptureFixture.Match(owner, false, null, fallback) == null &&
                UiGalleryCaptureFixture.Match(UiGalleryCaptureFixture.RemoteFixtureOwner, false, null, themed, sample) == null,
                "The native F8 allowlist recognizes only the canonical local identity recipes and their intended palettes.");
            var survival = UiThemePackParser.Parse(File.ReadAllBytes(Path.Combine(root, "mods", "TopiaForge.UiGallery",
                "ui", "themes", "survival.json"))).Value!;
            Check(UiGalleryCaptureFixture.MatchesCommittedIdentity(fallback, null, fallback, sample) &&
                UiGalleryCaptureFixture.MatchesCommittedIdentity(fallback, IdentityGalleryPages.FallbackChanged, fallback, survival) &&
                UiGalleryCaptureFixture.MatchesCommittedIdentity(fallback, IdentityGalleryPages.FallbackChanged, fallback, null) &&
                !UiGalleryCaptureFixture.MatchesCommittedIdentity(fallback, IdentityGalleryPages.FallbackChanged, fallback, sample) &&
                !UiGalleryCaptureFixture.MatchesCommittedIdentity(fallback, null, fallback, survival) &&
                !UiGalleryCaptureFixture.MatchesCommittedIdentity(fallback, "Edited body", fallback, null) &&
                UiGalleryCaptureFixture.MatchesCommittedIdentity(themed, null, themed, sample) &&
                !UiGalleryCaptureFixture.MatchesCommittedIdentity(themed, "Edited body", themed, sample),
                "The recorder accepts both stages on the same retained fallback fixture and rejects mismatched stages or edited identity pages.");
        }

        private static void CheckParticipantFixturePolicy(UiSurfaceRequest local, UiThemeDescriptor transport)
        {
            const string publisher = UiGalleryCaptureFixture.RemoteFixtureOwner;
            const string receiver = UiPresentationTheme.ReceiverOwner;
            var palette = local.Theme != null ? transport : null;
            var envelope = new UiWireEnvelope(publisher, new byte[32], 3, palette?.Id,
                palette == null ? new byte[32] : palette.Digest.Span);
            var altered = new byte[32];
            altered[0] = 77;
            var foreign = new UiWireEnvelope("foreign.publisher", new byte[32], 3, palette?.Id,
                palette == null ? new byte[32] : palette.Digest.Span);
            var mismatch = new UiWireEnvelope(publisher, new byte[32], 3, palette?.Id,
                palette == null ? new byte[32] : altered);
            var column = (UiColumn)local.Content!;
            var first = (UiParticipant)column.Children[0];
            var second = (UiParticipant)column.Children[1];
            var changed = new UiColumn(new UiNode[] { first,
                UiParticipants.For(new ParticipantId(second.Participant), new UiIdentityRef("green"), id: second.Id) });
            var repeated = new UiColumn(new UiNode[] { first,
                UiParticipants.For(new ParticipantId(first.Participant), second.Identity, id: second.Id) });

            Check(UiGalleryCaptureFixture.Match(publisher, false, null, local)?.Id == ParticipantPairGallery.Id &&
                UiGalleryCaptureFixture.Match(receiver, true, envelope, Received(column))?.Id == ParticipantPairGallery.Id &&
                UiGalleryCaptureFixture.Match(receiver, true, foreign, Received(column)) == null &&
                (palette == null || UiGalleryCaptureFixture.Match(receiver, true, mismatch, Received(column)) == null) &&
                UiGalleryCaptureFixture.Match(receiver, true, envelope, Received(column, "shared-5")) == null &&
                UiGalleryCaptureFixture.Match(receiver, true, envelope, Received(changed)) == null &&
                UiGalleryCaptureFixture.Match(receiver, true, envelope, Received(repeated)) == null,
                "Recorder admission requires the exact authenticated pair structure, identities and palette on the addressed route.");

            UiSurfaceRequest Received(UiNode content, string id = "remote-5") =>
                new UiSurfaceRequest(id, local.Title, local.Body, local.Kind, local.Width, local.Height, content);
        }
    }
}
