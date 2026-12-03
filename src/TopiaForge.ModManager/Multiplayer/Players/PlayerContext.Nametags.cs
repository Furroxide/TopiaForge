using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class PlayerContext : IInternalPlayerNametagBackend
    {
        OperationResult<IViewLease> IInternalPlayerNametagBackend.HideNametags(
            IReadOnlyList<ParticipantId> viewers, IReadOnlyList<ParticipantId>? targets) =>
            Runtime.ChangeNametags(this, viewers, targets, default, null);

        OperationResult<IViewLease> IInternalPlayerNametagBackend.DecorateNametags(
            IReadOnlyList<ParticipantId> viewers, ParticipantId target, NametagDecoration decoration) =>
            Runtime.ChangeNametags(this, viewers, null, target, decoration);
    }

    internal sealed partial class MultiplayerPlayers
    {
        internal OperationResult<IViewLease> ChangeNametags(PlayerContext owner, IReadOnlyList<ParticipantId> viewers,
            IReadOnlyList<ParticipantId>? targets, ParticipantId target, NametagDecoration? decoration) =>
            runtime.WorldViews is RuntimeWorldViews views
                ? views.ChangeNametags(owner, viewers, targets, target, decoration)
                : PlayerDirectory.Unavailable<IViewLease>();
    }
}
