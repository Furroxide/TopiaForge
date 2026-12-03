using System;

namespace TopiaForge.Mods
{
    internal static class UiScreenEffectRamp
    {
        internal const long LayerMicros = 160_000;

        internal static float Progress(long at, long start, long length) =>
            length == 0 || at - start >= length ? 1f : (float)(at - start) / length;

        internal static float Lerp(float from, float to, float progress) => from + (to - from) * progress;
    }

    internal readonly struct UiScreenLayerTarget
    {
        private const long PulsePeriodMicros = 2_000_000;
        private const float PulseDepth = 0.15f;

        internal UiScreenLayerTarget(UiScreenEffect effect, long issuedAt, float desaturation, UiScreenEffectSettings settings)
        {
            Gain = settings.LayerGain;
            Tone = Gain > 0f ? effect.Tone : null;
            Color = Tone.HasValue ? UiScreenEffectPalette.For(Tone.Value, flash: false) : default;
            Strength = Tone.HasValue ? effect.Strength : 0f;
            Desaturation = desaturation * Gain;
            Pulse = Tone.HasValue && Strength > 0f && effect.Pulse && !settings.Wash;
            PulseOrigin = Pulse ? issuedAt : 0;
        }

        private UiTone? Tone { get; }
        private UiScreenEffectColor Color { get; }
        private float Strength { get; }
        private float Gain { get; }
        private long PulseOrigin { get; }
        internal float Desaturation { get; }
        internal bool Pulse { get; }

        internal UiScreenEffectLayer Sample(long at)
        {
            var strength = Strength;
            if (Pulse)
            {
                var phase = (float)((at - PulseOrigin) % PulsePeriodMicros) / PulsePeriodMicros;
                strength = Math.Clamp(strength + PulseDepth * MathF.Sin(phase * 2f * MathF.PI), 0f, 1f);
            }
            return new UiScreenEffectLayer(Tone, Color, strength * Gain, Pulse);
        }

        internal bool SameAs(UiScreenLayerTarget other) =>
            Tone == other.Tone && Strength == other.Strength && Gain == other.Gain &&
            Pulse == other.Pulse && PulseOrigin == other.PulseOrigin && Desaturation == other.Desaturation;
    }

    internal struct UiScreenLayerRamp
    {
        private UiScreenLayerTarget target;
        private UiScreenEffectLayer from;
        private float fromDesaturation;
        private long start;
        private long duration;

        internal void Retarget(UiScreenLayerTarget next, long at, bool immediate)
        {
            if (target.SameAs(next))
            {
                if (immediate) duration = 0;
                return;
            }
            from = Sample(at);
            fromDesaturation = Desaturation(at);
            target = next;
            start = at;
            duration = immediate ? 0 : UiScreenEffectRamp.LayerMicros;
        }

        internal bool NeedsTick(long at) => target.Pulse || UiScreenEffectRamp.Progress(at, start, duration) < 1f;

        internal UiScreenEffectLayer Sample(long at)
        {
            var next = target.Sample(at);
            var progress = UiScreenEffectRamp.Progress(at, start, duration);
            if (progress >= 1f) return next;
            var color = from.Strength <= 0f ? next.Color : next.Tone == null ? from.Color :
                UiScreenEffectColor.Blend(from.Color, next.Color, progress);
            return new UiScreenEffectLayer(next.Tone, color,
                UiScreenEffectRamp.Lerp(from.Strength, next.Strength, progress), next.Pulse);
        }

        internal float Desaturation(long at)
        {
            var progress = UiScreenEffectRamp.Progress(at, start, duration);
            return progress >= 1f ? target.Desaturation : UiScreenEffectRamp.Lerp(fromDesaturation, target.Desaturation, progress);
        }
    }

    internal struct UiScreenFadeRamp
    {
        private float target;
        private float from;
        private long start;
        private long duration;

        internal void Retarget(float next, long at, int durationMs)
        {
            if (target == next) return;
            from = Sample(at);
            target = next;
            start = at;
            duration = durationMs * 1_000L;
        }

        internal void Settle() => duration = 0;

        internal bool NeedsTick(long at) => UiScreenEffectRamp.Progress(at, start, duration) < 1f;

        internal float Sample(long at)
        {
            var progress = UiScreenEffectRamp.Progress(at, start, duration);
            return progress >= 1f ? target : UiScreenEffectRamp.Lerp(from, target, progress);
        }
    }
}
