namespace TopiaForge.Mods
{
    public partial interface IPlayerUi
    {
        /// <summary>Gets the current package's world markers shown only to this player.</summary>
        /// <remarks>A viewer below UI contract version 4 returns <see cref="ModErrorCode.Unavailable"/> when adding a marker.</remarks>
        [RequiresTopiaForge(UiKitRelease.K3)]
        IUiWorldMarkers Markers => UnavailableUiWorldMarkers.Instance;
    }
}
