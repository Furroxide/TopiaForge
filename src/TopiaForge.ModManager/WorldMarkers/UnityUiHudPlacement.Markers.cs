using System;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UnityUiHudPlacement
    {
        internal int MarkerReservationCapacity => panels.Count + (protectedNoticeArea == null ? 0 : 1) +
            (captionReservation.HasArea ? 1 : 0) + UiHudViewport.GameHudReservationCount;

        internal int CopyMarkerReservations(Span<UiLayoutRect> destination)
        {
            var count = 0;
            foreach (var panel in panels)
            {
                if (panel.Rect == null || !panel.Rect.gameObject.activeInHierarchy ||
                    !dock.TryGetPosition(panel.Handle, out _, out _) || !TryProject(panel.Rect, out var area) || !area.HasArea)
                    continue;
                destination[count++] = area;
            }
            if (protectedNoticeArea != null && protectedNoticeArea.gameObject.activeInHierarchy &&
                TryProject(protectedNoticeArea, out var notice) && notice.HasArea)
                destination[count++] = notice;
            if (captionReservation.HasArea) destination[count++] = captionReservation;
            UiHudViewport.WriteGameHudReservations(new UiLayoutRect(0, 0, Screen.width, Screen.height), destination.Slice(count));
            return count + UiHudViewport.GameHudReservationCount;
        }
    }
}
