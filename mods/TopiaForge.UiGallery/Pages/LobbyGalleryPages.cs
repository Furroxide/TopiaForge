using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Samples.Ui;

namespace TopiaForge.UiGallery.Pages
{
    internal static class LobbyGalleryPages
    {
        internal const string Talk = LobbyGalleryFixture.Talk;
        internal const string Chat = LobbyGalleryFixture.Chat;

        internal static bool RegisterBindings(IInputService input) => LobbyGalleryFixture.RegisterBindings(input);

        internal static OperationResult<ExampleLobby> OpenLobby(IModContext context, IReadOnlyList<IPlayer> players,
            UiSurfaceKind presentation, UiSoundRef feedback) =>
            ExampleLobby.Open(context, players, presentation, Talk, Chat, feedback);
    }
}
