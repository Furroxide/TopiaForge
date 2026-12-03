using System;

namespace TopiaForge.Mods
{
    /// <summary>A pure sample in layout units, with positive X to the right and positive Y down.</summary>
    internal readonly struct UiTransitionSample
    {
        internal static readonly UiTransitionSample PendingEntrance = new UiTransitionSample(0f, 0f, waiting: true);
        internal static readonly UiTransitionSample Visible = new UiTransitionSample(1f, 1f);

        internal UiTransitionSample(float progress, float opacity, float scale = 1f, float offsetX = 0f,
            float offsetY = 0f, int? visibleCharacters = null, bool waiting = false)
        {
            Progress = progress;
            Opacity = opacity;
            Scale = scale;
            OffsetX = offsetX;
            OffsetY = offsetY;
            VisibleCharacters = visibleCharacters;
            Waiting = waiting;
        }

        internal float Progress { get; }
        internal float Opacity { get; }
        internal float Scale { get; }
        internal float OffsetX { get; }
        internal float OffsetY { get; }
        internal int? VisibleCharacters { get; }
        internal bool Waiting { get; }
        internal bool IsComplete => Progress >= 1f;
    }

    /// <summary>A theme-derived preset. Elapsed milliseconds come from a viewer's local unscaled clock.</summary>
    internal readonly struct UiTransitionPlan
    {
        internal const float MaximumDurationMs = 500f;
        internal const int MaximumConcurrentTransitions = 32;
        private const float SlideDistance = 16f;
        private const float PopPeak = .7f;
        private const float MillisecondsPerCharacter = 25f;

        private readonly UiTransition preset;
        private readonly bool entering;
        private readonly UiThemeEase ease;
        private readonly int characterCount;

        internal UiTransitionPlan(UiTransition preset, bool entering, UiThemeMotion motion, int characterCount = 0)
        {
            UiMotionInput.CheckPreset(preset, nameof(preset));
            if (characterCount < 0) throw new ArgumentOutOfRangeException(nameof(characterCount));
            this.preset = preset;
            this.entering = entering;
            this.characterCount = characterCount;
            ease = motion.Ease;

            var baseMs = BoundedDuration(motion.BaseMs);
            DurationMs = preset switch
            {
                UiTransition.None => 0f,
                _ when !entering => BoundedDuration(motion.FastMs),
                UiTransition.Pop => BoundedDuration(motion.SlowMs),
                UiTransition.Typewriter => Math.Clamp(characterCount * MillisecondsPerCharacter, baseMs, MaximumDurationMs),
                _ => baseMs,
            };
        }

        internal float DurationMs { get; }

        internal UiTransitionSample Sample(float elapsedMs, bool reducedMotion, float intensity)
        {
            var amplitude = reducedMotion || !(intensity > 0f) ? 0f : Math.Min(2f, intensity);
            var progress = amplitude == 0f || DurationMs <= 0f ? 1f : Math.Clamp(elapsedMs / DurationMs, 0f, 1f);

            if (preset == UiTransition.Typewriter && entering)
            {
                var visible = progress >= 1f ? characterCount : (int)(characterCount * (double)progress);
                return new UiTransitionSample(progress, 1f, visibleCharacters: visible);
            }

            var eased = entering ? EntranceEase(progress) : UiMotionEasing.OutQuad(progress);
            var opacity = entering ? eased : 1f - eased;
            if (preset == UiTransition.Pop && entering)
                return new UiTransitionSample(progress, opacity, PopScale(progress, amplitude));
            if (preset == UiTransition.FadeScale && entering)
                return new UiTransitionSample(progress, opacity, .96f + .04f * eased);

            // Slide in toward rest, then continue in the same direction on exit.
            var offset = SlideDistance * amplitude * (entering ? 1f - eased : -eased);
            return preset switch
            {
                UiTransition.SlideUp => new UiTransitionSample(progress, opacity, offsetY: offset),
                UiTransition.SlideDown => new UiTransitionSample(progress, opacity, offsetY: -offset),
                UiTransition.SlideLeft => new UiTransitionSample(progress, opacity, offsetX: offset),
                UiTransition.SlideRight => new UiTransitionSample(progress, opacity, offsetX: -offset),
                _ => new UiTransitionSample(progress, opacity),
            };
        }

        private float EntranceEase(float progress)
        {
            // OutBack can overshoot. Clamp composited properties at the edge of their safe rectangle.
            var value = preset != UiTransition.Pop && ease == UiThemeEase.OutBack
                ? UiMotionEasing.OutBack(progress) : UiMotionEasing.OutCubic(progress);
            return Math.Clamp(value, 0f, 1f);
        }

        private static float PopScale(float progress, float amplitude)
        {
            if (progress <= PopPeak)
                return .9f + .1f * UiMotionEasing.OutCubic(progress / PopPeak);

            var settle = (progress - PopPeak) / (1f - PopPeak);
            return 1f - .02f * amplitude * (4f * settle * (1f - settle));
        }

        private static float BoundedDuration(float millis) => Math.Clamp(millis, 0f, MaximumDurationMs);
    }

    internal static class UiMotionEasing
    {
        internal static float OutQuad(float value)
        {
            var remaining = 1f - value;
            return 1f - remaining * remaining;
        }

        internal static float OutCubic(float value)
        {
            var remaining = 1f - value;
            return 1f - remaining * remaining * remaining;
        }

        internal static float OutBack(float value)
        {
            const float overshoot = 1.70158f;
            var u = value - 1f;
            return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
        }
    }
}
