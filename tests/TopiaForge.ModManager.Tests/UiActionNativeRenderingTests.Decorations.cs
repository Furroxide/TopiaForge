namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiActionNativeRenderingTests
    {
        private const string DecorationScenarios = """"
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    private sealed partial class UnityUiLayoutRenderer
                    {
                        private static void ProbeDecorations()
                        {
                            var descriptor = DecorationTheme();
                            var frame = new UiCard(new UiText("Ready"), style: new UiStyleRef("frame"));
                            var background = new UiCard(new UiText("Ready"), style: new UiStyleRef("pattern"));
                            var band = new UiCard(new UiText("Ready"), style: new UiStyleRef("band"));
                            var outlined = new UiBadge("Ready", UiPaintRole.Raised, UiBadgeStyle.Outlined,
                                style: new UiStyleRef("badge"));
                            var solid = new UiBadge("Ready", UiPaintRole.Raised, style: new UiStyleRef("badge"));
                            var tree = new UiColumn(frame, background, band, outlined, solid);
                            var atlas = new Sprite("typed atlas sprite") { border = new Vector4(2f, 3f, 4f, 5f) };
                            var audit = new UnityUiBundleMetadata();
                            var frameImage = descriptor.Styles["frame"].Decoration!.Image;
                            Check(audit.CheckSprite(frameImage, atlas).Succeeded &&
                                audit.CheckSprite(frameImage, atlas with { border = new Vector4(2f, 5f, 4f, 3f) }).ErrorCode ==
                                    ModErrorCode.InvalidArgument,
                                "The native Sprite must attest asymmetric borders in left, bottom, right, top order.");
                            var assets = new UiThemeAcquisitions { Sprite = atlas };
                            var catalogue = new AdmittedUiCatalogue(descriptor.Id,
                                new Dictionary<string, UiThemeDescriptor> { [descriptor.Id] = descriptor });
                            using var held = UiSurfaceArtwork.Stage(tree, remote: true, null, catalogue, assets, _ => { }, descriptor);
                            Check(assets.Demands == 1, "The five decorations share one package sprite lease.");

                            var renderer = new UnityUiLayoutRenderer { artwork = held };
                            var theme = new TopiaForgeResolvedTheme { Descriptor = descriptor };
                            var colors = descriptor.SelectScheme(hud: true, highContrast: false);
                            var raised = ColorOf(colors.GetPair(UiPaintRole.Raised).Fill);
                            var viewport = new UiLayoutRect(14, 20, 144, 96);
                            var frameView = Card();
                            renderer.PaintCardFixture(frame, frameView, theme, descriptor, viewport);
                            var graphic = frameView.Container.Go.Part("Style artwork").GetComponent<TopiaForgeDecorationGraphic>();
                            var mesh = new VertexHelper();
                            graphic.Draw(mesh);
                            Check(graphic.enabled && ReferenceEquals(graphic.Artwork, descriptor.Styles["frame"].Decoration) &&
                                !graphic.raycastTarget && ReferenceEquals(graphic.mainTexture, atlas.texture) &&
                                frameView.Fill!.color == raised && frameView.Fill.color.a == 1f && !frameView.Border!.enabled &&
                                graphic.rectTransform.GetSiblingIndex() < frameView.Border.rectTransform.GetSiblingIndex(),
                                "The frame uses the typed atlas, preserves the original opaque fill, and replaces the plain border.");
                            Check(mesh.Vertices.Count == 32, "Frame paint contains eight quads and no source centre.");
                            var aperture = graphic.rectTransform.rect;
                            for (var index = 0; index < mesh.Vertices.Count; index += 4)
                            {
                                var first = mesh.Vertices[index].Position;
                                var last = mesh.Vertices[index + 2].Position;
                                Check(last.x <= aperture.xMin + 2f || first.x >= aperture.xMin + 140f ||
                                    first.y >= aperture.yMax - 5f || last.y <= aperture.yMin + 3f,
                                    "Asymmetric nine-slice edges do not paint any interior of the role fill.");
                            }
                            Check(mesh.Vertices.All(item => item.Uv.x >= 2.5f / 64f && item.Uv.x <= 25.5f / 64f &&
                                item.Uv.y >= 18.5f / 64f && item.Uv.y <= 41.5f / 64f),
                                "Frame samples are clamped inside this sprite's texels on the shared atlas.");

                            var body = frameView.Container.Rect;
                            Check(body.localRotation.Degrees == -10f && body.pivot == new Vector2(.5f, .5f) &&
                                body.anchoredPosition == new Vector2(86f, -68f) && body.sizeDelta == new Vector2(144f, 96f) &&
                                body.localScale == new Vector3(1f, 1f, 1f),
                                "Clockwise tilt retains the measured center, reference size and scale.");
                            theme.HighContrast = true;
                            renderer.PaintCardFixture(frame, frameView, theme, descriptor, viewport);
                            graphic.Draw(mesh);
                            Check(!graphic.enabled && graphic.Artwork == null && mesh.Vertices.Count == 0 && frameView.Border.enabled &&
                                frameView.Border.Stroke == 3f && body.localRotation == Quaternion.identity &&
                                body.pivot == new Vector2(0f, 1f) && body.anchoredPosition == new Vector2(14f, -20f),
                                "High contrast removes frame art and tilt while restoring the strong border and original origin.");
                            theme.HighContrast = false;
                            theme.Descriptor = UiThemePackParser.Default;
                            renderer.PaintCardFixture(frame, frameView, theme, descriptor, viewport);
                            Check(!graphic.enabled && body.localRotation == Quaternion.identity,
                                "An unrelated effective fallback cannot paint the declared theme's art or tilt.");
                            theme.Descriptor = descriptor;

                            var bandView = Card();
                            renderer.PaintCardFixture(band, bandView, theme, descriptor, viewport);
                            var strip = bandView.Fill!.gameObject.Part("Style artwork").GetComponent<TopiaForgeDecorationGraphic>();
                            var stencil = bandView.Fill.gameObject.GetComponent<Mask>();
                            strip.Draw(mesh);
                            var stripBounds = strip.rectTransform.rect;
                            Check(stencil.enabled && stencil.showMaskGraphic && bandView.Fill.color == raised &&
                                strip.color == Color.white && mesh.Vertices.Count > 4 &&
                                mesh.Vertices.All(item => item.Position.x >= stripBounds.xMin + 132f &&
                                    item.Position.x <= stripBounds.xMin + 144f && item.Position.y <= stripBounds.yMax &&
                                    item.Position.y >= stripBounds.yMin && item.Ink.A == 255),
                                "A repeating full-color band occupies only the right strip and keeps the rounded role fill visible.");
                            var reserve = UiDecorationGeometry.CardPadding(band, descriptor.Styles["band"].Decoration);
                            Check(reserve.Right - reserve.Left == 12d, "The band allocates additional right padding.");

                            var patternView = Card();
                            renderer.PaintCardFixture(background, patternView, theme, descriptor, viewport);
                            var pattern = patternView.Fill!.gameObject.Part("Style artwork").GetComponent<TopiaForgeDecorationGraphic>();
                            var firstTile = mesh.Vertices.Count;
                            pattern.Draw(mesh);
                            var tint = colors.ResolveForeground(UiTone.Primary, UiPaintRole.Raised);
                            Check(patternView.Fill.color == raised && patternView.Fill.gameObject.GetComponent<Mask>().enabled &&
                                mesh.Vertices.Count > firstTile && mesh.Vertices.All(item =>
                                    item.Ink.R == tint.R && item.Ink.G == tint.G && item.Ink.B == tint.B && item.Ink.A == 37),
                                "Faint tile paint stays behind content, uses the actual role tone and never rounds alpha above the bound.");
                            theme.HighContrast = true;
                            renderer.PaintCardFixture(background, patternView, theme, descriptor, viewport);
                            Check(!pattern.enabled && !patternView.Fill.gameObject.GetComponent<Mask>().enabled,
                                "High contrast clears the background mesh and its clip mask.");
                            theme.HighContrast = false;

                            ProbeBadge(outlined, filled: false);
                            ProbeBadge(solid, filled: true);

                            renderer.PaintCardFixture(background, patternView, theme, descriptor, new UiLayoutRect(0, 0, 2048, 2048));
                            pattern.Draw(mesh);
                            var largeBounds = pattern.rectTransform.rect;
                            Check(mesh.Vertices.Count <= 4 * 64 * 64 &&
                                mesh.Vertices.Max(item => item.Position.x) == largeBounds.xMin + 2048f &&
                                mesh.Vertices.Min(item => item.Position.y) == largeBounds.yMin,
                                "A large tiled panel still fills its bounds with bounded geometry.");
                            for (var frameIndex = 0; frameIndex < 16; frameIndex++) pattern.Draw(mesh);
                            var before = GC.GetAllocatedBytesForCurrentThread();
                            for (var frameIndex = 0; frameIndex < 1000; frameIndex++) pattern.Draw(mesh);
                            Check(GC.GetAllocatedBytesForCurrentThread() == before, "Steady decoration mesh repaint performs zero managed allocations.");
                            Console.WriteLine("Native decoration paint passed for Card and Badge, typed slices, retained bounds, and 1,000 mesh repaints at 0 B.");

                            NativeNode Card()
                            {
                                var host = new TopiaForgeContainer(theme, 1f, reduced: false);
                                return new NativeNode(host)
                                {
                                    Shadow = AddGraphic<TopiaForgeRoundedImage>(host, "Shadow"),
                                    Fill = AddGraphic<TopiaForgeRoundedImage>(host, "Fill"),
                                    Border = AddGraphic<TopiaForgeRoundedImage>(host, "Border"),
                                };
                            }

                            void ProbeBadge(UiBadge badge, bool filled)
                            {
                                var host = new TopiaForgeContainer(theme, 2f, reduced: false);
                                var badgeBounds = new UiLayoutRect(0d, 0d, 140d, 56d);
                                Place(host.Rect, badgeBounds);
                                var leaf = new NativeArtLeaf(host, badge, held, new UiCallbackGate());
                                var badgeFrame = descriptor.Styles["badge"].Decoration;
                                leaf.Apply(badgeBounds, UiPaintRole.Surface, colors, theme, descriptor, descriptor, badgeFrame);
                                var fill = host.Go.Part("Badge fill").GetComponent<TopiaForgeRoundedImage>();
                                var border = host.Go.Part("Badge boundary").GetComponent<TopiaForgeRoundedImage>();
                                var artwork = host.Go.Part("Style artwork").GetComponent<TopiaForgeDecorationGraphic>();
                                Check(fill.enabled == filled && (!filled || fill.color == raised) && artwork.enabled &&
                                    artwork.color == Color.white && !border.enabled,
                                    "A full-color badge frame replaces the normal outline and preserves the authored fill presentation.");
                                theme.HighContrast = true;
                                leaf.Apply(badgeBounds, UiPaintRole.Surface, descriptor.SelectScheme(hud: true, highContrast: true),
                                    theme, descriptor, descriptor, placedArtwork: null);
                                Check(!artwork.enabled && border.enabled && border.Stroke == 3f &&
                                    fill.enabled == filled, "High contrast restores a three-unit boundary to framed badges.");
                                theme.HighContrast = false;
                            }
                        }

                        private void PaintCardFixture(UiCard card, NativeNode view, TopiaForgeResolvedTheme theme,
                            UiThemeDescriptor descriptor, UiLayoutRect bounds)
                        {
                            var effective = theme.Descriptor ?? UiThemePackParser.Default;
                            var tree = new UiPadding(card, new UiInsets(UiSpace.Lg));
                            var result = UiLayoutEngine.Arrange(tree, UiLayoutConstraints.Loose(256, 192), static (_, _, _) =>
                                new UiLayoutLeafMeasurement(new UiLayoutExtent(72, 24), UiLayoutPaintKind.Protected),
                                highContrast: theme.HighContrast,
                                decorations: new UiDecorationLayoutContext(effective, descriptor, hud: true));
                            var placement = result.Placements.First(item => ReferenceEquals(item.Node, card));
                            var style = UiLayoutDecoration.Resolve(card, effective, descriptor,
                                new UiLayoutExtent(bounds.Width, bounds.Height), theme.HighContrast);
                            var position = new NativePlacement(view, placement, bounds, UiPaintRole.Surface, style);
                            Place(view.Container.Rect, bounds);
                            PlaceTilt(view, position);
                            PaintDecoration(position, effective.SelectScheme(hud: true, highContrast: theme.HighContrast), theme, descriptor);
                        }

                        private static UiThemeDescriptor DecorationTheme()
                        {
                            const string json = """
                                {"schema":1,"id":"decorative","images":[
                                  {"id":"mask","bundlePath":"ui/workshop.bundle","assetName":"Mask","licensePath":"LICENSE",
                                    "pixelWidth":24,"pixelHeight":24,"isMask":true,"slice":{"left":2,"top":5,"right":4,"bottom":3}},
                                  {"id":"color","bundlePath":"ui/workshop.bundle","assetName":"Colour","licensePath":"LICENSE",
                                    "pixelWidth":24,"pixelHeight":24,"isMask":false,"slice":{"left":2,"top":5,"right":4,"bottom":3}},
                                  {"id":"dot","bundlePath":"ui/workshop.bundle","assetName":"Dot","licensePath":"LICENSE",
                                    "pixelWidth":8,"pixelHeight":8,"isMask":true}],
                                  "styles":[
                                    {"id":"frame","target":"card","radius":"medium","fill":"raised","tilt":10,
                                      "decoration":{"mode":"frame","image":"mask","tone":"primary"}},
                                    {"id":"pattern","target":"card","radius":"medium","fill":"raised",
                                      "decoration":{"mode":"background","image":"dot","tone":"primary","opacity":0.149}},
                                    {"id":"band","target":"card","radius":"medium","fill":"raised",
                                      "decoration":{"mode":"band","image":"color","edge":"right","thickness":12}},
                                    {"id":"badge","target":"badge","radius":"small","fill":"raised",
                                      "decoration":{"mode":"frame","image":"color"}}]}
                                """;
                            var parsed = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(json));
                            return parsed.Value ?? throw new InvalidOperationException(parsed.ErrorMessage);
                        }
                    }
                }
            }
            """";
    }
}
