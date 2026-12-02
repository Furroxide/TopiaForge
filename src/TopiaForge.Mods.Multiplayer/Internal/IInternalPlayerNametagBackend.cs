using System.Collections.Generic;

namespace TopiaForge.Mods.Internal
{
    /// <summary>The provider applies one change for an entire captured audience in the consuming player scope.</summary>
    internal interface IInternalPlayerNametagBackend
    {
        // A null target list follows future joins. The provider validates authority and admits every viewer
        // before publishing or applying any part of the change.
        OperationResult<IViewLease> HideNametags(IReadOnlyList<ParticipantId> viewers, IReadOnlyList<ParticipantId>? targets);
        OperationResult<IViewLease> DecorateNametags(IReadOnlyList<ParticipantId> viewers, ParticipantId target, NametagDecoration decoration);
    }

    internal static class NametagLimits
    {
        internal const int MaximumPlayers = 256;
        internal const int MaximumLeasesPerViewer = 256;
        internal const int WireVersion = 5;
    }
}
