using System;
using TopiaForge.Mods;

namespace TopiaForge.CreatorTools.Shared
{
    internal sealed partial class CreatorWorkbench
    {
        private void MarkOwnedSpawn(CreatorRosterEntry entry)
        {
            if (options.ProjectScope != CreatorProjectScope.Sandbox || !entry.Owned || entry.Entity is not { } entity)
                return;
            if (robots.TryGetPlayerEntity(out var player) && player != null &&
                string.Equals(entity.Id, player.Id, StringComparison.Ordinal))
                return;

            var label = "Spawned " + entry.Kind.ToString().ToLowerInvariant();
            var request = UiWorldMarkerRequest.For(entity, label).WithEdgeArrow(false);
            if (context.Ui.Markers.Add(request).TryGetValue(out var marker)) entry.Marker = marker;
        }
    }
}
