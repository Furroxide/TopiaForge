namespace TopiaForge.Mods.Internal
{
    internal sealed partial class RemotePlayer
    {
        public OperationResult<bool> PlaySound(UiSoundRef sound) =>
            IsPresent && backend != null ? backend.Ui(Id).PlaySound(sound) : Fail<bool>();
    }
}
