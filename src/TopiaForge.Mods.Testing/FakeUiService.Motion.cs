using System;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        private long motionTime;
        internal long MotionTime => motionTime;
        internal event Action<long, long>? MotionAdvanced;
        internal bool MotionEnabled => !Accessibility.ReducedMotion && Accessibility.MotionIntensity > 0f;

        /// <summary>Advances this fake viewer's unscaled motion clock by the specified milliseconds.</summary>
        /// <remarks>This clock leaves gameplay composition deadlines on <see cref="ClockTime"/>.</remarks>
        /// <exception cref="ArgumentOutOfRangeException">The elapsed time is negative.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public void AdvanceMotion(int milliseconds)
        {
            gameThread.AssertCurrent();
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            var previous = motionTime;
            var next = checked(previous + milliseconds);
            foreach (var surface in surfaces) surface.AdvanceNodeMotion(next);
            foreach (var surface in exitingSurfaces) surface.NodeMotion?.Advance(next);
            motionTime = next;
            PruneSurfaceExits();
            MotionAdvanced?.Invoke(previous, next);
        }

        private void ApplyNodeMotionPreferences()
        {
            if (MotionEnabled) return;
            foreach (var surface in surfaces)
            {
                surface.NodeMotion?.SettleShell();
                surface.RefreshNodeMotion();
            }
            foreach (var surface in exitingSurfaces) surface.NodeMotion?.SettleShell();
            PruneSurfaceExits();
        }
    }

    public sealed partial class FakeUiSurface
    {
        internal FakeUiNodeMotion? NodeMotion { get; private set; }
        internal UiLayoutRect? HeldHudNotice { get; set; }

        internal void PlayMotionCue(UiSoundRef sound, string id) => owner.PlayLocalSound(sound, "switcher:" + id);

        internal void CommitNodeMotion(FakeUiImages? previousImages = null, UiLayoutResult? measured = null)
        {
            if (NodeMotion == null)
            {
                if (!Request.ExplicitTransition.HasValue && !FakeUiNodeMotion.ContainsMotion(Content)) return;
                NodeMotion = new FakeUiNodeMotion(this);
            }

            RefreshNodeMotion(previousImages, measured);
        }

        internal void RefreshNodeMotion(FakeUiImages? previousImages = null, UiLayoutResult? measured = null)
        {
            if (NodeMotion == null) return;
            var theme = owner.ResolveTheme(Request.Theme, Receiver).Descriptor.Motion;
            NodeMotion.Refresh(owner.MotionTime, theme, owner.MotionEnabled, previousImages, measured);
        }

        internal void ObserveNodeMotion()
        {
            if (NodeMotion?.VisibilityChanged == true) RefreshNodeMotion();
            ObserveShellVisibility();
        }

        internal void AdvanceNodeMotion(long next)
        {
            ObserveNodeMotion();
            NodeMotion?.Advance(next);
        }

        internal void SettleNodeMotion() => NodeMotion?.Settle();

        private bool shellVisible;

        internal UiCaptureMotion? CaptureShellMotion()
        {
            if (owner.IsStopping || !owner.MotionEnabled ||
                NodeMotion?.SampleShell(owner.MotionTime, owner.Accessibility.MotionIntensity) is not { IsComplete: false } sample)
                return null;
            return new UiCaptureMotion(sample, inert: !IsVisible);
        }

        internal void ObserveShellVisibility()
        {
            if (!Request.ExplicitTransition.HasValue) return;
            var visible = IsVisible;
            if (shellVisible == visible) return;
            shellVisible = visible;
            StartAuthoredShell(visible);
        }

        private void StartAuthoredShell(bool entering)
        {
            if (owner.IsStopping || !owner.MotionEnabled) return;
            var motion = owner.ResolveTheme(Request.Theme, Receiver).Descriptor.Motion;
            NodeMotion!.StartShell(new UiTransitionPlan(entering ? Request.Enter : Request.Exit, entering, motion), owner.MotionTime);
        }
    }
}
