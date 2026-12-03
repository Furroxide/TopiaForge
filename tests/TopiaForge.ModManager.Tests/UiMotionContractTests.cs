using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiMotionContractTests
    {
        private static readonly UiThemeMotion Cubic = new UiThemeMotion(80f, 200f, 300f, UiThemeEase.OutCubic);
        private static readonly UiThemeMotion Back = new UiThemeMotion(100f, 240f, 350f, UiThemeEase.OutBack);

        internal static void Run()
        {
            InputsAndTraversal();
            SwitcherReadsCommittedIdentity();
            LayoutUsesOnlyTheCurrentChild();
            PresetsFollowTheTheme();
            UnicodeRevealIsEvenAndBounded();
            StaggerIsVisibleOrderWithBoundedStarts();
            ReducedMotionSettles();
            SampleWithoutAllocations();
            Console.WriteLine("K4 motion nodes, theme timings, switcher identity, reveal, stagger and allocation probes passed.");
        }

        private static void InputsAndTraversal()
        {
            That((int)UiTransition.None == 0 && (int)UiTransition.Typewriter == 8 && (int)UiTransition.Pop == 7,
                "K4 transition tokens retain their assigned integers.");
            Reject<ArgumentNullException>(() => new UiAnimatedSwitcher(null!, null));
            Reject<ArgumentException>(() => new UiAnimatedSwitcher("", null));
            Reject<ArgumentNullException>(() => new UiAnimatedSwitcher("key", null, null!));
            Reject<ArgumentException>(() => new UiAnimatedSwitcher("key", null, new string('A', 65)));
            Reject<ArgumentException>(() => new UiAnimatedSwitcher("key", null, "a\nb"));
            Reject<ArgumentException>(() => new UiAnimatedSwitcher("key", null, "\ud800"));
            Reject<ArgumentException>(() => new UiAnimatedSwitcher("key", null, "a\u202eb"));
            Reject<ArgumentOutOfRangeException>(() => new UiAnimatedSwitcher("key", null, enter: (UiTransition)9));
            Reject<ArgumentOutOfRangeException>(() => new UiAnimatedSwitcher("key", null, exit: (UiTransition)(-1)));
            Reject<ArgumentException>(() => new UiAnimatedSwitcher("key", new UiRow(), enter: UiTransition.Typewriter),
                "A typewriter entrance rejects a present non-text child.");
            var empty = new UiAnimatedSwitcher("type", null, enter: UiTransition.Typewriter);
            That(empty.Child == null && empty.Exit == UiTransition.Typewriter && empty.Key == "",
                "An empty switcher can prepare a later typed entrance and default to the preset's exit form.");
            That(new UiAnimatedSwitcher("key", new UiText("Guide"), new string('\u754c', 64)).Key.Length == 64 &&
                new UiAnimatedSwitcher("key", null, " ").Key == " ",
                "Plain text keys preserve their ordinal value, including the full UTF-16 limit and a space.");

            var sound = new UiSoundRef("survival", "wave.start");
            That(sound.Equals(new UiSoundRef("survival", "wave.start")) &&
                !sound.Equals(new UiSoundRef("survival", "wave.end")) && sound.GetHashCode() ==
                new UiSoundRef("survival", "wave.start").GetHashCode(), "Sound references use ordinal two-field value identity.");
            Reject<ArgumentException>(() => new UiSoundRef("Foreign", "wave.start"));
            Reject<ArgumentException>(() => new UiSoundRef("survival", "../wave.start"));
            Reject<ArgumentException>(() => new UiSoundRef("survival", "wave.start", new byte[31]));
            Span<byte> descriptor = stackalloc byte[32];
            descriptor[5] = 42;
            var received = new UiSoundRef(sound.PackId, sound.SoundId, descriptor);
            descriptor[5] = 0;
            That(received.Equals(sound) && sound.DescriptorDigest.IsEmpty && received.DescriptorDigest.Span[5] == 42,
                "Received cues retain an independent exact digest while authored references contain only ids.");

            foreach (var container in new UiLayoutNode[] { new UiRow(), new UiColumn(), new UiWrap(Array.Empty<UiNode>()),
                new UiGrid(Array.Empty<UiNode>(), 48) })
                That(ReferenceEquals(new UiStaggered("group", container).Child, container), "Every approved layout is preserved.");
            Reject<ArgumentException>(() => new UiStaggered("group", new UiStack(Array.Empty<UiNode>(), 120, 80)));
            Reject<ArgumentOutOfRangeException>(() => new UiStaggered("group", new UiRow(), transition: UiTransition.Typewriter));
            Reject<ArgumentOutOfRangeException>(() => new UiStaggered("group", new UiRow(), intervalMs: 19));
            Reject<ArgumentOutOfRangeException>(() => new UiStaggered("group", new UiRow(), intervalMs: 121));

            var timer = new UiCountdown(30d, "Gate", id: "gate");
            var button = new UiButton("open", "Open", static () => { });
            var tile = new UiAnimatedSwitcher("switch", new UiStaggered("stagger", new UiRow(timer, button), key: "row"),
                "phase", UiTransition.SlideLeft, UiTransition.Pop, sound);
            var epoch = new string('e', 5);
            UiClockBinding.Bind(tile, epoch);
            That(UiComposition.ContainsInteractive(tile) && UiLayoutTree.TryFind(tile, "open", out var found, out _) &&
                ReferenceEquals(found, button) && timer.ClockEpoch == epoch && UiClockBinding.IsCurrent(tile, epoch) &&
                !UiClockBinding.IsCurrent(tile, new string('n', 5)),
                "Both wrappers preserve action discovery and exact deadline binding.");
            Reject<ArgumentException>(() => new UiSurfaceRequest("hud", "Alert", "", UiSurfaceKind.Hud, content: tile));
            Reject<ArgumentException>(() => UiComposition.Validate(new UiColumn(tile, new UiText("Duplicate", id: "open"))));

            var replacement = new UiButton("open", "Replaced", static () => { });
            var projected = (UiAnimatedSwitcher)UiTreeProjection.Rewrite(tile, node => ReferenceEquals(node, button) ? replacement : node)!;
            That(projected.Cue == sound && projected.Key == "phase" && projected.Enter == UiTransition.SlideLeft &&
                projected.Exit == UiTransition.Pop && projected.Child is UiStaggered { Key: "row" } group &&
                ReferenceEquals(group.Child.Children[0], timer) && ReferenceEquals(group.Child.Children[1], replacement),
                "A projection retains wrapper metadata, sibling order and the original bound countdown.");
        }

        private static void SwitcherReadsCommittedIdentity()
        {
            var old = new UiAnimatedSwitcher("phase", new UiText("Old"), "Route");
            var equalKey = new UiAnimatedSwitcher("phase", new UiText("New"), new string("Route".ToCharArray()));
            var changedKey = new UiAnimatedSwitcher("phase", new UiText("New"), "route");
            var empty = new UiAnimatedSwitcher("phase", null, "Route");
            var other = new UiAnimatedSwitcher("status", new UiText("Other"), "route");
            That(!UiSwitcherChange.Between(null, old).HasVisibleChange &&
                !UiSwitcherChange.Between(other, old).HasVisibleChange,
                "A switcher's first committed child appears immediately.");
            var displaced = new UiColumn(other, new UiRow(old));
            That(!UiSwitcherChange.Between(displaced, equalKey).HasVisibleChange,
                "An equal key updates the displaced switcher in place.");
            That(UiSwitcherChange.Between(displaced, changedKey) is { Enters: true, Exits: true },
                "A moved switcher matches its ordinal id and changes on a case-distinct key.");
            That(UiSwitcherChange.Between(displaced, empty) is { Enters: false, Exits: true } &&
                UiSwitcherChange.Between(new UiColumn(other, empty), old) is { Enters: true, Exits: false },
                "Presence changes enter or exit even with the same key.");
            That(!UiSwitcherChange.Between(empty, new UiAnimatedSwitcher("phase", null, "other")).HasVisibleChange,
                "Changing an empty switcher's key has no visible transition.");
        }

        private static void LayoutUsesOnlyTheCurrentChild()
        {
            static UiLayoutResult Layout(UiNode node) => UiLayoutEngine.Arrange(node, UiLayoutConstraints.Loose(400d, 400d),
                static (leaf, _, _) => new UiLayoutLeafMeasurement(new UiLayoutExtent(((UiText)leaf).Text.Length * 7, 20),
                    UiLayoutPaintKind.Protected));

            var first = new UiAnimatedSwitcher("phase", new UiText("A much wider heading", id: "old"), "first");
            var next = new UiAnimatedSwitcher("phase", new UiText("New", id: "next"), "next");
            var clear = new UiAnimatedSwitcher("phase", null, "next");
            That(Layout(first).Size.Width > Layout(next).Size.Width && Layout(next).Size.Width == 21d &&
                Layout(next).Placements.All(item => item.Node.Id != "old") && Layout(clear).Size.Width == 0d,
                "The switcher snaps to the current child and keeps no outgoing layout nodes.");

            foreach (var container in new UiLayoutNode[]
            {
                new UiRow(new UiText("A", id: "a"), new UiText("BB", id: "b")),
                new UiColumn(new UiText("A", id: "a"), new UiText("BB", id: "b")),
                new UiWrap(new[] { new UiText("A", id: "a"), new UiText("BB", id: "b") }),
                new UiGrid(new[] { new UiText("A", id: "a"), new UiText("BB", id: "b") }, 48),
            })
            {
                var ordinary = Layout(container);
                var animated = Layout(new UiStaggered("group", container));
                That(animated.Size.Width == ordinary.Size.Width && animated.Size.Height == ordinary.Size.Height &&
                    animated.Placements.Where(item => item.Node is UiText).Select(item => item.Node.Id)
                        .SequenceEqual(new[] { "a", "b" }),
                    "Stagger retains the exact layout and direct source order.");
            }
        }

        private static void PresetsFollowTheTheme()
        {
            var none = new UiTransitionPlan(UiTransition.None, true, Cubic);
            That(none.DurationMs == 0f && none.Sample(0f, false, 1f) is { IsComplete: true, Opacity: 1f },
                "None settles immediately.");
            var fade = new UiTransitionPlan(UiTransition.Fade, true, Cubic);
            var relaxed = new UiTransitionPlan(UiTransition.Fade, true, Back);
            That(fade.DurationMs == 200f && relaxed.DurationMs == 240f && fade.Sample(0f, false, 1f).Opacity == 0f &&
                Near(fade.Sample(100f, false, 1f).Opacity, .875f) &&
                Near(relaxed.Sample(60f, false, 1f).Opacity, .817f, .002f) &&
                relaxed.Sample(240f, false, 1f).Opacity == 1f,
                "Fade uses the selected theme duration and entrance ease.");

            var scale = new UiTransitionPlan(UiTransition.FadeScale, true, Cubic);
            That(scale.Sample(0f, false, 1f).Scale == .96f && Near(scale.Sample(100f, false, 1f).Scale, .995f) &&
                scale.Sample(200f, false, 1f).Scale == 1f &&
                new UiTransitionPlan(UiTransition.FadeScale, true, Back).Sample(180f, false, 1f).Scale <= 1f,
                "FadeScale stays inside the laid-out rectangle even under the Back curve.");

            foreach (var preset in new[] { UiTransition.Fade, UiTransition.FadeScale, UiTransition.Pop, UiTransition.Typewriter })
            {
                var exit = new UiTransitionPlan(preset, false, Back, 20);
                var sampled = exit.Sample(50f, false, 2f);
                That(exit.DurationMs == 100f && sampled is { Scale: 1f, VisibleCharacters: null } &&
                    Near(sampled.Opacity, .25f) && exit.Sample(100f, false, 1f).Opacity == 0f,
                    "Exit forms use fast OutQuad fade and no scale or typewriter activity.");
            }

            foreach (var (preset, x, y) in new[]
            {
                (UiTransition.SlideUp, 0f, 16f), (UiTransition.SlideDown, 0f, -16f),
                (UiTransition.SlideLeft, 16f, 0f), (UiTransition.SlideRight, -16f, 0f),
            })
            {
                var entrance = new UiTransitionPlan(preset, true, Cubic);
                var exit = new UiTransitionPlan(preset, false, Cubic);
                var initial = entrance.Sample(0f, false, 1f);
                var scaled = entrance.Sample(0f, false, 2f);
                var middle = entrance.Sample(100f, false, 2f);
                var exitMiddle = exit.Sample(40f, false, 1f);
                var final = exit.Sample(80f, false, 1f);
                That(entrance.DurationMs == 200f && exit.DurationMs == 80f && initial.OffsetX == x &&
                    initial.OffsetY == y && scaled.OffsetX == 2f * x && scaled.OffsetY == 2f * y &&
                    Near(middle.OffsetX, .25f * x) && Near(middle.OffsetY, .25f * y) &&
                    Near(exitMiddle.OffsetX, -.75f * x) && Near(exitMiddle.OffsetY, -.75f * y) &&
                    final.OffsetX == -x && final.OffsetY == -y && final.Opacity == 0f,
                    "Each slide uses a 16-unit start, bounded intensity, and continues in its named direction.");
            }

            var pop = new UiTransitionPlan(UiTransition.Pop, true, Back);
            That(pop.DurationMs == 350f && pop.Sample(0f, false, 2f).Scale == .9f &&
                Near(pop.Sample(245f, false, 2f).Scale, 1f) &&
                Near(pop.Sample(297.5f, false, 2f).Scale, .96f) &&
                Near(pop.Sample(297.5f, false, 1f).Scale, .98f) &&
                pop.Sample(350f, false, 2f).Scale == 1f,
                "Pop enters with its fixed ease, reaches one at seventy percent, then settles by intensity.");
            for (var time = 0; time <= 350; time++)
                That(pop.Sample(time, false, 2f).Scale <= 1f, "Pop never grows beyond the settled rectangle.");
        }

        private static void UnicodeRevealIsEvenAndBounded()
        {
            const string phrase = "A\U0001f642e\u0301z";
            var typed = new UiTypewriterText(phrase);
            That(typed.CharacterCount == 4 && typed.VisibleEnd(0) == 0 && typed.VisibleEnd(1) == 1 &&
                typed.VisibleEnd(2) == 3 && typed.VisibleEnd(3) == 5 && typed.VisibleEnd(4) == phrase.Length,
                "Typewriter never splits a surrogate pair or a combining text element.");
            Reject<ArgumentOutOfRangeException>(() => typed.VisibleEnd(5));
            var shortPlan = new UiTransitionPlan(UiTransition.Typewriter, true, Cubic, typed.CharacterCount);
            var longPlan = new UiTransitionPlan(UiTransition.Typewriter, true, Cubic, 4096);
            That(shortPlan.DurationMs == 200f && shortPlan.Sample(0f, false, 1f).VisibleCharacters == 0 &&
                shortPlan.Sample(100f, false, 1f).VisibleCharacters == 2 && shortPlan.Sample(200f, false, 1f).VisibleCharacters == 4,
                "Short typewriter text reveals characters evenly over at least the base duration.");
            That(longPlan.DurationMs == 500f && longPlan.Sample(250f, false, 1f).VisibleCharacters == 2048 &&
                longPlan.Sample(500f, false, 1f).VisibleCharacters == 4096,
                "Long typewriter lines finish within 500 ms and can reveal many characters in one frame.");
        }

        private static void StaggerIsVisibleOrderWithBoundedStarts()
        {
            var state = new UiStaggerState();
            That(!state.TryStart("setup", visible: false) && state.TryStart("", visible: true) &&
                !state.TryStart("", visible: true) && !state.TryStart("ready", visible: false) &&
                state.TryStart("ready", visible: true) && !state.TryStart("ready", visible: true),
                "A stagger plays on first visibility and a new visible key, even when the first key is empty.");
            var plan = new UiTransitionPlan(UiTransition.FadeScale, true, Cubic);
            That(UiStaggerTiming.DelayMs(0, 40) == 0 && UiStaggerTiming.DelayMs(1, 40) == 40 &&
                UiStaggerTiming.DelayMs(23, 40) == 920 && UiStaggerTiming.DelayMs(199, 120) == 2760 &&
                UiStaggerTiming.Sample(plan, 23, 40, 919f, false, 1f).Waiting &&
                UiStaggerTiming.Sample(plan, 23, 40, 920f, false, 1f) is { Waiting: false, IsComplete: false } &&
                UiStaggerTiming.Sample(plan, 199, 40, 919f, false, 1f).Waiting &&
                UiStaggerTiming.Sample(plan, 199, 40, 920f, false, 1f) is { Waiting: false, IsComplete: true },
                "Only the first 24 children animate and later children appear with the 24th start.");
            var slowest = new UiTransitionPlan(UiTransition.FadeScale, true,
                new UiThemeMotion(100f, 500f, 500f, UiThemeEase.OutCubic));
            That(UiStaggerTiming.Sample(slowest, 23, 40, 1419f, false, 1f) is { Waiting: false, IsComplete: false } &&
                UiStaggerTiming.Sample(slowest, 23, 40, 1420f, false, 1f) is { IsComplete: true } &&
                UiStaggerTiming.Sample(slowest, 23, 120, 2760f, false, 1f) is { Waiting: false, IsComplete: false } &&
                UiStaggerTiming.Sample(slowest, 23, 120, 3259f, false, 1f) is { Waiting: false, IsComplete: false } &&
                UiStaggerTiming.Sample(slowest, 23, 120, 3260f, false, 1f) is { IsComplete: true },
                "The last stagger starts on its authored interval and gets its full themed duration to settle.");
        }

        private static void ReducedMotionSettles()
        {
            foreach (var preset in Enum.GetValues<UiTransition>())
                foreach (var (reduced, intensity) in new[] { (true, 1f), (false, 0f) })
                {
                    var entrance = new UiTransitionPlan(preset, true, Back, 10);
                    var exit = new UiTransitionPlan(preset, false, Back, 10);
                    var shown = entrance.Sample(0f, reduced, intensity);
                    That(shown is { IsComplete: true, Opacity: 1f, Scale: 1f, OffsetX: 0f, OffsetY: 0f } &&
                        (preset != UiTransition.Typewriter || shown.VisibleCharacters == 10) &&
                        exit.Sample(0f, reduced, intensity) is { IsComplete: true, Opacity: 0f, OffsetX: 0f, OffsetY: 0f } &&
                        UiStaggerTiming.Sample(entrance, 199, 120, 0f, reduced, intensity) is { Waiting: false, IsComplete: true },
                        "Reduced motion and zero intensity settle each transition, typed reveal and stagger immediately.");
                }
        }

        private static void SampleWithoutAllocations()
        {
            var plans = new UiTransitionPlan[UiTransitionPlan.MaximumConcurrentTransitions];
            for (var index = 0; index < plans.Length; index++)
                plans[index] = new UiTransitionPlan((UiTransition)(1 + index % 8), true, Back, 50);
            var time = 0f;
            var opacity = 0f;
            void Frame(bool settled)
            {
                time = (time + 3f) % 80f;
                for (var index = 0; index < plans.Length; index++)
                    opacity += plans[index].Sample(settled ? 550f : time, false, 1f).Opacity;
            }
            var animated = AllocationProbe.Measure("32 animated kit transitions", () => Frame(false), 4096, 64);
            var still = AllocationProbe.Measure("32 settled kit transitions", () => Frame(true), 4096, 64);
            That(animated == 0 && still == 0 && opacity > 0f, "Sampling 32 live or settled transitions allocates no heap data.");
            Console.WriteLine($"K4 motion allocated {animated} B animated and {still} B settled over 4096 samples of 32 plans.");
        }

        private static bool Near(float actual, float expected, float tolerance = .0001f) =>
            Math.Abs(actual - expected) <= tolerance;

        private static void That(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        private static void Reject<T>(Action action, string? message = null) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException(message ?? "Expected " + typeof(T).Name + ".");
        }
    }
}
