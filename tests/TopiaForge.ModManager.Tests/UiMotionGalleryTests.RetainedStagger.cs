using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionGalleryTests
    {
        private static void MotionRetainedStaggerKeepsChildOnsets()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            UiStaggered BuildTree(bool reversed)
            {
                var first = new UiText("A", id: "retained-a");
                var second = new UiStaggered("retained-b", new UiColumn(
                    new UiText("First", id: "retained-first"), new UiText("Second", id: "retained-second")),
                    transition: UiTransition.Fade, intervalMs: 80);
                var items = reversed ? new UiNode[] { second, first } : new UiNode[] { first, second };
                return new UiStaggered("retained-outer", new UiColumn(items), transition: UiTransition.None, intervalMs: 120);
            }

            using var surface = Open(ui, new UiSurfaceRequest("retained", "Retained motion", "", content: BuildTree(false)));
            ui.AdvanceMotion(25);
            Ready(surface.SetContent(BuildTree(true)));
            Check(Row(surface, "retained-a").IsRendered && !Row(surface, "retained-first").IsRendered,
                "Fake retained IDs keep A visible and B waiting immediately after a reorder.");
            ui.AdvanceMotion(94);
            Check(Row(surface, "retained-a").IsRendered && !Row(surface, "retained-first").IsRendered,
                "Fake retained B still waits at 119 ms.");
            var before = GC.GetAllocatedBytesForCurrentThread();
            ui.AdvanceMotion(51);
            var crossing = GC.GetAllocatedBytesForCurrentThread() - before;
            var first = Row(surface, "retained-first");
            Check(first.IsRendered && first.TransitionProgress is float progress &&
                Math.Abs(progress - 50f / UiThemePackParser.Default.Motion.BaseMs) < .001f &&
                !Row(surface, "retained-second").IsRendered,
                "Fake reordered B starts its inner stagger at the retained 120 ms onset.");
            Check(crossing == 0, "Crossing the reordered fake ancestor onset allocates zero bytes.");
            var active = AllocationProbe.Measure("active reordered fake stagger", () => ui.AdvanceMotion(0), 4096, 64);
            ui.AdvanceMotion(501);
            var settled = AllocationProbe.Measure("settled reordered fake stagger", () => ui.AdvanceMotion(1), 4096, 64);
            Check(active == 0 && settled == 0, "The reordered fake stagger allocates zero bytes in active and settled frames.");
            Console.WriteLine("Retained fake stagger allocated " + active + " B active and " + settled + " B settled across 4,096 ticks each.");
        }

        private static void MotionRetainedStaggerKeepsActiveSample()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            var a = new UiText("A", id: "active-a");
            var b = new UiText("B", id: "active-b");
            static UiStaggered Build(params UiNode[] items) => new UiStaggered("active-seats",
                new UiColumn(items), transition: UiTransition.Fade, intervalMs: 120);
            using var surface = Open(ui, new UiSurfaceRequest("retained-active", "Retained samples", "", content: Build(a, b)));
            ui.AdvanceMotion(25);
            var prior = Row(surface, "active-a");
            Ready(surface.SetContent(Build(b, a)));
            var moved = Row(surface, "active-a");
            Check(prior.TransitionProgress is > 0f and < 1f && moved.IsRendered &&
                moved.TransitionProgress == prior.TransitionProgress && ObservedMotion(moved)?.Opacity == ObservedMotion(prior)?.Opacity &&
                !Row(surface, "active-b").IsRendered,
                "A moved active seat retains the same opacity and progress while the other seat is pending.");
        }

        private static void MotionRetainedStaggerMatchesAnonymousSeats()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            static UiStaggered Build(params UiNode[] items) =>
                new UiStaggered("retained-anonymous", new UiColumn(items), transition: UiTransition.None, intervalMs: 120);
            var original = Build(new UiText("First", id: "completed"),
                new UiColumn(new UiText("Was waiting", id: "original-anonymous")),
                new UiColumn(new UiText("Changes type", id: "original-type")),
                new UiText("Old explicit", id: "old-explicit"),
                new UiText("Old reused id", id: "reused-type"),
                new UiColumn(new[] { new UiText("Named child") }, new UiFlexLayout(), id: "named-column"));
            using var surface = Open(ui, new UiSurfaceRequest("anonymous", "Anonymous seats", "", content: original));
            ui.AdvanceMotion(25);
            var replacement = Build(new UiText("New first", id: "new-first"),
                new UiColumn(new UiText("Still waiting", id: "anonymous-retained")),
                new UiRow(new UiText("New row", id: "anonymous-type")),
                new UiText("New explicit", id: "new-explicit"),
                new UiBadge("Reused id", id: "reused-type"),
                new UiColumn(new UiText("Anonymous child", id: "new-anonymous")),
                new UiText("Added seat", id: "added-seat"));
            Ready(surface.SetContent(replacement));
            Check(Row(surface, "new-first").IsRendered && !Row(surface, "anonymous-retained").IsRendered,
                "A same-type anonymous child retains the pending seat at its original position.");
            Check(Row(surface, "anonymous-type").IsRendered && Row(surface, "reused-type").IsRendered,
                "A different type cannot inherit a pending seat even at the same position or with a reused ID.");
            Check(Row(surface, "new-anonymous").IsRendered,
                "An anonymous child cannot inherit a named seat at the same position.");
            Check(Row(surface, "new-explicit").IsRendered && Row(surface, "added-seat").IsRendered,
                "Unmatched explicit IDs and added seats are immediately visible for an equal stagger key.");
            ui.AdvanceMotion(95);
            Check(Row(surface, "anonymous-retained").IsRendered,
                "The retained anonymous seat appears at its original 120 ms onset.");
        }

        private static void MotionRetainedStaggerTransfersTailFollowers()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            static UiStaggered Build(int[] order) => new UiStaggered("retained-tail",
                new UiGrid(order.Select(index => new UiText("Seat", id: "tail-seat-" + index)), 96, maximumColumns: 4),
                transition: UiTransition.None, intervalMs: 20);
            var order = Enumerable.Range(0, 26).ToArray();
            using var surface = Open(ui, new UiSurfaceRequest("transferred-tail", "Retained tail", "", content: Build(order)));
            ui.AdvanceMotion(5);
            (order[1], order[23]) = (order[23], order[1]);
            (order[0], order[24]) = (order[24], order[0]);
            Ready(surface.SetContent(Build(order)));
            Check(Row(surface, "tail-seat-24").IsRendered && !Row(surface, "tail-seat-0").IsRendered &&
                !Row(surface, "tail-seat-1").IsRendered && !Row(surface, "tail-seat-23").IsRendered,
                "A former follower moved into an animated seat has no track, and the new tail follows the transferred 24th seat.");
            ui.AdvanceMotion(14);
            Check(!Row(surface, "tail-seat-0").IsRendered && !Row(surface, "tail-seat-25").IsRendered,
                "The transferred tail still waits immediately before the new 24th seat's onset.");
            ui.AdvanceMotion(1);
            Check(Row(surface, "tail-seat-0").IsRendered && Row(surface, "tail-seat-1").IsRendered &&
                Row(surface, "tail-seat-25").IsRendered && !Row(surface, "tail-seat-23").IsRendered,
                "Both tail followers appear with the transferred 24th seat at 20 ms.");
            ui.AdvanceMotion(440);
            Check(Row(surface, "tail-seat-23").IsRendered, "The old 24th seat retains its own 460 ms onset after moving forward.");
        }

        private static void MotionPendingStaggerUsesLatestSchedule()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            static UiStaggered Build(int interval) => new UiStaggered("pending-outer",
                new UiColumn(new UiText("Lead"), new UiStaggered("pending-inner",
                    new UiColumn(new UiText("One", id: "pending-one"), new UiText("Two", id: "pending-two")),
                    intervalMs: interval)), transition: UiTransition.None, intervalMs: 120);
            using var surface = Open(ui, new UiSurfaceRequest("pending-latest", "Pending revision", "", content: Build(80)));
            ui.AdvanceMotion(25);
            Ready(surface.SetContent(Build(20)));
            ui.AdvanceMotion(114);
            Check(Row(surface, "pending-one").IsRendered && !Row(surface, "pending-two").IsRendered,
                "An unseen retained stagger starts the latest authored schedule at its parent's onset.");
            ui.AdvanceMotion(1);
            Check(ObservedMotion(Row(surface, "pending-two")) is { Waiting: false, Progress: 0f },
                "The unseen group's new 20 ms interval applies exactly at 140 ms without a key change.");
        }
    }
}
