namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        private const string ScenarioIcons = """
            using System;
            using System.Linq;
            using System.Collections.Generic;
            using TopiaForge.ModManager.Core;
            using UnityEngine;
            using UnityEngine.UI;
            namespace TopiaForge.Mods.UnityUi
            {
                public static partial class FrontDoorKitScenario
                {
                    private static Dictionary<string, Texture2D> OwnerTextures(FrontDoorModel model) => model.MoreGames
                        .Concat(model.Hero == null ? Array.Empty<FrontDoorGame>() : new[] { model.Hero.Game })
                        .Select(game => game.PackageId).Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(id => id, _ => new Texture2D(), StringComparer.OrdinalIgnoreCase);

                    private static void CheckPackageIcons(GameObject root, FrontDoorModel model, bool withTexture,
                        Dictionary<string, Texture2D> textures, bool opened = false)
                    {
                        var slots = Tree(root).Where(item => item.name is "PackageIcon" or "Monogram").ToList();
                        var expected = opened ? model.MoreGames.Count : model.Surface == FrontDoorSurface.Waiting ? 0
                            : (model.Hero == null ? 0 : 1) + (Folded(root) ? 0 : model.MoreGames.Count);
                        Require(slots.Count == expected, "icons only on the hero and visible game rows");
                        var games = opened ? model.MoreGames.ToList() : model.Surface == FrontDoorSurface.Waiting
                            ? new List<FrontDoorGame>() : (model.Hero == null ? Array.Empty<FrontDoorGame>() : new[] { model.Hero.Game })
                                .Concat(Folded(root) ? Array.Empty<FrontDoorGame>() : model.MoreGames).ToList();
                        for (var index = 0; index < slots.Count; index++)
                        {
                            var slot = slots[index];
                            var owner = games[index];
                            var box = Box(slot);
                            var size = !opened && slot == slots[0] && model.Hero != null ? 72f : 40f;
                            var gap = size == 72f ? 16f : 12f;
                            Require(Same(box.Width, size) && Same(box.Height, size), "icon size");
                            var layout = slot.GetComponent<LayoutElement>();
                            Require(layout != null && layout.flexibleWidth == 0f && layout.flexibleHeight == 0f, "slot does not expand");
                            var row = size == 72f ? Parent(Parent(slot)) : Parent(slot);
                            var title = Placed(row)[1];
                            Require(Same(Box(title).Left, box.Left + size + gap), "title narrows by icon and gap");
                            if (size == 72f) Require(Same(box.Top, Box(title).Top) && Box(row).Height >= 72f, "hero is top aligned and at least 72 high");
                            Require(!Tree(slot).Select(item => item.GetComponent<Graphic>()).OfType<Graphic>().Any(graphic => graphic.raycastTarget), "icons cannot take input");
                            var fill = Tree(slot).Select(item => item.GetComponent<Image>()).OfType<Image>().Single(image => image.gameObject.name != "Ring");
                            Require(fill.sprite!.Radius == (size >= 56f ? 18 : 10), "rounded icon radius");
                            var raw = Tree(slot).Select(item => item.GetComponent<RawImage>()).OfType<RawImage>().SingleOrDefault();
                            Require((raw != null) == withTexture, "texture or monogram branch");
                            if (withTexture)
                            {
                                Require(ReferenceEquals(raw!.texture, textures[owner.PackageId]), "texture belongs to the displayed package owner");
                                Require(!fill.gameObject.GetComponent<Mask>().showMaskGraphic, "texture is masked, mask is invisible");
                                Require(Same(Box(raw.gameObject), box), "texture fills slot");
                            }
                            else
                            {
                                var monogram = PackageMonogram.Of(owner.PackageName, owner.PackageId);
                                var label = TopiaForgeLabel.Made.Single(value => Tree(slot).Contains(value.Go));
                                Require(label.Text == monogram.Letter, "monogram letter belongs to the displayed package owner");
                                Require(fill.color == IconColor(monogram.Colors.TileArgb) && label.Color == IconColor(monogram.Colors.LetterArgb),
                                    "monogram palette belongs to the displayed package owner");
                                var letter = Tree(slot).Select(item => item.GetComponent<TMPro.TextMeshProUGUI>()).OfType<TMPro.TextMeshProUGUI>().Single();
                                Require(Same(letter.fontSize, size * 0.5f) && !letter.enableAutoSizing && !letter.raycastTarget, "unscaled decorative half-size letter");
                            }
                        }
                    }

                    private static Color IconColor(uint argb) => new Color(((argb >> 16) & 255) / 255f,
                        ((argb >> 8) & 255) / 255f, (argb & 255) / 255f, ((argb >> 24) & 255) / 255f);
                }
            }
            """;
    }
}
