namespace TopiaForge.Mods.Internal
{
    internal sealed partial class RemotePlayer : IUiCaptions
    {
        public IUiCaptions Captions { get { directory.CheckThread(); return this; } }

        OperationResult<bool> IUiCaptions.Show(UiCaptionRequest request) =>
            IsPresent && backend != null ? backend.Ui(Id).Captions.Show(request) : Fail<bool>();
    }
}
