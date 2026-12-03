using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    /// <summary>Composes admitted view records into one viewer's local screen effect state.</summary>
    internal sealed partial class UiScreenEffects
    {
        internal const int MaximumLeases = 4_096;

        private readonly Dictionary<ulong, Lease> leases = new Dictionary<ulong, Lease>();
        private readonly int maximumLeases;
        private UiScreenEffectSettings settings = UiScreenEffectSettings.Default;
        private UiScreenLayerRamp vignette;
        private UiScreenLayerRamp tint;
        private UiScreenFadeRamp fade;
        private Lease? fadeWinner;
        private long now;
        private ulong order;

        internal UiScreenEffects(int maximumLeases = MaximumLeases)
        {
            if (maximumLeases < 1 || maximumLeases > MaximumLeases) throw new ArgumentOutOfRangeException(nameof(maximumLeases));
            this.maximumLeases = maximumLeases;
        }

        internal UiScreenEffectsFrame Current { get; private set; }
        internal int LeaseCount => leases.Count;
        internal bool NeedsTick => pendingFlashes.Count != 0 || activeFlashCount != 0 ||
            vignette.NeedsTick(now) || tint.NeedsTick(now) || fade.NeedsTick(now);

        internal bool IsActive(ulong leaseId) => leases.ContainsKey(leaseId);

        /// <summary>Accepts a record already scoped to this viewer by its authority and delivery path.</summary>
        internal bool TryAdd(ulong leaseId, UiScreenEffect effect, long nowMicros)
        {
            if (leaseId == 0 || effect == null) return false;
            if (leases.TryGetValue(leaseId, out var prior)) return SameEffect(prior.Effect, effect);
            ObserveTime(nowMicros);
            RetireFinishedFlashes();
            if (leases.Count == maximumLeases)
            {
                RefreshFrame();
                return false;
            }

            var lease = new Lease(leaseId, effect, now, ++order);
            leases.Add(leaseId, lease);
            if (effect.Kind == UiScreenEffectKind.Flash) lease.Waiting = pendingFlashes.AddLast(lease);
            else Recompose();
            RefreshFrame();
            return true;
        }

        internal bool Remove(ulong leaseId, long nowMicros)
        {
            if (!leases.TryGetValue(leaseId, out var lease)) return false;
            ObserveTime(nowMicros);
            leases.Remove(leaseId);
            CancelPendingFlash(lease);
            RetireFinishedFlashes();
            if (lease.Effect.Kind != UiScreenEffectKind.Flash) Recompose(lease);
            RefreshFrame();
            return true;
        }

        internal bool SetSettings(UiScreenEffectSettings value, long nowMicros)
        {
            ObserveTime(nowMicros);
            RetireFinishedFlashes();
            settings = value;
            ApplyFlashSettings();
            Recompose();
            return RefreshFrame();
        }

        internal bool Advance(long nowMicros)
        {
            var needsTick = NeedsTick;
            ObserveTime(nowMicros);
            if (!needsTick) return false;
            RetireFinishedFlashes();
            StartPendingFlashes();
            return RefreshFrame();
        }

        /// <summary>Clears a view projection and preserves the viewer's rolling flash budget.</summary>
        internal void Reset(long nowMicros)
        {
            ObserveTime(nowMicros);
            leases.Clear();
            ClearFlashes();
            vignette = default;
            tint = default;
            fade = default;
            fadeWinner = null;
            RefreshFrame();
        }

        private void Recompose(Lease? removed = null)
        {
            Lease? strongestVignette = null;
            Lease? latestTint = null;
            Lease? strongestFade = null;
            var desaturation = 0f;
            foreach (var lease in leases.Values)
            {
                switch (lease.Effect.Kind)
                {
                    case UiScreenEffectKind.Vignette:
                        if (Stronger(lease, strongestVignette)) strongestVignette = lease;
                        break;
                    case UiScreenEffectKind.Tint:
                        if (latestTint == null || lease.Order > latestTint.Order) latestTint = lease;
                        desaturation = Math.Max(desaturation, lease.Effect.Desaturation);
                        break;
                    case UiScreenEffectKind.Fade:
                        if (Stronger(lease, strongestFade)) strongestFade = lease;
                        break;
                }
            }

            var immediate = settings.ReducedMotion || settings.Mode == UiScreenEffectsMode.Off;
            vignette.Retarget(Target(strongestVignette), now, immediate);
            tint.Retarget(Target(latestTint, desaturation), now, immediate);
            var transition = removed != null && ReferenceEquals(removed, fadeWinner) ? removed : strongestFade;
            fade.Retarget(strongestFade?.Effect.Strength ?? 0f, now, transition?.Effect.DurationMs ?? 0);
            if (settings.ReducedMotion) fade.Settle();
            fadeWinner = strongestFade;
        }

        private UiScreenLayerTarget Target(Lease? lease, float desaturation = 0f) =>
            lease == null ? default : new UiScreenLayerTarget(lease.Effect, lease.IssuedAt, desaturation, settings);

        private bool RefreshFrame()
        {
            var frame = new UiScreenEffectsFrame(vignette.Sample(now), tint.Sample(now), tint.Desaturation(now),
                fade.Sample(now), flashesShown, flashesDropped);
            var changed = !Current.SameAs(frame);
            Current = frame;
            return RefreshFlashSamples() || changed;
        }

        private void ObserveTime(long nowMicros)
        {
            if (nowMicros < 0) throw new ArgumentOutOfRangeException(nameof(nowMicros));
            now = Math.Max(now, nowMicros);
        }

        private static bool Stronger(Lease candidate, Lease? current) => current == null ||
            candidate.Effect.Strength > current.Effect.Strength ||
            (candidate.Effect.Strength == current.Effect.Strength && candidate.Order > current.Order);

        private static bool SameEffect(UiScreenEffect first, UiScreenEffect second) =>
            first.Kind == second.Kind && first.Tone == second.Tone && first.Strength == second.Strength &&
            first.Desaturation == second.Desaturation && first.Pulse == second.Pulse && first.DurationMs == second.DurationMs;

        private sealed class Lease
        {
            internal Lease(ulong id, UiScreenEffect effect, long issuedAt, ulong order)
            {
                Id = id;
                Effect = effect;
                IssuedAt = issuedAt;
                Order = order;
            }

            internal ulong Id { get; }
            internal UiScreenEffect Effect { get; }
            internal long IssuedAt { get; }
            internal ulong Order { get; }
            internal LinkedListNode<Lease>? Waiting { get; set; }
        }
    }
}
