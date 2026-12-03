using System;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal readonly struct NametagSightTarget
    {
        internal NametagSightTarget(object identity, Vec3 head, IEntity? avatar)
        {
            Identity = identity;
            Head = head;
            Avatar = avatar;
        }

        internal object? Identity { get; }
        internal Vec3 Head { get; }
        internal IEntity? Avatar { get; }
    }

    /// <summary>Rotates completed sight samples through one viewer's pooled name tags.</summary>
    internal sealed class NametagSightSchedule
    {
        private const long MinimumIntervalMicros = 100_000;
        private const int MaximumCasts = 8;
        private readonly UnityNametagSight sight = new UnityNametagSight();
        private readonly int[] slots;
        private readonly History[] history;
        private int next;
        private int frame = -1;
        private int remaining;

        internal NametagSightSchedule(int capacity)
        {
            slots = new int[capacity];
            // Keep the cooldown of a recently absent avatar while its slot is reassigned.
            history = new History[2 * capacity];
            Array.Fill(slots, -1);
        }

        internal void Update(ReadOnlySpan<NametagSightTarget> targets, Vec3 camera, Transform? viewer,
            int frameNumber, double now, float fadeSeconds)
        {
            if (frame != frameNumber)
            {
                frame = frameNumber;
                remaining = MaximumCasts;
            }

            var micros = ToMicros(now);
            Bind(targets, micros);
            var first = next;
            for (var offset = 0; offset < slots.Length && remaining >= 2; offset++)
            {
                var slot = (first + offset) % slots.Length;
                if (slots[slot] < 0) continue;
                ref var entry = ref history[slots[slot]];
                if (micros < entry.Due) continue;

                var target = targets[slot];
                remaining -= 2;
                var clear = sight.HasSight(camera, target.Head, viewer, UnityNametagSight.ColliderRoot(target.Avatar), out var used);
                remaining += 2 - used;
                entry.Due = micros + MinimumIntervalMicros;
                entry.Visibility.Observe(clear);
                next = (slot + 1) % slots.Length;
            }

            foreach (var index in slots)
                if (index >= 0) history[index].Visibility.Advance(now, fadeSeconds);
        }

        internal float Opacity(int slot, object? identity)
        {
            var index = slots[slot];
            return index >= 0 && ReferenceEquals(history[index].Identity, identity)
                ? history[index].Visibility.Opacity : 0f;
        }

        internal void Revoke(double now)
        {
            Array.Fill(slots, -1);
            foreach (ref var entry in history.AsSpan()) entry.Bound = false;
            RetireUnbound(ToMicros(now));
        }

        private void Bind(ReadOnlySpan<NametagSightTarget> targets, long now)
        {
            foreach (ref var entry in history.AsSpan()) entry.Bound = false;
            for (var slot = 0; slot < slots.Length; slot++)
            {
                var identity = targets[slot].Identity;
                var index = slots[slot];
                if (identity == null) index = -1;
                else if (index < 0 || !ReferenceEquals(history[index].Identity, identity)) index = Find(identity);
                slots[slot] = index;
                if (index >= 0) history[index].Bound = true;
            }

            RetireUnbound(now);
            var available = 0;
            for (var slot = 0; slot < slots.Length; slot++)
            {
                if (slots[slot] >= 0 || targets[slot].Identity == null) continue;
                while (available < history.Length && history[available].Identity != null) available++;
                if (available == history.Length) break;
                history[available].Identity = targets[slot].Identity;
                history[available].Bound = true;
                slots[slot] = available++;
            }
        }

        private int Find(object identity)
        {
            for (var index = 0; index < history.Length; index++)
                if (ReferenceEquals(history[index].Identity, identity)) return index;
            return -1;
        }

        private void RetireUnbound(long now)
        {
            foreach (ref var entry in history.AsSpan())
            {
                if (entry.Bound || entry.Identity == null) continue;
                if (now >= entry.Due) entry = default;
                else entry.Visibility = default;
            }
        }

        private static long ToMicros(double seconds) => (long)Math.Round(seconds * 1_000_000d);

        private struct History
        {
            internal object? Identity;
            internal long Due;
            internal bool Bound;
            internal NametagSightVisibility Visibility;
        }
    }
}
