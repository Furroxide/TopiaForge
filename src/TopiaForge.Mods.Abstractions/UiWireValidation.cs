using System;
using System.Text;

namespace TopiaForge.Mods
{
    /// <summary>The bounded composition contract shared by player UI, mirrored HUDs and testing hosts.</summary>
    internal static class UiWireValidation
    {
        internal const int MaximumParticipantIdBytes = 128;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal static void Validate(UiNode? node, bool requireWireMetadata = false)
        {
            UiComposition.Validate(node);
            Visit(node, requireWireMetadata);
        }

        private static void Text(string? value, int maximum = 4096)
        {
            if (value == null || value.Length > maximum)
                throw new ArgumentException("Remote UI text exceeds its " + maximum + " character limit.");
        }

        private static void Visit(UiNode? node, bool requireWireMetadata)
        {
            if (node == null) return;
            if (node.Id != null) Text(node.Id, 128);
            switch (node)
            {
                case UiText n: Text(n.Text); break;
                case UiColumn or UiRow or UiScroll or UiSplitPane or UiPadding or UiSizedBox or UiExpanded or UiSpacer or
                    UiWrap or UiGrid or UiStack or UiPositioned or UiCard or UiDivider or UiBox or UiSteps:
                    break;
                case UiProgress n: Text(n.Label, 256); break;
                case UiCountdown n: Text(n.Label, 256); break;
                case UiStatBar n: Text(n.Label, 24); break;
                case UiIcon n: Text(n.SemanticLabel, 256); break;
                case UiImage n:
                    Text(n.SemanticLabel, 256);
                    if (requireWireMetadata &&
                        (!n.Width.HasValue || !n.Height.HasValue || n.PackDescriptorDigest.Length != 32))
                        throw new ArgumentException("Resolve the image box and its package-local descriptor before encoding remote UI.");
                    if (n.IdentityTint != null &&
                        (n.Width < UiImageFrame.MinimumIdentityDimension || n.Height < UiImageFrame.MinimumIdentityDimension))
                        throw new ArgumentException("An identity-tinted image must resolve to at least 36 by 36 reference units.");
                    break;
                case UiParticipant n: CheckParticipantId(n.Participant); break;
                case UiIdentitySwatch: break;
                case UiLog n: ValidateLogEntryIds(n); break;
                case UiAnimatedSwitcher n:
                    if (requireWireMetadata && n.Cue != null && n.Cue.DescriptorDigest.Length != 32)
                        throw new ArgumentException("Resolve the switcher cue's package-local descriptor before encoding remote UI.");
                    break;
                case UiStaggered: break;
                case UiBadge n: Text(n.Text, 256); break;
                case UiPips n: Text(n.Label, 256); break;
                case UiKeyGlyph n:
                    Text(n.ActionName, 64);
                    InputDefaults(n.HasWireDefaults, n.WireDefaults.Count, requireWireMetadata);
                    break;
                case UiActionSlot n:
                    Text(n.ActionName, 64); Text(n.Label, 24);
                    Text(n.Detail ?? string.Empty, 48); Text(n.UnavailableReason ?? string.Empty, 48);
                    InputDefaults(n.HasWireDefaults, n.WireDefaults.Count, requireWireMetadata);
                    if (requireWireMetadata && n.Image != null && n.PackDescriptorDigest.Length != 32)
                        throw new ArgumentException("Resolve the action slot image's package-local descriptor before encoding remote UI.");
                    break;
                case UiButton n: Text(n.Label); break;
                case UiToggle n: Text(n.Label); break;
                case UiCheckbox n: Text(n.Label); break;
                case UiSlider n: Text(n.Label); break;
                case UiTextInput n: Text(n.Label); Text(n.Value); Text(n.Placeholder); Text(n.Error ?? string.Empty, 256); break;
                case UiTabs n:
                    Text(n.SelectedTabId, 64);
                    foreach (var tab in n.Tabs) { Text(tab.Id, 64); Text(tab.Label, 32); }
                    break;
                case UiTooltip n: Text(n.Message, 256); break;
                case UiKeyBindingField n:
                    Text(n.ActionName, 64); Text(n.Label ?? string.Empty);
                    InputDefaults(n.HasWireDefaults, n.WireDefaults.Count, requireWireMetadata);
                    break;
                case UiDropdown n:
                    Text(n.Label); Text(n.SelectedValue);
                    if (n.Choices.Count > 256) throw new ArgumentException("UiDropdown supports at most 256 remote choices.");
                    foreach (var choice in n.Choices) { Text(choice.Value); Text(choice.Label); }
                    break;
                case UiVirtualList n:
                    Text(n.SelectedItemId ?? "");
                    if (n.Items.Count > 4096) throw new ArgumentException("UiVirtualList supports at most 4096 remote items.");
                    foreach (var item in n.Items) { Text(item.Id); Text(item.Title); Text(item.Subtitle); Text(item.Badge); }
                    break;
                default:
                    throw new ArgumentException(node.GetType().Name + " cannot be sent to a player. Use supported declarative UI nodes.");
            }

            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++) Visit(children[index], requireWireMetadata);
        }

        private static void ValidateLogEntryIds(UiLog log)
        {
            for (var index = 0; index < log.Entries.Count; index++)
            {
                if (log.Entries[index].Id is not { } id) continue;
                try { _ = Utf8.GetByteCount(id); }
                catch (EncoderFallbackException)
                {
                    throw new ArgumentException("A remote log entry id must contain valid Unicode.");
                }
            }
        }

        private static void CheckParticipantId(string participant)
        {
            int bytes;
            try { bytes = Utf8.GetByteCount(participant); }
            catch (EncoderFallbackException) { throw new ArgumentException("A remote participant id must contain valid Unicode."); }
            if (bytes > MaximumParticipantIdBytes)
                throw new ArgumentException("A remote participant id must fit in 128 UTF-8 bytes.");
        }

        private static void InputDefaults(bool hasDefaults, int count, bool required)
        {
            if ((required && !hasDefaults) || count > UiInputBindingHint.MaximumDefaults)
                throw new ArgumentException("Resolve the owning action's default bindings before encoding remote UI.");
        }
    }
}
