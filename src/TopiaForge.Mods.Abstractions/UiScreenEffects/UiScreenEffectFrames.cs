using System;

namespace TopiaForge.Mods
{
    internal enum UiScreenEffectsMode
    {
        Full = 0,
        Reduced = 1,
        Off = 2,
    }

    /// <summary>Viewer-owned presentation inputs shared by the renderer and test projection.</summary>
    internal readonly struct UiScreenEffectSettings
    {
        internal static UiScreenEffectSettings Default { get; } = new UiScreenEffectSettings(UiScreenEffectsMode.Full, true, 1f, false);

        internal UiScreenEffectSettings(UiScreenEffectsMode mode, bool flashing, float strength, bool reducedMotion)
        {
            if ((uint)mode > (uint)UiScreenEffectsMode.Off) throw new ArgumentOutOfRangeException(nameof(mode));
            if (!float.IsFinite(strength) || strength < 0f || strength > 1f) throw new ArgumentOutOfRangeException(nameof(strength));
            Mode = mode;
            Flashing = flashing;
            Strength = strength;
            ReducedMotion = reducedMotion;
        }

        internal UiScreenEffectsMode Mode { get; }
        internal bool Flashing { get; }
        internal float Strength { get; }
        internal bool ReducedMotion { get; }
        internal bool Wash => Mode == UiScreenEffectsMode.Reduced || ReducedMotion;
        internal bool ShowsFlashes => Flashing && Mode != UiScreenEffectsMode.Off && Strength > 0f;
        internal float LayerGain => Mode == UiScreenEffectsMode.Off ? 0f : Mode == UiScreenEffectsMode.Reduced ? Strength * 0.5f : Strength;
    }

    internal readonly struct UiScreenEffectColor
    {
        internal UiScreenEffectColor(float red, float green, float blue)
        {
            Red = red;
            Green = green;
            Blue = blue;
        }

        internal float Red { get; }
        internal float Green { get; }
        internal float Blue { get; }

        internal bool SameAs(UiScreenEffectColor other) => Red == other.Red && Green == other.Green && Blue == other.Blue;

        internal static UiScreenEffectColor From(UiThemeColor color) =>
            new UiScreenEffectColor(color.R / 255f, color.G / 255f, color.B / 255f);

        internal static UiScreenEffectColor Blend(UiScreenEffectColor from, UiScreenEffectColor to, float progress) =>
            new UiScreenEffectColor(
                UiScreenEffectRamp.Lerp(from.Red, to.Red, progress),
                UiScreenEffectRamp.Lerp(from.Green, to.Green, progress),
                UiScreenEffectRamp.Lerp(from.Blue, to.Blue, progress));
    }

    /// <summary>The effects use the fixed kit HUD palette, independent of mod or surface registration.</summary>
    internal static class UiScreenEffectPalette
    {
        private static readonly UiThemeScheme Hud = UiThemePackParser.Default.SelectScheme(hud: true, highContrast: false);

        internal static UiScreenEffectColor FadeColor => UiScreenEffectColor.From(Hud.GetPair(UiPaintRole.Surface).Fill);

        internal static UiScreenEffectColor For(UiTone tone, bool flash)
        {
            if (tone == UiTone.Neutral) return flash ? new UiScreenEffectColor(1f, 1f, 1f) : FadeColor;
            if (tone == UiTone.Muted)
                return UiScreenEffectColor.From(flash ? Hud.Muted : Hud.GetPair(UiPaintRole.Raised).Fill);
            return UiScreenEffectColor.From(Hud.GetPair(UiThemeScheme.RoleForTone(tone)).Fill);
        }
    }

    internal readonly struct UiScreenEffectLayer
    {
        internal UiScreenEffectLayer(UiTone? tone, UiScreenEffectColor color, float strength, bool pulse)
        {
            Tone = tone;
            Color = color;
            Strength = strength;
            Pulse = pulse;
        }

        internal UiTone? Tone { get; }
        internal UiScreenEffectColor Color { get; }
        internal float Strength { get; }
        internal bool Pulse { get; }

        internal bool SameAs(UiScreenEffectLayer other) =>
            Tone == other.Tone && Color.SameAs(other.Color) && Strength == other.Strength && Pulse == other.Pulse;
    }

    internal readonly struct UiScreenEffectsFrame
    {
        internal UiScreenEffectsFrame(UiScreenEffectLayer vignette, UiScreenEffectLayer tint, float desaturation,
            float fadeOpacity, int flashesShown, int flashesDropped)
        {
            Vignette = vignette;
            Tint = tint;
            Desaturation = desaturation;
            FadeOpacity = fadeOpacity;
            FlashesShown = flashesShown;
            FlashesDropped = flashesDropped;
        }

        internal UiScreenEffectLayer Vignette { get; }
        internal UiScreenEffectLayer Tint { get; }
        internal float Desaturation { get; }
        internal float FadeOpacity { get; }
        internal int FlashesShown { get; }
        internal int FlashesDropped { get; }

        internal bool SameAs(UiScreenEffectsFrame other) => Vignette.SameAs(other.Vignette) && Tint.SameAs(other.Tint) &&
            Desaturation == other.Desaturation && FadeOpacity == other.FadeOpacity &&
            FlashesShown == other.FlashesShown && FlashesDropped == other.FlashesDropped;
    }

    internal readonly struct UiScreenFlashSample
    {
        internal UiScreenFlashSample(ulong leaseId, UiTone tone, UiScreenEffectColor color, float strength)
        {
            LeaseId = leaseId;
            Tone = tone;
            Color = color;
            Strength = strength;
        }

        internal ulong LeaseId { get; }
        internal UiTone Tone { get; }
        internal UiScreenEffectColor Color { get; }
        internal float Strength { get; }

        internal bool SameAs(UiScreenFlashSample other) => LeaseId == other.LeaseId && Tone == other.Tone &&
            Color.SameAs(other.Color) && Strength == other.Strength;
    }
}
