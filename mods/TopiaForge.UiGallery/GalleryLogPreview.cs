using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    /// <summary>Applies the canonical append to the live Gallery log and keeps the log node ID.</summary>
    internal sealed class GalleryLogPreview
    {
        private readonly UiSurfaceKind kind;
        private readonly bool newestFirst;
        private readonly bool sample;
        private readonly IModLogger logger;
        private IUiSurface? surface;
        private bool appended;

        internal GalleryLogPreview(UiSurfaceKind kind, bool newestFirst, bool sample, IModLogger logger)
        {
            this.kind = kind;
            this.newestFirst = newestFirst;
            this.sample = sample;
            this.logger = logger;
        }

        internal UiSurfaceRequest Request() => StepsLogGalleryPages.Log(kind, newestFirst, sample, append: Append);
        internal void Attach(IUiSurface opened) => surface = opened;

        internal void Append()
        {
            if (appended || surface is not { IsVisible: true }) return;
            var content = StepsLogGalleryPages.Log(kind, newestFirst, sample, appended: true).Content!;
            var result = surface.SetContent(content);
            if (result.Succeeded)
                appended = true;
            else
                logger.Warn("Gallery log could not append an entry (" + result.ErrorCode + "): " + result.ErrorMessage);
        }
    }
}
