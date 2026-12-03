using System;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        internal event Action? PlayerSettingsChanged
        {
            add => soundViewer.SettingsChanged += value;
            remove => soundViewer.SettingsChanged -= value;
        }

        /// <summary>Gets or sets the local viewer settings used by fake presentation and captures.</summary>
        /// <exception cref="ArgumentNullException">The supplied settings are null.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public FakeUiPlayerSettings PlayerSettings
        {
            get => soundViewer.Settings;
            set
            {
                gameThread.AssertCurrent();
                if (value == null) throw new ArgumentNullException(nameof(value));
                if (ReferenceEquals(soundViewer.Settings, value)) return;
                soundViewer.Settings = value;
                if (!value.SoundCaptions) soundViewer.ClearCaptions();
                soundViewer.SettingsChanged?.Invoke();
            }
        }
    }
}
