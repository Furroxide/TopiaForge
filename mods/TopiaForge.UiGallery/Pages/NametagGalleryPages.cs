using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    internal enum NametagGalleryStep { Decorated, TagHidden, AvatarHidden, Released }

    internal static class NametagGalleryPages
    {
        internal const string LocalId = "gallery-name-tags";
        internal const int StepCount = 4;
        internal const string Badge = "Survey";
        internal const UiGlyph Marker = UiGlyph.Flag;
        internal static readonly UiIdentityRef Identity = new UiIdentityRef("sky");
        internal static readonly float[] SampleDistances = { 1f, 12f, 39f };

        internal static UiSurfaceRequest Local(UiSurfaceKind kind, UiThemeRef? theme) =>
            Surface(LocalId, "Name tags", kind, theme, new UiColumn(
                new UiText("Distance comparison", UiTextStyle.Heading),
                new UiText("View Relay at 1 m, 12 m and 39 m. The name keeps its size as its opacity fades."),
                new UiText("In a paired session, walk behind a wall to check line of sight."),
                new UiText("Survey", UiTextStyle.Label, id: "gallery-tag-badge")));

        internal static UiSurfaceRequest Paired(NametagGalleryStep step, bool guest, UiSurfaceKind kind, UiThemeRef? theme)
        {
            var (id, status) = step switch
            {
                NametagGalleryStep.Decorated => ("decorated", "Both viewers receive a badge, numbered identity and flag."),
                NametagGalleryStep.TagHidden => ("tag-hidden", guest ? "The host’s tag is hidden on this guest." : "The guest’s tag remains visible in clear sight."),
                NametagGalleryStep.AvatarHidden => ("avatar-hidden", guest ? "The host’s avatar and tag are hidden here." : "The guest’s avatar and tag stay available to the host."),
                _ => ("released", "The paired leases are retired. Look for an ordinary name tag in clear sight."),
            };
            return Surface(LocalId + "-" + id + (guest ? "-guest" : "-host"), "Name tags", kind, theme, new UiColumn(
                new UiText(guest ? "Remote guest" : "Listen host", UiTextStyle.Heading),
                new UiText(status, UiTextStyle.Label, id: "gallery-tag-state"),
                new UiText("Face the other player within 40 m. Step behind a wall and back to check visibility."),
                new UiText("F7 advances the paired fixture.", UiTextStyle.Caption)));
        }

        private static UiSurfaceRequest Surface(string id, string title, UiSurfaceKind kind, UiThemeRef? theme, UiNode content)
        {
            var request = new UiSurfaceRequest(id, title, "", kind, width: 516f, height: 300f, content: content);
            if (kind == UiSurfaceKind.Hud) request = request.WithHudAnchor(UiHudAnchor.TopRight).WithHudVisibility(UiHudVisibility.Always);
            return theme == null ? request : request.WithTheme(theme);
        }
    }
}
