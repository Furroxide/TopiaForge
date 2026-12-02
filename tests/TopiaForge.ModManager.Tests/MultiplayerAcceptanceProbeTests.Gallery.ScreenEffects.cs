using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        private static void ScreenEffectVisualFixtures()
        {
            var package = new AcceptanceGalleryPackage();
            using var rig = MultiplayerTestRig.CreateListenServer();
            using var directory = new FakePlayerDirectory();
            using var context = new FakeModContext();
            package.Install(context.Ui);
            var session = rig.Server.Session;
            var local = directory.Local!;
            var bystander = directory.Add(new ParticipantId("screen-effect-bystander"), "Bystander");
            var viewer = directory.State(local.Id).Ui;
            var world = directory.WorldView;
            Check(context.Extensions.Register(GalleryPreviewSessionProxy.Wrap(session, directory)).Succeeded &&
                context.Files.WriteDataTextAsync(GalleryRemotePreview.OptInFile, "").GetAwaiter().GetResult().Succeeded &&
                context.Files.WriteDataTextAsync(GalleryRemoteScreenEffects.OptInFile, "").GetAwaiter().GetResult().Succeeded &&
                context.Files.WriteDataTextAsync(GalleryRemotePreview.DecorationsOnlyOptInFile, "").GetAwaiter().GetResult().Succeeded,
                "The paired screen effects fixture is explicitly enabled alongside decorations.");
            using var runner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(context);
            runner.Load();
            PressGallery(context);
            Check(context.Ui.Surfaces.Count == 0, "The paired effect preview waits for the admitted guest.");
            var node = rig.AddRemoteClient("effect-target");
            rig.Advance(8);
            var guest = directory.Add(node.ParticipantId!.Value, "Guest");
            var guestUi = directory.State(guest.Id).Ui;
            package.Install(guestUi);
            Check(guestUi.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, uiScale: 2f, reducedMotion: true)).Succeeded,
                "The guest can use a separate accessibility profile.");
            guestUi.PlayerSettings = new FakeUiPlayerSettings(reducedMotion: true);

            PressGallery(context);
            var hostBoard = context.Ui.Surfaces.Single();
            var guestBoard = guestUi.Surfaces.Single();
            Check(hostBoard.Id == GalleryRemoteScreenEffects.SurfaceId && guestBoard.Id == hostBoard.Id,
                "Screen effects take precedence over decorations and open paired protected windows over the world.");
            Capture(hostBoard);
            Capture(guestBoard);

            PressGallery(context);
            Advance(160);
            Check(world.GetEffects(local.Id) is { VignetteTone: UiTone.Danger, VignettePulse: true } &&
                world.GetEffects(guest.Id).VignetteStrength == 0f, "The first effect changes only the host view.");
            PressGallery(context);
            Advance(160);
            Check(world.GetEffects(guest.Id) is { TintTone: UiTone.Accent, TintStrength: .3f, Desaturation: .4f } &&
                world.GetEffects(local.Id).TintStrength == 0f, "The tint is addressed to the guest.");
            PressGallery(context);
            guestUi.PlayerSettings = new FakeUiPlayerSettings(screenEffects: FakeScreenEffectsMode.Off, effectStrength: 0f, reducedMotion: true);
            Advance(240);
            Check(world.GetEffects(local.Id).FadeOpacity == .8f && world.GetEffects(guest.Id).FadeOpacity == .8f,
                "The state-carrying fade still darkens the guest with effects off.");
            Capture(hostBoard);
            Capture(guestBoard);
            guestUi.PlayerSettings = new FakeUiPlayerSettings(reducedMotion: true);
            PressGallery(context);
            Advance(0);
            Check(world.GetEffects(local.Id).FlashesShown == 0 &&
                world.GetEffects(guest.Id) is { FlashesShown: 3, FlashesDropped: 2 } &&
                world.GetEffects(bystander.Id) is { FlashesShown: 0, FadeOpacity: 0f },
                "Five requests stay private to the guest and share its flash limiter.");

            rig.Kick(node);
            rig.Advance(8);
            Advance(300);
            Check(context.Ui.Surfaces.Count == 0 && guestUi.Surfaces.Count == 0 &&
                world.GetEffects(guest.Id).FadeOpacity == 0f && world.GetEffects(local.Id).FadeOpacity == 0f,
                "Roster retirement closes both windows and releases each held effect.");
            Console.WriteLine("Gallery screen effect fixtures passed the five-step addressed preview and viewer retirement.");

            void Advance(int milliseconds)
            {
                viewer.AdvanceMotion(milliseconds);
                guestUi.AdvanceMotion(milliseconds);
            }

            static void Capture(FakeUiSurface surface)
            {
                var tree = surface.Capture(new UiCaptureViewport(1920, 1080));
                Check(tree.CheckAccessibility().Count == 0 &&
                    tree.Nodes.Any(row => row.Id == "screen-effect-purpose" && row.IsRendered && row.SemanticLabel.Length > 0),
                    "The paired purpose stays readable in the captured UI layer.");
            }
        }
    }
}
