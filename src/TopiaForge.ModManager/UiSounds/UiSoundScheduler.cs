using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Schedules one viewer's admitted UI sounds on the presentation thread.</summary>
    internal sealed partial class UiSoundScheduler
    {
        internal const int MaximumVoices = 12;
        internal const int MaximumVoicesPerOwner = 4;
        internal const int PlaysPerSecond = UiSoundAdmission.PlaysPerSecond;
        internal const int Burst = UiSoundAdmission.Burst;
        internal const long LoadDeadlineMicros = 250_000;
        internal const long DuplicateWindowMicros = UiSoundAdmission.DuplicateWindowMicros;
        private const int MaximumWaitingPerOwner = Burst + (int)(PlaysPerSecond * LoadDeadlineMicros / 1_000_000L);
        private static readonly OperationResult<bool> Accepted = OperationResult<bool>.Success(true);
        private static readonly OperationResult<bool> RateLimited =
            OperationResult<bool>.Failure(ModErrorCode.RateLimited, "This package's UI sound rate limit was reached.");

        private readonly IUiSoundVoiceOutput output;
        private readonly Dictionary<string, PackageAudio> packages = new Dictionary<string, PackageAudio>(StringComparer.Ordinal);
        private readonly List<PendingCue> pending = new List<PendingCue>();
        private readonly PlayingVoice[] voices = new PlayingVoice[MaximumVoices];
        private UiSoundPreferences preferences = UiSoundPreferences.Default;
        private long now;
        private ulong started;

        internal UiSoundScheduler(IUiSoundVoiceOutput output) => this.output = output ?? throw new ArgumentNullException(nameof(output));

        internal long DroppedLate { get; private set; }
        internal long DroppedCapacity { get; private set; }
        internal long FailedPlayback { get; private set; }
        internal int PendingCount => pending.Count;
        internal int ActiveVoiceCount { get; private set; }

        /// <summary>Accepts an owner-scoped cue after the caller has resolved its exact admitted pack and entry.</summary>
        internal OperationResult<bool> Play(string ownerPackageId, UiSoundRef sound, UiSoundCategory category,
            float declaredVolume, string label, IUiSoundClipSource clip, long nowMicros) =>
            Admit(ownerPackageId, sound, category, declaredVolume, label, clip, null, null, nowMicros);

        internal OperationResult<bool> Play(string ownerPackageId, UiSoundRef sound, UiThemeSound entry,
            IModLifetime scope, Func<IUiSoundClipSource?> acquire, long nowMicros) =>
            Admit(ownerPackageId, sound, entry.Category, entry.Volume, entry.Label, null, acquire, scope, nowMicros);

        private OperationResult<bool> Admit(string ownerPackageId, UiSoundRef sound, UiSoundCategory category,
            float declaredVolume, string label, IUiSoundClipSource? clip, Func<IUiSoundClipSource?>? acquire,
            IModLifetime? scope, long nowMicros)
        {
            var at = ObserveTime(nowMicros);
            if (!packages.TryGetValue(ownerPackageId, out var package))
            {
                package = new PackageAudio();
                packages.Add(ownerPackageId, package);
            }

            var admission = package.Admission.Inspect(sound, at);
            if (admission == UiSoundAdmissionResult.Coalesced) return Accepted;
            if (admission == UiSoundAdmissionResult.RateLimited) return RateLimited;
            package.Admission.Commit(sound);

            Advance(at);
            clip ??= acquire?.Invoke();
            if (clip == null)
            {
                FailedPlayback++;
                return Accepted;
            }

            var cue = new PendingCue(package, scope, sound, category, declaredVolume, label, clip, at);
            switch (clip.State)
            {
                case UiSoundClipState.Ready:
                    Start(cue);
                    break;
                case UiSoundClipState.Loading:
                    if (package.Waiting == MaximumWaitingPerOwner) DroppedCapacity++;
                    else
                    {
                        package.Waiting++;
                        pending.Add(cue);
                    }
                    break;
                default:
                    FailedPlayback++;
                    break;
            }
            return Accepted;
        }

        internal void Tick(long nowMicros) => Advance(ObserveTime(nowMicros));

        internal void SetPreferences(UiSoundPreferences value)
        {
            preferences = value;
            if (!value.Captions) RemoveCaptions(null);
            if (ActiveVoiceCount == 0) return;
            for (var slot = 0; slot < voices.Length; slot++)
            {
                ref var voice = ref voices[slot];
                if (voice.Owner == null) continue;
                var gain = value.Gain(voice.Volume, voice.Category);
                if (gain == voice.Gain) continue;
                output.SetGain(slot, gain);
                voice.Gain = gain;
            }
        }

        internal void RemoveOwner(string ownerPackageId)
        {
            if (!packages.TryGetValue(ownerPackageId, out var owner)) return;
            packages.Remove(ownerPackageId);
            for (var index = pending.Count - 1; index >= 0; index--)
                if (ReferenceEquals(pending[index].Owner, owner)) RemovePending(index, owner);
            for (var slot = 0; slot < voices.Length; slot++)
                if (ReferenceEquals(voices[slot].Owner, owner)) ReleaseVoice(slot);
            RemoveCaptions(owner);
        }

        internal void RemoveScope(IModLifetime scope)
        {
            for (var index = pending.Count - 1; index >= 0; index--)
                if (ReferenceEquals(pending[index].Scope, scope)) RemovePending(index, pending[index].Owner);
            for (var slot = 0; slot < voices.Length; slot++)
                if (ReferenceEquals(voices[slot].Scope, scope)) ReleaseVoice(slot);
            for (var slot = 0; slot < captions.Length; slot++)
                if (ReferenceEquals(captions[slot].Scope, scope)) RemoveCaption(slot);
        }

        internal void Clear()
        {
            for (var slot = 0; slot < voices.Length; slot++)
                if (voices[slot].Owner != null) ReleaseVoice(slot);
            pending.Clear();
            packages.Clear();
            RemoveCaptions(null);
        }

        private void Advance(long at)
        {
            if (ActiveVoiceCount != 0)
                for (var slot = 0; slot < voices.Length; slot++)
                    if (voices[slot].Owner != null && (voices[slot].Scope?.IsStopping == true || !output.IsPlaying(slot)))
                        ReleaseVoice(slot);
            ExpireCaptions(at);
            for (var index = 0; index < pending.Count;)
            {
                var cue = pending[index];
                if (cue.Scope?.IsStopping == true)
                {
                    RemovePending(index, cue.Owner);
                    continue;
                }
                if (at - cue.AdmittedAt > LoadDeadlineMicros)
                {
                    RemovePending(index, cue.Owner);
                    DroppedLate++;
                    continue;
                }
                var state = cue.Source.State;
                if (state == UiSoundClipState.Loading)
                {
                    index++;
                    continue;
                }
                RemovePending(index, cue.Owner);
                if (state == UiSoundClipState.Ready) Start(cue);
                else FailedPlayback++;
            }
        }

        private void Start(in PendingCue cue)
        {
            var slot = ChooseVoice(cue.Owner, cue.Category);
            if (slot < 0)
            {
                DroppedCapacity++;
                return;
            }
            var gain = preferences.Gain(cue.Volume, cue.Category);
            if (!output.TryPlay(slot, cue.Source, gain))
            {
                FailedPlayback++;
                return;
            }
            if (voices[slot].Owner == null) ActiveVoiceCount++;
            voices[slot] = new PlayingVoice
            {
                Owner = cue.Owner,
                Scope = cue.Scope,
                Category = cue.Category,
                Volume = cue.Volume,
                Gain = gain,
                Started = ++started,
            };
            if (preferences.Captions) ShowCaption(cue);
        }

        private int ChooseVoice(PackageAudio owner, UiSoundCategory requested)
        {
            var ownerVoices = 0;
            var free = -1;
            for (var slot = 0; slot < voices.Length; slot++)
            {
                var activeOwner = voices[slot].Owner;
                if (activeOwner == null)
                {
                    if (free < 0) free = slot;
                }
                else if (ReferenceEquals(activeOwner, owner)) ownerVoices++;
            }

            var onlyOwner = ownerVoices >= MaximumVoicesPerOwner;
            if (!onlyOwner && free >= 0) return free;
            var oldest = -1;
            for (var slot = 0; slot < voices.Length; slot++)
            {
                ref readonly var voice = ref voices[slot];
                if (voice.Owner == null || (onlyOwner && !ReferenceEquals(voice.Owner, owner)) ||
                    voice.Category == UiSoundCategory.Alert || voice.Category > requested) continue;
                if (oldest < 0 || voice.Category < voices[oldest].Category ||
                    (voice.Category == voices[oldest].Category && voice.Started < voices[oldest].Started))
                    oldest = slot;
            }
            return oldest;
        }

        private void RemovePending(int index, PackageAudio owner)
        {
            pending.RemoveAt(index);
            owner.Waiting--;
        }

        private void ReleaseVoice(int slot)
        {
            output.Stop(slot);
            voices[slot] = default;
            ActiveVoiceCount--;
        }

        private long ObserveTime(long nowMicros)
        {
            if (nowMicros < 0) throw new ArgumentOutOfRangeException(nameof(nowMicros));
            now = Math.Max(now, nowMicros);
            return now;
        }

        private sealed class PackageAudio
        {
            internal UiSoundAdmission Admission { get; } = new UiSoundAdmission();
            internal int Waiting { get; set; }
        }

        private readonly struct PendingCue
        {
            internal PendingCue(PackageAudio owner, IModLifetime? scope, UiSoundRef sound, UiSoundCategory category,
                float volume, string label, IUiSoundClipSource source, long admittedAt)
            {
                Owner = owner;
                Scope = scope;
                Sound = sound;
                Category = category;
                Volume = volume;
                Label = label;
                Source = source;
                AdmittedAt = admittedAt;
            }

            internal PackageAudio Owner { get; }
            internal IModLifetime? Scope { get; }
            internal UiSoundRef Sound { get; }
            internal UiSoundCategory Category { get; }
            internal float Volume { get; }
            internal string Label { get; }
            internal IUiSoundClipSource Source { get; }
            internal long AdmittedAt { get; }
        }

        private struct PlayingVoice
        {
            internal PackageAudio? Owner;
            internal IModLifetime? Scope;
            internal UiSoundCategory Category;
            internal float Volume;
            internal float Gain;
            internal ulong Started;
        }
    }
}
