using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        private sealed partial class UnityUiSurface
        {
            private UiParticipantReadoutSource? participantReadouts;

            internal void AttachParticipants(UiParticipantReadoutSource source) => participantReadouts = source;

            internal UiParticipantReadout Read(UiParticipant participant) =>
                (participantReadouts ?? throw new InvalidOperationException("The surface has no participant readout source."))
                .Read(participant);
        }
    }
}
