using System;
using System.Linq;
using TopiaForge.CreatorTools.Shared;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class CreatorWorkbenchLifecycleTests
    {
        private static void TestSandboxMarkersFollowOwnedSpawns()
        {
            using var context = CreateGameplayContext();
            using var content = new FakeCreatorContentService(context.Lifetime, "test.creator");
            var robots = new FakeRobotKit(context.Lifetime);
            var avatar = new FakeEntity("sandbox-local-avatar", "Local avatar", Vec3.Zero);
            robots.Agents.PlayerEntity = avatar;
            var borrowed = new FakeEntity("borrowed-prop", "Borrowed prop", new Vec3(0f, 0f, 9f));
            content.AddSceneTarget(new FakeCreatorSceneTarget("borrowed", "Borrowed prop", "test.adapter",
                borrowed, CreatorContentKind.Prop));
            content.AddSceneTarget(new FakeCreatorSceneTarget("avatar", "Local avatar", "test.adapter",
                avatar, CreatorContentKind.Character));
            using var source = content.Register(new CreatorContentRegistrationRequest(
                "marker-crate", "Marker crate", "Marker fixture.", CreatorContentKind.Prop,
                CreatorTransformCapabilities.All, new TestContentFactory())).Value!;
            var baseline = context.Lifetime.TrackedResourceCount;
            CreatorWorkbench? target = null;
            using var workbench = new CreatorWorkbench(context, SandboxOptions("sandbox-markers"), content, robots.Agents,
                () => RequireWorkbench(target).Hide(), () => RequireWorkbench(target).EndSession());
            target = workbench;

            Assert(workbench.Open().Succeeded, "open the actual Sandbox workbench for marker verification");
            var surface = Surface(context, "sandbox-markers-window");
            Assert(surface.TryFindNode("roster-list", out var roster) && roster is UiVirtualList { Items.Count: 2 } &&
                context.Ui.Markers.Count == 0, "native scene targets and the player avatar receive no Sandbox spawn markers");

            Assert(surface.SelectListItem("catalog-list", "content:test.creator:marker-crate").Succeeded,
                "select the registered prop in the real catalog");
            ClickEventControl(surface, "spawn-selected");
            var prop = context.Ui.Markers.Single();
            var entity = prop.Request.Entity!;
            Assert(content.ActiveSpawnCount == 1 && entity.Id == "creator-workbench-1" &&
                prop.Request is { Label: "Spawned prop", ThroughWalls: false, EdgeArrow: false, DistanceShown: true },
                "the spawn owns a marker for the new provider entity");
            var camera = new UiCaptureCamera(entity.Position - new Vec3(0f, 0f, 4f), 0f, 0f);
            var viewport = new UiCaptureViewport(1920, 1080);
            Assert(context.Ui.CaptureMarkers(camera, viewport).Single() is { Visible: true, OnEdge: false, DistanceText: "4 m" },
                "the Sandbox prop marker renders at the actual owned object with the kit distance readout");
            context.Ui.SetLineOfSight((_, _) => true);
            Assert(context.Ui.CaptureMarkers(camera, viewport).Single() is { Visible: false, HiddenReason: "blocked" },
                "a solid wall hides the Sandbox prop marker");
            context.Ui.SetLineOfSight(null);

            ClickEventControl(surface, "duplicate-selected");
            Assert(context.Ui.Markers.Count == 2 && content.ActiveSpawnCount == 2,
                "duplicating from the roster marks the new owned instance");
            var duplicate = context.Ui.Markers[1];
            Assert(duplicate.Request.Entity?.Id == "creator-workbench-2", "the duplicate marker follows its own entity");
            ClickEventControl(surface, "remove-selected");
            Assert(!duplicate.IsAlive && ReferenceEquals(prop, context.Ui.Markers.Single()) && content.ActiveSpawnCount == 1,
                "remove-selected releases only the removed instance's marker");

            Assert(workbench.SpawnRobot().Succeeded, "the real Sandbox robot spawn remains available");
            var robot = context.Ui.Markers[1];
            Assert(ReferenceEquals(robot.Request.Entity, robots.Agents.ActiveAgents.Single()) &&
                robot.Request.Label == "Spawned robot", "the owned RobotKit spawn gets its own marker");
            var retained = robot.Request;
            ClickEventControl(surface, "hide-workbench");
            for (var frame = 0; frame < 8; frame++) context.AdvanceFrame(TimeSpan.FromSeconds(.01));
            Assert(workbench.IsSessionActive && !workbench.IsVisible && ReferenceEquals(robot.Request, retained) &&
                prop.IsAlive && robot.IsAlive && workbench.Open().Succeeded,
                "hiding the editor keeps the active spawn markers without reissuing them");

            context.Scenes.Load("SandboxReplacement");
            Assert(!prop.IsAlive && !robot.IsAlive && context.Ui.Markers.Count == 0,
                "the viewer retires markers when the marked world ends");
            Assert(workbench.EndSession().Succeeded && content.ActiveSpawnCount == 0 &&
                robots.Agents.ActiveAgents.Count == 0 && borrowed.IsAlive && avatar.IsAlive,
                "session cleanup releases owned targets while borrowed scene entities and the avatar remain untouched");
            workbench.Dispose();
            Assert(context.Lifetime.TrackedResourceCount == baseline, "the workbench leaves no marker leases after teardown");
        }
    }
}
