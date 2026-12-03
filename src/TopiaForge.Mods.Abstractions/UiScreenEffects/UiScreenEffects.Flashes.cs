using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    internal sealed partial class UiScreenEffects
    {
        internal const int MaximumFlashes = 3;
        private const long RollingWindowMicros = 1_000_000;
        private const long RiseMicros = 60_000;
        private const long FallMicros = 240_000;
        internal const long LogicalFlashMicros = RiseMicros + FallMicros;
        private const long WashMicros = 200_000;
        private const float DangerStrength = 0.25f;

        private readonly LinkedList<Lease> pendingFlashes = new LinkedList<Lease>();
        private readonly ActiveFlash[] activeFlashes = new ActiveFlash[MaximumFlashes];
        private readonly FlashStart[] starts = new FlashStart[MaximumFlashes];
        private readonly UiScreenFlashSample[] flashSamples = new UiScreenFlashSample[MaximumFlashes];
        private int activeFlashCount;
        private int startCount;
        private int flashSampleCount;
        private int flashesShown;
        private int flashesDropped;

        internal int ReadFlashes(Span<UiScreenFlashSample> destination)
        {
            if (destination.Length < flashSampleCount) throw new ArgumentException("The destination cannot hold the visible flashes.", nameof(destination));
            flashSamples.AsSpan(0, flashSampleCount).CopyTo(destination);
            return flashSampleCount;
        }

        internal UiScreenFlashSample StrongestFlash()
        {
            // Sample order follows accepted starts, including starts in the same frame.
            UiScreenFlashSample chosen = default;
            for (var index = 0; index < flashSampleCount; index++)
            {
                var sample = flashSamples[index];
                if (sample.Strength > 0f && sample.Strength >= chosen.Strength) chosen = sample;
            }
            return chosen;
        }

        private void StartPendingFlashes()
        {
            while (pendingFlashes.First is { } next)
            {
                var lease = next.Value;
                pendingFlashes.RemoveFirst();
                lease.Waiting = null;
                var danger = lease.Effect.Tone == UiTone.Danger;
                if (!AllowStart(danger))
                {
                    leases.Remove(lease.Id);
                    if (flashesDropped < int.MaxValue) flashesDropped++;
                    continue;
                }

                var strength = danger ? Math.Min(lease.Effect.Strength, DangerStrength) : lease.Effect.Strength;
                var visible = settings.ShowsFlashes && strength > 0f;
                if (visible && flashesShown < int.MaxValue) flashesShown++;
                activeFlashes[activeFlashCount++] = new ActiveFlash
                {
                    Lease = lease,
                    At = now,
                    Strength = strength,
                    Color = UiScreenEffectPalette.For(lease.Effect.Tone, flash: true),
                    Wash = settings.Wash,
                    Suppressed = !visible,
                };
            }
        }

        private bool AllowStart(bool danger)
        {
            var kept = 0;
            var hasDanger = false;
            for (var index = 0; index < startCount; index++)
            {
                var start = starts[index];
                if (now - start.At >= RollingWindowMicros) continue;
                starts[kept++] = start;
                hasDanger |= start.Danger;
            }
            startCount = kept;
            if (startCount == MaximumFlashes || (danger && hasDanger)) return false;
            starts[startCount++] = new FlashStart(now, danger);
            return true;
        }

        private void RetireFinishedFlashes()
        {
            var kept = 0;
            for (var index = 0; index < activeFlashCount; index++)
            {
                var flash = activeFlashes[index];
                if (now - flash.At < LogicalFlashMicros)
                {
                    activeFlashes[kept++] = flash;
                    continue;
                }
                if (leases.TryGetValue(flash.Lease.Id, out var live) && ReferenceEquals(live, flash.Lease))
                    leases.Remove(flash.Lease.Id);
            }
            Array.Clear(activeFlashes, kept, activeFlashCount - kept);
            activeFlashCount = kept;
        }

        private void CancelPendingFlash(Lease lease)
        {
            if (lease.Waiting == null) return;
            pendingFlashes.Remove(lease.Waiting);
            lease.Waiting = null;
        }

        private void ClearFlashes()
        {
            pendingFlashes.Clear();
            Array.Clear(activeFlashes, 0, activeFlashCount);
            activeFlashCount = 0;
        }

        private void ApplyFlashSettings()
        {
            for (var index = 0; index < activeFlashCount; index++)
            {
                ref var flash = ref activeFlashes[index];
                flash.Wash |= settings.Wash;
                flash.Suppressed |= !settings.ShowsFlashes;
            }
        }

        private bool RefreshFlashSamples()
        {
            var count = 0;
            var changed = false;
            for (var index = 0; index < activeFlashCount; index++)
            {
                ref readonly var flash = ref activeFlashes[index];
                var elapsed = now - flash.At;
                if (flash.Suppressed || (flash.Wash && elapsed >= WashMicros)) continue;
                var envelope = flash.Wash ? 0.5f : Envelope(elapsed);
                var sample = new UiScreenFlashSample(flash.Lease.Id, flash.Lease.Effect.Tone, flash.Color,
                    flash.Strength * settings.Strength * envelope);
                changed |= count >= flashSampleCount || !flashSamples[count].SameAs(sample);
                flashSamples[count++] = sample;
            }
            changed |= count != flashSampleCount;
            flashSampleCount = count;
            return changed;
        }

        private static float Envelope(long elapsed) =>
            elapsed < RiseMicros ? (float)elapsed / RiseMicros : 1f - (float)(elapsed - RiseMicros) / FallMicros;

        private struct ActiveFlash
        {
            internal Lease Lease;
            internal long At;
            internal UiScreenEffectColor Color;
            internal float Strength;
            internal bool Wash;
            internal bool Suppressed;
        }

        private readonly struct FlashStart
        {
            internal FlashStart(long at, bool danger)
            {
                At = at;
                Danger = danger;
            }
            internal long At { get; }
            internal bool Danger { get; }
        }
    }
}
