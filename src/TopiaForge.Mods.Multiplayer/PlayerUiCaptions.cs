namespace TopiaForge.Mods
{
    public partial interface IPlayerUi
    {
        /// <summary>Gets captions addressed only to this player, available on UI contract version 4 and later.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        IUiCaptions Captions => UnavailableUiCaptions.Instance;
    }
}
