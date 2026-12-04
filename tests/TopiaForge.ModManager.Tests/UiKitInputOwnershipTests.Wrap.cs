using System;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitInputOwnershipTests
    {
        internal static void RunFrontDoorInput()
        {
            TheKitsNavigationStaysInsideItsSurface();
            FocusWrappingFollowsTheNavigationOwner();
            Console.WriteLine("Front-door input passed: vertical wrapping, target validation, unchanged ordinary navigation and owner lifecycle.");
        }

        private static void FocusWrappingFollowsTheNavigationOwner()
        {
            var rig = new Rig();
            var surface = new Surface(TopiaForgeLayerBand.Window);
            var root = new Root();
            Func<object?> target = () => root;
            rig.Order.Push(surface, TopiaForgeInputClaim.Navigation, root, false, target);
            AssertSame(rig.Order.FocusRoot(), root, "wrapping has the navigation root");
            AssertSame(rig.Order.FocusWrapDown(), target, "wrapping belongs to the navigation owner");
            root.Live = false;
            AssertSame(rig.Order.FocusWrapDown(), null, "a hidden or destroyed root cannot wrap");
            AssertSame(rig.Order.FocusWrapDown(root), null, "an old guard cannot wrap a hidden root");
            root.Live = true;
            rig.Order.Push(surface, TopiaForgeInputClaim.NavigationWhileSelected, root, false, target);
            rig.Selection = root;
            AssertSame(rig.Order.FocusWrapDown(), target, "a selected window can opt in");
            rig.Selection = null;
            AssertSame(rig.Order.FocusWrapDown(), null, "an unselected window does not own navigation");
            AssertSame(rig.Order.FocusWrapDown(root), target, "the move guard resolves a window from its prior selection");
            rig.Order.Push(surface, TopiaForgeInputClaim.Navigation, root, false, target);
            var other = new Surface(TopiaForgeLayerBand.Window);
            rig.Order.Push(other, TopiaForgeInputClaim.Navigation, new Root(), true, () => null);
            AssertSame(rig.Order.FocusWrapDown(root), null, "an old guard cannot use a different navigation owner's callback");
            rig.Order.Remove(other);
            var backOnly = new Surface(TopiaForgeLayerBand.Window);
            rig.Order.Push(backOnly, TopiaForgeInputClaim.Back, new Root(), true, () => null);
            AssertSame(rig.Order.FocusWrapDown(), target, "Back-only surfaces do not replace the navigation callback");
            var modal = new Surface(TopiaForgeLayerBand.Modal);
            rig.Order.Push(modal, TopiaForgeInputClaim.Back, new Root());
            AssertSame(rig.Order.FocusWrapDown(), null, "a modal without navigation blocks wrapping beneath it");
            AssertSame(rig.Order.FocusWrapDown(root), null, "a previous selection never bypasses a modal");
            rig.Order.Remove(modal);
            rig.Order.Remove(backOnly);
            AssertSame(rig.Order.TakeOnBack(true, true), surface, "Back reaches a persistent surface");
            AssertSame(rig.Order.FocusWrapDown(), target, "persistent Back keeps the callback");
            rig.Order.Push(surface, TopiaForgeInputClaim.Navigation, root, true);
            AssertSame(rig.Order.FocusWrapDown(), null, "the existing overload clears a previous opt-in");
            rig.Order.Push(surface, TopiaForgeInputClaim.Navigation, root, true, target);
            rig.Order.Remove(surface);
            AssertSame(rig.Order.FocusWrapDown(), null, "remove drops the callback");
            AssertSame(rig.Order.FocusWrapDown(root), null, "an old move guard never resurrects a removed callback");
            rig.Order.Push(surface, TopiaForgeInputClaim.Navigation, root, true, target);
            rig.Order.Clear();
            AssertSame(rig.Order.FocusWrapDown(), null, "clear drops the callback");
            rig.Order.Push(surface, TopiaForgeInputClaim.Navigation, root);
            AssertSame(rig.Order.FocusWrapDown(), null, "the three-argument overload does not wrap");
        }

        private const string WrapNavigationScenarios = """
            using System;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.EventSystems;
            using UnityEngine.UI;

            public static partial class NavigationScenarios
            {
                private static void Wrap(Func<object?> target)
                {
                    TopiaForgeDismissStack.FocusWrapDown = target;
                    Frame(0f, 0f, false);
                }

                public static void VerticalEdgesWrap()
                {
                    Start();
                    var preferred = Control(dialog, "Preferred action", 0f);
                    Wrap(() => preferred.gameObject);
                    Frame(0f, -1f, true);
                    Check(system.currentSelectedGameObject == preferred.gameObject && preferred.Submitted == 1,
                        "Down wraps to the callback and submits only the wrapped control");
                    system.SetSelectedGameObject(turnOn.gameObject);
                    Frame(0f, 0f, false);
                    Frame(0f, 1f, false);
                    Check(system.currentSelectedGameObject == preferred.gameObject,
                        "Up wraps to the last hierarchy control, not the lowest screen position");
                }

                public static void InvalidWrapTargetsFallBack()
                {
                    foreach (var invalid in new[] { "null", "outside", "inactive", "disabled", "uninteractable", "none", "plain" })
                    {
                        Start();
                        var target = Control(dialog, "Invalid preferred action", 0f);
                        GameObject? candidate = target.gameObject;
                        switch (invalid)
                        {
                            case "null": candidate = null; break;
                            case "outside": candidate = overlayTop.gameObject; break;
                            case "inactive": candidate.SetActive(false); break;
                            case "disabled": target.enabled = false; break;
                            case "uninteractable": target.interactable = false; break;
                            case "none": target.navigation = new Navigation { mode = Navigation.Mode.None }; break;
                            case "plain": candidate = new GameObject("Not a control", dialog); break;
                        }
                        Wrap(() => candidate);
                        Frame(0f, -1f, false);
                        Check(system.currentSelectedGameObject == turnOn.gameObject, invalid + " falls back to the first eligible control");
                    }
                    Start();
                    turnOn.enabled = false;
                    var firstEligible = Control(dialog, "First eligible after disabled", 0f);
                    Wrap(() => null);
                    Frame(0f, -1f, false);
                    Check(system.currentSelectedGameObject == notNow.gameObject,
                        "fallback skips disabled components and follows hierarchy order");
                    var last = Control(dialog, "Disabled last", 100f);
                    last.interactable = false;
                    system.SetSelectedGameObject(firstEligible.gameObject);
                    Frame(0f, 0f, false);
                    Frame(0f, 1f, false);
                    Check(system.currentSelectedGameObject == firstEligible.gameObject, "Up fallback skips an uninteractable last control");
                }

                public static void HorizontalMovesNeverWrap()
                {
                    foreach (var x in new[] { -1f, 1f })
                    {
                        Start();
                        Wrap(() => throw new InvalidOperationException("horizontal move invoked wrapDown"));
                        Frame(x, 0f, false);
                        Check(system.currentSelectedGameObject == notNow.gameObject, "Left and Right never wrap");
                    }
                }

                public static void InternalMovesDoNotWrap()
                {
                    Start();
                    Wrap(() => throw new InvalidOperationException("internal move invoked wrapDown"));
                    Frame(0f, 1f, false);
                    Check(system.currentSelectedGameObject == turnOn.gameObject, "Up follows an existing control");
                    Frame(0f, 0f, false);
                    Frame(0f, -1f, false);
                    Check(system.currentSelectedGameObject == notNow.gameObject, "Down follows an existing control");
                }

                public static void ModuleMovesWrapOnce()
                {
                    Start();
                    var calls = 0;
                    Wrap(() => { calls++; return turnOn.gameObject; });
                    ModuleMove(notNow, MoveDirection.Down);
                    Check(system.currentSelectedGameObject == turnOn.gameObject && calls == 1, "the module wraps once");
                    Start();
                    calls = 0;
                    Wrap(() => { calls++; return turnOn.gameObject; });
                    Frame(0f, -1f, false);
                    Check(system.currentSelectedGameObject == turnOn.gameObject && calls == 1, "kit and guard do not double wrap");
                }

                public static void WrapDoesNotStealGameplay()
                {
                    Start();
                    Wrap(() => throw new InvalidOperationException("gameplay move invoked wrapDown"));
                    TopiaForgeInputOwnership.SharedKeysReachTheGame = true;
                    ModuleMove(notNow, MoveDirection.Down);
                    Check(system.currentSelectedGameObject == notNow.gameObject, "a window leaves gameplay navigation alone");
                }

                public static void NoEligibleControlKeepsSelection()
                {
                    Start();
                    Wrap(() => null);
                    turnOn.enabled = false;
                    notNow.interactable = false;
                    Frame(0f, -1f, false);
                    Check(system.currentSelectedGameObject == notNow.gameObject, "an empty eligible set stays contained");
                }

                public static void AnOutsideNeighborDoesNotSkipAnInsideControl()
                {
                    foreach (var up in new[] { false, true })
                    {
                        Start();
                        var from = up ? turnOn : notNow;
                        var outside = up ? overlayTop : overlayFooter;
                        outside.Y = from.Y + (up ? 10f : -10f);
                        var inside = Control(dialog, "Further inside", from.Y + (up ? 100f : -100f));
                        system.SetSelectedGameObject(from.gameObject);
                        Wrap(() => throw new InvalidOperationException("wrapped before exhausting inside controls"));
                        Frame(0f, up ? 1f : -1f, false);
                        Check(system.currentSelectedGameObject == inside.gameObject,
                            "a closer outside neighbor never hides an eligible inside control");
                    }
                }

                public static void AChangedOptInTakesEffectBeforeTheNextTick()
                {
                    Start();
                    Wrap(() => turnOn.gameObject);
                    TopiaForgeDismissStack.FocusWrapDown = null;
                    ModuleMove(notNow, MoveDirection.Down);
                    Check(system.currentSelectedGameObject == notNow.gameObject, "an old guard cannot keep wrapping after opt-out");
                }

                public sealed class LateMove : MonoBehaviour, IMoveHandler
                {
                    public void OnMove(AxisEventData data) => data.selectedObject = overlayFooter.gameObject;
                }

                public static void LateHandlerCannotSubmitAnotherSurface()
                {
                    Start();
                    notNow.gameObject.AddComponent<LateMove>();
                    Frame(0f, -1f, true);
                    Check(overlayFooter.Submitted == 0 && notNow.Submitted == 1,
                        "a handler after the guard cannot send same-frame Submit beneath the modal");
                    Check(system.currentSelectedGameObject == notNow.gameObject, "final selection remains in the modal");
                }

                public static void LateHandlerAfterWrappingCannotResubmitOrWrapAgain()
                {
                    Start();
                    var calls = 0;
                    Wrap(() => { calls++; return turnOn.gameObject; });
                    notNow.gameObject.AddComponent<LateMove>();
                    Frame(0f, -1f, true);
                    Check(calls == 1 && overlayFooter.Submitted == 0 && notNow.Submitted == 1 && turnOn.Submitted == 0,
                        "post-dispatch containment restores the original control without a second wrap or submit");
                }

                public sealed class HandlesMove : Button
                {
                    public override void OnMove(AxisEventData data) => data.Use();
                }

                public static void ConsumedMovesDoNotWrap()
                {
                    foreach (var up in new[] { false, true })
                    {
                        Start();
                        var active = new GameObject("Active row", dialog).AddComponent<HandlesMove>();
                        active.Y = up ? 500f : -500f;
                        system.SetSelectedGameObject(active.gameObject);
                        var calls = 0;
                        Wrap(() => { calls++; return turnOn.gameObject; });
                        Frame(0f, up ? 1f : -1f, true);
                        Check(calls == 0 && system.currentSelectedGameObject == active.gameObject && active.Submitted == 1,
                            "a row that consumes a vertical move keeps focus and receives its own Submit");
                    }
                }

                public sealed class ConsumesAndEscapesMove : Button
                {
                    public override void OnMove(AxisEventData data)
                    {
                        data.Use();
                        data.selectedObject = overlayFooter.gameObject;
                    }
                }

                public static void ConsumedMoveStillStaysInsideItsSurface()
                {
                    Start();
                    var active = new GameObject("Active row", dialog).AddComponent<ConsumesAndEscapesMove>();
                    active.Y = -500f;
                    system.SetSelectedGameObject(active.gameObject);
                    var calls = 0;
                    Wrap(() => { calls++; return turnOn.gameObject; });
                    Frame(0f, -1f, true);
                    Check(calls == 0 && system.currentSelectedGameObject == active.gameObject
                        && overlayFooter.Submitted == 0 && active.Submitted == 1,
                        "consuming a move suppresses wrapping without suppressing containment");
                }
            }
            """;
    }
}
