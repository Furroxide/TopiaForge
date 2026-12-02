namespace TopiaForge.Mods
{
    public partial interface IPlayerUi
    {
        /// <summary>Plays one declared cue to this player for a visible interface event.</summary>
        /// <param name="sound">A sound declared by the calling package.</param>
        /// <returns>Success when admitted. Returns Unavailable if the player does not support UI contract 5.</returns>
        [RequiresTopiaForge(UiKitRelease.K4)]
        OperationResult<bool> PlaySound(UiSoundRef sound) => UnavailableUiSoundService.Result;
    }
}
