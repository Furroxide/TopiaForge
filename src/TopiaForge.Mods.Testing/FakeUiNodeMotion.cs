using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.Testing
{
    // Pending and active tracks are prepared on a committed revision or a visibility change.
    // Advancing the local clock only samples and retires those tracks.
    internal sealed class FakeUiNodeMotion
    {
        private readonly FakeUiSurface surface;
        private readonly Dictionary<string, Switcher> switchers = new Dictionary<string, Switcher>(StringComparer.Ordinal);
        private readonly Dictionary<string, Stagger> staggers = new Dictionary<string, Stagger>(StringComparer.Ordinal);
        private readonly List<FakeUiMotionTrack> waiting = new List<FakeUiMotionTrack>();
        private readonly List<FakeUiMotionTrack> active = new List<FakeUiMotionTrack>(UiTransitionPlan.MaximumConcurrentTransitions);
        private readonly List<Stagger> unrevealed = new List<Stagger>();
        private int visited;
        private int order;
        private bool surfaceVisible;
        private FakeUiMotionTrack? shell;

        internal FakeUiNodeMotion(FakeUiSurface surface) => this.surface = surface;

        internal static bool ContainsMotion(UiNode? node)
        {
            if (node == null) return false;
            if (node is UiAnimatedSwitcher or UiStaggered) return true;
            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++)
                if (ContainsMotion(children[index])) return true;
            return false;
        }

        internal void Refresh(long time, UiThemeMotion theme, bool enabled, FakeUiImages? previousImages = null,
            UiLayoutResult? measured = null)
        {
            surfaceVisible = surface.IsVisible;
            visited++;
            unrevealed.Clear();
            Visit(surface.Content, surfaceVisible, time, time, theme, enabled, previousImages, ZeroAreaSwitchers(measured));
            RemoveUnseen(switchers, visited);
            RemoveUnseen(staggers, visited);
            waiting.RemoveAll(FakeUiMotionTrack.IsFinished);
            waiting.Sort(FakeUiMotionTrack.CompareStart);
            Advance(time);
        }

        internal bool VisibilityChanged => surfaceVisible != surface.IsVisible;

        internal void StartShell(UiTransitionPlan plan, long time)
        {
            SettleShell();
            shell = Schedule(plan, time);
            waiting.Sort(FakeUiMotionTrack.CompareStart);
            Advance(time);
        }

        internal UiTransitionSample? SampleShell(long time, float intensity) => shell?.Sample(time, intensity);

        internal void SettleShell()
        {
            shell?.Finish();
            shell = null;
        }

        internal void Advance(long time)
        {
            var due = 0;
            for (; due < waiting.Count; due++)
            {
                var track = waiting[due];
                if (track.Finished) continue;
                if (track.Start > time) break;
                Expire(track.Start);
                if (track.Plan.DurationMs <= 0f || active.Count == UiTransitionPlan.MaximumConcurrentTransitions)
                {
                    track.Finish();
                    continue;
                }

                track.StartPlaying();
                active.Add(track);
            }
            if (due != 0) waiting.RemoveRange(0, due);
            Expire(time);
            for (var index = unrevealed.Count - 1; index >= 0; index--)
                if (unrevealed[index].Reveal(time)) unrevealed.RemoveAt(index);
        }

        internal void Settle()
        {
            SettleShell();
            foreach (var slot in switchers.Values) slot.Stop();
            foreach (var slot in staggers.Values) slot.Stop();
            waiting.Clear();
            active.Clear();
            unrevealed.Clear();
        }

        internal FakeUiMotionTrack? Entering(string id) =>
            switchers.TryGetValue(id, out var slot) ? slot.Enter : null;

        internal FakeUiMotionTrack? Exiting(string id) =>
            switchers.TryGetValue(id, out var slot) && slot.Exit is { Finished: false } exit ? exit : null;

        internal UiTransitionSample? SampleStagger(string id, int childIndex, long time, float intensity)
        {
            if (!staggers.TryGetValue(id, out var slot)) return null;
            if (childIndex < slot.Tracks.Length) return slot.Tracks[childIndex]?.Sample(time, intensity);
            return time < slot.TailAt ? UiTransitionSample.PendingEntrance : null;
        }

        internal bool IsInputDelayed(string id, long time)
        {
            if (waiting.Count == 0) return false;
            foreach (var slot in staggers.Values)
            {
                if (slot.Node is not { } stagger) continue;
                var items = stagger.Child.Children;
                for (var index = 0; index < items.Count; index++)
                {
                    if (slot.ChildOnset(index, time) > time &&
                        UiLayoutTree.TryFind(items[index], id, out _, out _))
                        return true;
                }
            }
            return false;
        }

        private static HashSet<string>? ZeroAreaSwitchers(UiLayoutResult? measured)
        {
            if (measured == null) return null;
            HashSet<string>? result = null;
            foreach (var placement in measured.Placements)
                if (placement.Node is UiAnimatedSwitcher && !placement.Bounds.HasArea)
                    (result ??= new HashSet<string>(StringComparer.Ordinal)).Add(placement.Node.Id!);
            return result;
        }

        private void Visit(UiNode? node, bool visible, long time, long visibleAt, UiThemeMotion theme,
            bool enabled, FakeUiImages? previousImages, HashSet<string>? zeroArea)
        {
            if (node == null) return;
            if (node is UiAnimatedSwitcher switcher)
                RefreshSwitcher(switcher, visible && visibleAt <= time && zeroArea?.Contains(switcher.Id!) != true,
                    time, theme, enabled, previousImages);
            if (node is UiStaggered stagger)
            {
                var state = RefreshStagger(stagger, visible, time, visibleAt, theme, enabled);
                if (state.PendingKey != null) unrevealed.Add(state);
                var items = stagger.Child.Children;
                for (var index = 0; index < items.Count; index++)
                    Visit(items[index], visible, time, state.ChildOnset(index, visibleAt), theme, enabled, previousImages, zeroArea);
                return;
            }

            var children = UiNodeChildren.Of(node);
            var selected = node is UiTabs tabs ? surface.ActiveTabIndex(tabs) : -1;
            for (var index = 0; index < children.Count; index++)
                Visit(children[index], visible && (selected < 0 || selected == index), time, visibleAt, theme, enabled, previousImages, zeroArea);
        }

        private void RefreshSwitcher(UiAnimatedSwitcher node, bool visible, long time, UiThemeMotion theme,
            bool enabled, FakeUiImages? previousImages)
        {
            var id = node.Id!;
            if (!switchers.TryGetValue(id, out var slot))
            {
                switchers.Add(id, new Switcher(node) { Mark = visited });
                return;
            }

            slot.Mark = visited;
            var previous = slot.Node;
            slot.Node = node;
            if (!visible)
            {
                slot.Stop();
                return;
            }
            if (previousImages == null)
            {
                if (!enabled) slot.Stop();
                return;
            }

            var change = UiSwitcherChange.Between(previous, node);
            if (change.HasVisibleChange && node.Cue is { } cue) surface.PlayMotionCue(cue, id);
            if (!enabled)
            {
                slot.Stop();
                return;
            }
            if (!change.HasVisibleChange)
            {
                if (!ReferenceEquals(previous.Child, node.Child)) slot.Enter?.UpdateTypedChild(node.Child);
                return;
            }
            slot.Stop();
            if (change.Exits)
                slot.Exit = Schedule(new UiTransitionPlan(node.Exit, false, theme), time, previous.Child, previousImages);
            if (change.Enters)
            {
                var text = node.Enter == UiTransition.Typewriter && node.Child is UiText typed
                    ? new UiTypewriterText(typed.Text) : null;
                slot.Enter = Schedule(new UiTransitionPlan(node.Enter, true, theme, text?.CharacterCount ?? 0), time);
            }
        }

        private Stagger RefreshStagger(UiStaggered node, bool visible, long time, long visibleAt, UiThemeMotion theme, bool enabled)
        {
            var id = node.Id!;
            if (!staggers.TryGetValue(id, out var slot))
            {
                slot = new Stagger();
                staggers.Add(id, slot);
            }

            slot.Mark = visited;
            if (!visible || !enabled)
            {
                if (visible) slot.State.TryStart(node.Key, visible: true);
                slot.Stop();
                return slot;
            }

            if (slot.PendingKey != null)
            {
                if (slot.RevealsAt == visibleAt && ReferenceEquals(slot.Node, node)) return slot;
                // A delayed ancestor has not shown this group yet. Prepare the latest authored order for its onset.
                slot.Stop();
            }

            var nextState = slot.State;
            if (!nextState.TryStart(node.Key, visible: true))
            {
                if (visibleAt > time) slot.Stop();
                else slot.Transfer(node);
                return slot;
            }
            slot.Stop();
            if (visibleAt > time)
            {
                slot.PendingKey = node.Key;
                slot.RevealsAt = visibleAt;
            }
            else slot.State = nextState;

            var count = node.Child.Children.Count;
            var animated = Math.Min(count, UiStaggerTiming.MaximumAnimatedChildren);
            var plan = new UiTransitionPlan(node.Transition, true, theme);
            slot.Node = node;
            slot.Tracks = new FakeUiMotionTrack?[animated];
            for (var index = 0; index < animated; index++)
                slot.Tracks[index] = Schedule(plan, visibleAt + UiStaggerTiming.DelayMs(index, node.IntervalMs));
            if (count > animated)
                slot.TailAt = visibleAt + UiStaggerTiming.DelayMs(animated - 1, node.IntervalMs);
            return slot;
        }

        private FakeUiMotionTrack Schedule(UiTransitionPlan plan, long time, UiNode? outgoing = null, FakeUiImages? images = null)
        {
            var track = new FakeUiMotionTrack(plan, time, order++, outgoing, images);
            waiting.Add(track);
            return track;
        }

        private void Expire(long time)
        {
            for (var index = active.Count - 1; index >= 0; index--)
            {
                var track = active[index];
                if (!track.Finished && time - track.Start < track.Plan.DurationMs) continue;
                track.Finish();
                active.RemoveAt(index);
            }
        }

        private static void RemoveUnseen<T>(Dictionary<string, T> slots, int mark) where T : Slot
        {
            List<string>? removed = null;
            foreach (var pair in slots)
            {
                if (pair.Value.Mark == mark) continue;
                pair.Value.Stop();
                (removed ??= new List<string>()).Add(pair.Key);
            }
            if (removed != null) foreach (var id in removed) slots.Remove(id);
        }

        private abstract class Slot
        {
            internal int Mark;
            internal abstract void Stop();
        }

        private sealed class Switcher : Slot
        {
            internal Switcher(UiAnimatedSwitcher node) => Node = node;
            internal UiAnimatedSwitcher Node;
            internal FakeUiMotionTrack? Enter;
            internal FakeUiMotionTrack? Exit;

            internal override void Stop()
            {
                Enter?.Finish();
                Exit?.Finish();
                Enter = null;
                Exit = null;
            }
        }

        private sealed class Stagger : Slot
        {
            internal UiStaggerState State;
            internal UiStaggered? Node;
            internal FakeUiMotionTrack?[] Tracks = Array.Empty<FakeUiMotionTrack?>();
            internal long TailAt;
            internal string? PendingKey;
            internal long RevealsAt;

            internal long ChildOnset(int index, long visibleAt) =>
                Math.Max(visibleAt, index < Tracks.Length ? Tracks[index]?.Start ?? 0L : TailAt);

            internal void Transfer(UiStaggered current)
            {
                if (Node == null || ReferenceEquals(Node.Child, current.Child)) return;
                var oldItems = Node.Child.Children;
                var newItems = current.Child.Children;
                var next = new FakeUiMotionTrack?[Math.Min(newItems.Count, UiStaggerTiming.MaximumAnimatedChildren)];
                Span<bool> moved = stackalloc bool[Tracks.Length];
                moved.Clear();

                for (var index = 0; index < next.Length; index++)
                {
                    var item = newItems[index];
                    var oldIndex = index;
                    if (item.Id is string id)
                    {
                        oldIndex = 0;
                        while (oldIndex < Tracks.Length && !string.Equals(oldItems[oldIndex].Id, id, StringComparison.Ordinal))
                            oldIndex++;
                    }
                    if (oldIndex >= Tracks.Length || oldItems[oldIndex].GetType() != item.GetType() ||
                        (item.Id == null && oldItems[oldIndex].Id != null)) continue;
                    next[index] = Tracks[oldIndex];
                    moved[oldIndex] = true;
                }

                for (var index = 0; index < Tracks.Length; index++)
                    if (!moved[index]) Tracks[index]?.Finish();
                Node = current;
                Tracks = next;
                TailAt = newItems.Count > next.Length ? next[next.Length - 1]?.Start ?? 0L : 0L;
            }

            internal bool Reveal(long time)
            {
                if (time < RevealsAt) return false;
                State.TryStart(PendingKey!, visible: true);
                PendingKey = null;
                return true;
            }

            internal override void Stop()
            {
                foreach (var track in Tracks) track?.Finish();
                Tracks = Array.Empty<FakeUiMotionTrack?>();
                Node = null;
                TailAt = 0L;
                PendingKey = null;
                RevealsAt = 0L;
            }
        }
    }

    internal sealed class FakeUiMotionTrack
    {
        private readonly int order;
        private bool playing;
        private bool replacedTypedText;
        private int? replacementCharacterCount;

        internal FakeUiMotionTrack(UiTransitionPlan plan, long start, int order, UiNode? outgoing, FakeUiImages? images)
        {
            Plan = plan;
            Start = start;
            this.order = order;
            Outgoing = outgoing;
            PreviousImages = images;
        }

        internal UiTransitionPlan Plan { get; }
        internal long Start { get; }
        internal UiNode? Outgoing { get; private set; }
        internal FakeUiImages? PreviousImages { get; private set; }
        internal bool Finished { get; private set; }

        internal void StartPlaying() => playing = true;

        internal void UpdateTypedChild(UiNode? current)
        {
            if (Finished || Plan.Sample(0, reducedMotion: false, intensity: 1f).VisibleCharacters == null) return;
            replacedTypedText = true;
            replacementCharacterCount = current is UiText text ? new UiTypewriterText(text.Text).CharacterCount : null;
        }

        internal UiTransitionSample? Sample(long time, float intensity)
        {
            if (Finished) return null;
            if (!playing) return UiTransitionSample.PendingEntrance;
            var sample = Plan.Sample(time - Start, reducedMotion: false, intensity);
            if (!replacedTypedText) return sample;
            var count = replacementCharacterCount is { } length ? (int?)(length * (double)sample.Progress) : null;
            return new UiTransitionSample(sample.Progress, sample.Opacity, sample.Scale, sample.OffsetX, sample.OffsetY, count);
        }

        internal void Finish()
        {
            Finished = true;
            Outgoing = null;
            PreviousImages = null;
        }

        internal static bool IsFinished(FakeUiMotionTrack track) => track.Finished;
        internal static int CompareStart(FakeUiMotionTrack first, FakeUiMotionTrack second)
        {
            var time = first.Start.CompareTo(second.Start);
            return time == 0 ? first.order.CompareTo(second.order) : time;
        }
    }
}
