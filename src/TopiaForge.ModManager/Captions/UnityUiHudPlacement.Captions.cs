using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UnityUiHudPlacement
    {
        private UiLayoutRect captionReservation;
        private float captionDockOffset;
        private int captionDockVersion;

        internal void SetCaptionReservation(in UiLayoutRect bounds)
        {
            var screenHeight = Screen.height;
            var subtitle = UiHudAnchors.SubtitleReserve(TopiaForgeCorner.BottomRight);
            var offset = bounds.HasArea && screenHeight > 0
                ? (float)Math.Max(0d, 1d - subtitle - bounds.Y / screenHeight) : 0f;

            if (bounds.X == captionReservation.X && bounds.Y == captionReservation.Y &&
                bounds.Width == captionReservation.Width && bounds.Height == captionReservation.Height &&
                offset == captionDockOffset) return;

            captionReservation = bounds;
            occupancyVersion++;
            if (captionDockOffset == offset) return;
            captionDockOffset = offset;
            captionDockVersion++;
            appliedVersion = int.MinValue;
            Apply();
        }

        private Vector2 EffectiveDockAnchor(Panel panel)
        {
            var anchor = panel.AuthoredAnchor;
            if (anchor.y == UiHudAnchors.SubtitleReserve(TopiaForgeCorner.BottomRight))
                anchor.y += captionDockOffset;
            return anchor;
        }
    }
}
