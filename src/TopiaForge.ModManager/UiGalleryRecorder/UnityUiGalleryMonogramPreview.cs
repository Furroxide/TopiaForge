using System;
using System.Collections.Generic;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        // Called only by the private stage controller; this is never an IUiService admission route.
        private IDisposable OpenMonogramPreview(GalleryPreviewPalette palette)
        {
            if (!GalleryCaptureEnabled || lifetime.IsStopping || !MonogramsPage.IsFixture(palette.Id))
                throw new InvalidOperationException("The native monogram preview is not available.");
            return new NativeMonogramPreview(this, palette);
        }

        private sealed class NativeMonogramPreview : IDisposable
        {
            private readonly OwnerUiService ui;
            private readonly string id;
            private readonly TopiaForgeWindow window;
            private readonly Canvas canvas;
            private readonly IReadOnlyList<MonogramsPage.Sample> samples;
            private readonly UnityUiGalleryCaptureDriver driver;
            private bool disposed;

            internal NativeMonogramPreview(OwnerUiService ui, GalleryPreviewPalette palette)
            {
                this.ui = ui;
                id = palette.Id;
                window = ui.host.Window(id, "MONOGRAMS · " + palette.Label, 640f, 460f, palette.Scheme, persistent: true);
                try
                {
                    ui.host.SetSurfaceTheme(window.CanvasRoot, palette.Descriptor);
                    samples = MonogramsPage.BuildSamples(window.Content);
                    canvas = window.CanvasRoot.GetComponent<Canvas>();
                    driver = window.CanvasRoot.AddComponent<UnityUiGalleryCaptureDriver>();
                    driver.Initialize(Collect, ui.logger.Warn, null);
                    window.Show();
                }
                catch { window.Destroy(); throw; }
            }

            private bool Collect(bool permitFallback)
            {
                if (disposed || ui.lifetime.IsStopping || window.Go == null) return true;
                if (!window.IsOpen || !canvas.isActiveAndEnabled || canvas.scaleFactor <= 0f ||
                    Screen.width <= 0 || Screen.height <= 0) return false;
                var visibility = window.Go.GetComponent<CanvasGroup>();
                if (visibility != null && visibility.alpha < .999f ||
                    !Mathf.Approximately(window.Rect.localScale.x, 1f) || !Mathf.Approximately(window.Rect.localScale.y, 1f)) return false;
                var recorder = new UiGalleryNativeTree(canvas, window.Content.ResolvedTheme,
                    ui.host.EffectiveAccessibility, false, 0d, "native-monograms");
                if (!recorder.TryCaptureMonograms(id, window.Rect, window.Content.Rect, samples, out var capture)) return false;
                UiGalleryCaptureJson.Save(ui.galleryCaptureDirectory, id, UiGalleryCaptureJson.Viewer(ui.galleryViewer, false),
                    capture!, recorder, null);
                ui.logger.Info("Captured the native Gallery fixture '" + id + "'.");
                return true;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (driver != null) driver.Release();
                if (window.Go != null) window.Destroy();
            }
        }
    }
}
