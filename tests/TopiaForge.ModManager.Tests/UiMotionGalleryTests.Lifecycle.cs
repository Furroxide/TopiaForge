using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionGalleryTests
    {
        private static readonly UiCaptureViewport View = new UiCaptureViewport(1920, 1080);

        private static void MotionLifecycleAndCapacity()
        {
            MotionClockAndCommittedInput();
            EmptySwitcherClipsToItsCurrentLayout();
            AuthoredSurfaceMotionUsesItsViewerClock();
            MotionVisibility();
            MotionCapacityAndAllocations();
            MotionStaggerCap();
            MotionStaggerInputWaitsForOnset();
            MotionNestedStaggerOnset();
            MotionRetainedStaggerKeepsChildOnsets();
            MotionRetainedStaggerKeepsActiveSample();
            MotionRetainedStaggerMatchesAnonymousSeats();
            MotionRetainedStaggerTransfersTailFollowers();
            MotionPendingStaggerUsesLatestSchedule();
            MotionNestedStaggerTail();
            MotionNestedStaggerRetirement();
            MotionNestedStaggerReduction();
        }

        private static void MotionClockAndCommittedInput()
        {
            using var context = new FakeModContext();
            var ui = context.Ui;
            var oldCalls = 0;
            var newCalls = 0;
            var initial = new UiAnimatedSwitcher("current", new UiButton("old", "Previous panel action", () => oldCalls++), "A");
            using var surface = Open(ui, new UiSurfaceRequest("clock", "Switcher", "", content: initial));
            Check(Row(surface, "old").TransitionPhase == null, "The initial child has no playback or outgoing copy.");

            var next = new UiAnimatedSwitcher("current", new UiButton("new", "Open", () => newCalls++), "B");
            // A rejected revision must leave the settled tree and its motion unchanged.
            ui.FailNextContentUpdate(surface.Id);
            Check(!surface.SetContent(next).Succeeded && Row(surface, "old").TransitionPhase == null,
                "Rejected revisions never start a switch.");
            Ready(surface.SetContent(next));
            var initialMotion = surface.Capture(View);
            var inert = initialMotion.Nodes.Where(row => row.IsInert == true).ToArray();
            Check(inert.Length > 0 && inert.All(row => row.IsRendered && row.Id == null && row.SemanticLabel == "") &&
                initialMotion.CheckAccessibility().Count == 0,
                "Outgoing controls are clipped, inert and missing from the accessibility tree.");
            Check(!surface.ActivateButton("old").Succeeded && oldCalls == 0, "An exiting button cannot receive input.");
            Ready(surface.ActivateButton("new"));
            Check(newCalls == 1, "Only the current button can receive input.");

            context.AdvanceFrame(TimeSpan.FromSeconds(2));
            Check(Row(surface, "new").TransitionProgress == 0f && ui.ClockTime == 2d,
                "Gameplay time leaves an active motion revision unchanged.");
            ui.AdvanceMotion(40);
            Check(Row(surface, "new").TransitionProgress > 0f && ui.ClockTime == 2d,
                "The fake motion clock advances only the animation.");
            Ready(ui.ApplyAccessibility(new UiAccessibilityPreferences(reducedMotion: true)));
            Check(surface.Capture(View).Nodes.All(row => row.TransitionPhase == null),
                "Turning on reduced motion retires active enter and exit paint.");
            Ready(ui.ApplyAccessibility(UiAccessibilityPreferences.Default));
            Check(Row(surface, "new").TransitionPhase == null, "Re-enabling motion does not replay a retired change.");
            Ready(ui.ApplyAccessibility(new UiAccessibilityPreferences(motionIntensity: 0f)));
            Ready(surface.SetContent(initial));
            Check(Row(surface, "old").TransitionPhase == null, "Zero intensity settles new changes immediately.");

            try { ui.AdvanceMotion(-1); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new InvalidOperationException("The fake motion clock refuses a negative advance.");
        }

        private static void EmptySwitcherClipsToItsCurrentLayout()
        {
            foreach (var reserved in new[] { false, true })
            {
                using var life = new FakeModLifetime();
                var ui = new FakeUiService(life);
                var oldCalls = 0;
                var siblingCalls = 0;
                UiNode Tree(UiNode? child) => new UiColumn(reserved
                    ? new UiSizedBox(new UiAnimatedSwitcher("empty-region", child), 170, 60)
                    : new UiAnimatedSwitcher("empty-region", child),
                    new UiButton("sibling", "Keep working", () => siblingCalls++));
                using var surface = Open(ui, new UiSurfaceRequest("empty-aperture", "Empty aperture", "",
                    content: Tree(new UiButton("retiring", "Old action", () => oldCalls++))));
                var originalSibling = Row(surface, "sibling");
                Ready(surface.SetContent(Tree(null)));
                var captured = surface.Capture(View);
                var sibling = Row(surface, "sibling");
                var outgoing = captured.Nodes.Where(row => row.IsInert == true).ToArray();
                Check((reserved ? outgoing.Length > 0 : outgoing.Length == 0) &&
                    outgoing.All(row => row.IsRendered && row.SemanticLabel == "" && row.Id == null) &&
                    (reserved ? originalSibling.Y == sibling.Y : sibling.Y < originalSibling.Y) &&
                    captured.CheckAccessibility().Count == 0,
                    "The current measured aperture alone bounds the exit, while the sibling follows committed layout.");
                Check(!surface.ActivateButton("retiring").Succeeded && oldCalls == 0, "The outgoing button loses input on commit.");
                Ready(surface.ActivateButton("sibling"));
                Check(siblingCalls == 1, "The independently arranged sibling still accepts input.");
                ui.AdvanceMotion(500);
                Check(surface.Capture(View).Nodes.All(row => row.IsInert != true), "Settling retires the outgoing capture.");
            }

            using var capacityLife = new FakeModLifetime();
            var capacity = new FakeUiService(capacityLife);
            UiNode Many(bool removing) => new UiColumn(Enumerable.Range(0, 32)
                .Select(index => (UiNode)new UiAnimatedSwitcher("leaving-" + index, removing ? null : new UiText("Previous")))
                .Append(new UiAnimatedSwitcher("arriving", removing ? new UiText("Current", id: "anchored") : null)));
            using var bounded = Open(capacity, new UiSurfaceRequest("exit-budget", "Motion budget", "", content: Many(false)));
            Ready(bounded.SetContent(Many(true)));
            Check(Row(bounded, "anchored").TransitionPhase == "entering",
                "Zero-area exits settle without consuming the new revision's animation slots.");
        }

        private static void AuthoredSurfaceMotionUsesItsViewerClock()
        {
            using var context = new FakeModContext();
            var ui = context.Ui;
            var implicitRequest = new UiSurfaceRequest("legacy", "Legacy", "", UiSurfaceKind.Overlay, 400, 250,
                new UiText("Status"));
            using var stock = Open(ui, implicitRequest);
            using var authored = Open(ui, new UiSurfaceRequest("authored", "Authored", "", UiSurfaceKind.Overlay, 400, 250,
                new UiButton("action", "Action", () => { })).WithTransition(UiTransition.SlideUp, UiTransition.Fade));
            var initial = authored.Capture(View).Nodes.Single(row => row.Path == "/");
            var legacy = stock.Capture(View).Nodes.Single(row => row.Path == "/");
            Check(initial.TransitionPhase == "entering" && initial.TransitionProgress == 0f &&
                Math.Abs(legacy.Y - initial.Y - 8f) < .001f,
                "Implicit K2 keeps a 24-unit start while explicit SlideUp moves the shell 16.");
            context.AdvanceFrame(TimeSpan.FromSeconds(1));
            Check(authored.Capture(View).Nodes.Single(row => row.Path == "/").TransitionProgress == 0f &&
                stock.Capture(View).Nodes.Single(row => row.Path == "/").Y < legacy.Y,
                "The authored shell uses viewer-local motion time, while K2 keeps its established clock.");
            ui.AdvanceMotion(501);
            var settled = authored.Capture(View).Nodes.Single(row => row.Path == "/");
            Check(settled.IsRendered && settled.TransitionPhase == null && Math.Abs(initial.Y - settled.Y - 16f) < .001f,
                "An explicit overlay ends at its settled aperture.");
            authored.DismissFromPlayer();
            Check(!authored.IsVisible && !authored.ActivateButton("action").Succeeded &&
                authored.Capture(View).Nodes.All(row => row.IsInert == true && row.SemanticLabel == ""),
                "Back retires input before the addressed overlay finishes exiting.");
            ui.AdvanceMotion(20);
            authored.Show();
            Check(authored.IsVisible && authored.Capture(View).Nodes.Single(row => row.Path == "/").TransitionPhase == "entering",
                "Reopening an exiting shell replaces its exit without later hiding the new entrance.");

            using var hud = Open(ui, new UiSurfaceRequest("hud-motion", "HUD", "", UiSurfaceKind.Hud, 300, 160,
                new UiText("HUD text", id: "status")).WithHudVisibility(UiHudVisibility.Always)
                .WithTransition(UiTransition.Pop, UiTransition.SlideLeft));
            Check(hud.Capture(View).Nodes.Single(row => row.Path == "/").TransitionPhase == "entering",
                "A HUD presents its authored entrance.");
            using var neighbor = Open(ui, new UiSurfaceRequest("next-hud", "Next", "", UiSurfaceKind.Hud, 300, 160,
                new UiText("Neighbor")).WithHudVisibility(UiHudVisibility.Always));
            var docked = neighbor.Capture(View).Nodes.First(row => row.Path == "/").Y;
            ui.AdvanceMotion(500);
            hud.Dispose();
            Check(!hud.IsVisible && ui.Capture(hud.Id, View).Nodes.Any(row => row.IsInert == true && row.IsRendered) &&
                neighbor.Capture(View).Nodes.First(row => row.Path == "/").Y == docked,
                "A disposed HUD handle keeps its inert outgoing paint and dock space until the exit ends.");
            ui.AdvanceMotion(501);
            Check(neighbor.Capture(View).Nodes.First(row => row.Path == "/").Y != docked,
                "Once the outgoing HUD settles, its neighbor can move into that dock space.");
            try { ui.Capture(hud.Id, View); }
            catch (System.Collections.Generic.KeyNotFoundException)
            {
                Ready(ui.ApplyAccessibility(new UiAccessibilityPreferences(reducedMotion: true)));
                authored.Hide();
                Check(authored.Capture(View).Nodes.All(row => row.TransitionPhase == null && !row.IsRendered),
                    "Reduced motion bypasses shell exits and clears their paint immediately.");
                Ready(ui.ApplyAccessibility(UiAccessibilityPreferences.Default));
                Check(authored.Capture(View).Nodes.All(row => row.TransitionPhase == null),
                    "Re-enabling motion cannot replay a retired shell exit.");
                return;
            }
            throw new InvalidOperationException("The completed HUD exit remains enrolled in fake captures.");
        }

        private static void MotionVisibility()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            UiNode Content(string key, string word) => new UiTabs("views",
                new[] { new UiTab("page", "Overview", new UiText("Ready")), new UiTab("motion", "Activity",
                    new UiColumn(new UiAnimatedSwitcher("phase", new UiText(word, id: "current-text"), key),
                        new UiStaggered("group", new UiColumn(new UiText("Check", id: "first-item")), key))) }, "page");
            using var surface = Open(ui, new UiSurfaceRequest("visible", "Motion visibility", "", content: Content("one", "One")));
            Ready(surface.SetContent(Content("two", "Two")));
            Check(surface.Capture(View).Nodes.All(row => row.Id != "current-text"), "An inactive tab is excluded from the capture.");
            Ready(surface.SelectTab("views", "motion"));
            Check(Row(surface, "current-text").Text == "Two" && Row(surface, "current-text").TransitionPhase == null &&
                Row(surface, "first-item").TransitionPhase == "entering",
                "An inactive commit settles its switcher and defers its first stagger until it becomes visible.");
            ui.AdvanceMotion(500);
            Ready(surface.SelectTab("views", "page"));
            Ready(surface.SelectTab("views", "motion"));
            Check(Row(surface, "first-item").TransitionPhase == null, "An equal stagger key does not replay when selecting its tab again.");

            surface.Hide();
            Ready(surface.SetContent(Content("three", "Three")));
            ui.AdvanceMotion(65);
            surface.Show();
            Check(Row(surface, "current-text").Text == "Three" && Row(surface, "current-text").TransitionPhase == null &&
                Row(surface, "first-item").TransitionProgress == 0f,
                "A hidden commit is settled while an unseen stagger key waits for the next Show.");
        }

        private static void MotionCapacityAndAllocations()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            static UiColumn Items(string key) => new UiColumn(Enumerable.Range(0, 40)
                .Select(index => new UiAnimatedSwitcher("motion-" + index, new UiText(key, id: "item-" + index), key)));
            using var surface = Open(ui, new UiSurfaceRequest("budget", "Motion capacity", "", content: Items("Prior")));
            Ready(surface.SetContent(Items("Next")));
            var animated = surface.Capture(View).Nodes.Count(row => row.Id?.StartsWith("item-", StringComparison.Ordinal) == true &&
                row.TransitionPhase == "entering");
            Check(animated == 16, "Enter and exit share the surface's 32 concurrently animated tracks.");
            Check(Row(surface, "item-16").TransitionPhase == null, "Overflow settles in the same commit.");
            ui.AdvanceMotion(10);
            var activeBytes = AllocationProbe.Measure("active fake motion clock", () => ui.AdvanceMotion(0), 4096, 64);
            ui.AdvanceMotion(500);
            Check(Row(surface, "item-0").TransitionPhase == null &&
                Row(surface, "item-16").TransitionPhase == null, "An overflow track never starts late.");
            var settledBytes = AllocationProbe.Measure("settled fake motion clock", () => ui.AdvanceMotion(1), 4096, 64);
            Check(activeBytes == 0 && settledBytes == 0, "The active fake motion scheduler and settled clock allocate no memory.");
            Console.WriteLine($"Fake motion allocated {activeBytes} B active and {settledBytes} B settled over 4096 ticks.");
        }

        private static void MotionStaggerCap()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            var cards = Enumerable.Range(0, 200).Select(index => new UiText("Ready", id: "capped-" + index)).ToArray();
            var group = new UiStaggered("large-stagger", new UiGrid(cards, 64, maximumColumns: 4), intervalMs: 40);
            using var surface = Open(ui, new UiSurfaceRequest("capped", "Motion timing", "", content: group));
            ui.AdvanceMotion(919);
            Check(Row(surface, "capped-199").TransitionPhase == "entering" &&
                Row(surface, "capped-199").TransitionProgress == 0f, "The tail waits for the 24th start.");
            ui.AdvanceMotion(1);
            Check(Row(surface, "capped-23").TransitionPhase == "entering" &&
                Row(surface, "capped-24").TransitionPhase == null && Row(surface, "capped-199").TransitionPhase == null,
                "Only the first 24 staggered children animate.");
        }

        private static void MotionStaggerInputWaitsForOnset()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            var readyCalls = 0;
            var delayedCalls = 0;
            var checkedValue = false;
            UiNode Content(string key) => new UiStaggered("input-outer", new UiColumn(
                new UiButton("stagger-ready", "Ready", () => readyCalls++),
                new UiStaggered("input-inner", new UiColumn(
                    new UiButton("stagger-delayed", "Open", () => delayedCalls++),
                    new UiCheckbox("stagger-check", "Confirm", false, isChecked => checkedValue = isChecked)),
                    key, transition: UiTransition.None, intervalMs: 80)),
                key, transition: UiTransition.None, intervalMs: 120);

            using var surface = Open(ui, new UiSurfaceRequest("stagger-input", "Stagger input", "", content: Content("first")));
            Ready(surface.ActivateButton("stagger-ready"));
            ui.AdvanceMotion(119);
            Check(readyCalls == 1 && surface.TryFindNode("stagger-delayed", out _) &&
                !Row(surface, "stagger-delayed").IsRendered &&
                surface.ActivateButton("stagger-delayed").ErrorCode == ModErrorCode.InvalidState && delayedCalls == 0,
                "A hidden delayed stagger button stays inspectable and cannot receive input before onset.");

            ui.AdvanceMotion(1);
            Ready(surface.ActivateButton("stagger-delayed"));
            Check(delayedCalls == 1 && Row(surface, "stagger-delayed").IsRendered,
                "The first control in the nested stagger receives input at its parent's onset.");
            Check(surface.ChangeCheckbox("stagger-check", true).ErrorCode == ModErrorCode.InvalidState &&
                surface.TryGetCheckboxValue("stagger-check", out var value) && !value && !checkedValue,
                "A later nested control cannot change state or invoke its callback before its own onset.");
            ui.AdvanceMotion(80);
            Ready(surface.ChangeCheckbox("stagger-check", true));
            Check(checkedValue, "The nested checkbox callback runs at its own onset.");

            Ready(surface.SetContent(Content("replay")));
            Check(!surface.ActivateButton("stagger-delayed").Succeeded && delayedCalls == 1,
                "A new stagger key starts a new input delay.");
            Ready(ui.ApplyAccessibility(new UiAccessibilityPreferences(reducedMotion: true)));
            Ready(surface.ActivateButton("stagger-delayed"));
            Check(delayedCalls == 2, "Reduced motion makes pending stagger controls available immediately.");
        }

        private static void MotionNestedStaggerOnset()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            using var surface = Open(ui, new UiSurfaceRequest("nested-onset", "Nested motion", "", content: NestedStagger()));
            ui.AdvanceMotion(25);
            Ready(surface.SetContent(NestedStagger(innerKey: "replacement", text: "New first")));
            ui.AdvanceMotion(94);
            Check(!Row(surface, "nested-first").IsRendered && !Row(surface, "nested-second").IsRendered,
                "The nested revision stays hidden until its delayed parent seat starts.");
            var before = GC.GetAllocatedBytesForCurrentThread();
            ui.AdvanceMotion(51);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            var first = Row(surface, "nested-first");
            Check(first.IsRendered && first.Text == "New first" && first.TransitionProgress is float progress &&
                Math.Abs(progress - 50f / UiThemePackParser.Default.Motion.BaseMs) < .001f &&
                !Row(surface, "nested-second").IsRendered,
                "One large fake time step keeps the latest nested key and counts from the parent's actual onset.");
            Check(allocated == 0, "Crossing the fake ancestor onset allocates no bytes during the scheduled frame.");
            ui.AdvanceMotion(30);
            Check(ObservedMotion(Row(surface, "nested-second")) is { Waiting: false, Progress: 0f },
                "The second nested seat starts exactly 80 ms after the parent reveals the group.");
            ui.AdvanceMotion(501);
            Check(AllocationProbe.Measure("settled nested fake stagger", () => ui.AdvanceMotion(1), 4096, 64) == 0,
                "The settled nested fake scheduler allocates zero bytes.");
        }

        private static void MotionNestedStaggerRetirement()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            using var surface = Open(ui, new UiSurfaceRequest("nested-retirement", "Nested motion", "", content: NestedStagger()));
            ui.AdvanceMotion(25);
            surface.Hide();
            ui.AdvanceMotion(501);
            surface.Show();
            Check(Row(surface, "nested-first").TransitionProgress == 0f && !Row(surface, "nested-second").IsRendered,
                "Hiding a pending ancestor leaves its unseen nested key available for the next real show.");
            ui.AdvanceMotion(20);
            surface.Hide();
            surface.Show();
            Check(Row(surface, "nested-first").TransitionPhase == null && Row(surface, "nested-second").IsRendered,
                "A nested key consumed by a real show does not replay after another hide.");

            Ready(surface.SetContent(NestedStagger(outerKey: "repeat", innerKey: "retired")));
            ui.AdvanceMotion(25);
            Ready(surface.SetContent(new UiText("Replacement surface content")));
            ui.AdvanceMotion(501);
            Check(surface.Capture(View).Nodes.All(row => row.Id != "nested-first"),
                "Retiring the pending tree discards its delayed descendants.");
            Ready(surface.SetContent(NestedStagger(outerKey: "repeat", innerKey: "retired")));
            ui.AdvanceMotion(121);
            Check(Row(surface, "nested-first").TransitionProgress > 0f && !Row(surface, "nested-second").IsRendered,
                "The same ids and keys can start afresh after actual retirement.");
        }

        private static void MotionNestedStaggerTail()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            var inner = new UiStaggered("tail-inner", new UiColumn(new UiText("A", id: "tail-first"),
                new UiText("B", id: "tail-second")), intervalMs: 80);
            var children = Enumerable.Range(0, 24).Select(_ => (UiNode)new UiText("Seat")).Append(inner);
            var outer = new UiStaggered("tail-outer", new UiGrid(children, 96, maximumColumns: 4),
                transition: UiTransition.None, intervalMs: 20);
            using var surface = Open(ui, new UiSurfaceRequest("nested-tail", "Nested motion", "", content: outer));
            ui.AdvanceMotion(459);
            Check(ObservedMotion(Row(surface, "tail-first")) is { Waiting: true },
                "A nested stagger in the non-animated tail waits for the 24th onset.");
            ui.AdvanceMotion(21);
            Check(ObservedMotion(Row(surface, "tail-first")) is { Waiting: false } sample &&
                Math.Abs(sample.Progress - 20f / UiThemePackParser.Default.Motion.BaseMs) < .001f &&
                ObservedMotion(Row(surface, "tail-second")) is { Waiting: true },
                "A nested tail uses the 24th seat's actual onset as its own origin.");
        }

        private static void MotionNestedStaggerReduction()
        {
            foreach (var preferences in new[]
            {
                new UiAccessibilityPreferences(reducedMotion: true),
                new UiAccessibilityPreferences(motionIntensity: 0f),
            })
            {
                using var life = new FakeModLifetime();
                var ui = new FakeUiService(life);
                using var surface = Open(ui, new UiSurfaceRequest("nested-reduction", "Nested motion", "", content: NestedStagger()));
                ui.AdvanceMotion(25);
                Check(!Row(surface, "nested-first").IsRendered, "The original ancestor is still waiting.");
                Ready(ui.ApplyAccessibility(preferences));
                Check(Row(surface, "nested-first").IsRendered && Row(surface, "nested-second").IsRendered &&
                    Row(surface, "nested-first").TransitionPhase == null && Row(surface, "nested-second").TransitionPhase == null,
                    "Reduced motion or zero intensity reveals both levels immediately.");
                Ready(ui.ApplyAccessibility(UiAccessibilityPreferences.Default));
                Ready(surface.SetContent(NestedStagger()));
                Check(Row(surface, "nested-first").TransitionPhase == null && Row(surface, "nested-second").TransitionPhase == null,
                    "The reduced-motion reveal consumes the nested key without reanimating when preferences return.");
            }
        }

        private static UiStaggered NestedStagger(string outerKey = "outer-key", string innerKey = "inner-key", string text = "First") =>
            new UiStaggered("nested-outer", new UiColumn(new UiText("Lead"), new UiStaggered("nested-inner",
                new UiColumn(new UiText(text, id: "nested-first"), new UiText("Second", id: "nested-second")), innerKey,
                UiTransition.Fade, intervalMs: 80)), outerKey, UiTransition.None, intervalMs: 120);

        private static UiCapturedNode Row(FakeUiSurface surface, string id) =>
            surface.Capture(View).Nodes.Single(row => row.Id == id);
    }
}
