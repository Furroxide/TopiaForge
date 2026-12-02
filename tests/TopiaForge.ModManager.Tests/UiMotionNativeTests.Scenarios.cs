namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        private const string Scenarios = """
            using System;
            using System.Linq;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    public static void Prove() => UnityUiLayoutRenderer.Prove();

                    private sealed partial class UnityUiLayoutRenderer
                    {
                        internal static void Prove()
                        {
                            SwitcherRetainsProgressAndPaint();
                            EmptySwitcherUsesNewAperture();
                            ShellSharesTheBoundedTweenRunner();
                            UsesOnlyTheOldGraphWithinAnExit();
                            StartsOnlyAfterShowAndHonorsStaggerLimit();
                            ZeroDurationStaggerUsesAuthoredOnsets();
                            IndependentStaggersShareOnlyActiveSlots();
                            DelayedOverflowSettlesAtItsActualOnset();
                            NativeNestedStaggerUsesItsParentOnset();
                            NativeRetainedStaggerKeepsChildOnsets();
                            HiddenSwitchesDoNotReplay();
                            NativeCueFollowsCommittedVisibleChange();
                            SettlesUnderViewerSettings();
                            KeepsGraphemesAndFullText();
                            SharesRunnerAndHasBoundedAllocation();
                        }

                        private static void UsesOnlyTheOldGraphWithinAnExit()
                        {
                            var host = new UiHost();
                            UiGraphCanvas Graph(string id) => new(id, Array.Empty<UiGraphNode>(), Array.Empty<UiGraphEdge>(), _ => { });
                            var old = new UnityUiLayoutRenderer(host, new UiColumn(
                                new UiAnimatedSwitcher("graph-switcher", Graph("inside"), "a"), Graph("outside")));
                            old.CommitMotion(null);
                            var next = new UnityUiLayoutRenderer(host, new UiColumn(
                                new UiAnimatedSwitcher("graph-switcher", Graph("inside"), "b"), Graph("outside")));
                            var snapshotHost = next.GraphExitHost(old)!;
                            Check(snapshotHost("inside") != null && snapshotHost("outside") == null,
                                "A transferred graph leaves a paint copy only when the former graph belongs to an admitted outgoing switcher.");
                            host.EffectiveReducedMotion = true;
                            Check(next.GraphExitHost(old) == null, "A reduced-motion viewer needs no outgoing graph paint.");
                            old.RetireMotion();
                        }

                        private static void SwitcherRetainsProgressAndPaint()
                        {
                            var host = new UiHost();
                            var from = new UiAnimatedSwitcher("move", new UiButton("from", "Former", () => { }), "a",
                                UiTransition.SlideUp, UiTransition.SlideUp);
                            var prior = new UnityUiLayoutRenderer(host, new UiColumn(new UiNode[] { from }));
                            prior.CommitMotion(null);
                            var oldFrame = prior.stage.Part(nameof(UiColumn)).Part("move").Part(TopiaForgeTransitionPaint.ClipName);
                            var old = oldFrame.GetComponent<TopiaForgeTransitionPaint>()!;
                            Check(!old.IsRunning && prior.motion!.Count == 0, "First switcher revision must be settled.");
                            var control = old.Child.Go;
                            TopiaForgeContainer.Focused = control;
                            var to = new UiAnimatedSwitcher("move", new UiText("Now", id: "to"), "b",
                                UiTransition.SlideUp, UiTransition.SlideUp);
                            var changed = new UnityUiLayoutRenderer(host, new UiRow(new UiNode[] { new UiText("Sibling"), to }));
                            changed.CommitMotion(prior);
                            prior.stage.Destroy();
                            var switcher = changed.stage.Part(nameof(UiRow)).Part("move");
                            var incomingFrame = switcher.Rect.Children[^1].gameObject;
                            var incoming = incomingFrame.GetComponent<TopiaForgeTransitionPaint>()!;
                            Check(changed.motion!.Count == 2 && incoming.IsRunning && old.IsRunning,
                                "An ordinal id match across a moved tree starts the incoming and outgoing transitions.");
                            Check(ReferenceEquals(oldFrame.Rect.parent, switcher.Rect) &&
                                ReferenceEquals(switcher.Rect.Children[0], oldFrame.Rect) &&
                                oldFrame.Rect.anchorMin == Vector2.zero && oldFrame.Rect.anchorMax == Vector2.one &&
                                oldFrame.GetComponent<RectMask2D>()!.enabled && incomingFrame.GetComponent<RectMask2D>()!.enabled &&
                                old.Child.Rect.sizeDelta.x == 180 && incoming.Child.Rect.sizeDelta.x == 90,
                                "Outgoing old paint is clipped underneath incoming paint in the new slot without moving its layout.");
                            Check(old.Inert && !control.GetComponent<Selectable>()!.enabled &&
                                !control.GetComponent<Graphic>()!.raycastTarget &&
                                !control.GetComponent<CanvasGroup>()!.ignoreParentGroups &&
                                !oldFrame.Rect.Children[0].gameObject.GetComponent<CanvasGroup>()!.blocksRaycasts &&
                                TopiaForgeContainer.Focused == null && prior.artwork.Holds == 1,
                                "The former subtree has no focus, raycasts, or event handlers and retains its art for its brief exit.");
                            TopiaForgeTween.Tick(.03f);
                            var progress = incoming.Progress;
                            var offset = incomingFrame.Rect.Children[0].gameObject.Rect.anchoredPosition.y;
                            Check(progress > 0f && progress < 1f && offset < -20f,
                                "A SlideUp changes only native paint, within its fixed clip and in the expected Unity direction.");
                            var same = new UnityUiLayoutRenderer(host, new UiAnimatedSwitcher("move", new UiText("Updated"), "b",
                                enter: UiTransition.Pop));
                            same.CommitMotion(changed);
                            changed.stage.Destroy();
                            var retained = same.stage.Part("move").Rect.Children[^1].gameObject.GetComponent<TopiaForgeTransitionPaint>()!;
                            Check(retained.Progress == progress && same.motion!.Count == 2 &&
                                oldFrame.Rect.parent == same.stage.Part("move").Rect,
                                "An equal key updates the active paint and preserves the original entrance and exit clocks.");
                            TopiaForgeTween.Tick(.5f);
                            Check(same.motion!.Count == 0 && oldFrame.Destroyed && prior.artwork.Holds == 0 && !retained.IsRunning &&
                                !same.stage.Part("move").Part(TopiaForgeTransitionPaint.ClipName).GetComponent<RectMask2D>()!.enabled,
                                "Completion retires old paint and resources and restores settled focus outsets.");
                            same.RetireMotion();
                        }

                        private static void EmptySwitcherUsesNewAperture()
                        {
                            foreach (var reserved in new[] { false, true })
                            {
                                var host = new UiHost();
                                UiNode Tree(UiNode? child) => new UiColumn(reserved
                                    ? new UiSizedBox(new UiAnimatedSwitcher("empty-exit", child), 72, 48, id: "reserved")
                                    : new UiAnimatedSwitcher("empty-exit", child),
                                    new UiButton("sibling", "Keep working", () => { }));
                                var prior = new UnityUiLayoutRenderer(host, Tree(new UiButton("from", "Retire", () => { })));
                                prior.CommitMotion(null);
                                var previousSwitcher = Switcher(prior);
                                var old = previousSwitcher.Part(TopiaForgeTransitionPaint.ClipName);
                                var paint = old.GetComponent<TopiaForgeTransitionPaint>()!;
                                TopiaForgeContainer.Focused = paint.Child.Go;
                                var next = new UnityUiLayoutRenderer(host, Tree(null));
                                next.CommitMotion(prior);
                                prior.stage.Destroy();
                                var empty = Switcher(next);
                                var sibling = next.stage.Part(nameof(UiColumn)).Part("sibling");
                                Check(sibling.GetComponent<Selectable>()!.enabled && sibling.GetComponent<Graphic>()!.raycastTarget,
                                    "The empty switcher never disables an independent selectable sibling.");
                                if (!reserved)
                                {
                                    Check(next.motion!.Count == 0 && old.Destroyed && empty.Rect.Children.Count == 0 && prior.artwork.Holds == 0,
                                        "A measured zero-area switcher settles the exit immediately.");
                                    next.RetireMotion();
                                    continue;
                                }

                                Check(next.motion!.Count == 1 && paint.Inert && paint.IsRunning && !old.Destroyed &&
                                    ReferenceEquals(old.Rect.parent, empty.Rect) && empty.Rect.sizeDelta == new Vector2(72, 48) &&
                                    old.Rect.anchorMin == Vector2.zero && old.Rect.anchorMax == Vector2.one &&
                                    old.GetComponent<RectMask2D>()!.enabled && paint.Child.Rect.sizeDelta.x == 180 &&
                                    !paint.Child.Go.GetComponent<Selectable>()!.enabled &&
                                    !paint.Child.Go.GetComponent<Graphic>()!.raycastTarget &&
                                    TopiaForgeContainer.Focused == null && prior.artwork.Holds == 1,
                                    "A positive empty aperture clips the old paint, keeps it inert, and releases focus.");
                                TopiaForgeTween.Tick(.025f);
                                var progress = paint.Progress;
                                var equal = new UnityUiLayoutRenderer(host, Tree(null));
                                equal.CommitMotion(next);
                                next.stage.Destroy();
                                Check(paint.Progress == progress && equal.motion!.Count == 1 &&
                                    ReferenceEquals(old.Rect.parent, Switcher(equal).Rect),
                                    "An equal empty revision keeps the same active exit in its new aperture.");
                                Switcher(equal).Rect.sizeDelta = Vector2.zero;
                                equal.motionById!["empty-exit"].FitExit();
                                Check(equal.motion!.Count == 0 && old.Destroyed && prior.artwork.Holds == 0,
                                    "A reflow to zero area settles the outgoing paint and releases its resource hold.");
                                equal.RetireMotion();

                                GameObject Switcher(UnityUiLayoutRenderer renderer)
                                {
                                    var column = renderer.stage.Part(nameof(UiColumn));
                                    return (reserved ? column.Part("reserved") : column).Part("empty-exit");
                                }
                            }
                        }

                        private static void ShellSharesTheBoundedTweenRunner()
                        {
                            var host = new UiHost();
                            var shell = new TopiaForgeContainer(host);
                            var paint = shell.CreateChild("panel");
                            var motion = TopiaForgeSurfaceMotion.Install(shell, shell, paint,
                                (UiTransition.SlideUp, UiTransition.Fade));
                            motion.Play(entering: true);
                            var opacity = shell.EnsureCanvasGroup();
                            var mask = shell.Go.GetComponent<RectMask2D>()!;
                            Check(opacity.alpha == 0f && paint.Rect.anchoredPosition.y == -16f &&
                                mask.enabled && motion.Timeline.Count == 1,
                                "An authored SlideUp moves the native shell 16 units and fades under its fixed clip.");
                            TopiaForgeTween.Tick(.05f);
                            Check(opacity.alpha > 0f && opacity.alpha < 1f && paint.Rect.anchoredPosition.y > -16f,
                                "The pooled runner samples actual overlay alpha and panel travel.");
                            TopiaForgeTween.Tick(.5f);
                            Check(opacity.alpha == 1f && paint.Rect.anchoredPosition == Vector2.zero && !mask.enabled,
                                "The settled native shell restores paint geometry and retires its clip.");
                            var exits = 0;
                            motion.Play(entering: false, () => exits++);
                            Check(exits == 0 && motion.Timeline.Count == 1,
                                "A live native exit defers the resource retirement.");
                            motion.Play(entering: true);
                            TopiaForgeTween.Tick(.5f);
                            Check(exits == 0 && opacity.alpha == 1f, "Showing again cancels a stale exit completion.");
                            motion.Play(entering: false, () => exits++);
                            host.EffectiveReducedMotion = true;
                            TopiaForgeTween.Tick(.001f);
                            Check(exits == 1 && opacity.alpha == 0f && motion.Timeline.Count == 0,
                                "A viewer preference settles an active exit and calls completion once.");
                            shell.Destroy();
                            Check(exits == 1 && motion.Destroyed, "Canvas loss cannot replay an already completed retirement.");
                        }

                        private static void StartsOnlyAfterShowAndHonorsStaggerLimit()
                        {
                            var host = new UiHost();
                            UiNode tree(string key) => new UiStaggered("stagger", new UiColumn(Enumerable.Range(0, 28)
                                .Select(index => new UiText("Seat " + index, id: "item-" + index))), key, UiTransition.Fade,
                                intervalMs: 20);
                            var hidden = new UnityUiLayoutRenderer(host, tree("old"), shown: false);
                            hidden.CommitMotion(null);
                            TopiaForgeTween.Tick(.20f);
                            Check(hidden.motion!.Count == 0, "A hidden hierarchy cannot start a stagger.");
                            hidden.stage.SetShown(true);
                            var layout = hidden.stage.Part("stagger").Part(nameof(UiColumn));
                            var first = layout.Rect.Children[0].gameObject.GetComponent<TopiaForgeTransitionPaint>()!;
                            var second = layout.Rect.Children[1].gameObject.GetComponent<TopiaForgeTransitionPaint>()!;
                            var cutoff = layout.Rect.Children[23].gameObject.GetComponent<TopiaForgeTransitionPaint>()!;
                            var tail = layout.Rect.Children[27].gameObject;
                            Check(hidden.motion.Count == 24 && !first.IsWaiting && second.IsWaiting && cutoff.IsWaiting &&
                                !tail.activeInHierarchy, "Only the first 24 stagger children have individual timelines.");
                            TopiaForgeTween.Tick(.01f);
                            Check(first.Progress > 0f && second.Progress == 0f && second.IsWaiting,
                                "The interval delays the next direct child.");
                            TopiaForgeTween.Tick(.01f);
                            Check(!second.IsWaiting && cutoff.IsWaiting && !tail.activeInHierarchy,
                                "The second child begins at its source interval.");
                            TopiaForgeTween.Tick(.441f);
                            Check(!cutoff.IsWaiting && cutoff.IsRunning && tail.activeInHierarchy,
                                "The non-animated tail becomes visible with the 24th start.");
                            TopiaForgeTween.Tick(.5f);
                            hidden.stage.SetShown(false);
                            hidden.stage.SetShown(true);
                            Check(hidden.motion.Count == 0, "A re-show of the same visible key does not replay.");
                            var equal = new UnityUiLayoutRenderer(host, tree("old"));
                            equal.CommitMotion(hidden);
                            Check(equal.motion!.Count == 0, "An equal-key revision does not replay.");
                            var changed = new UnityUiLayoutRenderer(host, tree("new"));
                            changed.CommitMotion(equal);
                            Check(changed.motion!.Count == 24, "A changed visible key replays the stagger.");
                            changed.RetireMotion();
                        }

                        private static void HiddenSwitchesDoNotReplay()
                        {
                            var host = new UiHost();
                            var prior = new UnityUiLayoutRenderer(host,
                                new UiAnimatedSwitcher("hidden", new UiText("Former"), "a"), shown: false);
                            prior.CommitMotion(null);
                            var changed = new UnityUiLayoutRenderer(host,
                                new UiAnimatedSwitcher("hidden", new UiText("Current"), "b"), shown: false);
                            changed.CommitMotion(prior);
                            changed.stage.SetShown(true);
                            Check(changed.motion!.Count == 0 && prior.artwork.Holds == 0,
                                "A key change in an inactive hierarchy settles there and does not replay when shown.");
                            changed.RetireMotion();
                        }

                        private static void NativeCueFollowsCommittedVisibleChange()
                        {
                            var host = new UiHost();
                            var cue = new UiSoundRef("gallery-sounds", "switch.click");
                            var count = 0;
                            void Play(UiSoundRef played)
                            {
                                Check(ReferenceEquals(played, cue), "The committed switcher passes the exact cue reference.");
                                count++;
                            }

                            UnityUiLayoutRenderer Frame(string key, string label, bool shown = true) =>
                                new UnityUiLayoutRenderer(host, new UiAnimatedSwitcher("audible", new UiText(label), key,
                                    UiTransition.Fade, cue: cue), shown: shown);

                            var first = Frame("a", "Ready");
                            first.CommitMotion(null, playCue: Play);
                            var retained = Frame("a", "Ready now");
                            retained.CommitMotion(first, playCue: Play);
                            Check(count == 0, "The first revision and equal-key replacement are silent.");

                            var changed = Frame("b", "Online");
                            Check(count == 0, "Staging a new key is silent before commit.");
                            changed.CommitMotion(retained, playCue: Play);
                            Check(count == 1, "A committed visible key change plays its cue once.");

                            host.EffectiveReducedMotion = true;
                            var reduced = Frame("c", "Waiting");
                            reduced.CommitMotion(changed, playCue: Play);
                            Check(count == 2 && reduced.motion!.Count == 0,
                                "Reduced motion bypasses the transition while allowing the one committed cue.");

                            var hidden = Frame("d", "Offline", shown: false);
                            hidden.CommitMotion(reduced, playCue: Play);
                            hidden.stage.SetShown(true);
                            TopiaForgeTween.Tick(.01f);
                            Check(count == 2, "A hidden revision stays silent after it becomes visible.");

                            host.EffectiveReducedMotion = false;
                            var empty = new UnityUiLayoutRenderer(host, new UiAnimatedSwitcher("audible", null, "e", cue: cue));
                            empty.CommitMotion(hidden, playCue: Play);
                            Check(count == 2, "An empty measured switcher aperture produces no cue.");
                            empty.RetireMotion();
                            TopiaForgeTween.Reset();
                        }

                        private static void SettlesUnderViewerSettings()
                        {
                            foreach (var reduced in new[] { true, false })
                            {
                                var viewer = new UiHost();
                                var prior = new UnityUiLayoutRenderer(viewer, new UiAnimatedSwitcher("receiver", null));
                                prior.CommitMotion(null);
                                var next = new UnityUiLayoutRenderer(viewer, new UiAnimatedSwitcher("receiver", new UiText("Receiver"),
                                    enter: UiTransition.FadeScale));
                                next.CommitMotion(prior);
                                Check(next.motion!.Count == 1, "A previously empty switcher animates when a child appears.");
                                if (reduced) viewer.EffectiveReducedMotion = true;
                                else viewer.EffectiveMotion = 0f;
                                TopiaForgeTween.Tick(.01f);
                                Check(next.motion.Count == 0, "Either viewer setting settles an in-flight transition immediately.");
                                var settled = new UnityUiLayoutRenderer(viewer, new UiAnimatedSwitcher("receiver", new UiText("Static"), "later"));
                                settled.CommitMotion(next);
                                Check(settled.motion!.Count == 0, "The viewer setting bypasses new animation and old paint together.");
                                settled.RetireMotion();
                            }

                            var local = new UiHost();
                            var stagger = new UnityUiLayoutRenderer(local,
                                new UiStaggered("reduce-stagger", new UiColumn(new UiText("First"), new UiText("Delayed"))));
                            stagger.CommitMotion(null);
                            var peer = new UiHost();
                            var other = new TopiaForgeTransitionGroup(peer);
                            var target = new TopiaForgeContainer(peer);
                            var paint = TopiaForgeTransitionPaint.Wrap(target, target.CreateChild("peer"));
                            other.Start(paint, new UiTransitionPlan(UiTransition.Fade, true, UiThemePackParser.Default.Motion));
                            local.EffectiveMotion = 0f;
                            TopiaForgeTween.Tick(.005f);
                            Check(stagger.motion!.Count == 0 && other.Count == 1 && paint.Progress > 0f,
                                "Intensity zero reveals waiting stagger items without affecting a different viewer's active transition.");
                            stagger.RetireMotion();
                            TopiaForgeTween.Reset();
                        }

                        private static void KeepsGraphemesAndFullText()
                        {
                            const string literal = "a\u0301\U0001F60Abc";
                            var viewer = new UiHost();
                            var prior = new UnityUiLayoutRenderer(viewer, new UiAnimatedSwitcher("typed", null));
                            prior.CommitMotion(null);
                            var next = new UnityUiLayoutRenderer(viewer, new UiAnimatedSwitcher("typed", new UiText(literal),
                                enter: UiTransition.Typewriter));
                            next.CommitMotion(prior);
                            var paint = next.stage.Part("typed").Part(TopiaForgeTransitionPaint.ClipName)
                                .GetComponent<TopiaForgeTransitionPaint>()!;
                            var label = paint.Child.Go.GetComponent<TMP_Text>()!;
                            Check(label.text == literal && label.maxVisibleCharacters == 0 && paint.VisibleCharacters == 0,
                                "The complete literal is available to telemetry from the first frame, with no visible glyph yet.");
                            TopiaForgeTween.Tick(.081f);
                            Check(label.text == literal && label.maxVisibleCharacters == 3 && paint.VisibleCharacters == 2,
                                "A combining sequence and an astral character reveal as two complete graphemes.");
                            viewer.EffectiveReducedMotion = true;
                            TopiaForgeTween.Tick(0f);
                            Check(label.text == literal && label.maxVisibleCharacters == int.MaxValue && paint.VisibleCharacters == null,
                                "Reduced motion takes typing straight to the complete full-text state.");
                            next.RetireMotion();
                        }

                        private static void SharesRunnerAndHasBoundedAllocation()
                        {
                            var host = new UiHost();
                            var group = new TopiaForgeTransitionGroup(host);
                            var root = new TopiaForgeContainer(host);
                            var scenes = new TopiaForgeTransitionPaint[33];
                            var plan = new UiTransitionPlan(UiTransition.SlideDown, true, UiThemePackParser.Default.Motion);
                            for (var index = 0; index < scenes.Length; index++)
                            {
                                scenes[index] = TopiaForgeTransitionPaint.Wrap(root, root.CreateChild("actor"));
                                scenes[index].Place(new UiLayoutRect(0, 0, 40, 40));
                                group.Start(scenes[index], plan);
                            }
                            var legacy = root.CreateChild("existing runner user");
                            TopiaForgeTween.FadeTo(legacy, 0, 1, .3f);
                            TopiaForgeTween.Tick(.01f);
                            Check(scenes[0].Progress > 0f && scenes[31].IsRunning && !scenes[32].IsRunning && group.Count == 32 &&
                                legacy.EnsureCanvasGroup().alpha > 0f && TopiaForgeTween.ActiveCount == 1,
                                "The bounded new groups share unscaled ticks without consuming or suppressing legacy channel slots.");
                            group.Start(scenes[0], plan);
                            Check(group.Count == 32 && scenes[0].Progress == 0f,
                                "A deliberate replacement reuses its native target's slot even at capacity.");
                            for (var index = 0; index < 10000; index++) TopiaForgeTween.Tick(.000001f);
                            var before = GC.GetAllocatedBytesForCurrentThread();
                            for (var index = 0; index < 10000; index++) TopiaForgeTween.Tick(.000001f);
                            Check(GC.GetAllocatedBytesForCurrentThread() == before && group.Count == 32 && scenes[0].Progress > .1f,
                                "Animating 32 changing native targets allocates zero managed bytes.");
                            TopiaForgeTween.Reset();
                            Check(group.Count == 0 && !scenes[0].IsRunning && !group.Attached && TopiaForgeTween.ActiveCount == 0,
                                "Shared runner reset disarms every active motion group.");
                            before = GC.GetAllocatedBytesForCurrentThread();
                            for (var index = 0; index < 10000; index++) TopiaForgeTween.Tick(.05f);
                            Check(GC.GetAllocatedBytesForCurrentThread() == before, "The settled runner allocates zero managed bytes.");
                        }

                        private static void Check(bool condition, string message)
                        {
                            if (!condition) throw new InvalidOperationException(message);
                        }
                    }
                }
            }
            """;
    }
}
