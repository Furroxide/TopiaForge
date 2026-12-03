using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        private IReadOnlyDictionary<string, UiNode>? previousMotion;

        internal void ObserveMotionFrom(IReadOnlyDictionary<string, UiNode>? priorFixture) => previousMotion = priorFixture;

        partial void UnwrapMotionSeat(ref RectTransform? child, ref UiCaptureMotion? motion)
        {
            if (child == null || child.GetComponent<TopiaForgeTransitionPaint>() is not { } seat) return;
            if (seat.Inert || !CorrectSeat(child, seat) || !seat.TryObserve(out var sample))
            {
                child = null;
                return;
            }

            if (sample.HasValue) motion = new UiCaptureMotion(sample.Value, inert: false);
            child = seat.Child.Rect;
        }

        partial void ObserveOutgoing(UiNode fixture, RectTransform native, string path, UiThemeColor? backdrop, ref bool valid)
        {
            if (fixture is not UiAnimatedSwitcher switcher || native.childCount <= UiNodeChildren.Of(switcher).Count ||
                native.GetChild(0) is not RectTransform clip ||
                clip.GetComponent<TopiaForgeTransitionPaint>() is not { Inert: true } seat) return;
            if (previousMotion == null) return;
            if (!CorrectSeat(clip, seat) || !seat.TryObserve(out var sample) || !sample.HasValue)
            {
                valid = false;
                return;
            }
            if (!previousMotion.TryGetValue(switcher.Id!, out var expected)) return;
            if (!string.Equals(seat.Child.Go.name, expected.Id ?? expected.GetType().Name, StringComparison.Ordinal))
            {
                valid = false;
                return;
            }

            var first = observations.Count;
            var group = groups.Count;
            valid = Visit(expected, seat.Child.Rect, path + "/outgoing", backdrop);
            if (!valid) return;
            groups.RemoveRange(group, groups.Count - group);
            AnnotateMotion(first, new UiCaptureMotion(sample.Value, inert: true));
        }

        partial void AnnotateMotion(int first, UiCaptureMotion motion)
        {
            for (var index = observations.Count - 1; index >= first; index--)
            {
                var item = observations[index];
                if (motion.Inert && (!item.Rendered ||
                    (item.Content.Flags & (UiCaptureNodeFlags.HitTarget | UiCaptureNodeFlags.FocusIndicator)) != 0))
                {
                    observations.RemoveAt(index);
                    continue;
                }
                if (!motion.Inert && item.Motion.HasValue) continue;
                item.Motion = motion;
                if (motion.Inert) item.Group = -1;
                observations[index] = item;
            }
        }

        private static bool CorrectSeat(RectTransform clip, TopiaForgeTransitionPaint seat) =>
            clip.childCount == 1 && clip.GetChild(0) is RectTransform paint && paint.childCount == 1 &&
            string.Equals(clip.name, TopiaForgeTransitionPaint.ClipName, StringComparison.Ordinal) &&
            string.Equals(paint.name, TopiaForgeTransitionPaint.PaintName, StringComparison.Ordinal) &&
            paint.GetChild(0) == seat.Child.Rect;
    }
}
