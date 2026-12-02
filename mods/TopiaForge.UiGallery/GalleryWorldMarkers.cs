using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed class GalleryWorldMarkers : IDisposable
    {
        private readonly IModContext context;
        private readonly IUiService ui;
        private readonly UiThemeRef? previousTheme;
        private readonly UiAccessibilityPreferences previousPreferences;
        private readonly List<IUiWorldMarker> leases = new List<IUiWorldMarker>();
        private readonly WorldMarkerGalleryPage page;
        private readonly bool survival;
        private IUiSurface? guide;
        private bool paletteChanged;
        private bool disposed;

        private GalleryWorldMarkers(IModContext context, WorldMarkerGalleryPage page, bool survival)
        {
            this.context = context;
            this.page = page;
            this.survival = survival;
            ui = context.Ui;
            previousTheme = ui.Themes.SelectedTheme;
            previousPreferences = ui.Accessibility;
        }

        internal bool IsShowing => !disposed && !context.Lifetime.IsStopping &&
            guide?.IsVisible == true && leases.Count != 0 && leases[0].IsAlive;

        internal static GalleryWorldMarkers? Open(IModContext context, WorldMarkerGalleryPage page, bool survival,
            UiAccessibilityPreferences preferences)
        {
            if (context.Lifetime.IsStopping) return null;
            if (!context.Scenes.TryGetActive(out var scene) || scene == null || GameScenes.IsNonGameplayScene(scene.Name) ||
                !context.LocalPlayer.TryGetSnapshot(out var player) || player == null)
            {
                context.Ui.ShowToast(WorldMarkerGalleryPages.NoWorld, UiTone.Warning);
                return null;
            }

            var view = player.AimRay;
            var wallDistance = 0f;
            if (page == WorldMarkerGalleryPage.Walls)
            {
                if (!context.Physics.TryRaycast(view, WorldMarkerGalleryPages.WallProbeRange, out var wall) || wall == null)
                {
                    context.Ui.ShowToast(WorldMarkerGalleryPages.NoWall, UiTone.Warning);
                    return null;
                }
                wallDistance = wall.Distance;
            }

            var setup = new GalleryWorldMarkers(context, page, survival);
            var opened = false;
            try
            {
                if (!setup.Accept(setup.ui.Themes.UseTheme(WorldMarkerGalleryPages.Theme(survival)), "select the marker theme") ||
                    !setup.Accept(setup.ui.ApplyAccessibility(preferences), "apply marker accessibility"))
                    return null;
                foreach (var request in WorldMarkerGalleryPages.Requests(page, view, survival, wallDistance))
                {
                    var added = setup.ui.Markers.Add(request);
                    if (!setup.Accept(added, "add a world marker")) return null;
                    setup.leases.Add(added.Value!);
                }

                var guide = setup.ui.CreateSurface(WorldMarkerGalleryPages.Guide(page));
                if (!setup.Accept(guide, "open the marker guide")) return null;
                setup.guide = guide.Value;
                opened = true;
                return setup;
            }
            finally
            {
                if (!opened) setup.Dispose();
            }
        }

        internal bool SwitchOnce()
        {
            if (page != WorldMarkerGalleryPage.Palette || paletteChanged || !IsShowing) return false;
            if (!Accept(ui.Themes.UseTheme(WorldMarkerGalleryPages.Theme(!survival)), "switch the marker palette")) return false;
            if (!Accept(guide!.SetContent(WorldMarkerGalleryPages.Instructions(page, true)), "update the marker guide"))
            {
                Accept(ui.Themes.UseTheme(WorldMarkerGalleryPages.Theme(survival)), "restore the marker palette");
                return false;
            }
            paletteChanged = true;
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            guide?.Dispose();
            guide = null;
            for (var index = leases.Count - 1; index >= 0; index--) leases[index].Dispose();
            leases.Clear();
            if (context.Lifetime.IsStopping) return;
            Accept(ui.Themes.UseTheme(previousTheme), "restore the Gallery theme");
            Accept(ui.ApplyAccessibility(previousPreferences), "restore Gallery accessibility");
        }

        private bool Accept<T>(OperationResult<T> result, string action) where T : notnull
        {
            if (result.Succeeded) return true;
            context.Logger.Warn("Gallery could not " + action + " (" + result.ErrorCode + ").");
            return false;
        }
    }
}
