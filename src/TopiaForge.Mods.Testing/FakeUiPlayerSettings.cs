using System;

namespace TopiaForge.Mods.Testing
{
    /// <summary>Identifies the simulated viewer's screen-effect mode.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public enum FakeScreenEffectsMode
    {
        /// <summary>Applies the authored effect strengths and motion.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Full = 0,

        /// <summary>Reduces strengths and replaces flashing with a steady wash.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Reduced = 1,

        /// <summary>Suppresses the optional screen effects while keeping gameplay fades.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Off = 2,
    }

    /// <summary>The viewer preferences used by deterministic UI and world-view captures.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class FakeUiPlayerSettings
    {
        internal static readonly FakeUiPlayerSettings Defaults = new FakeUiPlayerSettings();

        /// <summary>Creates a bounded snapshot of the simulated viewer's preferences.</summary>
        /// <param name="uiVolume">The overall UI cue gain from zero to one.</param>
        /// <param name="feedback">The feedback gain from zero to one.</param>
        /// <param name="notification">The notification gain from zero to one.</param>
        /// <param name="alert">The alert gain from zero to one.</param>
        /// <param name="soundCaptions">Whether played cues show a caption.</param>
        /// <param name="screenEffects">The viewer's screen-effect mode.</param>
        /// <param name="flashing">Whether flashes are enabled.</param>
        /// <param name="effectStrength">The optional effect strength multiplier from zero to one.</param>
        /// <param name="reducedMotion">Whether the viewer prefers reduced motion.</param>
        /// <exception cref="ArgumentOutOfRangeException">A gain, strength, or mode is outside its declared range.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public FakeUiPlayerSettings(float uiVolume = 1f, float feedback = 1f, float notification = 1f, float alert = 1f,
            bool soundCaptions = false, FakeScreenEffectsMode screenEffects = FakeScreenEffectsMode.Full,
            bool flashing = true, float effectStrength = 1f, bool reducedMotion = false)
        {
            UiVolume = Unit(uiVolume, nameof(uiVolume));
            Feedback = Unit(feedback, nameof(feedback));
            Notification = Unit(notification, nameof(notification));
            Alert = Unit(alert, nameof(alert));
            SoundCaptions = soundCaptions;
            if ((uint)screenEffects > (uint)FakeScreenEffectsMode.Off)
                throw new ArgumentOutOfRangeException(nameof(screenEffects));
            ScreenEffects = screenEffects;
            Flashing = flashing;
            EffectStrength = Unit(effectStrength, nameof(effectStrength));
            ReducedMotion = reducedMotion;
        }

        /// <summary>Gets the overall UI cue gain.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float UiVolume { get; }
        /// <summary>Gets the feedback category gain.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float Feedback { get; }
        /// <summary>Gets the notification category gain.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float Notification { get; }
        /// <summary>Gets the alert category gain.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float Alert { get; }
        /// <summary>Gets whether sound captions are enabled.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool SoundCaptions { get; }
        /// <summary>Gets the screen-effect mode.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public FakeScreenEffectsMode ScreenEffects { get; }
        /// <summary>Gets whether the viewer allows flashes.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool Flashing { get; }
        /// <summary>Gets the optional effect strength multiplier.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float EffectStrength { get; }
        /// <summary>Gets whether reduced motion is enabled.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool ReducedMotion { get; }

        private static float Unit(float value, string argument) => float.IsFinite(value) && value >= 0f && value <= 1f
            ? value : throw new ArgumentOutOfRangeException(argument);
    }
}
