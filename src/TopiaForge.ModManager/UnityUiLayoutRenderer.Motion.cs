using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        private sealed partial class UnityUiLayoutRenderer
        {
            private Dictionary<string, NativeMotionBinding>? motionById;
            private List<NativeMotionBinding>? motionOrder;
            private Dictionary<string, TopiaForgeContainer>? graphHosts;
            private TopiaForgeTransitionGroup? motion;
            internal bool HasActiveMotion => motion?.Count > 0;

            private void RegisterMotion(UiNode node, NativeNode view)
            {
                view.Motion = new NativeMotionBinding(node, view);
                (motionById ??= new Dictionary<string, NativeMotionBinding>(StringComparer.Ordinal)).Add(node.Id!, view.Motion);
                (motionOrder ??= new List<NativeMotionBinding>()).Add(view.Motion);
            }

            private void RegisterGraphHost(UiGraphCanvas graph, TopiaForgeContainer host)
            {
                if (motionById != null)
                    (graphHosts ??= new Dictionary<string, TopiaForgeContainer>(StringComparer.Ordinal)).Add(graph.Id!, host);
            }

            internal Func<string, TopiaForgeContainer?>? GraphExitHost(UnityUiLayoutRenderer? previous)
            {
                if (motionById == null || previous?.motionOrder == null || previous.graphHosts == null ||
                    stage.Host.EffectiveReducedMotion || !(stage.Host.EffectiveMotion > 0f)) return null;
                return Find;

                TopiaForgeContainer? Find(string graphId)
                {
                    if (!previous.graphHosts.TryGetValue(graphId, out var host)) return null;
                    foreach (var old in previous.motionOrder)
                        if (motionById.TryGetValue(old.Source.Id!, out var current) &&
                            current.ExitPaint(old, previous.content) is { } paint && paint.Contains(host.Rect))
                            return host;
                    return null;
                }
            }

            /// <summary>Swaps animation bindings only after the replacement has passed admission.</summary>
            internal void CommitMotion(UnityUiLayoutRenderer? previous, TopiaForgeTransitionGroup? surfaceTimeline = null,
                Action<UiSoundRef>? playCue = null)
            {
                if (motionById == null || motionOrder == null)
                {
                    previous?.RetireMotion();
                    return;
                }

                motion = previous?.motion ?? surfaceTimeline ?? new TopiaForgeTransitionGroup(stage.Host);
                var waitingCapacity = 0;
                foreach (var binding in motionOrder) waitingCapacity += binding.DelayedSeatCount;
                motion.ReserveWaiting(waitingCapacity);
                if (previous?.motionOrder is { } former)
                {
                    foreach (var binding in former) binding.Suspend();
                    try
                    {
                        foreach (var old in former)
                            if (motionById.TryGetValue(old.Source.Id!, out var binding))
                                binding.Transfer(motion, old, previous.content, previous.artwork);
                    }
                    finally { previous.RetireMotion(); }
                }

                foreach (var binding in motionOrder) binding.Commit(motion, playCue);
            }

            internal void RetireMotion()
            {
                if (motion == null || motionOrder == null) return;
                foreach (var binding in motionOrder) binding.Suspend();
                foreach (var binding in motionOrder) binding.Settle(motion);
                motion = null;
            }

            private sealed class NativeMotionBinding
            {
                private readonly NativeNode view;
                private TopiaForgeTransitionPaint[] seats = Array.Empty<TopiaForgeTransitionPaint>();
                private UiMotionVisibility? visibility;
                private UiStaggerState staggerState;
                private TopiaForgeTransitionGroup? group;
                private TopiaForgeTransitionPaint? outgoing;
                private bool pendingEntry;
                private bool pendingExit;
                private bool pendingCue;
                private Action<UiSoundRef>? playCue;

                internal NativeMotionBinding(UiNode source, NativeNode view)
                {
                    Source = source;
                    this.view = view;
                }

                internal UiNode Source { get; }
                internal int DelayedSeatCount => Source is UiStaggered ? Math.Max(0, seats.Length - 1) : 0;
                private bool HasAperture => view.Container.Rect.sizeDelta.x > 0f && view.Container.Rect.sizeDelta.y > 0f;

                internal void FitExit()
                {
                    if (outgoing != null && group != null && !HasAperture) Settle(group);
                }

                internal void Prepare()
                {
                    if (Source is UiStaggered)
                    {
                        var layout = view.Children[0];
                        var items = layout.Children;
                        var count = Math.Min(UiStaggerTiming.MaximumAnimatedChildren, items.Length);
                        seats = new TopiaForgeTransitionPaint[count];
                        for (var index = 0; index < count; index++) seats[index] = Wrap(layout, items[index]);
                        if (items.Length > count)
                        {
                            var rest = new TopiaForgeContainer[items.Length - count];
                            for (var index = count; index < items.Length; index++) rest[index - count] = items[index].Container;
                            seats[count - 1].Follow(rest);
                        }
                    }
                    else
                    {
                        seats = new[] { Wrap(view, view.Children[0]) };
                    }
                }

                private static TopiaForgeTransitionPaint Wrap(NativeNode parent, NativeNode child) =>
                    child.MotionPaint = TopiaForgeTransitionPaint.Wrap(parent.Container, child.Container);

                internal void Transfer(TopiaForgeTransitionGroup timeline, NativeMotionBinding old, UiNode priorRoot,
                    UiSurfaceArtwork? priorArtwork)
                {
                    if (Source is UiStaggered stagger && old.Source is UiStaggered priorStagger)
                    {
                        staggerState = old.staggerState;
                        if (!view.Container.Go.activeInHierarchy || !string.Equals(stagger.Key, priorStagger.Key, StringComparison.Ordinal)) return;
                        TransferStagger(timeline, old, priorStagger, stagger);
                        return;
                    }

                    if (Source is not UiAnimatedSwitcher current || old.Source is not UiAnimatedSwitcher) return;
                    var change = UiSwitcherChange.Between(priorRoot, current);
                    if (!HasAperture || !view.Container.Go.activeInHierarchy) return;
                    pendingEntry = change.Enters;
                    pendingCue = change.HasVisibleChange && current.Cue != null;
                    if (!change.HasVisibleChange)
                    {
                        if (seats.Length != 0 && old.seats.Length != 0)
                        {
                            var seat = seats[0];
                            if (old.seats[0].IsRunning && old.seats[0].VisibleCharacters.HasValue && current.Child is UiText text)
                                seat.PrepareText(text.Text);
                            timeline.Transfer(old.seats[0], seat);
                        }
                        if (!timeline.Reduced && old.outgoing is { IsRunning: true } previousExit)
                        {
                            previousExit.MoveOutgoing(view.Container);
                            outgoing = previousExit;
                            old.outgoing = null;
                        }
                        return;
                    }

                    if (timeline.Reduced || ExitPaint(old, priorRoot) is not { } previous || previous.IsWithinOutgoing()) return;
                    timeline.Finish(previous);
                    previous.MakeOutgoing(priorArtwork?.HoldForOutgoingPaint());
                    previous.MoveOutgoing(view.Container);
                    outgoing = previous;
                    pendingExit = true;
                }

                internal void Commit(TopiaForgeTransitionGroup timeline, Action<UiSoundRef>? play)
                {
                    group = timeline;
                    playCue = play;
                    if (!view.Container.Go.activeInHierarchy && Source is UiAnimatedSwitcher)
                    {
                        pendingEntry = pendingCue = false;
                        Settle(timeline);
                    }
                    visibility = view.Container.Go.AddComponent<UiMotionVisibility>();
                    visibility.Follow(Visible);
                }

                internal void Suspend()
                {
                    if (visibility != null) visibility.Follow(null);
                    playCue = null;
                    group = null;
                }

                internal void Settle(TopiaForgeTransitionGroup timeline)
                {
                    foreach (var seat in seats)
                        if (!seat.Inert) timeline.Finish(seat);
                    if (outgoing == null) return;
                    if (pendingExit)
                    {
                        pendingExit = false;
                        outgoing.RetireOutgoing();
                    }
                    else timeline.Finish(outgoing);
                    outgoing = null;
                }

                internal TopiaForgeTransitionPaint? ExitPaint(NativeMotionBinding old, UiNode priorRoot) =>
                    Source is UiAnimatedSwitcher { Exit: not UiTransition.None } current &&
                    HasAperture && old.seats.Length != 0 &&
                    old.Source is UiAnimatedSwitcher && UiSwitcherChange.Between(priorRoot, current).Exits &&
                    old.seats[0] is { IsDrawn: true, Inert: false } paint ? paint : null;

                private void TransferStagger(TopiaForgeTransitionGroup timeline, NativeMotionBinding old,
                    UiStaggered former, UiStaggered current)
                {
                    var oldItems = former.Child.Children;
                    var newItems = current.Child.Children;
                    for (var index = 0; index < seats.Length; index++)
                    {
                        var item = newItems[index];
                        var oldIndex = index;
                        if (item.Id is string id)
                        {
                            oldIndex = 0;
                            while (oldIndex < old.seats.Length &&
                                !string.Equals(oldItems[oldIndex].Id, id, StringComparison.Ordinal)) oldIndex++;
                        }
                        if (oldIndex < old.seats.Length && oldItems[oldIndex].GetType() == item.GetType() &&
                            (item.Id != null || oldItems[oldIndex].Id == null))
                            timeline.Transfer(old.seats[oldIndex], seats[index]);
                    }
                }

                private void Visible(bool shown)
                {
                    if (group == null) return;
                    if (!shown)
                    {
                        Settle(group);
                        return;
                    }

                    var theme = view.Container.ResolvedTheme.Descriptor ?? UiThemePackParser.Default;
                    if (Source is UiStaggered stagger)
                    {
                        if (!staggerState.TryStart(stagger.Key, visible: true)) return;
                        var plan = new UiTransitionPlan(stagger.Transition, entering: true, theme.Motion);
                        for (var index = 0; index < seats.Length; index++)
                            group.Start(seats[index], plan, UiStaggerTiming.DelayMs(index, stagger.IntervalMs));
                        return;
                    }

                    var switcher = (UiAnimatedSwitcher)Source;
                    if (pendingExit)
                    {
                        pendingExit = false;
                        group.Start(outgoing!, new UiTransitionPlan(switcher.Exit, entering: false, theme.Motion));
                    }
                    if (pendingEntry)
                    {
                        pendingEntry = false;
                        var textLength = switcher.Enter == UiTransition.Typewriter && switcher.Child is UiText text
                            ? seats[0].PrepareText(text.Text) : 0;
                        group.Start(seats[0], new UiTransitionPlan(switcher.Enter, entering: true, theme.Motion, textLength));
                    }
                    if (!pendingCue) return;
                    pendingCue = false;
                    playCue?.Invoke(switcher.Cue!);
                }
            }
        }
    }

    /// <summary>Observes a committed widget's real hierarchy visibility, including inactive tabs.</summary>
    internal sealed class UiMotionVisibility : MonoBehaviour
    {
        private Action<bool>? changed;

        internal void Follow(Action<bool>? callback)
        {
            changed = callback;
            if (gameObject.activeInHierarchy) changed?.Invoke(true);
        }

        private void OnEnable() => changed?.Invoke(true);
        private void OnDisable() => changed?.Invoke(false);
    }
}
