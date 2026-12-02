using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService : IUiGalleryCaptionPreview
    {
        private static readonly object CaptionThinkingSampleKey = new object();

        IDisposable? IUiGalleryCaptionPreview.BeginThinkingSample(IEntity? source) =>
            CanRecordLocalGallery
                ? CaptionScope()?.BeginThinkingCaption(UiGalleryCaptionSamples.Thinking(source), CaptionThinkingSampleKey)
                : null;

        UiGalleryListeningSample? IUiGalleryCaptionPreview.BeginListeningSample() =>
            CanRecordLocalGallery && CaptionScope()?.BeginListeningCaption() is { } cue
                ? new UiGalleryListeningSample(cue)
                : null;
    }
}
