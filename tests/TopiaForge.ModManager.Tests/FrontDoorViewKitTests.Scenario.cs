namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// The scenario, compiled with the kit, the views and the stand-ins. It first shows what the kit does with the calls the
        /// views make, then solves each view's layout with the stand-ins' solver and checks the rects the views end with, with
        /// the checks in ScenarioChecks. Text sizes in those rects come from the label stand-in's metrics, not a font's.
        /// </summary>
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
                public static partial class FrontDoorKitScenario
                {
                    public static string Run()
                    {
                        DismissStackRoutesOnlyTheOptedInSurface();
                        ClearTakesAPanelsOwnDecoration();
                        DockAndFixedWidthGiveAFreeElementNoSize();
                        APanelInAColumnTakesNoHeight();
                        FixedWidthLeavesAColumnFlexible();
                        TheFrontDoorKeepsItsDecorationOverASecondShow();
                        EveryFrontDoorSurfaceIsLaidOut();
                        TheCornerCardIsLaidOutAroundItsContent();
                        TheNoticeIsLaidOutAroundItsRows();
                        TheCurtainTipIsOneCentredLine();
                        EveryStateFitsEveryScreenAndScale();
                        FoldedListsOpenAndGoBack(false);
                        FoldedListsOpenAndGoBack(true);
                        AListOpenOverAShortColumnStaysOpen();
                        ARepeatShowMeasuresOnlyTheNewFrontDoor();
                        AResizedScreenRefitsTheLists();
                        return "Clear takes a panel's own decoration, Dock and FixedWidth size nothing, a panel in a column takes no height "
                            + "and FixedWidth leaves a column flexible; solved, every front door surface, the corner card, the notice and "
                            + "the curtain are laid out around their content, every state fits five screens at three UI scales with its "
                            + "lists folded where the rule says, and a folded list opens, goes back and keeps the focus.";
                    }

                    private sealed class WrappingSurface : ITopiaForgeDismissable
                    {
                        public TopiaForgeLayerBand Band => TopiaForgeLayerBand.Window;
                        public void Dismiss() { }
                    }

                    private static void DismissStackRoutesOnlyTheOptedInSurface()
                    {
                        TopiaForgeDismissStack.Reset();
                        using var host = Host();
                        var layer = host.KitLayer("navigation", TopiaForgeLayerBand.Window, TopiaForgeScheme.Paper,
                            interactive: true, persistent: false);
                        var surface = new WrappingSurface();
                        Func<GameObject?> target = () => layer.Go;
                        TopiaForgeDismissStack.Push(surface, TopiaForgeInputClaim.Navigation, layer.Go, false, target);
                        Require(TopiaForgeDismissStack.OwnsNavigation(layer.Go), "The navigation owner is recognized independently of its callback.");
                        Require(ReferenceEquals(TopiaForgeDismissStack.FocusRoot, layer.Go)
                            && ReferenceEquals(TopiaForgeDismissStack.FocusWrapDown, target),
                            "The internal overload carries the callback to the navigation owner.");
                        TopiaForgeDismissStack.Push(surface, TopiaForgeInputClaim.Navigation, layer.Go, false);
                        Require(TopiaForgeDismissStack.FocusWrapDown == null, "The existing overload does not opt in.");
                        TopiaForgeDismissStack.Push(surface, TopiaForgeInputClaim.Navigation, layer.Go, true, target);
                        TopiaForgeDismissStack.Push(surface, TopiaForgeInputClaim.Navigation, layer.Go);
                        Require(TopiaForgeDismissStack.FocusWrapDown == null, "The three-argument overload does not opt in.");
                        TopiaForgeDismissStack.Push(surface, TopiaForgeInputClaim.Navigation, layer.Go, true, target);
                        TopiaForgeDismissStack.Push(surface);
                        Require(!TopiaForgeDismissStack.OwnsNavigation(layer.Go), "Back alone does not retain navigation ownership.");
                        Require(TopiaForgeDismissStack.FocusRoot == null && TopiaForgeDismissStack.FocusWrapDown == null,
                            "The public overload takes only Back.");
                        TopiaForgeDismissStack.Remove(surface);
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
                        Require(decoration.All(Live) && panel.Go.transform.childCount == 4,
                            "Until the frame ends, Unity keeps what Clear destroys: the panel still holds its shadow, fill, ring and content.");
                        Frame();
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
                        var label = layer.Label(FrontDoorText.CurtainTip, TopiaForgeTextStyle.Caption);
                        label.Dock(TopiaForgeCorner.Bottom, 44f);
                        LayoutPass.Solve(layer.Go);
                        Require(!card.Rect.Sized && Same(Box(card.Go).Width, 100f) && Same(Box(card.Go).Height, 100f) && !Laid(layer.Go)
                                && card.Go.GetComponent<LayoutElement>()!.preferredWidth == 600f,
                            "Solved, a docked panel with a fixed width keeps the 100 by 100 a RectTransform made by script starts with: "
                            + "FixedWidth only writes a LayoutElement, and the layer has no layout group to read it.");
                        Require(!label.Rect.Sized && Same(Box(label.Go).Width, 100f) && label.Layout.Lines(100f) > 1,
                            "A free label docked alone keeps that 100 by 100 too, and its text wraps to it.");
                    }

                    /// <summary>Finding 2's premise: a panel reports no height, and nothing sizes a column built in it.</summary>
                    private static void APanelInAColumnTakesNoHeight()
                    {
                        using var host = Host();
                        var layer = host.KitLayer("kit", TopiaForgeLayerBand.Window, TopiaForgeScheme.Paper, interactive: true, persistent: false);
                        var column = layer.Column(TopiaForgeGap.Md, TopiaForgeGap.Lg).Stretch();
                        var panel = column.Panel(TopiaForgePanelStyle.Card);
                        panel.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg).Label("Zombies", TopiaForgeTextStyle.Display);
                        var fitted = column.FittedPanel(TopiaForgePanelStyle.Card).Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg);
                        var title = fitted.Label("Zombies", TopiaForgeTextStyle.Display);
                        LayoutPass.Solve(layer.Go);
                        var inside = Box(Children(panel.Go).Single(Laid));
                        Require(Box(panel.Go).Height == 0f && Same(inside.Width, 100f) && Same(inside.Height, 100f),
                            "Solved, a panel in a column is 0 high: it has no layout group or element to report a height. The column "
                            + "built in it keeps the 100 by 100 a RectTransform made by script starts with.");
                        var frame = Parent(fitted.Go);
                        Require(Same(Box(frame).Height, 2f * (int)TopiaForgeGap.Lg + title.Layout.LineHeight)
                                && Same(Box(Children(frame)[0]), Box(frame)) && Same(Box(fitted.Go), Box(frame)),
                            "A fitted panel is a column as tall as its content, with the panel's chrome stretched behind it.");
                    }

                    /// <summary>Finding 1's premise: a column reports a flexible width for the content it stretches.</summary>
                    private static void FixedWidthLeavesAColumnFlexible()
                    {
                        using var host = Host();
                        var layer = host.KitLayer("kit", TopiaForgeLayerBand.Hud, TopiaForgeScheme.Paper, interactive: true, persistent: false);
                        var strip = layer.Column(TopiaForgeGap.None, TopiaForgeGap.None, expandChildWidth: false).Stretch(40f, 40f);
                        var card = strip.Column(TopiaForgeGap.None).FixedWidth(600f);
                        card.Column(TopiaForgeGap.Sm, TopiaForgeGap.Lg).Label("3 mods loaded", TopiaForgeTextStyle.Heading);
                        LayoutPass.Solve(layer.Go);
                        Require(card.Go.GetComponent<LayoutElement>()!.flexibleWidth == -1f && LayoutUtility.GetFlexibleSize(card.Rect, 0) == 1f
                                && Box(strip.Go).Width > 600f && Same(Box(card.Go).Width, Box(strip.Go).Width),
                            "FixedWidth leaves unset the flexible width of a column, which reports 1 for the content it stretches: "
                            + "solved, a strip that does not stretch its children still widens that column across the layer.");
                        card.Flex(0f, 0f);
                        LayoutPass.Solve(layer.Go);
                        Require(Same(Box(card.Go).Width, 600f), "With Flex(0, 0) as well, the column keeps its 600.");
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
                        Frame();
                        Require(decoration.All(Live), "A second Show keeps the front door panel's shadow, fill and ring.");
                        Require(Children(panel).SequenceEqual(decoration.Append(content[0])) && !first.Any(Live) && Children(content[0]).Count > 0,
                            "It replaces only the content: the first build is gone, and the panel holds its decoration and the same column.");
                        view.Dispose();
                        Require(TopiaForgeDismissStack.Count == 0, "Disposing the front door gives back the navigation it took.");
                    }

                    private static void EveryFrontDoorSurfaceIsLaidOut()
                    {
                        foreach (var (surface, facts, cards) in FrontDoorSurfaces())
                        {
                            using var host = Host();
                            var view = new FrontDoorView(host, new FrontDoorActions());
                            view.Show(FrontDoorModel.Build(facts));
                            var root = Root(view);
                            LayoutPass.Solve(root);
                            LaidOut(root, surface);
                            var screen = Box(root);
                            var panel = Children(root).Single(child => child.name == "Panel");
                            var column = Children(panel).Single(Laid);
                            Require(Same(Box(panel), (screen.Width - 688f, 96f, 640f, screen.Height - 168f)) && Same(Box(column), Box(panel)),
                                surface + ": the front door is 640 wide, 48 from the right, 96 from the top and 72 from the bottom, its "
                                + "column filling it.");
                            var panels = Tree(root).Count(IsPanel) - 1;
                            Require(panels == cards, surface + ": it builds " + cards + " panels in its column; found " + panels + ".");
                            var parts = Placed(column);
                            var foot = Box(parts[parts.Count - 1]);
                            Require(Same(Extent(column), Box(column).Height) && Same(foot.Height, TopiaForgeTokens.ControlLgHeight),
                                surface + ": its column is filled from top to bottom, and its bottom row is a large control high at the foot, "
                                + "the row's spacer flexing only sideways: " + Show(foot) + ".");
                            if (!facts.WaitingInSomeoneElsesGame)
                            {
                                var scroll = Box(parts.Single(part => part.name == "Scroll"));
                                Require(Same(Box(parts[0]).Height, 56f) && scroll.Height > 0f,
                                    surface + ": its header is 56 high, its heading flexing only sideways, and the scroll view takes the "
                                    + "height left: header " + Show(Box(parts[0])) + ", scroll view " + Show(scroll) + ".");
                            }

                            view.Dispose();
                            Frame();
                        }
                    }

                    private static void TheCornerCardIsLaidOutAroundItsContent()
                    {
                        foreach (var (surface, facts) in CornerSurfaces())
                        {
                            using var host = Host();
                            var view = new CornerCardView(host, () => { }, () => { });
                            view.Show(FrontDoorModel.Build(facts), hasMultiplayer: true);
                            var root = Root(view);
                            LayoutPass.Solve(root);
                            LaidOut(root, surface);
                            var card = Children(Children(root).Single()).Single();
                            var box = Box(card);
                            Require(Same(box.Left, 40f) && Same(box.Top, 40f) && Same(box.Width, 600f) && box.Height > 0f && Same(box.Height, Extent(card))
                                    && Children(card).Count(IsPanel) == 1,
                                surface + ": the corner card is 600 wide at (40, 40) and as tall as its content: " + Show(box) + ".");
                            view.Dispose();
                        }

                        using var again = Host();
                        var corner = new CornerCardView(again, () => { }, () => { });
                        corner.Show(FrontDoorModel.Build(CornerSurfaces().First().Facts), hasMultiplayer: true);
                        var frame = Children(Children(Root(corner)).Single()).Single();
                        var decoration = Descendants(frame).Where(child => child.name is "Shadow" or "Fill" or "Ring").ToList();
                        var parts = Children(frame);
                        Require(decoration.Count == 3 && decoration.All(Live), "After its first Show the corner card still has its shadow, fill and ring.");
                        corner.Show(FrontDoorModel.Build(new FrontDoorFacts(NativeModesDecision.None) { SafeMode = true }), hasMultiplayer: true);
                        Frame();
                        LayoutPass.Solve(Root(corner));
                        Require(decoration.All(Live) && Children(frame).SequenceEqual(parts) && Children(parts[1]).Count == 1
                                && Same(Box(frame).Width, 600f) && Same(Box(frame).Height, Extent(frame)),
                            "A second Show, the Safe Mode tag, keeps the card's shadow, fill and ring, replaces only its content, and the "
                            + "card is still 600 wide around it.");
                        corner.Dispose();
                        Frame();
                    }

                    private static void TheNoticeIsLaidOutAroundItsRows()
                    {
                        foreach (var atRisk in new[] { false, true })
                        {
                            var surface = atRisk ? "the notice with the save at risk" : "the notice with the save copied";
                            using var host = Host();
                            var notice = new NativeModesNotice(host);
                            var decision = NativeModesDecision.RollUp(new[]
                            {
                                new PackageNativeModes("example.gun", "Gravity Gun", NativeModesEffect.Modified, NativeModesSource.Declared),
                                new PackageNativeModes("example.time", "Slow Time", NativeModesEffect.Modified, NativeModesSource.Declared),
                            });
                            var descriptions = new Dictionary<string, string>
                            {
                                ["example.gun"] = "Lets the player pick up and throw props in every mode, Robotopia's own included.",
                            };
                            var saveLine = atRisk
                                ? "No copy of this save was made: a start with these mods can change it for good."
                                : "This save was copied before the start.";
                            notice.Show(NativeModeEntry.LoadLastSave, decision, descriptions, saveLine, atRisk, canRestartWithoutMods: !atRisk,
                                _ => { }, () => { });
                            var root = Field<TopiaForgeModalInstance>(notice, "open").CanvasRoot;
                            LayoutPass.Solve(root);
                            LaidOut(root, surface);
                            var dialog = Children(root).Single(child => child.name == "Dialog");
                            var box = Box(dialog);
                            var screen = Box(root);
                            Require(Same(box, ((screen.Width - 680f) / 2f, (screen.Height - box.Height) / 2f, 680f, box.Height))
                                    && Same(box.Height, Extent(dialog))
                                    && Children(dialog).Where(child => child.name is "Fill" or "Ring").All(chrome => Same(Box(chrome), box)),
                                surface + ": the notice is 680 wide, centred, as tall as its content and covered by its chrome: " + Show(box) + ".");
                            var rows = Placed(dialog).Where(part => Children(part).Any(IsPanel)).ToList();
                            Require(rows.Count == 2 && rows.All(row => Box(row).Height > 0f),
                                surface + ": it has a row with a height for each mod: " + string.Join(", ", rows.Select(row => Show(Box(row)))) + ".");
                            notice.Close();
                            Require(TopiaForgeDismissStack.Count == 0, surface + ": closing the notice gives back the navigation it took.");
                        }
                    }

                    private static void TheCurtainTipIsOneCentredLine()
                    {
                        using var host = Host();
                        TopiaForgeLabel.Made.Clear();
                        var view = new LaunchCurtainView(host, () => { });
                        view.Show("Zombies", "Open Sandbox", 9, WorldSessionPhase.Preparing);
                        var root = Root(view);
                        LayoutPass.Solve(root);
                        LaidOut(root, "the curtain");
                        var tip = TopiaForgeLabel.Made.Single(label => label.Text == FrontDoorText.CurtainTip);
                        var screen = Box(root);
                        var box = Box(tip.Go);
                        Require(ReferenceEquals(tip.Go.transform.Parent, root.transform) && tip.Centred
                                && Same(box, ((screen.Width - 1040f) / 2f, screen.Height - 44f - 32f, 1040f, 32f))
                                && tip.Layout.Lines(box.Width) == 1 && tip.Layout.LineHeight <= box.Height,
                            "Solved, the curtain's tip is one centred line, 1040 wide and 32 high, 44 above the bottom: " + Show(box) + ".");
                        view.Dispose();
                        Require(TopiaForgeDismissStack.Count == 0, "Disposing the curtain gives back the navigation it took.");
                    }

                    private static IEnumerable<(string Surface, FrontDoorFacts Facts, int Panels)> FrontDoorSurfaces()
                    {
                        yield return ("the front door with a game to start", Facts(waiting: false), 3);
                        var failed = Facts(waiting: false);
                        failed.FailedGameId = "zombies";
                        failed.FailureText = "A mod stopped the world while it loaded. Try again, or turn the mods off and start it alone.";
                        yield return ("the front door after a failed start", failed, 3);
                        yield return ("the front door finding games", new FrontDoorFacts(NativeModesDecision.None)
                        {
                            LoadedModCount = 3,
                            FindingGames = true,
                            DeclaresGames = true,
                            MultiplayerAvailable = true,
                        }, 2);
                        yield return ("the front door with no game to start", new FrontDoorFacts(Decision(NativeModesEffect.Unsupported))
                        {
                            LoadedModCount = 2,
                            Games = new[]
                            {
                                new FrontDoorGame("zombies", "Zombies", "Survive the waves.", "Open Sandbox", canPlay: false, canHost: false,
                                    blockText: "Needs Example Pack 2.0, which is turned off."),
                            },
                            CanRestartWithoutMods = true,
                        }, 2);
                        yield return ("the waiting front door", Facts(waiting: true), 0);
                    }

                    private static IEnumerable<(string Surface, FrontDoorFacts Facts)> CornerSurfaces()
                    {
                        yield return ("the corner card with Robotopia's modes changed",
                            new FrontDoorFacts(Decision(NativeModesEffect.Modified)) { LoadedModCount = 4, GuardedModes = 2 });
                        yield return ("the corner card with Robotopia's modes as they are", new FrontDoorFacts(NativeModesDecision.None) { LoadedModCount = 2 });
                        yield return ("the Safe Mode tag", new FrontDoorFacts(NativeModesDecision.None) { SafeMode = true });
                    }

                    private static NativeModesDecision Decision(NativeModesEffect effect) => NativeModesDecision.RollUp(new[]
                    {
                        new PackageNativeModes("example.gun", "Gravity Gun", effect, NativeModesSource.Declared),
                    });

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
                        WaitingLine = waiting ? "Waiting for the host to pick the next game." : string.Empty,
                    };
                }
            }
            """;
    }
}
