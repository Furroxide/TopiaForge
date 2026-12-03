using System;
using System.Linq;
using System.Reflection;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using TopiaForge.Zombies;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class ZombiesControllerTests
    {
        private static void UplinkMarkerFollowsTheAcceptedEnemy()
        {
            var config = FastConfig();
            config.OverrideEnabled = true;
            config.OverrideCharges = 4;
            config.MaxConvertedAllies = 0;
            using var harness = new Harness(config);
            harness.Advance(.01f);
            harness.Controller.TestingSetWavePhase();
            Assert(harness.Controller.TestingSpawn(ZombieKind.Grunt, new Vec3(0f, 0f, 8f)) &&
                harness.Controller.TestingSpawn(ZombieKind.Grunt, new Vec3(3f, 0f, 12f)),
                "the live wave has two independently owned infected agents");
            var first = (FakeRobotAgent)harness.Controller.TestingEnemies[0].Agent;
            var second = (FakeRobotAgent)harness.Controller.TestingEnemies[1].Agent;
            var player = harness.Robots.Agents.PlayerEntity!;
            var initialCharges = harness.Controller.TestingUplinkCharges;
            harness.Context.Physics.RaycastHit = new PhysicsHit(player, player.Position, new Vec3(0f, 1f, 0f), 1f);
            PressJackIn(harness);
            Assert(harness.Context.Ui.Markers.Count == 0 && harness.Controller.TestingUplinkCharges == initialCharges,
                "aiming at the local avatar cannot acquire an uplink marker or spend a charge");

            AimAtProxy(harness, first);
            PressJackIn(harness);
            var marked = harness.Context.Ui.Markers.Single();
            Assert(harness.Controller.TestingUplinkCharges == initialCharges - 1 && ReferenceEquals(marked.Request.Entity, first) &&
                marked.Request is { Label: "Uplink target", Glyph: UiGlyph.Signal, EdgeArrow: true, DistanceShown: true } &&
                marked.Request.MaximumDistance == config.ZapperRange, "accepted JACK IN follows the real infected agent");

            harness.Context.Physics.RaycastHit = null;
            harness.Context.Ui.SetLineOfSight((_, _) => true);
            harness.Advance(.01f);
            var viewport = new UiCaptureViewport(1920, 1080);
            var front = harness.Context.Ui.CaptureMarkers(new UiCaptureCamera(Vec3.Zero, 0f, 0f), viewport).Single();
            var rear = harness.Context.Ui.CaptureMarkers(new UiCaptureCamera(Vec3.Zero, 180f, 0f), viewport).Single();
            Assert(front is { Visible: true, OnEdge: false, DistanceText: "8 m" } &&
                rear is { Visible: true, OnEdge: true, DistanceText: "8 m" },
                "the acquired object remains visible through a wall and keeps its metres on the edge");

            var maintainMarker = typeof(ZombiesController).GetMethod("PruneUplinkMarker",
                BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Action>(harness.Controller);
            var retained = marked.Request;
            var bytes = AllocationProbe.Measure("Zombies uplink marker", maintainMarker, 4096, warmups: 32);
            Assert(bytes == 0 && ReferenceEquals(marked.Request, retained) && ReferenceEquals(marked, harness.Context.Ui.Markers.Single()),
                "settled uplink marker maintenance uses zero bytes and retains the same request");
            Console.WriteLine("Settled Zombies uplink marker maintenance allocated " + bytes + " bytes over 4,096 calls.");

            AimAtProxy(harness, first);
            PressJackIn(harness);
            Assert(ReferenceEquals(marked, harness.Context.Ui.Markers.Single()),
                "another accepted link to the same live target retains its marker");
            AimAtProxy(harness, second);
            PressJackIn(harness);
            var replacement = harness.Context.Ui.Markers.Single();
            Assert(!marked.IsAlive && ReferenceEquals(replacement.Request.Entity, second),
                "an accepted link to another owned enemy replaces the marker once");

            AimAtProxy(harness, second);
            harness.Context.Input.SetValue("zapper-fire", 1f);
            harness.Advance(.01f);
            harness.Context.Input.SetValue("zapper-fire", 0f);
            Assert(!second.IsAlive && !replacement.IsAlive && harness.Context.Ui.Markers.Count == 0,
                "lethal fire releases the defeated enemy and its marker");

            AimAtProxy(harness, first);
            PressJackIn(harness);
            var finalMarker = harness.Context.Ui.Markers.Single();
            harness.Controller.TestingDamagePlayer(config.PlayerIntegrity * 2f);
            Assert(harness.Controller.TestingPhase == ZombiesPhase.GameOver && first.IsAlive &&
                !finalMarker.IsAlive && harness.Context.Ui.Markers.Count == 0,
                "game over retires the marker while its target is alive");
        }

        private static void UplinkMarkerEndsWhenTheWaveClears()
        {
            var config = FastConfig();
            config.OverrideEnabled = true;
            config.SuggestibilityMin = 1f;
            config.SuggestibilityMax = 1f;
            config.LoyaltyMin = 0f;
            config.LoyaltyMax = 0f;
            config.CorruptionBase = 0f;
            config.CorruptionPerWave = 0f;
            config.BiasAmplitude = 0f;
            config.OverrideResistGrunt = 0f;
            config.OverrideDifficulty = .25f;
            using var harness = new Harness(config);
            harness.Advance(.01f);
            harness.Controller.TestingSetWavePhase();
            Assert(harness.Controller.TestingSpawn(ZombieKind.Grunt, new Vec3(0f, 0f, 8f)) &&
                harness.Controller.TestingSpawn(ZombieKind.Grunt, new Vec3(2f, 0f, 10f)),
                "the wave has a convertible target and a separate final hostile");
            var ally = harness.Controller.TestingEnemies[0];
            var hostile = harness.Controller.TestingEnemies[1];
            AimAtProxy(harness, (FakeRobotAgent)ally.Agent);
            PressJackIn(harness);
            var marker = harness.Context.Ui.Markers.Single();
            Assert(ally.IsAlly && ReferenceEquals(marker.Request.Entity, ally.Agent),
                "the link remains on its converted agent during the wave");

            AimAtProxy(harness, (FakeRobotAgent)hostile.Agent);
            harness.Context.Input.SetValue("zapper-fire", 1f);
            harness.Advance(.01f);
            harness.Context.Input.SetValue("zapper-fire", 0f);
            Assert(harness.Controller.TestingPhase == ZombiesPhase.InterWave && ally.Agent.IsAlive &&
                !marker.IsAlive && harness.Context.Ui.Markers.Count == 0,
                "wave clear releases the uplink marker immediately while its allied target stays alive");
        }

        private static void PressJackIn(Harness harness)
        {
            harness.Context.Input.SetValue("jack-in", 1f);
            harness.Advance(.01f);
            harness.Context.Input.SetValue("jack-in", 0f);
            harness.Advance(.01f);
        }
    }
}
