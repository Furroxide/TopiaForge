using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService : IUiSoundService
    {
        private static readonly OperationResult<bool> SoundStopped = OperationResult<bool>.Failure(
            ModErrorCode.Cancelled, "The UI sound scope is stopping.");
        private static readonly OperationResult<bool> SoundMissing = OperationResult<bool>.Failure(
            ModErrorCode.NotFound, "This fake package does not declare the requested UI sound.");
        private static readonly OperationResult<bool> SoundForeign = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "The UI sound reference belongs to another package descriptor.");
        private static readonly OperationResult<bool> SoundThrottled = OperationResult<bool>.Failure(
            ModErrorCode.RateLimited, "This player's UI sound limit was reached.");
        private FakeSoundViewer soundViewer = new FakeSoundViewer();

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public IUiSoundService Sounds => this;

        /// <summary>Gets the sounds that began on this fake viewer, in playback order.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public IReadOnlyList<FakePlayedSound> PlayedSounds
        {
            get
            {
                gameThread.AssertCurrent();
                AdvanceStingers();
                return soundViewer.History;
            }
        }

        OperationResult<bool> IUiSoundService.Play(UiSoundRef sound) => PlayLocalSound(sound, "play");

        Task<OperationResult<bool>> IUiSoundService.PreloadAsync(UiSoundRef sound, CancellationToken cancellationToken)
        {
            gameThread.AssertCurrent();
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            if (cancellationToken.IsCancellationRequested || lifetime.IsStopping) return Task.FromResult(SoundStopped);
            return Task.FromResult(ResolveSound(sound, out _, out _));
        }

        internal OperationResult<bool> ShowTargetedSound(FakeUiService author, UiSoundRef sound, string target)
        {
            gameThread.AssertCurrent();
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            if (lifetime.IsStopping || author.lifetime.IsStopping) return SoundStopped;
            var resolved = author.ResolveSound(sound, out var pack, out _);
            if (!resolved.Succeeded) return resolved;

            var exact = sound.DescriptorDigest.IsEmpty ? new UiSoundRef(sound.PackId, sound.SoundId, pack!.Digest.Span) : sound;
            return ResolveSound(exact, out _, out var entry).Succeeded
                ? PlaySound(author.themeScope.Package, exact, entry!, "player:" + target)
                : FakeUiThemePackage.Success;
        }

        internal OperationResult<bool> PlayLocalSound(UiSoundRef sound, string source)
        {
            gameThread.AssertCurrent();
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            if (lifetime.IsStopping) return SoundStopped;
            var resolved = ResolveSound(sound, out _, out var entry);
            return resolved.Succeeded ? PlaySound(themeScope.Package, sound, entry!, source) : resolved;
        }

        private OperationResult<bool> ResolveSound(UiSoundRef sound, out UiThemeDescriptor? pack, out UiThemeSound? entry)
        {
            pack = themeScope.Package.DescriptorForWire(themeScope, new UiThemeRef(sound.PackId));
            entry = null;
            if (!sound.DescriptorDigest.IsEmpty && (pack == null || !sound.DescriptorDigest.Span.SequenceEqual(pack.Digest.Span))) return SoundForeign;
            entry = pack?.FindSound(sound.SoundId);
            return entry == null ? SoundMissing : FakeUiThemePackage.Success;
        }

        private OperationResult<bool> PlaySound(FakeUiThemePackage owner, UiSoundRef sound, UiThemeSound entry, string source)
        {
            var view = soundViewer;
            var now = MotionTime * 1000L;
            var budget = view.ForPackage(owner);
            var admitted = budget.Inspect(sound, now);
            if (admitted == UiSoundAdmissionResult.Coalesced) return FakeUiThemePackage.Success;
            if (admitted == UiSoundAdmissionResult.RateLimited) return SoundThrottled;
            budget.Commit(sound);

            var settings = view.Settings;
            var categoryGain = entry.Category switch
            {
                UiSoundCategory.Feedback => settings.Feedback,
                UiSoundCategory.Notification => settings.Notification,
                _ => settings.Alert,
            };
            (view.Played ??= new List<FakePlayedSound>()).Add(new FakePlayedSound(sound, entry, source,
                settings.UiVolume * entry.Volume * categoryGain > 0f));
            if (settings.SoundCaptions) view.ShowCaption(owner, sound, entry.Label, MotionTime);
            return FakeUiThemePackage.Success;
        }

        private void PlayStingerCue(FakeStinger shown)
        {
            var pack = shown.Declared;
            var entry = pack?.FindStingerSound(shown.Request);
            if (pack == null || entry == null) return;
            var sound = new UiSoundRef(pack.Id, entry.Id, pack.Digest.Span);
            if (ResolveSound(sound, out _, out var exact).Succeeded)
                PlaySound(themeScope.Package, sound, exact!, "stinger:" + (shown.Request.Style?.Id ?? "default"));
        }

        private sealed partial class FakeSoundViewer
        {
            private readonly Dictionary<FakeUiThemePackage, UiSoundAdmission> budgets =
                new Dictionary<FakeUiThemePackage, UiSoundAdmission>();
            private IReadOnlyList<FakePlayedSound>? history;
            internal FakeUiPlayerSettings Settings = FakeUiPlayerSettings.Defaults;
            internal Action? SettingsChanged;
            internal List<FakePlayedSound>? Played;
            internal IReadOnlyList<FakePlayedSound> History => Played == null ? Array.Empty<FakePlayedSound>() : history ??= Played.AsReadOnly();

            internal UiSoundAdmission ForPackage(FakeUiThemePackage owner)
            {
                if (!budgets.TryGetValue(owner, out var budget)) budgets.Add(owner, budget = new UiSoundAdmission());
                return budget;
            }
        }
    }
}
