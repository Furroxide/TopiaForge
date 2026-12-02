using TopiaForge.Mods.UnityUi;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private bool motionHudPreview;

        private GallerySoundPreview? soundPreview;

        private void BuildMotion(TopiaForgeContainer page)
        {
            var examples = page.Row(TopiaForgeGap.Sm);
            examples.Button("Switcher presets", () => ShowMotionPreview(stagger: false), TopiaForgeButtonStyle.Outline);
            examples.Button("Staggered layouts", () => ShowMotionPreview(stagger: true), TopiaForgeButtonStyle.Outline);
            examples.Button("HUD transition", ShowMotionHudPreview, TopiaForgeButtonStyle.Outline);
            examples.Button("Sound cues", ShowSoundPreview, TopiaForgeButtonStyle.Outline);
            examples.Button("Screen effects", ShowScreenEffects, TopiaForgeButtonStyle.Outline);
            Pages.MotionPage.Build(page);
        }

        private void ShowSoundPreview()
        {
            var sound = soundPreview ??= new GallerySoundPreview(previewUi, context.Lifetime.StoppingToken);
            sound.Reset();
            ShowSafePreview(sound.Request(PreviewTheme));
            sound.Follow(preview);
        }

        private void ShowMotionPreview(bool stagger)
        {
            var motion = new GalleryMotionPreview(stagger);
            ShowSafePreview(motion.Request(PreviewTheme));
            motion.Follow(preview);
        }

        private void ShowMotionHudPreview()
        {
            if (disposed || preview != null) return;
            ShowSafePreview(Pages.MotionGalleryPages.HudTransitions(PreviewTheme));
            motionHudPreview = preview != null;
        }
    }
}
