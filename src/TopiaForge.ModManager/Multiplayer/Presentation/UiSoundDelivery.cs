using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal static class UiSoundDelivery
    {
        internal const byte EventKind = 39;
    }

    internal interface IRemoteUiSoundReceiver
    {
        OperationResult<bool> PlayRemoteSound(string owner, AdmittedUiCatalogue catalogue, UiSoundRef sound, UiThemeSound entry);
        void ResetRemoteSounds();
    }
}
