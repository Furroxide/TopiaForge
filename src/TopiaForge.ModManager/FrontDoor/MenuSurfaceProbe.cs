using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// What Robotopia's main menu looked like when TopiaForge drew over it, for <c>manager.log</c>. Diagnostics only:
    /// nothing about the front door depends on it. Moved from the menu-button injector the front door replaced.
    /// </summary>
    internal static class MenuSurfaceProbe
    {
        internal static string Describe(string sceneName) =>
            MenuSurfaceCensus.Describe(sceneName, mounted: true, attempts: 1, canvasSortingOrder: 0, CollectSurfaces());

        /// <summary>
        /// Describes the game's own menu surfaces for the log. Diagnostics only — nothing here decides
        /// whether the buttons mount — so both probes fail soft.
        /// </summary>
        internal static List<MenuSurfaceCandidate> CollectSurfaces()
        {
            var surfaces = new List<MenuSurfaceCandidate>();
            CollectCanvases(surfaces);
            CollectUiToolkitPanels(surfaces);
            return surfaces;
        }

        private static void CollectCanvases(List<MenuSurfaceCandidate> surfaces)
        {
            try
            {
                foreach (var canvas in Resources.FindObjectsOfTypeAll<Canvas>())
                {
                    if (canvas == null
                        || !canvas.gameObject.activeInHierarchy
                        || MenuSurfaceCensus.IsTopiaForgeOwned(canvas.name))
                    {
                        continue;
                    }

                    surfaces.Add(new MenuSurfaceCandidate(
                        MenuSurfaceCandidate.UguiCanvasKind,
                        canvas.name,
                        canvas.sortingOrder,
                        canvas.GetComponentsInChildren<Selectable>(true).Length));
                }
            }
            catch (Exception)
            {
                // A census is never worth failing over.
            }
        }

        /// <summary>
        /// Counts UI Toolkit runtime panels by reflection, so the loader needs no UIElements reference
        /// and degrades to reporting none if a future build drops the module.
        /// </summary>
        private static void CollectUiToolkitPanels(List<MenuSurfaceCandidate> surfaces)
        {
            try
            {
                var documentType = Type.GetType(
                    "UnityEngine.UIElements.UIDocument, UnityEngine.UIElementsModule",
                    throwOnError: false);
                if (documentType == null)
                {
                    return;
                }

                var sortingOrderProperty = documentType.GetProperty("sortingOrder");
                foreach (var document in Resources.FindObjectsOfTypeAll(documentType).OfType<Component>())
                {
                    if (document == null || !document.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    // Accept any numeric type. UIDocument.sortingOrder is a float on the engine we
                    // target, but this whole probe exists because an assumption about the game's UI
                    // stopped holding silently -- a census that reports every panel at order 0 after a
                    // type change would be the same failure in a new place.
                    var order = 0;
                    var rawOrder = sortingOrderProperty?.GetValue(document, null);
                    if (rawOrder is IConvertible)
                    {
                        try
                        {
                            order = Convert.ToInt32(rawOrder, CultureInfo.InvariantCulture);
                        }
                        catch (Exception)
                        {
                            // Overflow or an unconvertible numeric: report 0 rather than lose the panel.
                        }
                    }

                    surfaces.Add(new MenuSurfaceCandidate(
                        MenuSurfaceCandidate.UiToolkitPanelKind,
                        document.gameObject.name,
                        order,
                        0));
                }
            }
            catch (Exception)
            {
                // Reflection into an engine module is best-effort by construction.
            }
        }
    }
}
