using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.Mods.UnityUi
{
    internal sealed partial class TopiaForgeSurfaceMotion
    {
        internal bool TryObserve(out RectTransform panel, out RectTransform aperture, out UiTransitionSample? sample)
        {
            panel = paint;
            sample = null;
            aperture = (RectTransform)clip.transform;
            if (Destroyed || !shell.Go.activeInHierarchy || panel.parent != aperture ||
                opacity.transform != aperture || clip.isActiveAndEnabled != IsMoving ||
                !Mathf.Approximately(panel.localScale.x, panel.localScale.y)) return false;

            var position = panel.anchoredPosition;
            var scale = panel.localScale.x;
            if (IsMoving) sample = new UiTransitionSample(progress, opacity.alpha, scale, position.x, -position.y);
            return IsMoving || (Mathf.Approximately(opacity.alpha, 1f) &&
                Mathf.Approximately(scale, 1f) && position == Vector2.zero);
        }
    }
}
