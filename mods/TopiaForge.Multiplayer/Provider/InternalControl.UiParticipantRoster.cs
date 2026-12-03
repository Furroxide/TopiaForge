using TopiaForge.Mods.Internal;

namespace TopiaForge.Multiplayer
{
    internal sealed partial class InternalControl : IInternalUiParticipantRosterView
    {
        ulong IInternalUiParticipantRoster.ParticipantListGeneration
        {
            get
            {
                engine.RequireOwnerThread();
                return engine.ParticipantListGeneration;
            }
        }

        UiParticipantRoster IInternalUiParticipantRosterView.CurrentRoster => engine.GetUiParticipantRoster();
    }
}
