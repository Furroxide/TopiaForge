namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        private const string Scenario = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using TopiaForge.ModManager;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                public static class FrontDoorKitScenario
                {
                    public static string Run()
                    {
                        ClearTakesAPanelsOwnDecoration();
                        DockAndFixedWidthGiveAFreeElementNoSize();
                        TheFrontDoorKeepsItsDecorationOverASecondShow();
                        TheCornerCardIsLaidOutAroundItsContent();
                        TheCurtainTipIsOneCentredLine();
                        return "Clear takes a panel's own decoration and Dock and FixedWidth size nothing; the front door and corner card keep "
                            + "their decoration over a second Show, the card is 600 wide around its content, and the curtain's tip is one line.";
                    }

                    private static void ClearTakesAPanelsOwnDecoration()
                    {
                        using var host = Host();
                        var layer = host.KitLayer("kit", TopiaForgeLayerBand.Window, TopiaForgeScheme.Paper, interactive: true, persistent: false);
                        var panel = layer.Panel(TopiaForgePanelStyle.Card);
                        var decoration = Decoration(panel.Go);
                        panel.Column(TopiaForgeGap.Md, TopiaForgeGap.Lg);
                        Require(decoration.Count == 3 && decoration.All(Live) && panel.Go.transform.childCount == 4,
                            "A card panel makes its shadow, fill and ring as children of itself, beside its content.");
                        host.Clear(panel);
                        Require(!decoration.Any(Live) && panel.Go.transform.childCount == 0,
                            "UiHost.Clear destroys every child of the panel: its shadow, fill and ring go with its content.");
                    }

                    private static void DockAndFixedWidthGiveAFreeElementNoSize()
                    {
                        using var host = Host();
                        var layer = host.KitLayer("kit", TopiaForgeLayerBand.Hud, TopiaForgeScheme.Paper, interactive: true, persistent: false);
                        var card = layer.Panel(TopiaForgePanelStyle.Card);
                        card.Dock(TopiaForgeCorner.TopLeft, 40f);
                        card.FixedWidth(600f);
                        Require(!card.Rect.Sized && card.Rect.sizeDelta == new Vector2(100f, 100f),
                            "Dock and FixedWidth leave a free panel at the 100 by 100 a RectTransform made by script starts with.");
                        Require(card.Go.GetComponent<LayoutElement>()!.preferredWidth == 600f && !Laid(layer.Go)
                                && card.Go.GetComponent<ContentSizeFitter>() == null,
                            "FixedWidth only writes a LayoutElement, and nothing reads it: the layer has no layout group, the panel no fitter.");
                        var label = layer.Label(FrontDoorText.CurtainTip, TopiaForgeTextStyle.Caption);
                        label.Dock(TopiaForgeCorner.Bottom, 44f);
                        Require(!label.Rect.Sized && label.Rect.sizeDelta == new Vector2(100f, 100f), "A free label docked alone keeps that 100 by 100 too.");
                    }

                    private static void TheFrontDoorKeepsItsDecorationOverASecondShow()
                    {
                        using var host = Host();
                        var view = new FrontDoorView(host, new FrontDoorActions());
                        view.Show(FrontDoorModel.Build(Facts(waiting: false)));
                        var panel = Children(Root(view)).Single(child => child.name == "Panel");
                        var decoration = Decoration(panel);
                        Require(decoration.Count == 3 && decoration.All(Live), "After its first Show the front door panel still has its shadow, fill and ring.");
                        var content = Children(panel).Except(decoration).ToList();
                        Require(content.Count == 1 && Children(content[0]).Count > 0, "Its content is one column in the panel.");
                        var first = Children(content[0]);
                        view.Show(FrontDoorModel.Build(Facts(waiting: true)));
                        Require(decoration.All(Live), "A second Show keeps the front door panel's shadow, fill and ring.");
                        Require(Children(panel).SequenceEqual(decoration.Append(content[0])) && !first.Any(Live) && Children(content[0]).Count > 0,
                            "It replaces only the content: the first build is gone, and the panel holds its decoration and the same column.");
                        view.Dispose();
                        Require(TopiaForgeDismissStack.Count == 0, "Disposing the front door gives back the navigation it took.");
                    }

                    private static void TheCornerCardIsLaidOutAroundItsContent()
                    {
                        using var host = Host();
                        var view = new CornerCardView(host, () => { }, () => { });
                        var modded = NativeModesDecision.RollUp(new[]
                        {
                            new PackageNativeModes("example.gun", "Gravity Gun", NativeModesEffect.Modified, NativeModesSource.Declared),
                        });
                        view.Show(FrontDoorModel.Build(new FrontDoorFacts(modded) { LoadedModCount = 4, GuardedModes = 2 }), hasMultiplayer: true);
                        var root = Root(view);
                        var decoration = Descendants(root).Where(child => child.name is "Shadow" or "Fill" or "Ring").ToList();
                        Require(decoration.Count == 3 && decoration.All(Live), "After its first Show the corner card still has its shadow, fill and ring.");

                        var corner = Children(root).Single();
                        var strip = corner.GetComponent<VerticalLayoutGroup>();
                        var across = (RectTransform)corner.transform;
                        Require(strip != null && strip.childControlWidth && !strip.childForceExpandWidth && strip.childControlHeight
                                && !strip.childForceExpandHeight && strip.childAlignment == TextAnchor.UpperLeft
                                && strip.padding.left == 0 && strip.padding.top == 0
                                && across.anchorMin == Vector2.zero && across.anchorMax == Vector2.one
                                && across.offsetMin == new Vector2(40f, 0f) && across.offsetMax == new Vector2(0f, -40f),
                            "A column across the layer, 40 in from its top left, lays the card out at the card's own width and height.");
                        var card = Children(corner).Single();
                        var size = card.GetComponent<LayoutElement>();
                        var column = card.GetComponent<VerticalLayoutGroup>();
                        Require(size != null && size.minWidth == 600f && size.preferredWidth == 600f && size.flexibleWidth <= 0f && size.preferredHeight < 0f
                                && column != null && column.childControlWidth && column.childForceExpandWidth && column.childControlHeight
                                && !column.childForceExpandHeight && column.padding.left == 0 && column.padding.top == 0,
                            "The card is 600 wide and as tall as its content column, which it stretches to its width.");
                        var parts = Children(card);
                        var behind = (RectTransform)parts[0].transform;
                        Require(parts.Count == 2 && Decoration(parts[0]).SequenceEqual(decoration) && parts[0].GetComponent<LayoutElement>()!.ignoreLayout
                                && behind.anchorMin == Vector2.zero && behind.anchorMax == Vector2.one
                                && behind.offsetMin == Vector2.zero && behind.offsetMax == Vector2.zero
                                && parts[1].GetComponent<LayoutElement>()?.ignoreLayout != true && parts[1].GetComponent<VerticalLayoutGroup>() != null,
                            "The card's chrome is stretched behind the content and out of the layout, which lays the content column out.");
                        var content = parts[1];
                        view.Show(FrontDoorModel.Build(new FrontDoorFacts(NativeModesDecision.None) { SafeMode = true }), hasMultiplayer: true);
                        Require(decoration.All(Live) && Children(card).SequenceEqual(parts) && Children(content).Count == 1,
                            "A second Show, the Safe Mode tag, keeps the card's shadow, fill and ring and replaces only its content.");
                        view.Dispose();
                    }

                    private static void TheCurtainTipIsOneCentredLine()
                    {
                        using var host = Host();
                        TopiaForgeLabel.Made.Clear();
                        var view = new LaunchCurtainView(host, () => { });
                        view.Show("Zombies", "Open Sandbox", 9, WorldSessionPhase.Preparing);
                        var tip = TopiaForgeLabel.Made.Single(label => label.Text == FrontDoorText.CurtainTip);
                        var rect = tip.Rect;
                        Require(ReferenceEquals(tip.Go.transform.Parent, Root(view).transform) && tip.Centred
                                && rect.sizeDelta == new Vector2(1040f, 32f) && rect.anchorMin == new Vector2(0.5f, 0f)
                                && rect.anchorMax == new Vector2(0.5f, 0f) && rect.pivot == new Vector2(0.5f, 0f)
                                && rect.anchoredPosition == new Vector2(0f, 44f),
                            "The curtain's tip is one centred line as wide as its column, 44 above the bottom.");
                        view.Dispose();
                        Require(TopiaForgeDismissStack.Count == 0, "Disposing the curtain gives back the navigation it took.");
                    }

                    private static FrontDoorFacts Facts(bool waiting) => new FrontDoorFacts(NativeModesDecision.None)
                    {
                        LoadedModCount = 3,
                        Games = new[]
                        {
                            new FrontDoorGame("zombies", "Zombies", "Survive the waves.", "Open Sandbox", canPlay: true, canHost: true, blockText: string.Empty),
                            new FrontDoorGame("sandbox", "Sandbox", "Build freely.", "Open Sandbox", canPlay: true, canHost: true, blockText: string.Empty),
                        },
                        MultiplayerAvailable = true,
                        WaitingInSomeoneElsesGame = waiting,
                    };

                    private static UiHost Host() => new UiHost(new TopiaForgeUiOptions { OwnerId = "front-door" });

                    private static List<GameObject> Decoration(GameObject panel) =>
                        Children(panel).Where(child => child.name is "Shadow" or "Fill" or "Ring" && child.GetComponent<Image>() != null).ToList();

                    private static List<GameObject> Children(GameObject parent) =>
                        Enumerable.Range(0, parent.transform.childCount).Select(index => parent.transform.GetChild(index).gameObject).ToList();

                    private static IEnumerable<GameObject> Descendants(GameObject parent) =>
                        Children(parent).SelectMany(child => Descendants(child).Prepend(child));

                    /// <summary>The root of a view's layer, found through the layer it holds.</summary>
                    private static GameObject Root(object view) => Field<MenuLayer>(view, "layer").Root.Go;

                    private static bool Live(GameObject target) => target;

                    private static bool Laid(GameObject target) => target.GetComponent<LayoutGroup>() != null;

                    private static T Field<T>(object owner, string name) =>
                        (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

                    private static void Require(bool condition, string message)
                    {
                        if (!condition) throw new InvalidOperationException(message);
                    }
                }
            }
            """;
    }
}
