using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryPresentation
    {
        private readonly IUiGalleryCaptionPreview? captionPreview;
        private IDisposable? thinkingSample;
        private UiGalleryListeningSample? listeningSample;

        private void ShowCaption(CaptionExample example)
        {
            if (!IsShowing) return;
            switch (example)
            {
                case CaptionExample.ThinkingBubble:
                case CaptionExample.ThinkingBand:
                    StartThinkingSample(example == CaptionExample.ThinkingBubble);
                    break;
                case CaptionExample.Listening:
                    ClearCaptionSamples();
                    listeningSample = captionPreview?.BeginListeningSample();
                    launcher!.SetBody(listeningSample == null ? "Enable Gallery capture to try this sample." :
                        "Choose a finish action. This sample uses no microphone.");
                    break;
                case CaptionExample.Heard:
                case CaptionExample.Missed:
                    FinishListeningSample(example == CaptionExample.Heard);
                    break;
                default:
                    ShowScriptedCaption(example);
                    break;
            }
        }

        private void StartThinkingSample(bool bubble)
        {
            IEntity? source = null;
            if (bubble && !TryFindCaptionSource(out source)) return;
            ClearCaptionSamples();
            thinkingSample = captionPreview?.BeginThinkingSample(source);
            launcher!.SetBody(thinkingSample == null ? "Enable Gallery capture to try this sample." : string.Empty);
        }

        private void FinishListeningSample(bool heard)
        {
            if (listeningSample == null)
            {
                launcher!.SetBody("Start the listening sample first.");
                return;
            }

            listeningSample.Finish(heard);
            listeningSample = null;
            launcher!.SetBody(string.Empty);
        }

        private void ShowScriptedCaption(CaptionExample example)
        {
            IEntity? source = null;
            if (example == CaptionExample.Anchored && !TryFindCaptionSource(out source)) return;
            ClearCaptionSamples();

            launcher!.SetBody(source == null ? string.Empty : "Close this window to turn away from the captioned entity.");
            var survival = ui.Themes.SelectedTheme?.Equals(IdentityGalleryPages.SampleTheme) == true;
            foreach (var request in CaptionGalleryPages.Requests(example, survival, source))
            {
                var shown = ui.Captions.Show(request);
                if (shown.ErrorCode == ModErrorCode.RateLimited)
                {
                    launcher.SetBody("Wait for the captions to clear before trying another example.");
                    return;
                }

                if (!Accept(shown, "show a caption")) return;
            }
        }

        private bool TryFindCaptionSource(out IEntity? source)
        {
            if (context.LocalPlayer.TryGetSnapshot(out var player) && player != null &&
                context.Physics.TryRaycast(player.AimRay, CaptionGalleryPages.AnchorRange, out var hit) &&
                hit?.Entity is { IsAlive: true } anchor)
            {
                source = anchor;
                return true;
            }

            source = null;
            launcher!.SetBody(CaptionGalleryPages.AimAtEntity);
            return false;
        }

        private void ClearCaptionSamples()
        {
            thinkingSample?.Dispose();
            thinkingSample = null;
            listeningSample?.Dispose();
            listeningSample = null;
        }
    }
}
