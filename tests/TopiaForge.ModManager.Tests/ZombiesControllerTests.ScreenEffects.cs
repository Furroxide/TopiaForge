using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class ZombiesControllerTests
    {
        private static void DamageEffectsFollowOnlyTheLocalPlayer()
        {
            using var rig = MultiplayerTestRig.CreateListenServer();
            using var players = new FakePlayerDirectory();
            var local = players.Local!;
            var guest = players.Add(new ParticipantId("zombies-spectator"), "Spectator");
            var ui = players.State(local.Id).Ui;
            var guestUi = players.State(guest.Id).Ui;
            var view = players.WorldView;
            var config = FastConfig();
            config.PlayerIntegrity = 100f;
            using var harness = new Harness(config, multiplayer: GalleryPreviewSessionProxy.Wrap(rig.Server.Session, players));
            harness.ReadyToWave();

            harness.Controller.TestingDamagePlayer(20f);
            ui.AdvanceMotion(160);
            guestUi.AdvanceMotion(160);
            Assert(view.GetEffects(local.Id) is { FlashesShown: 1, VignetteStrength: 0f } &&
                view.GetEffects(guest.Id) is { FlashesShown: 0, VignetteStrength: 0f },
                "damage uses the local player view while higher integrity keeps the edge clear");
            ui.AdvanceMotion(1000);
            guestUi.AdvanceMotion(1000);

            harness.Controller.TestingDamagePlayer(55f);
            ui.AdvanceMotion(160);
            guestUi.AdvanceMotion(160);
            var low = view.GetEffects(local.Id);
            Assert(low is { FlashesShown: 2, VignetteTone: UiTone.Danger, VignettePulse: true } &&
                low.VignetteStrength > 0f && view.GetEffects(guest.Id).VignetteStrength == 0f,
                "crossing the 25-percent Integrity threshold holds a local Danger vignette");
            ui.PlayerSettings = new FakeUiPlayerSettings(screenEffects: FakeScreenEffectsMode.Off,
                flashing: false, effectStrength: 0f, reducedMotion: true);
            Assert(view.GetEffects(local.Id).VignetteStrength == 0f && harness.Controller.TestingIntegrity == 25f,
                "the viewer can suppress the effect while the run keeps its authoritative integrity");
            ui.PlayerSettings = new FakeUiPlayerSettings(reducedMotion: true);
            Assert(view.GetEffects(local.Id) is { VignetteStrength: .45f, VignettePulse: false },
                "turning effects back on reveals the retained lease at rest");
            harness.Controller.Dispose();
            ui.AdvanceMotion(160);
            Assert(view.GetEffects(local.Id).VignetteStrength == 0f, "run teardown releases the damage vignette");
        }
    }
}
