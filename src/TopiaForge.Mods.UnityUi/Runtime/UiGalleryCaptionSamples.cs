using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods.UnityUi
{
    internal interface IUiGalleryCaptionPreview
    {
        IDisposable? BeginThinkingSample(IEntity? source);
        UiGalleryListeningSample? BeginListeningSample();
    }

    internal static class UiGalleryCaptionSamples
    {
        internal const string Transcript = "The supply lift is ready.";

        internal static UiCaptionRequest Thinking(IEntity? source) =>
            new UiCaptionRequest("thinking", new UiSpeaker("Survey robot")).WithSource(source);
    }

    internal sealed class UiGalleryListeningSample : IDisposable
    {
        private IInternalListeningCaption? cue;

        internal UiGalleryListeningSample(IInternalListeningCaption cue) => this.cue = cue;

        internal void Finish(bool heard)
        {
            var active = cue;
            cue = null;
            active?.Complete(heard ? UiGalleryCaptionSamples.Transcript : null);
        }

        public void Dispose()
        {
            var active = cue;
            cue = null;
            active?.Dispose();
        }
    }
}
