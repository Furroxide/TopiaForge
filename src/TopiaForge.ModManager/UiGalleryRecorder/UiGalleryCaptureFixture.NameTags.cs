using System;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    internal static partial class UiGalleryCaptureFixture
    {
        internal static UiThemeDescriptor NameTagSampleBackdrop => UiGallerySurvivalTheme.Descriptor;

        private static UiSurfaceRequest? MatchNameTags(string owner, UiWireEnvelope? envelope, UiSurfaceRequest request,
            UiThemeDescriptor? declared)
        {
            if (request.Title != "Name tags" || request.Kind is not (UiSurfaceKind.Window or UiSurfaceKind.Hud)) return null;
            var remote = envelope != null;
            if (remote && (request.Theme != null || !IsTransportId(request.Id, "remote-"))) return null;

            var id = remote ? envelope!.ThemeId : DeclaredThemeId(declared);
            UiThemeRef? theme = null;
            if (id != null)
            {
                if (id != FoundationPages.SurvivalTheme.Id || !SameDescriptor(declared, UiGallerySurvivalTheme.Descriptor) ||
                    (remote && !envelope!.DescriptorDigest.Span.SequenceEqual(UiGallerySurvivalTheme.Descriptor.Digest.Span)))
                    return null;
                theme = FoundationPages.SurvivalTheme;
            }
            else if (DeclaredThemeId(declared) != null) return null;
            if (!remote && request.Theme != null && !Equals(request.Theme, theme)) return null;

            if (owner == Owner) return Matches(NametagGalleryPages.Local(request.Kind, theme));
            for (var index = 0; index < NametagGalleryPages.StepCount; index++)
            {
                var paired = Matches(NametagGalleryPages.Paired((NametagGalleryStep)index, remote, request.Kind, theme));
                if (paired != null) return paired;
            }

            return null;

            UiSurfaceRequest? Matches(UiSurfaceRequest expected) => request.Dismissible == expected.Dismissible &&
                SameStatusSurface(request, expected, remote) && SameNode(request.Content, expected.Content) ? expected : null;
        }
    }
}
