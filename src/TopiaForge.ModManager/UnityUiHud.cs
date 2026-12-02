using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        /// <summary>
        /// Builds a HUD on a persistent canvas: a panel of the requested size, docked at its corner or edge and stacked with
        /// every other mod's HUD there, holding a text column that fills the panel inside its padding. The title stays on one
        /// line, and the body wraps only past the panel's inner width, so a short line such as "Shared count: 12" never
        /// wraps. A gameplay HUD starts hidden when the game is not in gameplay, and shows by itself when it is.
        /// </summary>
        private UnityUiSurface CreateHud(UiSurfaceRequest request, string? packageName, ref TopiaForgeWidget? nativeRoot)
        {
            var layer = host.HudLayer(request.Id, persistent: true);
            nativeRoot = layer;
            var column = TopiaForgeHudColumn.For(request.Width, request.Height);
            var panel = layer.Panel(TopiaForgePanelStyle.HudPanel).Size(column.PanelWidth, column.PanelHeight);
            var text = panel.Column(TopiaForgeGap.Sm, TopiaForgeGap.Md).Stretch();
            var title = text.Label(request.Title, TopiaForgeTextStyle.Heading).Ellipsis();
            var body = text.Label(request.Body, TopiaForgeTextStyle.Body);
            body.SetShown(request.Body.Length != 0);
            var corner = UiHudAnchors.CornerOf(request.HudAnchor, request.HudVisibility);
            var surface = UnityUiSurface.ForHud(
                request.Id,
                layer,
                body,
                text,
                followsGameplay: request.HudVisibility == UiHudVisibility.Gameplay,
                gameplay: gameplay.IsGameplay,
                lifetime,
                logger,
                ReleaseSurface);
            var dockRect = panel.Rect;
            if (request.ExplicitTransition is { } transitions)
            {
                var aperture = layer.CreateChild("HUD motion aperture");
                aperture.Rect.sizeDelta = new Vector2(column.PanelWidth, column.PanelHeight);
                panel.Rect.SetParent(aperture.Rect, false);
                TopiaForgeAnchors.Stretch(panel.Rect);
                dockRect = aperture.Rect;
                surface.AttachHudMotion(TopiaForgeSurfaceMotion.Install(layer, aperture, panel, transitions));
            }
            surface.AttachDock(hudPlacement, hudPlacement.Add(host, dockRect, corner, column.PanelHeight), title, request.Title);
            surface.SetHudNoticeSource(packageName, request.HudAnchor, request.HudVisibility);
            return surface;
        }
    }
}
