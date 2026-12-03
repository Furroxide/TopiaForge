using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        private sealed partial class UnityUiLayoutRenderer
        {
            private readonly UiParticipantReadoutSource? participantReadouts;
            private Dictionary<UiNode, TopiaForgeParticipantView>? participantMeasurements;
            private List<(UiParticipant Node, TopiaForgeParticipantView Widget)>? participantViews;

            internal bool RefreshDynamicLeaves()
            {
                var changed = RefreshKeyGlyphs();
                if (participantViews == null) return changed;
                for (var index = 0; index < participantViews.Count; index++)
                {
                    var view = participantViews[index];
                    changed |= ReadParticipant(view.Node, view.Widget);
                }
                return changed;
            }

            private void CreateParticipant(NativeNode view, UiParticipant node, UiPaintRole backdrop)
            {
                var participant = new TopiaForgeParticipantView(view.Container, node, backdrop);
                ReadParticipant(node, participant);
                view.Participant = participant;
                (participantMeasurements ??= new Dictionary<UiNode, TopiaForgeParticipantView>(NodeIdentity.Instance)).TryAdd(node, participant);
                (participantViews ??= new List<(UiParticipant, TopiaForgeParticipantView)>()).Add((node, participant));
            }

            private bool ReadParticipant(UiParticipant node, TopiaForgeParticipantView widget)
            {
                var readout = participantReadouts?.Read(node) ?? UiParticipantReadouts.Unknown;
                var stateText = readout.State == UiParticipantTalkState.Unknown ? readout.Name : readout.StateLabel ?? string.Empty;
                return widget.Update(readout.Name, readout.DisplayName, stateText, readout.State);
            }
        }
    }
}
