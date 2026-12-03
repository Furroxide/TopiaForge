using System.Threading;
using System.Threading.Tasks;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    internal sealed class GallerySoundPreview
    {
        private readonly IUiService ui;
        private static readonly UiSoundRef[] CaptionSequence =
        {
            SoundGalleryPages.Feedback, SoundGalleryPages.Notification, SoundGalleryPages.Alert, SoundGalleryPages.CaptionTap,
        };

        private readonly PendingOperation<bool> stingerTheme = new PendingOperation<bool>();
        private readonly PendingOperation<bool> captionAudio = new PendingOperation<bool>();
        private OperationResult<bool>? warmedAudio;
        private OperationResult<bool>? waveTheme;
        private IUiSurface? surface;
        private int revision;
        private string status = "Choose a cue to play.";

        internal GallerySoundPreview(IUiService ui, CancellationToken cancellation = default)
        {
            this.ui = ui;
            stingerTheme.Begin(token => ui.Themes.PreloadAsync(SoundGalleryPages.StingerTheme, token), cancellation, 0f);
            captionAudio.Begin(PreloadCaptionSequenceAsync, cancellation, 0f);
        }

        internal UiSurfaceRequest Request(UiThemeRef? theme) => SoundGalleryPages.Request(Content(revision, status), theme);
        internal void Reset()
        {
            surface = null;
            revision = 0;
            status = "Choose a cue to play.";
        }

        internal void Follow(IUiSurface? shown) => surface = shown;

        private UiNode Content(int next, string message) =>
            SoundGalleryPages.Content(next, message, Play, ChangeRelay, Stinger, PlayCaptionSequence, Settings);

        private bool Change(int next, string message)
        {
            if (surface?.SetContent(Content(next, message)).Succeeded != true) return false;
            revision = next;
            status = message;
            return true;
        }

        private void Play(UiSoundRef cue, string message)
        {
            if (!Change(revision, message)) return;
            var result = ui.Sounds.Play(cue);
            if (!result.Succeeded) Change(revision, result.ErrorMessage);
        }

        private void ChangeRelay() => Change(revision + 1, "Relay status changed");

        private void Stinger()
        {
            if (waveTheme == null &&
                stingerTheme.Poll(0f, float.PositiveInfinity, out var ready) == PendingOperationState.Completed)
                waveTheme = ready;
            if (waveTheme?.Succeeded != true)
            {
                Change(revision, waveTheme?.ErrorMessage ?? "Wave style is loading");
                return;
            }
            if (!Change(revision, "Wave stinger requested")) return;
            var past = ui.Themes.SelectedTheme;
            var selected = ui.Themes.UseTheme(SoundGalleryPages.StingerTheme);
            if (!selected.Succeeded)
            {
                Change(revision, selected.ErrorMessage);
                return;
            }
            try
            {
                var result = ui.ShowStinger(SoundGalleryPages.Stinger());
                if (!result.Succeeded) Change(revision, result.ErrorMessage);
            }
            finally { ui.Themes.UseTheme(past); }
        }

        private async Task<OperationResult<bool>> PreloadCaptionSequenceAsync(CancellationToken cancellation)
        {
            var work = new Task<OperationResult<bool>>[CaptionSequence.Length];
            for (var index = 0; index < work.Length; index++)
                work[index] = ui.Sounds.PreloadAsync(CaptionSequence[index], cancellation);
            foreach (var result in await Task.WhenAll(work).ConfigureAwait(false))
                if (!result.Succeeded) return result;
            return OperationResult<bool>.Success(true);
        }

        private void PlayCaptionSequence()
        {
            if (warmedAudio == null &&
                captionAudio.Poll(0f, float.PositiveInfinity, out var ready) == PendingOperationState.Completed)
                warmedAudio = ready;
            if (warmedAudio?.Succeeded != true)
            {
                Change(revision, warmedAudio?.ErrorMessage ?? "Sound cues are loading");
                return;
            }
            if (!Change(revision, "Four cues requested")) return;
            foreach (var cue in CaptionSequence)
            {
                var result = ui.Sounds.Play(cue);
                if (result.Succeeded) continue;
                Change(revision, result.ErrorMessage);
                break;
            }
        }

        private void Settings() => (ui as IUiGallerySoundSettings)?.OpenSoundSettings();
    }
}
