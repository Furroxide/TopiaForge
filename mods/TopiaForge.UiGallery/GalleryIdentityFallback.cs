using System;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed class GalleryIdentityFallback : IDisposable
    {
        private readonly IModContext context;
        private readonly UiThemeRef? priorTheme;
        private readonly UiAccessibilityPreferences priorPreferences;
        private IUiSurface? surface;
        private bool changed;
        private bool disposed;

        private GalleryIdentityFallback(IModContext context)
        {
            this.context = context;
            priorTheme = context.Ui.Themes.SelectedTheme;
            priorPreferences = context.Ui.Accessibility;
        }

        internal bool IsVisible => surface?.IsVisible == true;

        internal static GalleryIdentityFallback? Open(IModContext context, UiSurfaceKind kind, ParticipantId participant,
            UiAccessibilityPreferences preferences)
        {
            var demo = new GalleryIdentityFallback(context);
            var ui = context.Ui;
            if (!demo.Accept(ui.Themes.UseTheme(IdentityGalleryPages.SampleTheme), "select the Survival palette"))
                return null;

            try
            {
                if (!demo.Accept(ui.ApplyAccessibility(preferences), "apply preview accessibility")) return null;
                var start = ui.CreateSurface(IdentityGalleryPages.PaletteFallback(kind, participant));
                if (demo.Accept(start, "open the palette-change preview")) demo.surface = start.Value;
                return demo.surface == null ? null : demo;
            }
            finally
            {
                if (demo.surface == null) demo.Dispose();
            }
        }

        internal bool SwitchOnce()
        {
            if (changed || !IsVisible || context.Lifetime.IsStopping) return false;
            // The original Survival theme has the same paint and inherits the kit identity palette.
            if (!Accept(context.Ui.Themes.UseTheme(FoundationPages.SurvivalTheme), "switch to the kit identity palette"))
                return false;
            changed = true;
            surface!.SetBody(IdentityGalleryPages.FallbackChanged);
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            surface?.Dispose();
            surface = null;
            if (context.Lifetime.IsStopping) return;
            Accept(context.Ui.Themes.UseTheme(priorTheme), "restore the Gallery theme");
            Accept(context.Ui.ApplyAccessibility(priorPreferences), "restore the Gallery accessibility");
        }

        private bool Accept<T>(OperationResult<T> result, string action) where T : notnull
        {
            if (result.Succeeded) return true;
            context.Logger.Warn("Gallery could not " + action + " (" + result.ErrorCode + "). " + result.ErrorMessage);
            return false;
        }
    }
}
