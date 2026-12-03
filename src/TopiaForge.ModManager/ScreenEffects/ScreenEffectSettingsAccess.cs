namespace TopiaForge.ModManager
{
    public sealed partial class ModRuntime
    {
        internal UiScreenEffectPlayerSettings ScreenEffectSettings { get; }
    }

    public sealed partial class TopiaForgeModManagerPlugin
    {
        internal UiScreenEffectPlayerSettings ScreenEffectSettings => runtime.ScreenEffectSettings;
    }
}
