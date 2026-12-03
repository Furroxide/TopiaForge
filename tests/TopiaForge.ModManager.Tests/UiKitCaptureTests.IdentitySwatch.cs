using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        internal static void RunIdentitySwatch() => VerifyStandaloneIdentitySwatch();

        private static void VerifyStandaloneIdentitySwatch()
        {
            const string variant = """
                {"schema":1,"id":"independent-palette",
                 "identities":[{"id":"mark","name":"Mark","number":12,"color":"#226699","pattern":"dots"}]}
                """;
            using var lifetime = new FakeModLifetime();
            var ui = new FakeUiService(lifetime);
            var node = new UiIdentitySwatch(new UiIdentityRef("mark"), "standalone-mark");
            var content = new UiSizedBox(node, width: 64, height: 60);
            var request = new UiSurfaceRequest("swatch", "Palette swatch", "", UiSurfaceKind.Hud, 260, 200, content);
            Check(ui.CreateSurface(request).ErrorCode == ModErrorCode.InvalidArgument && ui.Surfaces.Count == 0,
                "An undeclared standalone identity refuses admission before any surface is created.");
            Check(ui.AddThemeFixture(variant).Succeeded && ui.Themes.UseTheme(new UiThemeRef("independent-palette")).Succeeded,
                "Select a palette entry absent from the kit.");
            Check(ui.CreateSurface(new UiSurfaceRequest("clip", "Clipped swatch", "", UiSurfaceKind.Hud, 260, 200,
                new UiColumn(new[] { new UiSizedBox(node, width: 35, height: 36) },
                    new UiFlexLayout(crossAxisAlignment: UiCrossAxisAlignment.Start)))).ErrorCode == ModErrorCode.InvalidArgument,
                "A standalone swatch cannot be squeezed or silently clipped inside a smaller allocation.");
            using var surface = Make(ui, request);
            ui.CompletePendingThemeRegistrations();
            var styled = surface.Capture(Viewport);
            Check(styled.CheckAccessibility().Count == 0 && Row(styled, "standalone-mark") is
            {
                IdentityNumber: 12, IdentityPattern: "dots", SemanticLabel: "Mark, 12",
                Width: 36, Height: 36, UsedFallback: false, IsRendered: true
            } &&
                Child(styled, "standalone-mark", "IdentityNumber") is { Text: "12", ContrastRatio: >= 4.5f } &&
                Child(styled, "standalone-mark", "IdentitySwatch").FillColor == "#226699",
                "The independent 36-unit swatch emits the inferred name and number, readable digits, and real palette paint. " +
                string.Join(", ", styled.CheckAccessibility().Select(issue => $"{issue.Kind} {issue.Path}")) + " " +
                string.Join(", ", styled.Nodes.Select(row =>
                    $"{row.Id} {row.Kind} [{row.Width}×{row.Height}] {row.SemanticLabel} {row.InkColor}/{row.FillColor} {row.IsRendered}")));
            Check(ui.ApplyAccessibility(new UiAccessibilityPreferences(true, 2f, true)).Succeeded,
                "Enable viewer high contrast, scale and reduced motion.");
            var high = surface.Capture(Viewport);
            var prior = Row(high, "standalone-mark");
            Check(high.CheckAccessibility().Count == 0 && prior is { Width: 72, Height: 72 } &&
                Child(high, "standalone-mark", "IdentityBoundary") is { BorderWidthPixels: 6, ContrastRatio: >= 3f } &&
                Child(high, "standalone-mark", "IdentityNumber").ContrastRatio >= 7f,
                "The resolved dark kit scheme keeps a readable label with a scaled three-unit edge.");
            Check(ui.Themes.UseTheme(null).Succeeded, "A theme selection cannot evict already admitted swatch geometry.");
            var fallback = surface.Capture(Viewport);
            var missing = Row(fallback, "standalone-mark");
            Check(fallback.CheckAccessibility().Count == 0 &&
                missing is
                {
                    IsRendered: true, UsedFallback: true, IdentityNumber: null, IdentityPattern: null,
                    SemanticLabel: "Unknown identity"
                } &&
                (missing.X, missing.Y, missing.Width, missing.Height) == (prior.X, prior.Y, prior.Width, prior.Height) &&
                Child(fallback, "standalone-mark", "IdentityNumber").Text == "?" &&
                Child(fallback, "standalone-mark", "IdentitySwatch").FillColor == "#7F7F7F",
                "The same retained box repaints neutral with a readable question mark and an inferred fallback label.");
            Check(surface.SetContent(new UiIdentitySwatch(new UiIdentityRef("mark"), "new-mark")).ErrorCode ==
                ModErrorCode.InvalidArgument && surface.TryFindNode("standalone-mark", out _),
                "Replacing an admitted composition applies the current palette without dropping its previous view on refusal.");

            for (var index = 0; index < 10; index++) _ = surface.SetContent(content);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 10_000; index++) _ = surface.SetContent(content);
            Check(GC.GetAllocatedBytesForCurrentThread() == before,
                "Reapplying the retained composition after its palette change allocates no bytes at rest.");
        }
    }
}
