namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// The front door on the screens and UI scales the design is checked at: every state the gallery draws, laid out at
        /// 1920 Ã— 1080, 2560 Ã— 1080, 1920 Ã— 1200, 1280 Ã— 720 and 1600 Ã— 1200, at UI scale 1.0 and 1.5, and at 1.25, where a
        /// short column folds by height alone. Then the folded lists: a row opens its list in the hero's place, Back, B and
        /// "â€¹ Back" go back, and the focus follows.
        /// </summary>
        private const string ScenarioFits = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using TopiaForge.ModManager;
            using TopiaForge.ModManager.Core;
            using TopiaForge.UiGallery.Pages;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                public static partial class FrontDoorKitScenario
                {
                    private static readonly (int Width, int Height)[] Screens =
                        { (1920, 1080), (2560, 1080), (1920, 1200), (1280, 720), (1600, 1200) };

                    private static readonly float[] Scales = { 1f, 1.25f, 1.5f };

                    /// <summary>
                    /// Every front door state on every screen and scale: nothing overlaps, no label is cut, the hero is as tall as
                    /// it asks, and the lists are folded exactly when the rule says, from the solved rects. At 1920 Ã— 1080 and
                    /// scale 1.0 they never fold, at 1.5 they always do, and at least one short column under 1.5 folds by height.
                    /// </summary>
                    private static void EveryStateFitsEveryScreenAndScale()
                    {
                        var byHeight = 0;
                        foreach (var withTexture in new[] { false, true })
                        foreach (var (width, height) in Screens)
                        {
                            foreach (var scale in Scales)
                            {
                                foreach (FrontDoorState state in Enum.GetValues(typeof(FrontDoorState)))
                                {
                                    var model = FrontDoorModel.Build(FrontDoorFakes.For(state, startedByLauncher: true, liveMultiplayer: true));
                                    if (model.Surface is not (FrontDoorSurface.FrontDoor or FrontDoorSurface.Waiting)) continue;
                                    var surface = FormattableString.Invariant($"{state} at {width} x {height}, UI scale {scale}");
                                    Clean(width, height);
                                    using var host = Host();
                                    host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: scale));
                                    var textures = OwnerTextures(model);
                                    var view = new FrontDoorView(host, new FrontDoorActions(), lost =>
                                        new MenuLayers(host, lost, id => withTexture && textures.TryGetValue(id, out var texture) ? texture : null));
                                    view.Show(model);
                                    view.Tick();
                                    Frame();
                                    var root = Root(view);
                                    LayoutPass.Solve(root);
                                    LaidOut(root, surface);
                                    CheckPackageIcons(root, model, withTexture, textures);
                                    var folds = Folded(root);
                                    if (model.Surface == FrontDoorSurface.Waiting)
                                    {
                                        Require(!folds && !HasLists(root), surface + ": the waiting card has no lists to fold.");
                                        view.Dispose();
                                        continue;
                                    }

                                    var column = Column(root);
                                    var scroll = Placed(column).Single(part => part.name == "Scroll");
                                    var hero = Placed(Middle(scroll))[0];
                                    var fixedParts = Extent(column) - Box(scroll).Height;
                                    var expected = FrontDoorRules.FoldsLists(scale, Box(column).Height, fixedParts, Box(hero).Height);
                                    Require(folds == expected && HasLists(root) == !expected,
                                        surface + FormattableString.Invariant($": the lists are {(folds ? "folded" : "unfolded")}, where the rule ")
                                        + FormattableString.Invariant($"says {(expected ? "fold" : "unfold")}: column {Box(column).Height:0.#}, fixed parts ")
                                        + FormattableString.Invariant($"{fixedParts:0.#}, hero {Box(hero).Height:0.#}."));
                                    Require(Children(hero).Any(IsPanel) && Same(Box(hero).Height, LayoutUtility.GetPreferredHeight((RectTransform)hero.transform)),
                                        surface + ": the hero is as tall as it asks, " + Show(Box(hero)) + ", never squeezed.");
                                    Require(!(width == 1920 && height == 1080 && scale == 1f) || !folds,
                                        surface + ": at 1920 x 1080 and UI scale 1.0 the lists never fold.");
                                    Require(scale < FrontDoorRules.FoldScale || folds, surface + ": at UI scale 1.5 the lists always fold.");
                                    if (folds && scale < FrontDoorRules.FoldScale) byHeight++;
                                    view.Dispose();
                                }
                            }
                        }

                        Clean(1920, 1080);
                        Require(byHeight > 0, "A short column under UI scale 1.5 folds its lists by height alone.");
                    }

                    /// <summary>
                    /// The folded lists at 1920 Ã— 1080 and UI scale 1.5. A row opens its list in the hero's place with the list's
                    /// first action focused. The opened list's buttons call what the unfolded list's call, so Robotopia's own modes
                    /// still reach the coordinator's gate. Back and B, or "â€¹ Back", return with the focus on the row, and a further
                    /// Back does nothing, as on the front door. A model change keeps an opened list, and unfolding closes it.
                    /// </summary>
                    private static void FoldedListsOpenAndGoBack(bool withTexture)
                    {
                        Clean(1920, 1080);
                        using var host = Host();
                        host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: 1.5f));
                        var started = new List<NativeModeEntry>();
                        var played = new List<string>();
                        var model = FrontDoorModel.Build(FrontDoorFakes.For(FrontDoorState.Modded, startedByLauncher: true, liveMultiplayer: true));
                        var textures = OwnerTextures(model);
                        var view = new FrontDoorView(host, new FrontDoorActions { StartNative = started.Add, Play = game => played.Add(game.Id) },
                            lost => new MenuLayers(host, lost, id => withTexture && textures.TryGetValue(id, out var texture) ? texture : null));
                        view.Show(model);
                        var root = Root(view);
                        var more = Live(root, FrontDoorText.MoreFolded(model.MoreGames.Count));
                        var modes = Live(root, FrontDoorText.NativeFolded(model.NativeGroup.Chip));
                        var play = Live(root, FrontDoorText.Play);
                        Require(TopiaForgeInputOwnership.Selected == play.Go, "Folded, the hero's PLAY keeps the first focus.");

                        modes.Click();
                        FollowTick();
                        var demo = Live(root, FrontDoorText.StartDemo);
                        Require(!play.Go.activeInHierarchy && !modes.Go.activeInHierarchy && TopiaForgeInputOwnership.Selected == demo.Go,
                            "The Robotopia row opens its group in the hero's place, with Start demo, its first action, focused.");
                        LayoutPass.Solve(root);
                        LaidOut(root, "Robotopia's own modes, opened");
                        Require(ReferenceEquals(followed, demo.Go) && Same(followedAt, Box(demo.Go)),
                            "The kit's scroll-follow reads Start demo where the opened group lays it out, " + Show(Box(demo.Go))
                            + ": the view laid the group out before it moved the focus, not " + Show(followedAt) + ".");
                        demo.Click();
                        Live(root, FrontDoorText.LevelSelect).Click();
                        Require(started.SequenceEqual(new[] { NativeModeEntry.StartDemo, NativeModeEntry.LevelSelect }),
                            "The opened group's buttons ask to start Robotopia's own modes as the unfolded group's do, so the gate still decides.");
                        PressBack();
                        Frame();
                        Require(play.Go.activeInHierarchy && modes.Go.activeInHierarchy && !demo.Go && TopiaForgeInputOwnership.Selected == modes.Go,
                            "Back returns to the front door, with the focus on the row that opened the list.");
                        PressBack();
                        Require(view.IsShown && play.Go.activeInHierarchy && TopiaForgeInputOwnership.Selected == modes.Go,
                            "A further Back does nothing: the front door keeps it.");

                        more.Click();
                        FollowTick();
                        var playable = model.MoreGames.ToList().FindIndex(game => game.CanPlay);
                        var first = Lives(root, FrontDoorText.PlayRow)[playable];
                        Require(TopiaForgeInputOwnership.Selected == first.Go && !play.Go.activeInHierarchy,
                            "The More row opens its games in the hero's place, with the first playable game's Play focused.");
                        LayoutPass.Solve(root);
                        Require(ReferenceEquals(followed, first.Go) && Same(followedAt, Box(first.Go)),
                            "The kit's scroll-follow reads the first playable game's Play where its row lays it out, " + Show(Box(first.Go))
                            + ", not " + Show(followedAt) + ".");
                        CheckPackageIcons(root, model, withTexture, textures, opened: true);
                        LaidOut(root, "Opened games with icons");
                        first.Click();
                        Require(played.SequenceEqual(new[] { model.MoreGames[playable].Id }), "An opened game's Play starts that game.");
                        Live(root, FrontDoorText.Back).Click();
                        Frame();
                        Require(play.Go.activeInHierarchy && TopiaForgeInputOwnership.Selected == more.Go, "â€¹ Back returns too, to the More row.");

                        Live(root, FrontDoorText.NativeFolded(model.NativeGroup.Chip)).Click();
                        view.Show(model);
                        Frame();
                        Require(Live(root, FrontDoorText.StartDemo).Go.activeInHierarchy && TopiaForgeInputOwnership.Selected == Live(root, FrontDoorText.StartDemo).Go,
                            "A model change while a list is open keeps that list open, its first action focused.");
                        host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: 1f));
                        view.Tick();
                        Frame();
                        Require(HasLists(root) && !Folded(root) && TopiaForgeInputOwnership.Selected == Live(root, FrontDoorText.Play).Go,
                            "Unfolding with a list open returns to the hero, unfolded, with the focus on PLAY.");
                        view.Dispose();
                    }

                    /// <summary>
                    /// Where the lists fold by height alone, for a failed start at 2560 Ã— 1080 and UI scale 1.25, a list opened from
                    /// its row stays open through a refit: the hero it covers keeps the height it had, since Unity measures nothing hidden.
                    /// </summary>
                    private static void AListOpenOverAShortColumnStaysOpen()
                    {
                        Clean(2560, 1080);
                        using (var host = Host())
                        {
                            host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: 1.25f));
                            var view = new FrontDoorView(host, new FrontDoorActions());
                            var model = FrontDoorModel.Build(FrontDoorFakes.For(FrontDoorState.FailedStart, startedByLauncher: true, liveMultiplayer: true));
                            view.Show(model);
                            var root = Root(view);
                            Require(Folded(root), "A failed start at 2560 x 1080 and UI scale 1.25 folds its lists by height.");
                            Live(root, FrontDoorText.NativeFolded(model.NativeGroup.Chip)).Click();
                            host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: 1.3f));
                            view.Tick();
                            Frame();
                            Require(Live(root, FrontDoorText.StartDemo).Go.activeInHierarchy && !Live(root, FrontDoorText.TryAgain.ToUpperInvariant()).Go.activeInHierarchy,
                                "A refit with the list open keeps it open: the hero it covers keeps its height, and the column still can't hold the lists.");
                            view.Dispose();
                        }

                        Clean(1920, 1080);
                    }

                    /// <summary>
                    /// A repeat Show measures only the new front door. Clear has Unity destroy the old parts at the frame's end, so
                    /// until then the column still holds them beside the new ones, and a forced layout counts both. At UI scale 1.25
                    /// on 1920 Ã— 1080, Finding games then Games stays unfolded, shown in one frame or in two; so does a failed start
                    /// shown again at 2560 Ã— 1080 and 1.0, and at 1920 Ã— 1200 and 1.25. Measuring the column instead folds all three.
                    /// </summary>
                    private static void ARepeatShowMeasuresOnlyTheNewFrontDoor()
                    {
                        var cases = new[]
                        {
                            (Width: 1920, Height: 1080, Scale: 1.25f, First: FrontDoorState.FindingGames, Then: FrontDoorState.Games),
                            (Width: 2560, Height: 1080, Scale: 1f, First: FrontDoorState.FailedStart, Then: FrontDoorState.FailedStart),
                            (Width: 1920, Height: 1200, Scale: 1.25f, First: FrontDoorState.FailedStart, Then: FrontDoorState.FailedStart),
                        };
                        foreach (var shown in cases)
                        {
                            foreach (var sameFrame in new[] { true, false })
                            {
                                var surface = FormattableString.Invariant($"{shown.Then} after {shown.First} at {shown.Width} x {shown.Height}, UI scale ")
                                    + FormattableString.Invariant($"{shown.Scale}, {(sameFrame ? "in the same frame" : "a frame later")}");
                                Clean(shown.Width, shown.Height);
                                using (var host = Host())
                                {
                                    host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: shown.Scale));
                                    var view = new FrontDoorView(host, new FrontDoorActions());
                                    view.Show(FrontDoorModel.Build(FrontDoorFakes.For(shown.First, startedByLauncher: true, liveMultiplayer: true)));
                                    if (!sameFrame) Frame();
                                    view.Show(FrontDoorModel.Build(FrontDoorFakes.For(shown.Then, startedByLauncher: true, liveMultiplayer: true)));
                                    Frame();
                                    view.Tick();
                                    Frame();
                                    var root = Root(view);
                                    LayoutPass.Solve(root);
                                    LaidOut(root, surface);
                                    Require(!Folded(root) && HasLists(root), surface + ": the lists stay unfolded, with room for them under the hero.");
                                    view.Dispose();
                                }
                            }
                        }

                        Clean(1920, 1080);
                    }

                    /// <summary>
                    /// The screen changes under a shown front door at the same UI scale: a failed start folded by height at 2560 Ã—
                    /// 1080 and 1.25 unfolds on the next tick once the screen is 1920 Ã— 1200, its column's new height alone telling it.
                    /// </summary>
                    private static void AResizedScreenRefitsTheLists()
                    {
                        Clean(2560, 1080);
                        using (var host = Host())
                        {
                            host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: 1.25f));
                            var view = new FrontDoorView(host, new FrontDoorActions());
                            view.Show(FrontDoorModel.Build(FrontDoorFakes.For(FrontDoorState.FailedStart, startedByLauncher: true, liveMultiplayer: true)));
                            Frame();
                            var root = Root(view);
                            Require(Folded(root), "A failed start at 2560 x 1080 and UI scale 1.25 folds its lists by height.");
                            Screen.width = 1920;
                            Screen.height = 1200;
                            view.Tick();
                            Frame();
                            Require(!Folded(root) && HasLists(root), "At 1920 x 1200 the next tick unfolds them: the taller column has room.");
                            view.Dispose();
                        }

                        Clean(1920, 1080);
                    }

                    /// <summary>The screen a step lays out on, with no surface, selection or Back left from an earlier step.</summary>
                    private static void Clean(int width, int height)
                    {
                        Frame();
                        followed = null;
                        Screen.width = width;
                        Screen.height = height;
                        TopiaForgeDismissStack.Reset();
                        TopiaForgeInputOwnership.Selected = null;
                        TopiaForgeInput.BackDown = false;
                        TopiaForgeButton.Made.Clear();
                        TopiaForgeLabel.Made.Clear();
                    }

                    private static GameObject Column(GameObject root) => Children(Children(root).Single(child => child.name == "Panel")).Single(Laid);

                    /// <summary>What a scroll view scrolls: its viewport's content column.</summary>
                    private static GameObject Middle(GameObject scroll) => Children(Children(scroll).Single(child => child.name == "Viewport")).Single();
                }
            }
            """;
    }
}
