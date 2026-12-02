using System;
using System.Diagnostics.CodeAnalysis;

namespace TopiaForge.Mods
{
    /// <summary>Identifies a kit effect on an addressed player's world view.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public enum UiScreenEffectKind
    {
        /// <summary>Shades the edges of the view.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Vignette = 0,

        /// <summary>Applies a colour wash and optional desaturation.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Tint = 1,

        /// <summary>Offers a single brief wash subject to the local viewer's flashing limits.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Flash = 2,

        /// <summary>Shades the view toward the kit's HUD surface colour.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Fade = 3,
    }

    /// <summary>An immutable request for a kit effect on an addressed view.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class UiScreenEffect
    {
        private UiScreenEffect(UiScreenEffectKind kind, UiTone tone, float strength, float desaturation, bool pulse, int durationMs)
        {
            Kind = kind;
            Tone = tone;
            Strength = strength;
            Desaturation = desaturation;
            Pulse = pulse;
            DurationMs = durationMs;
        }

        /// <summary>Creates a vignette in one of the kit's HUD tones.</summary>
        /// <param name="tone">The kit tone of the vignette.</param>
        /// <param name="strength">The edge shading strength, from zero to one.</param>
        /// <param name="pulse">Whether the shading breathes when the viewer allows motion.</param>
        /// <exception cref="ArgumentOutOfRangeException">The tone is undefined or the strength is outside its finite range.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public static UiScreenEffect Vignette(UiTone tone = UiTone.Danger, float strength = 0.5f, bool pulse = false) =>
            Create(UiScreenEffectKind.Vignette, tone, strength, maximumStrength: 1f, desaturation: 0f, pulse, durationMs: 0);

        /// <summary>Creates a tint in one of the kit's HUD tones.</summary>
        /// <param name="tone">The kit tone of the wash.</param>
        /// <param name="strength">The wash strength, from zero to one half.</param>
        /// <param name="desaturation">The colour reduction, from zero to one.</param>
        /// <exception cref="ArgumentOutOfRangeException">The tone is undefined or a value is outside its finite range.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public static UiScreenEffect Tint(UiTone tone, float strength = 0.2f, float desaturation = 0f) =>
            Create(UiScreenEffectKind.Tint, tone, strength, maximumStrength: 0.5f, desaturation, pulse: false, durationMs: 0);

        /// <summary>Creates a single flash. The viewer's flashing limits and settings govern its presentation.</summary>
        /// <param name="tone">The kit tone of the flash.</param>
        /// <param name="strength">The requested strength, from zero to one half.</param>
        /// <exception cref="ArgumentOutOfRangeException">The tone is undefined or the strength is outside its finite range.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public static UiScreenEffect Flash(UiTone tone = UiTone.Neutral, float strength = 0.3f) =>
            Create(UiScreenEffectKind.Flash, tone, strength, maximumStrength: 0.5f, desaturation: 0f, pulse: false, durationMs: 0);

        /// <summary>Creates a fade to the kit's HUD surface colour.</summary>
        /// <param name="opacity">The held opacity, from zero to one.</param>
        /// <param name="durationMs">The entrance and release duration, from zero to 2,000 milliseconds.</param>
        /// <exception cref="ArgumentOutOfRangeException">The opacity or duration is outside its finite range.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public static UiScreenEffect Fade(float opacity = 1f, int durationMs = 240)
        {
            if (!ValidRange(opacity, 1f)) throw new ArgumentOutOfRangeException(nameof(opacity));
            if ((uint)durationMs > 2_000) throw new ArgumentOutOfRangeException(nameof(durationMs));
            return new UiScreenEffect(UiScreenEffectKind.Fade, UiTone.Neutral, opacity, 0f, false, durationMs);
        }

        /// <summary>Gets the kind of effect requested.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiScreenEffectKind Kind { get; }

        /// <summary>Gets the authored kit tone. Fades use Neutral.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiTone Tone { get; }

        /// <summary>Gets the requested strength, or the held opacity for a fade.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float Strength { get; }

        /// <summary>Gets the tint's requested desaturation. Other effects return zero.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public float Desaturation { get; }

        /// <summary>Gets whether a vignette requests a pulse.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool Pulse { get; }

        /// <summary>Gets the authored fade duration in milliseconds. Other effects return zero.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public int DurationMs { get; }

        internal static bool TryCreate(UiScreenEffectKind kind, UiTone tone, float strength, float desaturation,
            bool pulse, int durationMs, [NotNullWhen(true)] out UiScreenEffect? effect)
        {
            effect = null;
            if (!ValidTone(tone)) return false;
            var valid = kind switch
            {
                UiScreenEffectKind.Vignette => ValidRange(strength, 1f) && desaturation == 0f && durationMs == 0,
                UiScreenEffectKind.Tint => ValidRange(strength, 0.5f) && ValidRange(desaturation, 1f) && !pulse && durationMs == 0,
                UiScreenEffectKind.Flash => ValidRange(strength, 0.5f) && desaturation == 0f && !pulse && durationMs == 0,
                UiScreenEffectKind.Fade => tone == UiTone.Neutral && ValidRange(strength, 1f) &&
                    desaturation == 0f && !pulse && (uint)durationMs <= 2_000,
                _ => false,
            };
            if (valid) effect = new UiScreenEffect(kind, tone, strength, desaturation, pulse, durationMs);
            return valid;
        }

        private static UiScreenEffect Create(UiScreenEffectKind kind, UiTone tone, float strength, float maximumStrength,
            float desaturation, bool pulse, int durationMs)
        {
            if (!ValidTone(tone)) throw new ArgumentOutOfRangeException(nameof(tone));
            if (!ValidRange(strength, maximumStrength)) throw new ArgumentOutOfRangeException(nameof(strength));
            if (!ValidRange(desaturation, 1f)) throw new ArgumentOutOfRangeException(nameof(desaturation));
            return new UiScreenEffect(kind, tone, strength, desaturation, pulse, durationMs);
        }

        private static bool ValidTone(UiTone tone) => (uint)tone <= (uint)UiTone.Accent;
        private static bool ValidRange(float value, float maximum) => float.IsFinite(value) && value >= 0f && value <= maximum;
    }
}
