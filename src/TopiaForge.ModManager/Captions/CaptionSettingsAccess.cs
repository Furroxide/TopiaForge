namespace TopiaForge.ModManager
{
    public sealed partial class ModRuntime
    {
        internal UiCaptionPlayerSettings CaptionSettings { get; }
    }

    public sealed partial class TopiaForgeModManagerPlugin
    {
        internal UiCaptionPlayerSettings CaptionSettings => runtime.CaptionSettings;
    }
}
