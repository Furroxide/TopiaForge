namespace TopiaForge.Mods
{
    /// <summary>Checks palette membership for a new, structurally validated composition.</summary>
    internal static class UiIdentityAdmission
    {
        private static readonly OperationResult<bool> Admitted = OperationResult<bool>.Success(true);
        private static readonly OperationResult<bool> Missing = OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
            "A UI identity must be declared in the selected theme's palette.");

        internal static OperationResult<bool> Check(UiNode? node, UiThemeDescriptor? descriptor) =>
            ContainsOnlyKnownIdentities(node, (descriptor ?? UiThemePackParser.Default).Identities) ? Admitted : Missing;

        // A receiver with an exact palette can verify each new swatch. A previously admitted
        // swatch stays in its box if a theme revision removes its palette entry.
        internal static bool AdmitsReceivedSwatches(UiNode? content, UiIdentityPalette palette, UiNode? previous)
        {
            if (content == null) return true;
            if (previous != null && (previous.GetType() != content.GetType() || previous.Id != content.Id)) previous = null;
            if (content is UiIdentitySwatch swatch)
                return palette.TryGet(swatch.Identity.Id, out _) ||
                    previous is UiIdentitySwatch retained && retained.Identity.Id == swatch.Identity.Id;

            var children = UiNodeChildren.Of(content);
            var previousChildren = previous == null ? default : UiNodeChildren.Of(previous);
            for (var index = 0; index < children.Count; index++)
            {
                var previousChild = index < previousChildren.Count ? previousChildren[index] : null;
                if (!AdmitsReceivedSwatches(children[index], palette, previousChild)) return false;
            }

            return true;
        }

        private static bool ContainsOnlyKnownIdentities(UiNode? node, UiIdentityPalette palette)
        {
            if (node == null) return true;
            var identity = node switch
            {
                UiParticipant participant => participant.Identity,
                UiIdentitySwatch swatch => swatch.Identity,
                UiImage image => image.IdentityTint,
                _ => null,
            };
            if (identity != null && !palette.TryGet(identity.Id, out _)) return false;
            if (node is UiLog log)
            {
                for (var index = 0; index < log.Entries.Count; index++)
                    if (log.Entries[index].Speaker?.Identity is { } speaker && !palette.TryGet(speaker.Id, out _))
                        return false;
            }
            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++)
                if (!ContainsOnlyKnownIdentities(children[index], palette)) return false;
            return true;
        }
    }
}
