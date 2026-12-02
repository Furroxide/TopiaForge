using System;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed class GalleryMotionPreview
    {
        private readonly bool stagger;
        private IUiSurface? surface;
        private UiTransition preset = UiTransition.Fade;
        private MotionLayout layout;
        private int revision;
        private bool alternate;
        private bool present = true;

        internal GalleryMotionPreview(bool stagger) => this.stagger = stagger;

        internal UiSurfaceRequest Request(UiThemeRef? theme)
        {
            var request = new UiSurfaceRequest(stagger ? MotionGalleryPages.StaggerSurface : MotionGalleryPages.SwitcherSurface,
                stagger ? "Staggered layouts" : "Switcher presets", "", UiSurfaceKind.Window, 760f, 430f, Content());
            return theme == null ? request : request.WithTheme(theme);
        }

        internal void Follow(IUiSurface? opened) => surface = opened;

        private UiNode Content() => stagger
            ? MotionGalleryPages.StaggerContent(layout, revision, SelectLayout, AdvanceKey)
            : MotionGalleryPages.SwitcherContent(preset, revision, alternate, present, SelectPreset,
                ChangeKey, KeepKey, ToggleChild);

        private void SelectPreset(string value)
        {
            if (!Enum.TryParse<UiTransition>(value, out var next) || preset == next) return;
            preset = next;
            Refresh();
        }

        private void SelectLayout(string value)
        {
            if (!Enum.TryParse<MotionLayout>(value, out var next) || layout == next) return;
            layout = next;
            AdvanceKey();
        }

        private void AdvanceKey()
        {
            revision++;
            Refresh();
        }

        private void ChangeKey()
        {
            alternate = !alternate;
            AdvanceKey();
        }

        private void KeepKey()
        {
            alternate = !alternate;
            Refresh();
        }

        private void ToggleChild()
        {
            present = !present;
            Refresh();
        }

        private void Refresh()
        {
            if (surface?.IsVisible == true) _ = surface.SetContent(Content());
        }
    }
}
