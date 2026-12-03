using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Retains only the verified authored children that may still be painted during an exit.</summary>
    internal sealed class UiGalleryMotionHistory
    {
        private UiNode? previous;
        private Dictionary<string, UiNode> outgoing = new Dictionary<string, UiNode>(StringComparer.Ordinal);

        internal UiGalleryMotionHistory(UiNode? initial) => previous = initial;

        internal IReadOnlyDictionary<string, UiNode> Outgoing => outgoing;

        internal void Commit(UiNode? verified)
        {
            var next = new Dictionary<string, UiNode>(StringComparer.Ordinal);
            if (previous != null && verified != null) Visit(verified);
            previous = verified;
            outgoing = next;

            void Visit(UiNode node)
            {
                if (node is UiAnimatedSwitcher { Child: not null } switcher &&
                    UiLayoutTree.TryFind(previous, switcher.Id!, out var old, out _) && old is UiAnimatedSwitcher prior)
                {
                    var change = UiSwitcherChange.Between(previous, switcher);
                    if (change.Exits && prior.Child != null && switcher.Exit != UiTransition.None)
                        next.Add(switcher.Id!, prior.Child);
                    else if (!change.HasVisibleChange && outgoing.TryGetValue(switcher.Id!, out var active))
                        next.Add(switcher.Id!, active);
                }
                var children = UiNodeChildren.Of(node);
                for (var index = 0; index < children.Count; index++) Visit(children[index]);
            }
        }
    }
}
