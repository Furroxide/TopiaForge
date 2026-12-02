using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager.Sessions
{
    /// <summary>Creates a viewer-local row, including for a virtualized table cell.</summary>
    internal delegate IMultiplayerParticipantRow CreateMultiplayerParticipantRow(TopiaForgeContainer parent, bool pooled);

    internal interface IMultiplayerParticipantRow
    {
        string? ParticipantKey { get; }
        void Bind(string participantKey);
        void Refresh(bool selected);
    }
}
