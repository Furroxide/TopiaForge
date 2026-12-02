namespace TopiaForge.Mods.Testing
{
    /// <summary>Describes one simulated sound that began playing on this fake viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class FakePlayedSound
    {
        internal FakePlayedSound(UiSoundRef sound, UiThemeSound entry, string source, bool audible)
        {
            PackId = sound.PackId;
            SoundId = sound.SoundId;
            Category = entry.Category switch
            {
                UiSoundCategory.Feedback => "feedback",
                UiSoundCategory.Notification => "notification",
                _ => "alert",
            };
            Source = source;
            Audible = audible;
        }

        /// <summary>Gets the admitting package's theme pack id.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string PackId { get; }
        /// <summary>Gets the sound id.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string SoundId { get; }
        /// <summary>Gets the authored sound category.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string Category { get; }
        /// <summary>Gets the local play, switcher, stinger or addressed player that produced the cue.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string Source { get; }
        /// <summary>Gets whether this simulated viewer could hear the cue at its start.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public bool Audible { get; }
    }
}
