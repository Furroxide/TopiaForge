namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryNativeStatusTests
    {
        private const string DecorationRecorderCases = """"
            using System;
            using System.Linq;
            using System.Text;
            using TMPro;
            using TopiaForge.ModManager;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            public static class NativeDecorationCases
            {
                private static readonly UiThemeDescriptor Theme = ReadTheme();
                private static readonly UiThemeScheme Scheme = Theme.SelectScheme(hud: true, highContrast: false);
                private static readonly UiThemeColor Fill = Scheme.GetPair(UiPaintRole.Surface).Fill;
                private static readonly UiThemeColor Ink = Scheme.GetPair(UiPaintRole.Surface).On;
                private static readonly Sprite Atlas = new Sprite();

                public static void Run()
                {
                    CardFrameNeedsVisibleRim();
                    BandUsesItsPaintedStrip();
                    BackgroundVisibilityRequiresPaint();
                    BadgeUsesItsRealRotation();
                    Console.WriteLine("Native decoration recorder passed Card and Box art, Badge frame and tilt, clipped paint and stable geometry reads.");
                }

                private static void CardFrameNeedsVisibleRim()
                {
                    var (scene, artwork) = MakeCard("frame", housedInFill: false);
                    var row = scene.Row();
                    Check(row is { DecorationMode: "frame", DecorationImageId: "panel", BorderWidthPixels: 0, IsRendered: true },
                        "An enabled Card frame reports its observed artwork in the original panel row.");
                    Check(scene.Capture().Nodes.Single(node => node.Id == "copy").ContrastRatio >= 4.5f,
                        "The Card frame keeps the readable opaque fill beneath its text.");

                    scene.Viewport.Frame = new UiCaptureRect(108, 108, 140, 50);
                    Check(scene.Row() is { DecorationMode: null, IsRendered: true },
                        "A clipped-away rim cannot report paint merely because the frame center is visible.");
                    scene.Viewport.Frame = new UiCaptureRect(100, 100, 160, 72);
                    Check(scene.Row().DecorationMode == "frame", "An actually visible rim is reported again.");

                    var mesh = new VertexHelper();
                    artwork.Populate(mesh);
                    Span<Rect> regions = stackalloc Rect[TopiaForgeDecorationGraphic.MaximumPaintRegions];
                    Check(artwork.ReadPaintRegions(regions) == 4 && mesh.Vertices.Count == 32 &&
                        regions[0] == new Rect(0, 68, 160, 4) && regions[1] == new Rect(0, 0, 160, 4),
                        "The live frame read exposes its four exact border strips and the real mesh leaves the center clear.");

                    for (var index = 0; index < 64; index++) _ = artwork.ReadPaintRegions(regions);
                    var dirty = artwork.DirtyCalls;
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    var count = 0;
                    for (var index = 0; index < 4096; index++) count += artwork.ReadPaintRegions(regions);
                    Check(count == 4 * 4096 && GC.GetAllocatedBytesForCurrentThread() == before && artwork.DirtyCalls == dirty,
                        "Settled decoration geometry reads perform no allocation or mutation of the live graphic.");
                    Console.WriteLine("Native geometry reads allocated 0 B over 4,096 calls with zero graphic dirty operations.");

                    artwork.enabled = false;
                    scene.Border.enabled = true;
                    scene.Border.ResolvedBorderWidth = 3f;
                    Check(scene.Row(highContrast: true) is { DecorationMode: null, DecorationImageId: null, BorderWidthPixels: 3f },
                        "A high-contrast refresh records the actual strong border and clears frame facts.");
                }

                private static void BandUsesItsPaintedStrip()
                {
                    var (scene, band) = MakeCard("band", housedInFill: true);
                    Span<Rect> regions = stackalloc Rect[TopiaForgeDecorationGraphic.MaximumPaintRegions];
                    var mesh = new VertexHelper();
                    band.Populate(mesh);
                    Check(band.ReadPaintRegions(regions) == 1 && regions[0] == new Rect(148, 0, 12, 72) &&
                        mesh.Vertices.Min(item => item.Position.x) == regions[0].xMin &&
                        mesh.Vertices.Max(item => item.Position.x) == regions[0].xMax,
                        "The recorder region follows the actual right band mesh and its exact axis extent.");
                    Check(scene.Row() is { DecorationMode: "band", DecorationImageId: "strip", IsRendered: true },
                        "A visible Card band contributes its mode and image to the panel row.");
                    scene.Viewport.Frame = new UiCaptureRect(100, 100, 140, 72);
                    Check(scene.Row() is { DecorationMode: null, IsRendered: true },
                        "A viewport showing the panel but clipping the band does not report the band.");
                }

                private static void BackgroundVisibilityRequiresPaint()
                {
                    var (panel, card) = MakeCard("dots", housedInFill: true);
                    Check(panel.Row() is { DecorationMode: "background", DecorationImageId: "dots", IsRendered: true },
                        "The recorder reads actual background art on a Card from its fill child.");
                    var boxNode = new UiBox(160, 72, style: new UiStyleRef("box"), id: "subject");
                    var box = new Scene(boxNode);
                    var actual = AddArtwork(box.Plate.rectTransform, Theme.Styles["box"].Decoration!);
                    Check(box.Row() is { DecorationMode: "background", DecorationImageId: "dots", SemanticLabel: "", IsRendered: true },
                        "A Box background enters the existing Box row with no extra semantic label.");

                    actual.canvasRenderer.cull = true;
                    Check(box.Row().DecorationImageId == null, "A culled graphic cannot claim observed artwork.");
                    actual.canvasRenderer.cull = false;
                    actual.canvasRenderer.InheritedAlpha = 0f;
                    Check(box.Row().DecorationMode == null, "Zero inherited alpha makes actual artwork invisible.");
                    actual.canvasRenderer.InheritedAlpha = 1f;
                    actual.enabled = false;
                    Check(box.Row().DecorationMode == null, "An inactive graphic does not report its retained authored metadata.");
                    actual.enabled = true;
                    actual.SetArtwork(Atlas, Theme.Styles["invisible"].Decoration!, new Color(Ink));
                    var mesh = new VertexHelper();
                    actual.Populate(mesh);
                    Check(mesh.Vertices.Count > 0 && mesh.Vertices.All(item => item.Ink.a == 0) &&
                        box.Row().DecorationMode == null,
                        "Quantization that produces zero mesh alpha also suppresses a decoration fact.");

                    card.ClearArtwork();
                    Check(panel.Row().DecorationMode == null,
                        "A still-enabled graphic whose actual sprite was cleared supplies no artwork fact.");
                }

                private static void BadgeUsesItsRealRotation()
                {
                    var badge = new UiBadge("Stored", presentation: UiBadgeStyle.Outlined, icon: UiGlyph.Info,
                        style: new UiStyleRef("badge"), id: "subject");
                    var scene = new Scene(badge);
                    var art = AddArtwork(scene.Artwork, Theme.Styles["badge"].Decoration!);
                    var expected = UiBadgePresentation.Glyph(badge, highContrast: false);
                    var glyph = new RectTransform(scene.Artwork, "Badge glyph", 116, 124, 20, 20)
                        .Attach(new Image { sprite = expected, color = new Color(Ink) });
                    var label = Label(scene.Artwork, "Label", badge.Text, UiTextStyle.Label, 166, 125, 76);
                    var baseRow = scene.Row();
                    Check(baseRow.TiltDegrees == null, "An authored tilt cannot substitute for the unrotated native transform.");
                    scene.Node.localRotation = new Quaternion(new Vector3(0, 0, -12));
                    var capture = scene.Capture();
                    var row = capture.Nodes.Single(node => node.Id == "subject");
                    var observedLabel = capture.Nodes.Single(node => node.Kind == "BadgeLabel");
                    var radians = 12f * MathF.PI / 180f;
                    Check(row is { TiltDegrees: 12f, DecorationMode: "frame", DecorationImageId: "panel" } &&
                        Near(row.Width, 160f * MathF.Cos(radians) + 72f * MathF.Sin(radians)) &&
                        Near(row.Height, 160f * MathF.Sin(radians) + 72f * MathF.Cos(radians)) &&
                        observedLabel.Y + observedLabel.Height / 2f > label.rectTransform.Frame.Y + label.rectTransform.Frame.Height / 2f + 4f,
                        "The recorder derives clockwise tilt and exact rotated bounds from the real owner and descendant transforms.");
                    Check(observedLabel.SemanticLabel == badge.Text &&
                        Near(observedLabel.TextHeightPixels, Theme.GetText(UiTextStyle.Label).ReferenceSize) &&
                        capture.CheckAccessibility().Count == 0 && capture.Nodes.Count == 4,
                        "The rotated badge keeps its label, text role, glyph and flat capture shape accessible.");

                    scene.Node.localRotation = new Quaternion(new Vector3(0, 0, 12));
                    Check(scene.Row().TiltDegrees == -12f, "Opposite native rotation reports the opposite tilt.");
                    scene.Node.localRotation = default;
                    art.ClearArtwork();
                    scene.Border.enabled = true;
                    scene.Border.ResolvedBorderWidth = 3f;
                    glyph.sprite = UiBadgePresentation.Glyph(badge, highContrast: true);
                    glyph.color = new Color(Theme.SelectScheme(hud: true, highContrast: true).GetPair(UiPaintRole.Surface).On);
                    label.color = glyph.color;
                    var high = scene.Row(highContrast: true);
                    Check(high is { TiltDegrees: null, DecorationMode: null, BorderWidthPixels: 3f, Width: 160f, Height: 72f },
                        "High contrast records the real untilted Badge with its ordinary strong outline.");
                }

                private static (Scene Scene, TopiaForgeDecorationGraphic Art) MakeCard(string style, bool housedInFill)
                {
                    var node = new UiCard(new UiText("Ready", id: "copy"),
                        style: new UiStyleRef(style), id: "subject");
                    var scene = new Scene(node);
                    var art = AddArtwork(housedInFill ? scene.Plate.rectTransform : scene.Node, Theme.Styles[style].Decoration!);
                    var copy = new RectTransform(scene.Node, "copy", 114, 116, 90, 24);
                    var widget = new RectTransform(copy, "Widget", 114, 116, 90, 24);
                    Label(widget, "text", "Ready", UiTextStyle.Body, 114, 116, 90);
                    return (scene, art);
                }

                private static TopiaForgeDecorationGraphic AddArtwork(RectTransform owner, UiThemeDecoration artwork)
                {
                    var frame = owner.Frame;
                    var graphic = new RectTransform(owner, "Style artwork", frame.X, frame.Y, frame.Width, frame.Height)
                        .Attach(new TopiaForgeDecorationGraphic());
                    graphic.SetArtwork(Atlas, artwork, new Color(Ink));
                    return graphic;
                }

                private static TMP_Text Label(RectTransform owner, string name, string text, UiTextStyle role, float x, float y, float width)
                {
                    var height = Theme.GetText(role).ReferenceSize;
                    return new RectTransform(owner, name, x, y, width, height)
                        .Attach(new TMP_Text { text = text, color = new Color(Ink), fontSize = height, font = new TMP_FontAsset("Fixture") });
                }

                private static UiThemeDescriptor ReadTheme() => UiThemePackParser.Parse(Encoding.UTF8.GetBytes("""
                    {"schema":1,"id":"observed-decorations",
                     "images":[
                      {"id":"panel","bundlePath":"ui/art/decorations.bundle","assetName":"panel","licensePath":"LICENSE",
                       "pixelWidth":24,"pixelHeight":24,"isMask":true,"slice":{"left":4,"top":4,"right":4,"bottom":4}},
                      {"id":"strip","bundlePath":"ui/art/decorations.bundle","assetName":"band-diagonal","licensePath":"LICENSE",
                       "pixelWidth":24,"pixelHeight":12,"isMask":true},
                      {"id":"dots","bundlePath":"ui/art/decorations.bundle","assetName":"dots","licensePath":"LICENSE",
                       "pixelWidth":16,"pixelHeight":16,"isMask":true}],
                     "styles":[
                      {"id":"frame","target":"card","radius":"small","decoration":{"mode":"frame","image":"panel"}},
                      {"id":"band","target":"card","radius":"small","decoration":{"mode":"band","image":"strip","edge":"right","thickness":12}},
                      {"id":"dots","target":"card","radius":"small","decoration":{"mode":"background","image":"dots"}},
                      {"id":"box","target":"box","radius":"small","decoration":{"mode":"background","image":"dots"}},
                      {"id":"invisible","target":"box","radius":"small","decoration":{"mode":"background","image":"dots","opacity":0.003}},
                      {"id":"badge","target":"badge","radius":"small","tilt":12,"decoration":{"mode":"frame","image":"panel"}}]}
                    """)).Value ?? throw new InvalidOperationException("Decoration recorder fixture failed to parse.");

                private static bool Near(float first, float second) => MathF.Abs(first - second) < 0.02f;

                private static void Check(bool passed, string description)
                {
                    if (!passed) throw new InvalidOperationException(description);
                }

                private sealed class Scene
                {
                    private readonly Canvas canvas;
                    private readonly RectTransform surface;
                    private readonly RectTransform composition;
                    private readonly UiSurfaceRequest request;
                    internal RectTransform Node { get; }
                    internal RectTransform Artwork { get; }
                    internal RectTransform Viewport { get; }
                    internal TopiaForgeRoundedImage Plate { get; }
                    internal TopiaForgeRoundedImage Border { get; }

                    internal Scene(UiNode node)
                    {
                        canvas = new RectTransform(null, "Canvas", 0, 0, 1920, 1080).Attach(new Canvas());
                        surface = new RectTransform(canvas.transform, "Surface", 80, 80, 210, 125);
                        new RectTransform(surface, "Fill", 80, 80, 210, 125).Attach(new Image { color = new Color(Fill) });
                        Viewport = new RectTransform(surface, "Viewport", 80, 80, 210, 125);
                        Viewport.Attach(new RectMask2D());
                        composition = new RectTransform(Viewport, "Composition", 80, 80, 210, 125);
                        Node = new RectTransform(composition, "subject", 100, 100, 160, 72);
                        var badge = node is UiBadge;
                        Artwork = badge ? new RectTransform(Node, "Artwork", 100, 100, 160, 72) : Node;
                        Plate = Part(badge ? "Badge fill" : "Fill", active: !badge);
                        Border = Part(badge ? "Badge boundary" : "Border", active: false);
                        Part(badge ? "Badge shadow" : "Shadow", active: false);
                        if (badge)
                        {
                            var observed = Artwork.Attach(new UiNativeStatusPaint());
                            observed.Record(UiLayoutDecoration.Resolve(node, Theme, Theme, new UiLayoutExtent(160, 72), false));
                        }
                        request = new UiSurfaceRequest("native-decor", "Decorations", "", UiSurfaceKind.Hud, content: node);
                    }

                    internal UiCapturedNode Row(bool highContrast = false) => Capture(highContrast).Nodes.Single(node => node.Id == "subject");

                    internal UiTreeCapture Capture(bool highContrast = false)
                    {
                        var recorder = new UiGalleryNativeTree(canvas, new TopiaForgeResolvedTheme(Theme, highContrast),
                            new TopiaForgeEffectiveAccessibility(1f), false, 0d, "paint");
                        Check(recorder.TryCapture(request, surface, composition, null, out var result) && result != null,
                            "The live decoration hierarchy is accepted by the native recorder.");
                        return result!;
                    }

                    private TopiaForgeRoundedImage Part(string name, bool active) =>
                        new RectTransform(Artwork, name, 100, 100, 160, 72)
                            .Attach(new TopiaForgeRoundedImage { color = new Color(Fill), enabled = active, ResolvedCornerRadius = 4f });
                }
            }
            """";
    }
}
