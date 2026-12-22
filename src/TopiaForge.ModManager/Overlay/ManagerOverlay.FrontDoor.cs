using TopiaForge.ModManager.Sessions;

namespace TopiaForge.ModManager
{
    /// <summary>What the main menu's front door reads from the overlay, and the two shortcuts it opens.</summary>
    internal sealed partial class ManagerOverlay
    {
        /// <summary>Live multiplayer is on, so the front door offers hosting and joining.</summary>
        internal bool MultiplayerAvailable => HasMultiplayer && multiplayer.IsAvailable;

        /// <summary>This game follows someone else's session, so the front door shows the waiting card.</summary>
        internal bool WaitingInSomeoneElsesGame => HasMultiplayer && multiplayer.IsJoined;

        /// <summary>The runtime's own line for why a joined game waits, or empty. Changes only with the follow's state.</summary>
        internal string WaitingLine => multiplayer.WaitingLine;

        /// <summary>Opens MULTIPLAYER on HOST, from the front door's HOST.</summary>
        public void ShowHost()
        {
            multiplayer.SelectTab(MultiplayerSubTab.Host);
            ShowMultiplayer();
        }

        /// <summary>Opens MULTIPLAYER on SESSION, where a joined player leaves.</summary>
        public void ShowSession()
        {
            multiplayer.SelectTab(MultiplayerSubTab.Session);
            ShowMultiplayer();
        }
    }
}
