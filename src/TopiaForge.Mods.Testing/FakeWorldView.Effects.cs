using System;
using System.Collections.Generic;
using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeWorldView
    {
        private readonly Dictionary<string, EffectViewer> effectViewers = new Dictionary<string, EffectViewer>(StringComparer.Ordinal);
        private long effectTime;
        private event Action<long>? EffectTimeAdvanced;

        /// <inheritdoc/>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public OperationResult<IViewLease> Effect(UiScreenEffect effect) => controls.Effect(effect);

        /// <summary>Gets the resolved effect state of the addressed simulated viewer.</summary>
        /// <exception cref="ArgumentException">The viewer identifier is invalid.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public FakeScreenEffectState GetEffects(ParticipantId viewer)
        {
            if (!viewer.IsValid) throw new ArgumentException("A viewer is required.", nameof(viewer));
            if (!IsAvailable) return new FakeScreenEffectState(default);
            return new FakeScreenEffectState(EffectViewerFor(viewer.Value!).State.Current);
        }

        private void ConfigureEffects()
        {
            EffectViewerFor("local");
            leases.ConfigureEffects(AdmitEffect, effect =>
            {
                foreach (var viewer in effectViewers.Values)
                    if (effect.Addresses(viewer.Id)) viewer.Add(effect);
            }, effect =>
            {
                foreach (var viewer in effectViewers.Values) viewer.Remove(effect);
            });
        }

        private OperationResult<WorldEffectAudience> AdmitEffect(string? owner, string? player, UiScreenEffect effect)
        {
            var recipients = effect.Kind == UiScreenEffectKind.Flash ? new List<WorldFlashViewer>() : null;
            foreach (var viewer in effectViewers.Values)
            {
                if (player != null && viewer.Id != player) continue;
                if (!viewer.SupportsEffects)
                    return OperationResult<WorldEffectAudience>.Failure(ModErrorCode.Unavailable,
                        "Every addressed player must support screen effects.");
                recipients?.Add(new WorldFlashViewer(viewer.Id));
            }
            return OperationResult<WorldEffectAudience>.Success(new WorldEffectAudience(1, null, recipients?.ToArray()));
        }

        private EffectViewer EffectViewerFor(string id)
        {
            if (effectViewers.TryGetValue(id, out var existing)) return existing;
            var viewer = new EffectViewer(this, id);
            effectViewers.Add(id, viewer);
            viewer.Reset();
            return viewer;
        }

        internal void FollowEffectViewer(ParticipantId id, FakeUiService service, Func<int> version) =>
            EffectViewerFor(id.Value!).Follow(service, version);

        internal void ForgetEffectViewer(ParticipantId id)
        {
            if (!effectViewers.TryGetValue(id.Value!, out var viewer)) return;
            effectViewers.Remove(id.Value!);
            viewer.Unfollow();
        }

        private void DisconnectEffectViewers()
        {
            foreach (var viewer in effectViewers.Values) viewer.Unfollow();
            effectViewers.Clear();
            EffectTimeAdvanced = null;
        }

        private void AdvanceEffectTime(long at)
        {
            effectTime = Math.Max(effectTime, at);
            leases.AdvanceEffectLeases(effectTime);
            EffectTimeAdvanced?.Invoke(effectTime);
        }

        private sealed class EffectViewer
        {
            private readonly FakeWorldView owner;
            private FakeUiService? ui;
            private Func<int>? version;
            private long worldClockOffset;

            internal EffectViewer(FakeWorldView owner, string id) { this.owner = owner; Id = id; }
            internal string Id { get; }
            internal UiScreenEffects State { get; } = new UiScreenEffects();
            internal bool SupportsEffects => Id == "local" || version == null || version() >= UiWireCodec.PolishContractVersion;
            private long Now => ui == null ? owner.effectTime : checked(ui.MotionTime * 1_000L);

            internal void Follow(FakeUiService service, Func<int> contractVersion)
            {
                Unfollow();
                ui = service;
                version = contractVersion;
                worldClockOffset = owner.effectTime - checked(ui.MotionTime * 1_000L);
                ui.MotionAdvanced += Advance;
                ui.PlayerSettingsChanged += SettingsChanged;
                SettingsChanged();
                Reset();
            }

            internal void Unfollow()
            {
                if (ui == null) return;
                ui.MotionAdvanced -= Advance;
                ui.PlayerSettingsChanged -= SettingsChanged;
                ui = null;
                version = null;
            }

            internal void Reset()
            {
                State.Reset(Now);
                if (!SupportsEffects) return;
                foreach (var effect in owner.leases.Effects)
                    if (!effect.IsFlash && effect.Addresses(Id)) Add(effect);
            }

            internal void Add(HostedWorldEffect effect)
            {
                if (!State.TryAdd((ulong)effect.Id, effect.Effect, Now))
                    throw new InvalidOperationException("The fake viewer could not admit the screen effect.");
            }

            internal void Remove(HostedWorldEffect effect) => State.Remove((ulong)effect.Id, Now);

            private void SettingsChanged()
            {
                var settings = ui!.PlayerSettings;
                State.SetSettings(new UiScreenEffectSettings((UiScreenEffectsMode)settings.ScreenEffects,
                    settings.Flashing, settings.EffectStrength, settings.ReducedMotion), Now);
            }

            private void Advance(long previous, long next)
            {
                var start = checked(previous * 1_000L);
                var end = checked(next * 1_000L);
                owner.AdvanceEffectTime(checked(start + worldClockOffset));
                State.Advance(start);
                State.Advance(end);
                owner.AdvanceEffectTime(checked(end + worldClockOffset));
            }
        }

        private sealed partial class Scoped
        {
            public OperationResult<IViewLease> Effect(UiScreenEffect effect) => !shadow ? controls.Effect(effect) :
                effect == null ? OperationResult<IViewLease>.Failure(ModErrorCode.InvalidArgument, "An effect is required.") :
                Shadow(effect.Kind == UiScreenEffectKind.Flash);

            public OperationResult<bool> CheckEffect(UiScreenEffect effect) => !shadow ? ViewEffectAdmission.Check(controls, effect) :
                lifetime.IsStopping || !owner.IsAvailable
                    ? OperationResult<bool>.Failure(ModErrorCode.Cancelled, "The view's scope or world is stopping.")
                    : ViewEffectAdmission.Allowed;
        }
    }

    /// <summary>The resolved screen effects for one simulated viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class FakeScreenEffectState
    {
        private readonly UiScreenEffectsFrame frame;
        internal FakeScreenEffectState(UiScreenEffectsFrame frame) => this.frame = frame;

        /// <summary>Gets the winning vignette tone, if present.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public UiTone? VignetteTone => frame.Vignette.Tone;
        /// <summary>Gets the currently sampled vignette strength.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public float VignetteStrength => frame.Vignette.Strength;
        /// <summary>Gets whether the visible vignette is pulsing.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public bool VignettePulse => frame.Vignette.Pulse;
        /// <summary>Gets the latest live tint tone, if present.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public UiTone? TintTone => frame.Tint.Tone;
        /// <summary>Gets the currently sampled tint strength.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public float TintStrength => frame.Tint.Strength;
        /// <summary>Gets the currently sampled desaturation.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public float Desaturation => frame.Desaturation;
        /// <summary>Gets the current opacity of the held fade.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public float FadeOpacity => frame.FadeOpacity;
        /// <summary>Gets the number of eligible visible flash starts for this viewer.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public int FlashesShown => frame.FlashesShown;
        /// <summary>Gets the number of flash starts suppressed by this viewer's rolling cap.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)] public int FlashesDropped => frame.FlashesDropped;
    }
}
