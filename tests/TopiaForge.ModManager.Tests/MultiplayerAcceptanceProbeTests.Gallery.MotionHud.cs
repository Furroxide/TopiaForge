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
        private static void MotionHudVisualFixture(bool competingMarkers = false)
        {
            using (var unarmed = new FakeModContext())
            {
                Arm(unarmed, GalleryRemotePreview.MotionOnlyOptInFile);
                using var soloRunner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(unarmed);
                soloRunner.Load();
                Check(unarmed.Input.ActiveActionCount == 0, "The motion rotation needs the primary F7 opt-in marker.");
            }

            using var rig = MultiplayerTestRig.CreateListenServer();
            using var players = new FakePlayerDirectory();
            using var author = new FakeModContext();
            author.Extensions.Register(GalleryPreviewSessionProxy.Wrap(rig.Server.Session, players));
            Arm(author, GalleryRemotePreview.OptInFile);
            Arm(author, GalleryRemotePreview.MotionOnlyOptInFile);
            if (competingMarkers)
            {
                Arm(author, GalleryRemoteSounds.OptInFile);
                Arm(author, GalleryRemoteScreenEffects.OptInFile);
                Arm(author, GalleryRemotePreview.DecorationsOnlyOptInFile);
            }
            using var runner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(author);
            runner.Load();
            PressGallery(author);
            Check(author.Ui.Surfaces.Count == 0, "A host alone cannot start the paired motion HUD.");

            var guest = rig.AddRemoteClient("motion-gallery-guest");
            rig.Advance(8);
            var id = guest.ParticipantId!.Value;
            players.Add(id, "Motion guest");
            var target = players.State(id).Ui;
            PressGallery(author);
            Check(author.Ui.Surfaces.Count == 1 && target.Surfaces.Count == 1,
                "The paired HUD publishes exactly one surface per viewer, even with the other Gallery markers.");
            var local = author.Ui.Surfaces.Single();
            var remote = target.Surfaces.Single();
            var view = new UiCaptureViewport(1920, 1080);
            Check(ReferenceEquals(local.Request, remote.Request) &&
                local.Request is
                {
                    Id: MotionGalleryPages.HudSurface, Kind: UiSurfaceKind.Hud, Theme: null,
                    Enter: UiTransition.SlideUp, Exit: UiTransition.Fade
                } &&
                local.Capture(view).Nodes[0].TransitionPhase == "entering" &&
                remote.Capture(view).Nodes[0].TransitionPhase == "entering",
                "The real F7 handler creates the same kit HUD locally and through the exact player route, even with the other markers.");

            author.Ui.AdvanceMotion(501);
            target.AdvanceMotion(501);
            PressGallery(author);
            Check(ReferenceEquals(author.Ui.Surfaces.Single(), local) && ReferenceEquals(target.Surfaces.Single(), remote) &&
                !local.IsVisible && !remote.IsVisible && local.Capture(view).Nodes[0].TransitionPhase == "exiting" &&
                remote.Capture(view).Nodes[0].TransitionPhase == "exiting",
                "The next F7 hides both retained handles and preserves their viewer-local exits.");
            author.Ui.AdvanceMotion(501);
            target.AdvanceMotion(501);
            PressGallery(author);
            Check(local.IsVisible && remote.IsVisible && local.Capture(view).Nodes[0].TransitionPhase == "entering" &&
                remote.Capture(view).Nodes[0].TransitionPhase == "entering" &&
                author.Ui.Toasts.Count == 0 && target.Toasts.Count == 0,
                "F7 reopens the same quiet HUD pair, with no toast delivered.");

            players.ReplaceGeneration();
            PressGallery(author);
            Check(author.Ui.Surfaces.Single() != local && target.Surfaces.Single() != remote &&
                !local.IsVisible && !remote.IsVisible,
                "Reusing a participant ID through a new directory incarnation publishes fresh HUD handles.");
            var stranger = rig.AddRemoteClient("motion-gallery-other");
            rig.Advance(8);
            Check(author.Ui.Surfaces.Count == 0 && target.Surfaces.Count == 0,
                "Ambiguous audiences retire the host and original guest HUD.");
            PressGallery(author);
            Check(author.Ui.Surfaces.Count == 0 && target.Surfaces.Count == 0,
                "F7 cannot recreate the HUD while two guests are connected.");
            rig.Disconnect(stranger);
            rig.Advance(8);
            PressGallery(author);
            Check(author.Ui.Surfaces.Single() != local && target.Surfaces.Single() != remote,
                "A new exact pair needs fresh surface handles.");
            rig.StartNewSession("session:motion-gallery-replacement");
            rig.Advance(8);
            Check(author.Ui.Surfaces.Count == 0 && target.Surfaces.Count == 0,
                "Even visible motion handles retire on a session replacement.");
            runner.Unload();
            author.AssertNoLeaks();
            Console.WriteLine("Paired F7 HUD motion passed opt-in, exact audience, hide, show and session retirement.");

            static void Arm(FakeModContext context, string marker) => Check(
                context.Files.WriteDataTextAsync(marker, string.Empty).GetAwaiter().GetResult().Succeeded,
                "The opt-in marker is written in the fixture's data directory.");
        }
    }
}
