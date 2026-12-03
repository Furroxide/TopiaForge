namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakePlayerDirectory
    {
        private sealed partial class FakeTargetUi : IUiCaptions
        {
            private static readonly OperationResult<bool> CaptionsUnsupported = OperationResult<bool>.Failure(
                ModErrorCode.Unavailable, "This player does not support captions.");

            public IUiCaptions Captions => this;

            OperationResult<bool> IUiCaptions.Show(UiCaptionRequest request)
            {
                if (!owner.Allowed(id)) return Refused<bool>();
                var viewer = owner.State(id);
                if (id.Value != "local" && viewer.UiContractVersion < UiWireCodec.IdentityContractVersion)
                    return CaptionsUnsupported;
                return viewer.Ui.ShowTargetedCaption(request, owner.State(new ParticipantId("local")).Ui);
            }
        }
    }
}
