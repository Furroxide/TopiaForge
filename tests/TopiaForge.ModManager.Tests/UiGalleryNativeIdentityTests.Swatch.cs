namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryNativeIdentityTests
    {
        internal const string StandaloneSwatchCases = """
            using System.Linq;
            using TopiaForge.Mods;
            using TopiaForge.ModManager;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;

            public static partial class NativeIdentityCases
            {
                private static void StandaloneSwatch()
                {
                    var seat = new Stage(new UiIdentitySwatch(new UiIdentityRef("sky"), "standalone"));
                    var view = Rect(seat.Node, "Standalone identity", 66, 70, 36, 36);
                    var swatch = Rect(view, "Identity swatch", 66, 70, 36, 36);
                    Rounded(swatch, "Identity fill", SwatchFill, 66, 70, 36, 36, 4);
                    var mark = Rect(swatch, "Identity pattern", 69, 73, 30, 30)
                        .Attach(new TopiaForgeIdentityPatternGraphic { Pattern = UiIdentityPattern.Stripes, color = new Color(PlateFill) });
                    var edge = Rounded(swatch, "Identity edge", PlateInk, 66, 70, 36, 36, 4, 2);
                    var badge = Rounded(view, "Identity number badge", PlateFill, 71, 80, 26, 22, 4);
                    var text = Text(badge.rectTransform, "Identity number", "2", 71, 80, 26, 22);
                    Check(seat.Read("gallery-identity-swatch", null, out var tree, out _) &&
                        tree!.CheckAccessibility().Count == 0 &&
                        tree.Nodes.Single(node => node.Kind == nameof(UiIdentitySwatch)) is
                            { Width: 36, Height: 36, IdentityNumber: 2, SemanticLabel: "Sky, 2", IdentityPattern: "stripes" } &&
                        tree.Nodes.Single(node => node.Kind == "IdentityNumber") is { Text: "2", SemanticLabel: "Sky, 2", ContrastRatio: >= 4.5f },
                        "The recorder observes the actual native hierarchy, readable number and fixed standalone box.");
                    mark.Pattern = UiIdentityPattern.Dots;
                    Check(seat.Read("gallery-identity-swatch", null, out tree, out _) &&
                        HasIssue(tree!, UiAccessibilityIssueKind.InvalidLayout),
                        "A wrong native paint pattern cannot serve as standalone identity evidence.");
                    mark.Pattern = UiIdentityPattern.Stripes;
                    edge.enabled = false;
                    Check(seat.Read("gallery-identity-swatch", null, out tree, out _) &&
                        HasIssue(tree!, UiAccessibilityIssueKind.InvalidLayout),
                        "A hidden native border is diagnosed.");
                    edge.enabled = true;
                    text.text = "Foreign value";
                    Check(!seat.Read("gallery-identity-swatch", null, out _, out _),
                        "The recorder refuses an unexpected number rather than exporting arbitrary TMP text.");
                    var retained = new Stage(new UiIdentitySwatch(new UiIdentityRef("missing"), "standalone"));
                    view = Rect(retained.Node, "Standalone identity", 66, 70, 36, 36);
                    swatch = Rect(view, "Identity swatch", 66, 70, 36, 36);
                    Rounded(swatch, "Identity fill", UiIdentityPresentation.UnknownColor, 66, 70, 36, 36, 4);
                    Rect(swatch, "Identity pattern", 69, 73, 30, 30)
                        .Attach(new TopiaForgeIdentityPatternGraphic { Pattern = UiIdentityPattern.Solid, color = new Color(PlateFill) });
                    Rounded(swatch, "Identity edge", PlateInk, 66, 70, 36, 36, 4, 3);
                    badge = Rounded(view, "Identity number badge", PlateFill, 71, 80, 26, 22, 4);
                    Text(badge.rectTransform, "Identity number", "?", 71, 80, 26, 22);
                    Check(retained.Read("gallery-identity-swatch", null, out tree, out _, highContrast: true) &&
                        tree!.CheckAccessibility().Count == 0 &&
                        tree.Nodes.Single(node => node.Kind == nameof(UiIdentitySwatch)) is
                            { Width: 36, Height: 36, UsedFallback: true, IdentityNumber: null, SemanticLabel: "Unknown identity" } &&
                        tree.Nodes.Single(node => node.Kind == "IdentityNumber").Text == "?",
                        "The native capture exposes the question mark and unchanged logical dimensions after palette removal.");
                }
            }
            """;
    }
}
