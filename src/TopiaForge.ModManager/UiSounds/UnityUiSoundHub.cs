using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Owns the one local viewer's playback slots and independent sound-caption views.</summary>
    internal sealed class UnityUiSoundHub : IDisposable
    {
        private readonly IHostDispatcher dispatcher;
        private readonly UiSoundPlayerSettings settings;
        private readonly UnityUiSoundOutput output = new UnityUiSoundOutput();
        private readonly UiSoundScheduler scheduler;
        private readonly Dictionary<string, IModLifetime> owners = new Dictionary<string, IModLifetime>(StringComparer.Ordinal);
        private readonly string?[] captions = new string?[TopiaForgeToasts.MaximumSoundCaptions];
        private ulong presentedRevision;
        private bool disposed;

        internal UnityUiSoundHub(IHostDispatcher dispatcher, UiSoundPlayerSettings settings)
        {
            this.dispatcher = dispatcher;
            this.settings = settings;
            scheduler = new UiSoundScheduler(output);
            scheduler.SetPreferences(settings.Current);
            settings.Changed += ChangePreferences;
        }

        internal long DroppedLate => scheduler.DroppedLate;

        internal void BuildSettings(TopiaForgeContainer content) => UiSoundSettingsView.Build(content, settings);

        internal static readonly OperationResult<bool> Stopped =
            OperationResult<bool>.Failure(ModErrorCode.Cancelled, "The UI sound scope is stopping.");

        internal OperationResult<bool> Play(string owner, IModLifetime scope, UiSoundRef sound, UiThemeSound entry,
            UnityUiSoundAcquisitions acquisitions)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed || scope.IsStopping) return Stopped;
            var accepted = scheduler.Play(owner, sound, entry, scope, Acquire, Now);
            PresentCaptions();
            return accepted;

            IUiSoundClipSource? Acquire() => acquisitions.Play(scope, entry).Value;
        }

        internal void Tick()
        {
            if (disposed) return;
            scheduler.Tick(Now);
            PresentCaptions();
        }

        internal void Retire(IModLifetime scope)
        {
            if (!dispatcher.IsCurrent)
            {
                dispatcher.Post(() => Retire(scope));
                return;
            }
            if (disposed) return;
            scheduler.RemoveScope(scope);
            PresentCaptions();
        }

        internal void RegisterPackage(string owner, IModLifetime package)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed || package.IsStopping) return;
            if (owners.TryGetValue(owner, out var former))
            {
                if (ReferenceEquals(former, package) || !former.IsStopping) return;
                RetirePackage(owner, former);
            }

            owners.Add(owner, package);
            package.Track(package.StoppingToken.Register(() => RetirePackage(owner, package)));
        }

        private void RetirePackage(string owner, IModLifetime package)
        {
            if (!dispatcher.IsCurrent)
            {
                dispatcher.Post(() => RetirePackage(owner, package));
                return;
            }
            if (disposed || !owners.TryGetValue(owner, out var exact) || !ReferenceEquals(exact, package)) return;
            owners.Remove(owner);
            scheduler.RemoveOwner(owner);
            PresentCaptions();
        }

        private void ChangePreferences(UiSoundPreferences value)
        {
            if (disposed) return;
            scheduler.SetPreferences(value);
            PresentCaptions();
        }

        private void PresentCaptions()
        {
            if (presentedRevision == scheduler.CaptionRevision) return;
            presentedRevision = scheduler.CaptionRevision;
            var overflow = scheduler.CaptionOverflow;
            for (var slot = 0; slot < captions.Length; slot++)
            {
                if (!scheduler.TryGetCaption(slot, out var value))
                {
                    captions[slot] = null;
                    continue;
                }
                var text = value.Repetitions == 1 ? "♪ " + value.Label
                    : "♪ " + value.Label + " ×" + value.Repetitions.ToString(CultureInfo.InvariantCulture);
                if (overflow > 0)
                {
                    text += " +" + overflow.ToString(CultureInfo.InvariantCulture);
                    overflow = 0;
                }
                captions[slot] = text;
            }
            TopiaForgeToasts.SetSoundCaptions(captions);
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (disposed) return;
            disposed = true;
            settings.Changed -= ChangePreferences;
            owners.Clear();
            scheduler.Clear();
            PresentCaptions();
            output.Dispose();
        }

        private static long Now => (long)(Math.Max(0d, Time.realtimeSinceStartupAsDouble) * 1_000_000d);
    }
}
