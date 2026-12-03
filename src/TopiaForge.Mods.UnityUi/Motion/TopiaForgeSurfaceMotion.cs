using System;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Runs one authored surface transition on the same viewer clock as its composition.</summary>
    internal sealed partial class TopiaForgeSurfaceMotion : MonoBehaviour, TopiaForgeTransitionTarget
    {
        private TopiaForgeWidget shell = null!;
        private RectTransform paint = null!;
        private CanvasGroup opacity = null!;
        private RectMask2D clip = null!;
        private (UiTransition Enter, UiTransition Exit) options;
        private Action? complete;
        private float progress = 1f;

        internal TopiaForgeTransitionGroup Timeline { get; private set; } = null!;
        internal bool Destroyed { get; private set; }
        internal bool IsMoving => progress < 1f;

        internal static TopiaForgeSurfaceMotion Install(TopiaForgeWidget shell, TopiaForgeContainer aperture,
            TopiaForgeContainer paint, (UiTransition Enter, UiTransition Exit) transitions)
        {
            var motion = shell.Go.AddComponent<TopiaForgeSurfaceMotion>();
            motion.shell = shell;
            motion.paint = paint.Rect;
            motion.opacity = aperture.EnsureCanvasGroup();
            motion.clip = aperture.Go.AddComponent<RectMask2D>();
            motion.clip.enabled = false;
            motion.options = transitions;
            motion.Timeline = new TopiaForgeTransitionGroup(shell.Host);
            return motion;
        }

        internal void Play(bool entering, Action? onComplete = null)
        {
            complete = onComplete;
            var motion = (shell.ResolvedTheme.Descriptor ?? UiThemePackParser.Default).Motion;
            var plan = new UiTransitionPlan(entering ? options.Enter : options.Exit, entering, motion);
            Timeline.Start(this, plan);
        }

        internal void Cancel()
        {
            complete = null;
            Timeline.Cancel(this);
        }

        void TopiaForgeTransitionTarget.Apply(in UiTransitionSample sample)
        {
            progress = sample.Progress;
            opacity.alpha = sample.Opacity;
            clip.enabled = !sample.IsComplete;
            paint.anchoredPosition = sample.IsComplete ? Vector2.zero : new Vector2(sample.OffsetX, -sample.OffsetY);
            paint.localScale = new Vector3(sample.Scale, sample.Scale, 1f);
        }

        void TopiaForgeTransitionTarget.Complete() => Finish();

        private void OnDestroy()
        {
            Destroyed = true;
            Timeline?.Cancel(this);
            Finish();
        }

        private void Finish()
        {
            var callback = complete;
            complete = null;
            callback?.Invoke();
        }
    }
}
