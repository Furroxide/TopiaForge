using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.CreatorTools.Shared;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class CreatorWorkbenchLifecycleTests
    {
        private static readonly UiCaptureViewport[] EventLogViewports =
        {
            new UiCaptureViewport(1920, 1080),
            new UiCaptureViewport(2560, 1440),
        };

        private static void TestSandboxEventLogTracksExecutedGraph()
        {
            using var context = CreateGameplayContext();
            using var content = new FakeCreatorContentService(context.Lifetime);
            var robots = new FakeRobotKit(context.Lifetime);
            var project = EventLogProject(
                new[]
                {
                    EventNode("start", CreatorGraphNodeKind.ProjectStart),
                    EventNode("pulse", CreatorGraphNodeKind.ShowToast, CreatorGraphParameters.Text, "Graph pulse"),
                    EventNode("delay", CreatorGraphNodeKind.Delay, CreatorGraphParameters.Seconds, "2"),
                    EventNode("audio", CreatorGraphNodeKind.PlayAudio, CreatorGraphParameters.CueId, "test-cue"),
                },
                new[]
                {
                    EventEdge("start", "fired", "pulse"), EventEdge("pulse", "success", "delay"), EventEdge("delay", "done", "audio"),
                });
            using var registration = RegisterEventProject(context, project);
            context.Audio.PlayErrorCode = ModErrorCode.Unavailable;
            context.AdvanceFrame(TimeSpan.FromSeconds(10));
            var origin = context.Ui.ClockTime;
            var baseline = context.Lifetime.TrackedResourceCount;
            CreatorWorkbench? target = null;
            using var workbench = new CreatorWorkbench(context, SandboxOptions("sandbox-event-log"), content, robots.Agents,
                () => RequireWorkbench(target).Hide(), () => RequireWorkbench(target).EndSession());
            target = workbench;

            Assert(workbench.Open().Succeeded, "open the actual Sandbox workbench");
            var surface = Surface(context, "sandbox-event-log-window");
            LoadEventProject(context, surface, project);
            Assert(workbench.SpawnRobot().Succeeded && robots.Agents.ActiveAgents.Count == 1,
                "keep a live Sandbox target in the roster when navigating to the log");
            ClickEventControl(surface, "show-event-log");
            Assert(surface.Request.Kind == UiSurfaceKind.FullscreenTool && EventLog(surface).Entries.Count == 0 &&
                EventLog(surface).Origin == origin, "Event Projects opens an empty log in the same safe window with its session origin");
            ClickEventControl(surface, "back-to-event-projects");

            context.AdvanceFrame(TimeSpan.FromSeconds(3));
            var firstAt = context.Ui.ClockTime;
            ClickEventControl(surface, "run-project");
            Assert(context.Ui.Toasts.Any(toast => toast.Message == "Graph pulse"), "the real runner executed the first graph action");
            ClickEventControl(surface, "show-event-log");
            var first = EventLog(surface);
            Assert(first.Entries.Count == 1 && first.Entries[0].At == firstAt && first.Entries[0].Text == "Show Toast" &&
                first.Entries[0].Id == "run-1-step-1" && first.Entries[0].Tags[0].Role == UiPaintRole.Success,
                "the first actual Sandbox action appears with its execution timestamp, stable step id and successful outcome");
            var firstContent = surface.Content;
            for (var index = 0; index < 32; index++) context.AdvanceFrame(TimeSpan.Zero);
            context.AdvanceFrame(TimeSpan.FromSeconds(1));
            Assert(ReferenceEquals(firstContent, surface.Content), "settled updates reuse the admitted log page before the delayed action");

            ClickEventControl(surface, "hide-workbench");
            Assert(workbench.IsSessionActive && !surface.IsVisible && context.LocalPlayer.ActiveControlLeaseCount == 0,
                "hiding the log page keeps the creator session alive and releases controls");
            context.AdvanceFrame(TimeSpan.FromSeconds(2));
            var secondAt = context.Ui.ClockTime;
            Assert(ReferenceEquals(firstContent, surface.Content), "the hidden log avoids rebuilding its existing surface");
            Assert(workbench.Open().Succeeded && context.LocalPlayer.ActiveControlLeaseCount == 1,
                "F5 reopens the same session and restores workbench controls");
            var later = EventLog(surface);
            Assert(later.Entries.Count == 2 && ReferenceEquals(first.Entries[0], later.Entries[0]) &&
                later.Entries[1].At == secondAt && later.Entries[1].Text == "Play Audio" && later.Entries[1].Id == "run-1-step-3" &&
                later.Entries[1].Tags[0].Role == UiPaintRole.Danger, "an action executed while hidden appears once on the retained log page");
            foreach (var scale in new[] { 1f, 2f })
            {
                Assert(context.Ui.ApplyAccessibility(new UiAccessibilityPreferences(uiScale: scale, highContrast: true)).Succeeded,
                    "apply the requested accessible profile");
                foreach (var viewport in EventLogViewports)
                {
                    var capture = surface.Capture(viewport);
                    Assert(capture.Nodes.Any(node => node is { Kind: "LogTime", Text: "0:03", IsRendered: true }) &&
                        capture.Nodes.Any(node => node is { Kind: "LogTime", Text: "0:06", IsRendered: true }) &&
                        capture.Nodes.Any(node => node is { Kind: "LogTag", Text: "Failed", IsRendered: true }) &&
                        capture.CheckAccessibility().Count == 0, "the Sandbox surface captures elapsed labels and the failed outcome");
                }
            }

            ClickEventControl(surface, "back-to-event-projects");
            Assert(surface.TryFindNode("stop-project", out _) &&
                surface.TryFindNode("roster-list", out var roster) && roster is UiVirtualList { Items.Count: 1 },
                "return to Event Projects at scale 2.0 with the live roster intact. "
                + string.Join(" ", context.Ui.Toasts.Select(toast => toast.Message)));
            ClickEventControl(surface, "stop-project");
            ClickEventControl(surface, "run-project");
            ClickEventControl(surface, "show-event-log");
            Assert(EventLog(surface).Entries.Select(entry => entry.Id).SequenceEqual(new[] { "run-1-step-1", "run-1-step-3", "run-2-step-1" }),
                "stopping retains history and restarting a graph gives its executed steps distinct ids");
            ClickEventControl(surface, "end-session");
            context.Ui.Modals.Single().Confirm();
            Assert(!workbench.IsSessionActive && !surface.IsVisible && context.LocalPlayer.ActiveControlLeaseCount == 0 &&
                robots.Agents.ActiveAgents.Count == 0, "the existing confirmed end action closes the log and releases the Sandbox target");
            context.AdvanceFrame(TimeSpan.FromSeconds(5));
            Assert(workbench.Open().Succeeded, "reopen a fresh creator session after ending the old one");
            ClickEventControl(surface, "show-event-log");
            Assert(EventLog(surface).Entries.Count == 0 && EventLog(surface).Origin == context.Ui.ClockTime, "the new session starts a fresh log");
            workbench.Dispose();
            Assert(context.Lifetime.TrackedResourceCount == baseline, "the event log adds no resources after workbench teardown");
        }

        private static void TestSandboxEventLogKeepsItsBoundedHistory()
        {
            using var context = CreateGameplayContext();
            using var content = new FakeCreatorContentService(context.Lifetime);
            var robots = new FakeRobotKit(context.Lifetime);
            var nodes = new List<CreatorGraphNode>
            {
                EventNode("start", CreatorGraphNodeKind.ProjectStart),
                EventNode("pulse", CreatorGraphNodeKind.ShowToast, CreatorGraphParameters.Text, "Repeat pulse"),
            };
            var edges = new List<CreatorGraphEdge> { EventEdge("start", "fired", "repeat-0") };
            for (var index = 0; index < 6; index++)
            {
                var id = "repeat-" + index.ToString(CultureInfo.InvariantCulture);
                nodes.Add(EventNode(id, CreatorGraphNodeKind.Repeat, CreatorGraphParameters.Value, "100"));
                edges.Add(EventEdge(id, "each", "pulse"));
                if (index < 5) edges.Add(EventEdge(id, "done", "repeat-" + (index + 1).ToString(CultureInfo.InvariantCulture)));
            }
            var project = EventLogProject(nodes, edges);
            using var registration = RegisterEventProject(context, project);
            using var workbench = new CreatorWorkbench(context, SandboxOptions("sandbox-log-bound"), content, robots.Agents, () => { }, () => { });
            Assert(workbench.Open().Succeeded, "open the real Sandbox workbench for the bounded graph run");
            var surface = Surface(context, "sandbox-log-bound-window");
            LoadEventProject(context, surface, project);
            ClickEventControl(surface, "run-project");
            ClickEventControl(surface, "show-event-log");
            var first = EventLog(surface);
            Assert(first.Entries.Count == 63 && SetEventLogScroll(surface, "event-log", 12.5d),
                "the first frame records actual actions within the runner's frame budget and the fullscreen log can scroll");
            var before = CapturedEventRows(surface).First();
            context.AdvanceFrame(TimeSpan.FromSeconds(1));
            var after = CapturedEventRows(surface).First();
            Assert(before.Id == after.Id && Math.Abs(before.Y - after.Y) < .001f,
                "appending actual runner actions preserves the visible entry and fractional offset");
            for (var frame = 0; frame < 12; frame++) context.AdvanceFrame(TimeSpan.FromSeconds(1));

            var retained = EventLog(surface).Entries;
            Assert(retained.Count == 512 && retained[0].At > first.Entries[0].At && retained[^1].Id == "run-1-step-606" &&
                retained.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count() == 512,
                "the live log keeps the latest 512 unique executions across all 600 repeated actions");
        }

        private static CreatorGraphNode EventNode(string id, CreatorGraphNodeKind kind, string? key = null, string? value = null) =>
            new CreatorGraphNode(id, kind, Vec2.Zero, key == null ? null : new Dictionary<string, string> { [key] = value! });

        private static CreatorGraphEdge EventEdge(string from, string output, string to) => new CreatorGraphEdge(from, output, to, "in");

        private static CreatorEventProject EventLogProject(IEnumerable<CreatorGraphNode> nodes, IEnumerable<CreatorGraphEdge> edges) =>
            new CreatorEventProject(1, "event-log-fixture", "Event log fixture", "", CreatorProjectScope.Sandbox, "", "",
                DateTimeOffset.UnixEpoch, nodes: nodes, edges: edges);

        private static IDisposable RegisterEventProject(FakeModContext context, CreatorEventProject project)
        {
            var library = new FakeCreatorProjectLibrary();
            Assert(library.SaveAsync(project).GetAwaiter().GetResult().Succeeded, "save the real event graph in the fake library");
            return context.Extensions.Register<ICreatorProjectLibrary>(library).Value!;
        }

        private static void LoadEventProject(FakeModContext context, FakeUiSurface surface, CreatorEventProject project)
        {
            context.AdvanceFrame(TimeSpan.Zero);
            Assert(surface.SelectListItem("project-list", project.Id).Succeeded, "select the real Event Projects list entry");
            ClickEventControl(surface, "load-project");
            context.AdvanceFrame(TimeSpan.Zero);
        }

        private static void ClickEventControl(FakeUiSurface surface, string id)
        {
            var result = surface.ActivateButton(id);
            Assert(result.Succeeded && surface.CallbackErrors.Count == 0,
                "use the " + id + " control. " + result.ErrorMessage + string.Join(" ", surface.CallbackErrors));
        }

        private static UiLog EventLog(FakeUiSurface surface) =>
            surface.TryFindNode("event-log", out var node) && node is UiLog log
                ? log
                : throw new InvalidOperationException("The Sandbox Event Log page has no safe UiLog node.");

        private static IEnumerable<UiCapturedNode> CapturedEventRows(FakeUiSurface surface) =>
            surface.Capture(EventLogViewports[0]).Nodes.Where(node => node is { Kind: nameof(UiLogEntry), IsRendered: true });

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetLogRowOffset")]
        private static extern bool SetEventLogScroll(FakeUiSurface surface, string id, double rows);
    }
}
