using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>One bounded, viewer-local set of composited transitions for a surface.</summary>
    internal sealed class TopiaForgeTransitionGroup : TopiaForgeTweenGroup
    {
        private readonly UiHost host;
        private readonly Slot[] slots = new Slot[UiTransitionPlan.MaximumConcurrentTransitions];
        private readonly List<Slot> waiting = new List<Slot>();
        private int activeCount;
        private double now;
        private bool settling;

        internal TopiaForgeTransitionGroup(UiHost host) => this.host = host;

        internal int Count => activeCount + waiting.Count;
        internal bool Reduced => host.EffectiveReducedMotion || !(host.EffectiveMotion > 0f);

        // The admitted tree reserves its delayed seats before any visibility callback can start them.
        internal void ReserveWaiting(int count)
        {
            if (count > waiting.Capacity) waiting.Capacity = Math.Min(count, UiLayoutTree.MaximumNodes);
        }

        internal void Start(TopiaForgeTransitionTarget target, in UiTransitionPlan plan, float delayMs = 0f)
        {
            Cancel(target);
            var slot = new Slot(target, plan, now + Math.Max(0f, delayMs));
            if (settling || Reduced)
            {
                Complete(slot);
                return;
            }

            if (delayMs <= 0f)
            {
                Begin(slot, host.EffectiveMotion);
                return;
            }

            Queue(slot);
            TopiaForgeTween.Attach(this);
            target.Apply(UiTransitionSample.PendingEntrance);
        }

        internal bool Transfer(TopiaForgeTransitionTarget from, TopiaForgeTransitionTarget to)
        {
            var index = ActiveIndex(from);
            if (index >= 0)
            {
                slots[index] = slots[index].Retarget(to);
                SampleActive(index, Reduced, host.EffectiveMotion);
                return true;
            }

            index = WaitingIndex(from);
            if (index < 0) return false;
            waiting[index] = waiting[index].Retarget(to);
            if (Reduced) Complete(TakeWaiting(index));
            else to.Apply(UiTransitionSample.PendingEntrance);
            return true;
        }

        internal void Finish(TopiaForgeTransitionTarget target)
        {
            var index = ActiveIndex(target);
            if (index >= 0) { SampleActive(index, reduced: true, intensity: 0f); return; }
            index = WaitingIndex(target);
            if (index >= 0) Complete(TakeWaiting(index));
        }

        internal void Cancel(TopiaForgeTransitionTarget target)
        {
            var index = ActiveIndex(target);
            if (index >= 0) { ReleaseActive(index); return; }
            index = WaitingIndex(target);
            if (index >= 0) TakeWaiting(index);
        }

        internal override void Advance(float unscaledDelta)
        {
            if (Reduced) { Settle(); return; }
            var intensity = host.EffectiveMotion;
            var end = now + Math.Max(0f, unscaledDelta) * 1000f;

            // Visit crossed onsets in order. A revealed seat can synchronously start its nested stagger.
            while (waiting.Count != 0 && waiting[0].StartsAt <= end)
            {
                now = waiting[0].StartsAt;
                for (var index = 0; index < slots.Length; index++)
                    if (slots[index].Target != null && now - slots[index].StartsAt >= slots[index].Plan.DurationMs)
                        SampleActive(index, reduced: false, intensity);

                while (waiting.Count != 0 && waiting[0].StartsAt <= now)
                    Begin(TakeWaiting(0), intensity);
            }

            now = end;
            for (var index = 0; index < slots.Length; index++)
                if (slots[index].Target != null) SampleActive(index, reduced: false, intensity);
        }

        internal override void Settle()
        {
            if (settling) return;
            settling = true;
            try
            {
                for (var index = 0; index < slots.Length; index++)
                    if (slots[index].Target != null) SampleActive(index, reduced: true, intensity: 0f);
                while (waiting.Count != 0) Complete(TakeWaiting(0));
            }
            finally { settling = false; }
        }

        private void Begin(in Slot slot, float intensity)
        {
            if (slot.Plan.DurationMs <= 0f || activeCount == slots.Length)
            {
                Complete(slot);
                return;
            }

            for (var index = 0; index < slots.Length; index++)
            {
                if (slots[index].Target != null) continue;
                slots[index] = slot;
                activeCount++;
                TopiaForgeTween.Attach(this);
                SampleActive(index, reduced: false, intensity);
                return;
            }
        }

        private void Queue(in Slot slot)
        {
            if (waiting.Count == UiLayoutTree.MaximumNodes)
                throw new InvalidOperationException("The motion schedule exceeds the admitted layout size.");
            // Insert after equal onsets to preserve source order.
            var index = waiting.Count;
            while (index > 0 && waiting[index - 1].StartsAt > slot.StartsAt) index--;
            waiting.Insert(index, slot);
        }

        private int ActiveIndex(TopiaForgeTransitionTarget target)
        {
            for (var index = 0; index < slots.Length; index++)
                if (ReferenceEquals(slots[index].Target, target)) return index;
            return -1;
        }

        private int WaitingIndex(TopiaForgeTransitionTarget target)
        {
            for (var index = 0; index < waiting.Count; index++)
                if (ReferenceEquals(waiting[index].Target, target)) return index;
            return -1;
        }

        private Slot TakeWaiting(int index)
        {
            var slot = waiting[index];
            waiting.RemoveAt(index);
            DetachWhenIdle();
            return slot;
        }

        private void SampleActive(int index, bool reduced, float intensity)
        {
            var slot = slots[index];
            var target = slot.Target!;
            var sample = slot.Plan.Sample((float)(now - slot.StartsAt), reduced, intensity);
            if (sample.IsComplete) ReleaseActive(index);
            target.Apply(sample);
            if (sample.IsComplete) target.Complete();
        }

        private static void Complete(in Slot slot)
        {
            var target = slot.Target!;
            target.Apply(slot.Plan.Sample(0f, reducedMotion: true, intensity: 0f));
            target.Complete();
        }

        private void ReleaseActive(int index)
        {
            slots[index] = default;
            activeCount--;
            DetachWhenIdle();
        }

        private void DetachWhenIdle()
        {
            if (Count == 0) TopiaForgeTween.Detach(this);
        }

        private readonly struct Slot
        {
            internal Slot(TopiaForgeTransitionTarget target, UiTransitionPlan plan, double startsAt)
            { Target = target; Plan = plan; StartsAt = startsAt; }

            internal TopiaForgeTransitionTarget? Target { get; }
            internal UiTransitionPlan Plan { get; }
            internal double StartsAt { get; }
            internal Slot Retarget(TopiaForgeTransitionTarget target) => new Slot(target, Plan, StartsAt);
        }
    }

    internal interface TopiaForgeTransitionTarget
    {
        void Apply(in UiTransitionSample sample);
        void Complete();
    }
}
