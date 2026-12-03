using System;

namespace TopiaForge.Mods
{
    internal enum UiSoundAdmissionResult
    {
        Accepted,
        Coalesced,
        RateLimited,
    }

    /// <summary>Applies a viewer's per-package cue budget and duplicate window to monotonic microseconds.</summary>
    internal sealed class UiSoundAdmission
    {
        internal const int PlaysPerSecond = 8;
        internal const int Burst = 16;
        internal const long DuplicateWindowMicros = 50_000;
        private const long PlayCredit = 1_000_000;
        private const long Capacity = PlayCredit * Burst;
        private readonly RecentCue[] recent = new RecentCue[Burst];
        private long credits = Capacity;
        private long observedAt;
        private int next;

        internal UiSoundAdmissionResult Inspect(UiSoundRef sound, long now)
        {
            now = Math.Max(observedAt, now);
            foreach (var cue in recent)
                if (now - cue.At < DuplicateWindowMicros && sound.Equals(cue.Sound))
                    return UiSoundAdmissionResult.Coalesced;

            var elapsed = Math.Min(now - observedAt, Capacity / PlaysPerSecond);
            credits = Math.Min(Capacity, credits + elapsed * PlaysPerSecond);
            observedAt = now;
            return credits >= PlayCredit ? UiSoundAdmissionResult.Accepted : UiSoundAdmissionResult.RateLimited;
        }

        internal void Commit(UiSoundRef sound)
        {
            credits -= PlayCredit;
            recent[next] = new RecentCue(sound, observedAt);
            next = (next + 1) % recent.Length;
        }

        private readonly struct RecentCue
        {
            internal RecentCue(UiSoundRef sound, long at) { Sound = sound; At = at; }
            internal UiSoundRef? Sound { get; }
            internal long At { get; }
        }
    }
}
