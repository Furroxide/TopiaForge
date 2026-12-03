namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        private const string StaggerScenarios = """
            using System;
            using System.Linq;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    private sealed partial class UnityUiLayoutRenderer
                    {
                        private static void ZeroDurationStaggerUsesAuthoredOnsets()
                        {
                            var host = new UiHost();
                            var authored = Stagger("none", 26, UiTransition.None);
                            var original = new UnityUiLayoutRenderer(host, authored);
                            original.CommitMotion(null);
                            var initial = StaggerLayout(original.stage.Go, "none");
                            Check(Seat(initial, 0).IsDrawn && Seat(initial, 1).IsWaiting &&
                                original.motion!.Count == 23 && !initial.Part("none-25").activeInHierarchy,
                                "None stages an instant arrival at each authored onset, including the delayed tail.");
                            TopiaForgeTween.Tick(.060f);

                            var retained = new UnityUiLayoutRenderer(host, Stagger("none", 26, UiTransition.None));
                            retained.CommitMotion(original);
                            original.stage.Destroy();
                            var next = StaggerLayout(retained.stage.Go, "none");
                            TopiaForgeTween.Tick(.039f);
                            Check(Seat(next, 1).IsWaiting, "A retained None seat waits to the millisecond before its authored onset.");
                            TopiaForgeTween.Tick(.001f);
                            Check(Seat(next, 1).IsDrawn && !Seat(next, 1).IsRunning && Seat(next, 2).IsWaiting,
                                "A transferred zero-duration seat appears at its original 100 ms onset.");
                            for (var index = 0; index < 21; index++) TopiaForgeTween.Tick(.1f);
                            TopiaForgeTween.Tick(.099f);
                            Check(Seat(next, 23).IsWaiting && !next.Part("none-24").activeInHierarchy &&
                                !next.Part("none-25").activeInHierarchy, "The tail is hidden immediately before the 24th start.");
                            TopiaForgeTween.Tick(.001f);
                            Check(Seat(next, 23).IsDrawn && next.Part("none-24").activeInHierarchy &&
                                next.Part("none-25").activeInHierarchy && retained.motion!.Count == 0,
                                "None reveals the 24th seat and its entire tail together at 2,300 ms.");
                            retained.RetireMotion();

                            foreach (var reduce in new[] { true, false })
                            {
                                var viewer = new UiHost();
                                var waiting = new UnityUiLayoutRenderer(viewer, authored);
                                waiting.CommitMotion(null);
                                if (reduce) viewer.EffectiveReducedMotion = true;
                                else viewer.EffectiveMotion = 0f;
                                TopiaForgeTween.Tick(0f);
                                var layout = StaggerLayout(waiting.stage.Go, "none");
                                Check(Seat(layout, 23).IsDrawn && layout.Part("none-25").activeInHierarchy && waiting.motion!.Count == 0,
                                    "Reduced motion or zero intensity snaps every delayed None seat and follower at once.");
                                waiting.RetireMotion();
                            }
                        }

                        private static void IndependentStaggersShareOnlyActiveSlots()
                        {
                            var host = new UiHost();
                            var view = new UnityUiLayoutRenderer(host,
                                new UiColumn(Stagger("left", 24, UiTransition.Fade), Stagger("right", 24, UiTransition.Fade)));
                            view.CommitMotion(null);
                            var column = view.stage.Part(nameof(UiColumn));
                            var left = StaggerLayout(column, "left");
                            var right = StaggerLayout(column, "right");
                            Check(view.motion!.Count == 48 && Seat(left, 23).IsWaiting && Seat(right, 23).IsWaiting &&
                                Seat(left, 0).IsRunning && Seat(right, 0).IsRunning,
                                "Two independent 24-item stagger schedules do not use active budget for waiting seats.");
                            for (var index = 1; index < 24; index++)
                            {
                                TopiaForgeTween.Tick(.099f);
                                Check(Seat(left, index).IsWaiting && Seat(right, index).IsWaiting,
                                    "Both source orders remain hidden until their actual 100 ms interval.");
                                TopiaForgeTween.Tick(.001f);
                                Check(!Seat(left, index).IsWaiting && !Seat(right, index).IsWaiting &&
                                    Seat(left, index).IsRunning && Seat(right, index).IsRunning,
                                    "Both seats at an authored onset use available active slots.");
                            }
                            TopiaForgeTween.Tick(.5f);
                            Check(view.motion.Count == 0, "Both schedules retire after their own final sample.");
                            view.RetireMotion();
                        }

                        private static void DelayedOverflowSettlesAtItsActualOnset()
                        {
                            var host = new UiHost();
                            var group = new TopiaForgeTransitionGroup(host);
                            group.ReserveWaiting(3);
                            var root = new TopiaForgeContainer(host);
                            var plan = new UiTransitionPlan(UiTransition.Fade, true,
                                new UiThemeMotion(80f, 500f, 500f, UiThemeEase.OutCubic));
                            TopiaForgeTransitionPaint Paint() =>
                                TopiaForgeTransitionPaint.Wrap(root, root.CreateChild("actor"));
                            for (var index = 0; index < 31; index++) group.Start(Paint(), plan);
                            var admitted = Paint();
                            var overflow = Paint();
                            var later = Paint();
                            group.Start(admitted, plan, 100f);
                            group.Start(overflow, plan, 100f);
                            group.Start(later, plan, 600f);
                            TopiaForgeTween.Tick(.099f);
                            Check(admitted.IsWaiting && overflow.IsWaiting && later.IsWaiting && group.Count == 34,
                                "Even a seat that will exceed the active budget stays hidden until its actual onset.");
                            TopiaForgeTween.Tick(.001f);
                            Check(admitted.IsRunning && !admitted.IsWaiting && overflow.IsDrawn && !overflow.IsRunning && later.IsWaiting,
                                "The first due seat takes the 32nd active slot and actual overflow settles at that same onset.");
                            TopiaForgeTween.Tick(.55f);
                            Check(!later.IsWaiting && later.IsRunning && Math.Abs(later.Progress - .1f) < .001f && group.Count == 1,
                                "A crossed onset sees slots that actually finished by then and keeps its elapsed time.");
                            TopiaForgeTween.Reset();
                        }

                        private static void NativeNestedStaggerUsesItsParentOnset()
                        {
                            var host = new UiHost();
                            UiStaggered BuildTree() => new("outer", new UiColumn(new UiText("First"),
                                Stagger("inner", 24, UiTransition.Fade)), transition: UiTransition.None, intervalMs: 120);
                            // Warm the visibility callback route before measuring the first nested reveal on another surface.
                            for (var index = 0; index < 3; index++)
                            {
                                var view = new UnityUiLayoutRenderer(host, BuildTree());
                                view.CommitMotion(null);
                                var before = GC.GetAllocatedBytesForCurrentThread();
                                TopiaForgeTween.Tick(.17f);
                                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                                var outer = StaggerLayout(view.stage.Go, "outer");
                                var inner = Seat(outer, 1).Child.Go.Part(nameof(UiColumn));
                                Check(Seat(inner, 0).IsRunning && Math.Abs(Seat(inner, 0).Progress -
                                    50f / UiThemePackParser.Default.Motion.BaseMs) < .001f && Seat(inner, 1).IsWaiting,
                                    "A crossed native ancestor onset gives the nested group all 50 elapsed milliseconds.");
                                if (index == 2) Check(allocated == 0, "Starting a nested native schedule in an animated tick allocates zero bytes.");
                                view.RetireMotion();
                            }
                        }

                        private static void NativeRetainedStaggerKeepsChildOnsets()
                        {
                            var host = new UiHost();
                            UiStaggered BuildTree(bool reversed)
                            {
                                var first = new UiText("A", id: "retained-a");
                                var second = new UiStaggered("retained-b", new UiColumn(
                                    new UiText("First", id: "retained-first"), new UiText("Second", id: "retained-second")),
                                    transition: UiTransition.Fade, intervalMs: 80);
                                var items = reversed ? new UiNode[] { second, first } : new UiNode[] { first, second };
                                return new UiStaggered("retained-outer", new UiColumn(items), transition: UiTransition.None, intervalMs: 120);
                            }

                            var original = new UnityUiLayoutRenderer(host, BuildTree(false));
                            original.CommitMotion(null);
                            TopiaForgeTween.Tick(.025f);
                            var updated = new UnityUiLayoutRenderer(host, BuildTree(true));
                            updated.CommitMotion(original);
                            original.stage.Destroy();
                            var outer = StaggerLayout(updated.stage.Go, "retained-outer");
                            Check(Seat(outer, 0).IsWaiting && !Seat(outer, 0).IsDrawn && Seat(outer, 1).IsDrawn,
                                "Native retained IDs keep A visible and B waiting immediately after a reorder.");
                            TopiaForgeTween.Tick(.094f);
                            Check(Seat(outer, 0).IsWaiting && Seat(outer, 1).IsDrawn,
                                "Native retained B still waits at 119 ms.");
                            TopiaForgeTween.Tick(.051f);
                            var inner = Seat(outer, 0).Child.Go.Part(nameof(UiColumn));
                            Check(Seat(inner, 0).IsRunning && Seat(inner, 1).IsWaiting &&
                                Math.Abs(Seat(inner, 0).Progress - 50f / UiThemePackParser.Default.Motion.BaseMs) < .001f,
                                "Native reordered B starts its inner stagger at the retained 120 ms onset.");
                            updated.RetireMotion();
                        }

                        private static UiStaggered Stagger(string id, int count, UiTransition preset) =>
                            new(id, new UiColumn(Enumerable.Range(0, count).Select(index =>
                                new UiText("Seat", id: id + "-" + index))), transition: preset, intervalMs: 100);

                        private static GameObject StaggerLayout(GameObject parent, string id) =>
                            parent.Part(id).Part(nameof(UiColumn));

                        private static TopiaForgeTransitionPaint Seat(GameObject layout, int index) =>
                            layout.Rect.Children[index].gameObject.GetComponent<TopiaForgeTransitionPaint>()!;
                    }
                }
            }
            """;
    }
}
