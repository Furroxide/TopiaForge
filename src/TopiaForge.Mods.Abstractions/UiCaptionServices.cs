namespace TopiaForge.Mods
{
    public partial interface IUiService
    {
        /// <summary>Gets the mod scope's capability to show captions to the local player.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        IUiCaptions Captions => UnavailableUiCaptions.Instance;
    }

    /// <summary>Shows captions owned by a mod scope to this capability's viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public interface IUiCaptions
    {
        /// <summary>Requests a caption in the viewer's kit presentation, subject to their accessibility preferences.</summary>
        /// <param name="request">The caption text, optional speaker, tags, source and minimum time.</param>
        /// <returns>Success when accepted, or a failure when the viewer or caption capability is unavailable or rate-limited.</returns>
        [RequiresTopiaForge(UiKitRelease.K3)]
        OperationResult<bool> Show(UiCaptionRequest request);
    }

    internal sealed class UnavailableUiCaptions : IUiCaptions
    {
        internal static readonly IUiCaptions Instance = new UnavailableUiCaptions();

        private static readonly OperationResult<bool> Result = OperationResult<bool>.Failure(
            ModErrorCode.Unavailable, "This UI host does not provide captions. Update its implementation.");

        private UnavailableUiCaptions() { }

        public OperationResult<bool> Show(UiCaptionRequest request) => Result;
    }
}
