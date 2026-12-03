using System;
using UnityEngine;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>
    /// Pooled channel-based tween runner ticked by TopiaForgeRuntime. Channels write directly
    /// to CanvasGroup alpha / localScale / anchoredPosition — no boxing, no closures in
    /// the hot loop (completion callbacks fire once at trigger time). Unscaled time so
    /// menus animate while the game is paused. Under ReducedMotion every tween applies
    /// its end state immediately.
    /// </summary>
    public static class TopiaForgeTween
    {
        private enum Channel
        {
            Alpha,
            ScaleUniform,
            OffsetX,
            OffsetY,
        }

        private struct Tween
        {
            public bool Active;
            public TopiaForgeWidget Target;
            public Channel Kind;
            public float From;
            public float To;
            public float Duration;
            public float Elapsed;
            public TopiaForgeEase Ease;
            public Action? OnDone;
            public bool SkipAtZeroIntensity;
            public UiHost? AccessibilityHost;

            // The intent the code that began the tween acted on: its completion runs with it (TopiaForgeIntent).
            public object? Intent;
        }

        private const int Capacity = 96;
        private static readonly Tween[] Pool = new Tween[Capacity];
        private static int highWater;
        private static bool overflowLogged;
        private static TopiaForgeTweenGroup? groups;

        /// <summary>Gets or sets active count.</summary>
        public static int ActiveCount { get; private set; }

        /// <summary>Animates this element to the requested opacity.</summary>
        public static void FadeTo(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease = TopiaForgeEase.OutQuad, Action? onDone = null)
            => FadeTo(target, from, to, duration, ease, onDone, skipAtZeroIntensity: false);

        internal static void FadeTo(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease,
            Action? onDone, bool skipAtZeroIntensity, UiHost? accessibilityHost = null)
        {
            target.EnsureCanvasGroup().alpha = from;
            Start(target, Channel.Alpha, from, to, duration, ease, onDone, skipAtZeroIntensity, accessibilityHost);
        }

        /// <summary>Animates this element to the requested scale.</summary>
        public static void ScaleTo(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease = TopiaForgeEase.OutCubic, Action? onDone = null)
            => ScaleTo(target, from, to, duration, ease, onDone, skipAtZeroIntensity: false);

        internal static void ScaleTo(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease,
            Action? onDone, bool skipAtZeroIntensity)
        {
            target.Rect.localScale = new Vector3(from, from, 1f);
            Start(target, Channel.ScaleUniform, from, to, duration, ease, onDone, skipAtZeroIntensity);
        }

        /// <summary>Animates this element along the horizontal axis.</summary>
        public static void MoveX(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease = TopiaForgeEase.OutCubic, Action? onDone = null)
            => Start(target, Channel.OffsetX, from, to, duration, ease, onDone);

        internal static void MoveX(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease,
            UiHost? accessibilityHost) =>
            Start(target, Channel.OffsetX, from, to, duration, ease, null, skipAtZeroIntensity: true, accessibilityHost);

        /// <summary>Animates this element along the vertical axis.</summary>
        public static void MoveY(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease = TopiaForgeEase.OutCubic, Action? onDone = null)
            => MoveY(target, from, to, duration, ease, onDone, skipAtZeroIntensity: false);

        internal static void MoveY(TopiaForgeWidget target, float from, float to, float duration, TopiaForgeEase ease,
            Action? onDone, bool skipAtZeroIntensity, UiHost? accessibilityHost = null)
        {
            Start(target, Channel.OffsetY, from, to, duration, ease, onDone, skipAtZeroIntensity, accessibilityHost);
        }

        /// <summary>Cancels every tween on a widget (end values are NOT applied).</summary>
        public static void Cancel(TopiaForgeWidget target)
        {
            for (var index = 0; index < highWater; index++)
            {
                if (Pool[index].Active && ReferenceEquals(Pool[index].Target, target))
                {
                    Release(index);
                }
            }
        }

        internal static void Tick(float unscaledDelta)
        {
            for (var group = groups; group != null;)
            {
                var next = group.Next;
                group.Advance(unscaledDelta);
                group = next;
            }

            if (ActiveCount == 0)
            {
                return;
            }

            for (var index = 0; index < highWater; index++)
            {
                if (!Pool[index].Active)
                {
                    continue;
                }

                if (Pool[index].Target.Go == null)
                {
                    Release(index);
                    continue;
                }

                if (MotionDisabled(Pool[index].AccessibilityHost ?? Pool[index].Target.Host, Pool[index].SkipAtZeroIntensity))
                {
                    var target = Pool[index].Target;
                    var kind = Pool[index].Kind;
                    var endValue = Pool[index].To;
                    var onDone = Pool[index].OnDone;
                    var intent = Pool[index].Intent;
                    Release(index);
                    Apply(target, kind, endValue);
                    TopiaForgeCallbacks.Resume(intent, onDone, "Tween completion");
                    continue;
                }

                Pool[index].Elapsed += unscaledDelta;
                var t = Pool[index].Duration <= 0f ? 1f : Mathf.Clamp01(Pool[index].Elapsed / Pool[index].Duration);
                var eased = TopiaForgeEasing.Evaluate(Pool[index].Ease, t);
                var value = Pool[index].From + ((Pool[index].To - Pool[index].From) * eased);
                Apply(Pool[index].Target, Pool[index].Kind, value);

                if (t >= 1f)
                {
                    var onDone = Pool[index].OnDone;
                    var intent = Pool[index].Intent;
                    Release(index);
                    TopiaForgeCallbacks.Resume(intent, onDone, "Tween completion");
                }
            }
        }

        internal static void Reset()
        {
            while (groups is { } group)
            {
                Detach(group);
                group.Settle();
            }

            Array.Clear(Pool, 0, Pool.Length);
            highWater = 0;
            overflowLogged = false;
            ActiveCount = 0;
        }

        internal static void Attach(TopiaForgeTweenGroup group)
        {
            if (group.Attached) return;
            TopiaForgeRuntime.Ensure();
            group.Next = groups;
            if (groups != null) groups.Previous = group;
            groups = group;
            group.Attached = true;
        }

        internal static void Detach(TopiaForgeTweenGroup group)
        {
            if (!group.Attached) return;
            if (group.Previous is { } previous) previous.Next = group.Next;
            else groups = group.Next;
            if (group.Next is { } next) next.Previous = group.Previous;
            group.Previous = null;
            group.Next = null;
            group.Attached = false;
        }

        private static void Release(int index)
        {
            Pool[index] = default;
            ActiveCount--;
        }

        private static bool MotionDisabled(UiHost host, bool skipAtZeroIntensity) =>
            host.EffectiveReducedMotion || (skipAtZeroIntensity && host.EffectiveMotion <= 0f);

        private static void Start(TopiaForgeWidget target, Channel kind, float from, float to, float duration,
            TopiaForgeEase ease, Action? onDone, bool skipAtZeroIntensity = false, UiHost? accessibilityHost = null)
        {
            TopiaForgeRuntime.Ensure();

            if (MotionDisabled(accessibilityHost ?? target.Host, skipAtZeroIntensity) || duration <= 0f)
            {
                Apply(target, kind, to);
                TopiaForgeCallbacks.Invoke(onDone, "Tween completion");
                return;
            }

            // Replace an existing tween on the same channel of the same target.
            for (var index = 0; index < highWater; index++)
            {
                if (Pool[index].Active && ReferenceEquals(Pool[index].Target, target) && Pool[index].Kind == kind)
                {
                    Pool[index].From = from;
                    Pool[index].To = to;
                    Pool[index].Duration = duration;
                    Pool[index].Elapsed = 0f;
                    Pool[index].Ease = ease;
                    Pool[index].SkipAtZeroIntensity = skipAtZeroIntensity;
                    Pool[index].AccessibilityHost = accessibilityHost;
                    Pool[index].OnDone = onDone;
                    Pool[index].Intent = onDone == null ? null : TopiaForgeIntent.Capture();
                    return;
                }
            }

            for (var index = 0; index < Capacity; index++)
            {
                if (!Pool[index].Active)
                {
                    Pool[index] = new Tween
                    {
                        Active = true,
                        Target = target,
                        Kind = kind,
                        From = from,
                        To = to,
                        Duration = duration,
                        Elapsed = 0f,
                        Ease = ease,
                        SkipAtZeroIntensity = skipAtZeroIntensity,
                        AccessibilityHost = accessibilityHost,
                        OnDone = onDone,
                        Intent = onDone == null ? null : TopiaForgeIntent.Capture(),
                    };
                    highWater = Math.Max(highWater, index + 1);
                    ActiveCount++;
                    return;
                }
            }

            // Pool exhausted: apply the end state so nothing sticks mid-transition.
            if (!overflowLogged)
            {
                overflowLogged = true;
                TopiaForgeLog.Warn("Tween pool exhausted (" + Capacity + "); applying end states immediately. A mod is animating an unusual number of widgets.");
            }

            Apply(target, kind, to);
            TopiaForgeCallbacks.Invoke(onDone, "Tween completion");
        }

        private static void Apply(TopiaForgeWidget target, Channel kind, float value)
        {
            if (target.Go == null)
            {
                return; // widget destroyed mid-tween
            }

            switch (kind)
            {
                case Channel.Alpha:
                    target.EnsureCanvasGroup().alpha = value;
                    break;
                case Channel.ScaleUniform:
                    target.Rect.localScale = new Vector3(value, value, 1f);
                    break;
                case Channel.OffsetX:
                    {
                        var position = target.Rect.anchoredPosition;
                        position.x = value;
                        target.Rect.anchoredPosition = position;
                        break;
                    }

                case Channel.OffsetY:
                    {
                        var position = target.Rect.anchoredPosition;
                        position.y = value;
                        target.Rect.anchoredPosition = position;
                        break;
                    }
            }
        }
    }

    // A composited transition occupies one logical slot even when its paint uses multiple channels.
    internal abstract class TopiaForgeTweenGroup
    {
        internal TopiaForgeTweenGroup? Previous;
        internal TopiaForgeTweenGroup? Next;
        internal bool Attached;

        internal abstract void Advance(float unscaledDelta);
        internal abstract void Settle();
    }
}
