using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        private static void DecorationVisualFixtures()
        {
            var package = new AcceptanceGalleryPackage();
            using var rig = MultiplayerTestRig.CreateListenServer();
            using var players = new FakePlayerDirectory();
            using var author = new FakeModContext();
            author.Extensions.Register(GalleryPreviewSessionProxy.Wrap(rig.Server.Session, players));
            package.Install(author.Ui);
            Arm(GalleryRemotePreview.OptInFile);
            Arm(GalleryRemotePreview.DecorationsOnlyOptInFile);
            Arm(GalleryRemoteNametags.OptInFile);
            Arm(GalleryRemoteLobby.OptInFile);
            using var runner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(author);
            runner.Load();

            PressGallery(author);
            Check(author.Ui.Surfaces.Count == 0, "The decoration fixture requires the ready pair.");
            var guest = rig.AddRemoteClient("decoration-viewer");
            rig.Advance(8);
            var id = guest.ParticipantId!.Value;
            players.Add(id, "Decoration viewer");
            var target = players.State(id).Ui;
            var unrelated = players.State(players.Add(new ParticipantId("other-decoration-viewer"), "Other viewer").Id).Ui;
            package.Install(target);
            Check(target.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, uiScale: 2)).Succeeded,
                "The addressed viewer keeps its own high contrast and scale.");

            var (firstHost, firstGuest) = Open(DecorationGalleryPages.Stock);
            Check(firstGuest.ActivateButton("decoration-reject").Succeeded &&
                author.Logger.Entries.Any(entry => entry.Message == "The deliberately unreadable decorated HUD was refused.") &&
                author.Ui.Surfaces.Single() == firstHost && target.Surfaces.Single() == firstGuest,
                "The actual addressed control reaches the host contrast check and keeps the admitted boards in place.");
            var (secondHost, secondGuest) = Open(FoundationPages.SurvivalTheme);
            Check(!firstHost.IsVisible && !firstGuest.IsVisible, "The Survival preview retires both stock palette handles.");

            players.ReplaceGeneration();
            var next = Open(DecorationGalleryPages.Stock);
            Check(next.Host != secondHost && next.Guest != secondGuest && !secondHost.IsVisible && !secondGuest.IsVisible,
                "A new player incarnation gets fresh decoration handles.");
            var stranger = rig.AddRemoteClient("unexpected-decoration-viewer");
            rig.Advance(8);
            Check(author.Ui.Surfaces.Count == 0 && target.Surfaces.Count == 0,
                "An ambiguous audience retires both decoration handles.");
            PressGallery(author);
            Check(author.Ui.Surfaces.Count == 0 && target.Surfaces.Count == 0 && unrelated.Surfaces.Count == 0,
                "An ambiguous audience receives no decoration fixture.");
            rig.Disconnect(stranger);
            runner.Unload();
            author.AssertNoLeaks();
            Console.WriteLine("Paired F7 decorations passed the two palettes, exact viewer scope, contrast refusal and retirement.");

            void Arm(string marker) =>
                Check(author.Files.WriteDataTextAsync(marker, string.Empty).GetAwaiter().GetResult().Succeeded,
                    "Arm the explicit paired decoration fixture.");

            (FakeUiSurface Host, FakeUiSurface Guest) Open(UiThemeRef theme)
            {
                PressGallery(author);
                Check(author.Ui.Surfaces.Count == 1 && target.Surfaces.Count == 1 && unrelated.Surfaces.Count == 0,
                    "F7 seats one decoration surface on the admitted host and guest only.");
                var local = author.Ui.Surfaces.Single();
                var remote = target.Surfaces.Single();
                Check(ReferenceEquals(local.Request, remote.Request) &&
                    local.Request is { Id: DecorationGalleryPages.SurfaceId, Kind: UiSurfaceKind.Window } &&
                    Equals(local.Request.Theme, theme), "Decorations keep precedence over name tags and Lobby, with the exact fixture shape and palette.");
                return (local, remote);
            }
        }
    }
}
