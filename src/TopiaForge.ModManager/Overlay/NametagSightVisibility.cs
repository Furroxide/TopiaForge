using System;

namespace TopiaForge.ModManager
{
    /// <summary>Keeps the sight verdict and the opacity of one visible avatar's tag.</summary>
    internal struct NametagSightVisibility
    {
        private bool seenBlocked;
        private bool clear;
        private bool targetVisible;
        private float from;
        private double startedAt;

        internal float Opacity { get; private set; }

        internal void Observe(bool sightClear)
        {
            if (sightClear) clear = true;
            else if (seenBlocked) clear = false;
            seenBlocked = !sightClear;
        }

        internal float Advance(double now, float fadeSeconds)
        {
            var target = clear ? 1f : 0f;
            if (fadeSeconds <= 0f)
            {
                targetVisible = clear;
                from = Opacity = target;
                return target;
            }
            if (targetVisible != clear)
            {
                targetVisible = clear;
                from = Opacity;
                startedAt = now;
            }
            if (Opacity == target) return target;
            var progress = (float)Math.Clamp((now - startedAt) / fadeSeconds, 0d, 1d);
            Opacity = from + (target - from) * progress;
            return Opacity;
        }
    }
}
