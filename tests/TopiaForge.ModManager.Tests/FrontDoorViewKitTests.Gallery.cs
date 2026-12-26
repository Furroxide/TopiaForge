namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        /// <summary>
        /// The UI Gallery's FRONT DOOR page on the same kit and stand-ins: its MenuLayer stand-in, demo, made-up start and facts,
        /// compiled with the views in place of the manager's MenuLayer. The kit's own dismiss stack takes each Back press, its
        /// own cursor counts the leases, and its own dismiss order says where navigation goes. Unity's EventSystem is the
        /// selection a button's Focus sets, and F8 is the gallery window's lease, which the scenario holds and gives back.
        /// </summary>
        private const string GalleryScenario = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using TopiaForge.ModManager;
            using TopiaForge.ModManager.Core;
            using TopiaForge.UiGallery.Pages;
            using UnityEngine;

            namespace TopiaForge.Mods.UnityUi
            {
                public static partial class FrontDoorKitScenario
                {
                    public static string RunGallery()
                    {
                        ShownLayersHoldTheCursor();
                        ALeaseReturnsTheCursorTheGameSetLast();
                        BackStaysWithTheViewsAndCancelHasTheFocus();
                        TheDoorPageFoldsWithTheUiScale();
                        return "In the gallery, each shown layer holds the cursor and gives it back once, Back stays with the front door "
                            + "and the curtain while they show, the held curtain's Cancel has the focus, and the front door folds with the "
                            + "UI scale, its opened Robotopia list still asking the gate.";
                    }

                    /// <summary>
                    /// The DOOR page follows the gallery's UI scale: at 1.5 its front door folds its lists, and back at 1.0 it
                    /// unfolds them. The gallery's layer cannot measure, so the scale alone decides there. Folded, Start demo in the
                    /// opened Robotopia list still goes through the gate, which asks first in a modded profile.
                    /// </summary>
                    private static void TheDoorPageFoldsWithTheUiScale()
                    {
                        Fresh();
                        using var host = Host();
                        var page = Page(host);
                        var demo = Demo(page);
                        demo.Show(FrontDoorState.Modded);
                        var door = ViewRoot(demo, "frontDoor");
                        Require(!Folded(door) && HasLists(door), "At UI scale 1.0 the page's front door shows its lists unfolded.");
                        host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: 1.5f));
                        FrontDoorPage.Tick(0f);
                        Frame();
                        Require(Folded(door) && !HasLists(door), "At the gallery's UI scale 1.5 the page's front door folds its lists.");
                        Lives(door, null).Single(button => button.Text.StartsWith(FrontDoorText.NativeGroupTitle + " · ", StringComparison.Ordinal)).Click();
                        Live(door, FrontDoorText.StartDemo).Click();
                        Require(Field<NativeModesNotice>(demo, "notice").IsOpen,
                            "Start demo from the opened list goes through the gate, which asks first in a modded profile.");
                        host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: 1f));
                        FrontDoorPage.Tick(0f);
                        Frame();
                        Require(!Folded(door) && HasLists(door), "Back at UI scale 1.0 it unfolds them.");
                        FrontDoorPage.Reset();
                    }

                    /// <summary>
                    /// Over a running world the game locks and hides the cursor. The gallery window holds a lease while it is open,
                    /// and F8 gives it back while the views stay up, so each layer holds one while it shows: taken as it shows, and
                    /// given back once as it hides, is destroyed, or its page is detached or reset.
                    /// </summary>
                    private static void ShownLayersHoldTheCursor()
                    {
                        Fresh();
                        using var host = Host();
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                        var window = new TopiaForgeCursorLease();
                        window.Acquire();
                        var page = Page(host);
                        var demo = Demo(page);
                        demo.Show(FrontDoorState.Games);
                        Require(TopiaForgeCursor.ActiveLeases == 2, "The front door holds a cursor lease while it shows, beside the window's.");
                        window.Release();
                        Require(TopiaForgeCursor.ActiveLeases == 1 && Free(),
                            "F8 gives back the window's lease, and the cursor stays free while the front door shows.");
                        demo.Show(FrontDoorState.CardUnaffected);
                        Require(TopiaForgeCursor.ActiveLeases == 1 && Free(),
                            "The corner card holds one in its turn: the front door gave its own back as it hid.");
                        demo.HideAll();
                        Require(TopiaForgeCursor.ActiveLeases == 0 && Locked(), "With the views hidden, none is held, and the game's cursor returns.");

                        window.Acquire();
                        demo.Hold(0);
                        Require(TopiaForgeCursor.ActiveLeases == 2, "The curtain holds one while it shows.");
                        demo.Show(FrontDoorState.Games);
                        Require(TopiaForgeCursor.ActiveLeases == 2, "Lifting the curtain for the front door swaps one lease for the other.");
                        FrontDoorPage.Detach(page);
                        Require(TopiaForgeCursor.ActiveLeases == 1 && Free() && TopiaForgeDismissStack.Count == 0,
                            "Detaching the page destroys the shown front door's layer, which gives its lease and its place back once: the "
                            + "window keeps its own lease.");
                        var next = Page(host);
                        Demo(next).Show(FrontDoorState.CardSaveCopied);
                        Require(TopiaForgeCursor.ActiveLeases == 2, "A new page's corner card holds one.");
                        FrontDoorPage.Reset();
                        Require(TopiaForgeCursor.ActiveLeases == 1 && Free(), "Reset destroys every page's layers and gives back each lease once.");
                        window.Release();
                        Require(TopiaForgeCursor.ActiveLeases == 0 && Locked(), "Nothing is left holding the cursor.");
                    }

                    /// <summary>
                    /// A lease can outlive the scene it began in: joining a game holds one from the main menu into the world, and
                    /// leaving one from the overlay holds it back out. What the game set meanwhile is what returns.
                    /// </summary>
                    private static void ALeaseReturnsTheCursorTheGameSetLast()
                    {
                        Fresh();
                        Cursor.lockState = CursorLockMode.Confined;
                        Cursor.visible = true;
                        var overlay = new TopiaForgeCursorLease();
                        var nested = new TopiaForgeCursorLease();
                        overlay.Acquire();
                        TopiaForgeCursor.Tick();
                        Require(Free(), "The lease frees the menu's cursor.");
                        Cursor.lockState = CursorLockMode.Locked;
                        TopiaForgeCursor.Tick();
                        Require(Free(), "A world that locks the cursor as it loads does not take it from the lease.");
                        overlay.Release();
                        Require(Cursor.lockState == CursorLockMode.Locked, "Joining leaves the world's cursor locked, not confined as in the menu.");

                        overlay.Acquire();
                        Cursor.lockState = CursorLockMode.Confined;
                        nested.Acquire();
                        nested.Release();
                        overlay.Release();
                        Require(Cursor.lockState == CursorLockMode.Confined && Cursor.visible,
                            "Leaving gives the main menu its own cursor back, never the world's lock, with no frame between.");

                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                        overlay.Acquire();
                        for (var frame = 0; frame < 3; frame++)
                        {
                            Cursor.lockState = CursorLockMode.Locked;
                            TopiaForgeCursor.Tick();
                        }
                        overlay.Release();
                        Require(Locked(), "A game that locks the cursor again every frame gets it back locked and hidden.");
                    }

                    /// <summary>
                    /// Back, through the gallery's stand-in, as the game has it: it does nothing on the front door and cancels the
                    /// curtain's start, and while either shows no later press reaches what is beneath, here a window pushed first.
                    /// The held curtain's Cancel, its first control, has the focus as it opens, so the kit's navigation is the
                    /// curtain's.
                    /// </summary>
                    private static void BackStaysWithTheViewsAndCancelHasTheFocus()
                    {
                        Fresh();
                        using var host = Host();
                        var beneath = new Beneath();
                        TopiaForgeDismissStack.Push(beneath);
                        var page = Page(host);
                        var demo = Demo(page);
                        demo.Show(FrontDoorState.Games);
                        var door = ViewRoot(demo, "frontDoor");
                        Require(TopiaForgeDismissStack.FocusRoot == door, "PLAY has the focus, so the kit's navigation is the front door's.");
                        for (var press = 0; press < 3; press++) PressBack();
                        Require(beneath.Dismissed == 0 && door.activeSelf && TopiaForgeDismissStack.FocusRoot == door,
                            "Back on the front door does nothing, three times over: it keeps Back, and nothing beneath is dismissed.");

                        demo.Hold(0);
                        var curtain = ViewRoot(demo, "curtain");
                        var cancel = TopiaForgeButton.Made.Single(button => button.Text == FrontDoorText.Cancel && button.Go.transform.IsChildOf(curtain.transform));
                        var first = Tree(curtain).First(item => TopiaForgeButton.Made.Any(button => button.Go == item));
                        Require(TopiaForgeInputOwnership.Selected == cancel.Go && first == cancel.Go && TopiaForgeDismissStack.FocusRoot == curtain,
                            "The held curtain's Cancel, its first control, has the focus as it opens, so the kit's navigation is the curtain's.");
                        var view = Field<LaunchCurtainView>(demo, "curtain");
                        PressBack();
                        Require(Field<bool>(view, "returning") && beneath.Dismissed == 0 && TopiaForgeDismissStack.Top() is not Beneath,
                            "Back on the curtain cancels its start, and the curtain keeps Back on the way back to the menu.");
                        PressBack();
                        PressBack();
                        Require(beneath.Dismissed == 0 && curtain.activeSelf, "Later presses reach nothing beneath the curtain.");
                        for (var tick = 0; tick < 16; tick++) FrontDoorPage.Tick(0.25f);
                        Require(!curtain.activeSelf && door.activeSelf && TopiaForgeDismissStack.Top() is not Beneath && beneath.Dismissed == 0,
                            "Once the start has stopped, the curtain lifts and the front door takes Back again.");
                        demo.HideAll();
                        PressBack();
                        Require(beneath.Dismissed == 1 && TopiaForgeDismissStack.Count == 0,
                            "Hidden, the views hold no place on the stack, and Back reaches what is beneath.");
                        FrontDoorPage.Reset();
                    }

                    /// <summary>No surface, lease, selection or Back left over from an earlier step.</summary>
                    private static void Fresh()
                    {
                        Frame();
                        FrontDoorPage.Reset();
                        TopiaForgeDismissStack.Reset();
                        TopiaForgeCursor.Reset();
                        TopiaForgeInputOwnership.Selected = null;
                        TopiaForgeInput.BackDown = false;
                        TopiaForgeButton.Made.Clear();
                        TopiaForgeLabel.Made.Clear();
                    }

                    private static TopiaForgeContainer Page(UiHost host)
                    {
                        var page = host.Layer("gallery-page", TopiaForgeLayerBand.Window, TopiaForgeScheme.Paper, interactive: true);
                        FrontDoorPage.Build(page, host);
                        return page;
                    }

                    private static FrontDoorDemo Demo(TopiaForgeContainer page) =>
                        ((List<FrontDoorDemo>)typeof(FrontDoorPage).GetField("Demos", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!)
                            .Single(demo => ReferenceEquals(demo.Page, page));

                    private static GameObject ViewRoot(FrontDoorDemo demo, string view) => Root(Field<object>(demo, view));

                    private static bool Free() => Cursor.lockState == CursorLockMode.None && Cursor.visible;

                    private static bool Locked() => Cursor.lockState == CursorLockMode.Locked && !Cursor.visible;

                    /// <summary>What sits beneath the views, as the gallery window does: pushed first, in the window band.</summary>
                    private sealed class Beneath : ITopiaForgeDismissable
                    {
                        internal int Dismissed;
                        public TopiaForgeLayerBand Band => TopiaForgeLayerBand.Window;
                        public void Dismiss() => Dismissed++;
                    }
                }
            }
            """;
    }
}
