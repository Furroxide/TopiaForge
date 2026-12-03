using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    internal static class LobbyGalleryFixture
    {
        internal const string Talk = "gallery-lobby-talk";
        internal const string Chat = "gallery-lobby-chat";
        internal const string PairedSoundPack = "f7-sound-preview";
        internal const string LocalSoundPack = "gallery-sounds";
        internal const string Feedback = "switch.click";
        private static readonly InputBinding[] TalkDefaults = { InputBinding.Key("V") };
        private static readonly InputBinding[] ChatDefaults = { InputBinding.Key("T") };

        internal static IReadOnlyList<InputBinding>? Defaults(string action) => action switch
        {
            Talk => TalkDefaults,
            Chat => ChatDefaults,
            _ => null,
        };

        internal static bool RegisterBindings(IInputService input)
        {
            var talk = input.RegisterAction(new InputActionDefinition(Talk, "Gallery example · Hold to talk", TalkDefaults));
            var chat = input.RegisterAction(new InputActionDefinition(Chat, "Gallery example · Type", ChatDefaults));
            return talk.Succeeded && chat.Succeeded;
        }
    }
}
