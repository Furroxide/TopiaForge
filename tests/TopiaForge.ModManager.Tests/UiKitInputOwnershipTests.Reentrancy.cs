using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitInputOwnershipTests
    {
        private static void NavigationOwnershipUsesPriorSelection()
        {
            var rig = new Rig();
            var root = new Root();
            var window = new Surface(TopiaForgeLayerBand.Window);
            rig.Order.Push(window, TopiaForgeInputClaim.NavigationWhileSelected, root);
            rig.Selection = root;
            Assert(rig.Order.OwnsNavigation(root), "a selected window owns navigation without opting into wrapping");
            rig.Selection = null;
            AssertSame(rig.Order.FocusRoot(), null, "transient outside selection clears the ordinary focus root");
            Assert(rig.Order.OwnsNavigation(root), "ownership validation uses the move's prior selected root");
            root.Live = false;
            Assert(!rig.Order.OwnsNavigation(root), "prior selection never revives a hidden root");
            root.Live = true;
            var cover = new Surface(TopiaForgeLayerBand.Modal);
            rig.Order.Push(cover, TopiaForgeInputClaim.Back, new Root());
            Assert(!rig.Order.OwnsNavigation(root), "a covering modal without navigation still revokes the old owner");
            rig.Order.Remove(cover);
            var next = new Root();
            rig.Order.Push(cover, TopiaForgeInputClaim.Navigation, next);
            Assert(!rig.Order.OwnsNavigation(root) && rig.Order.OwnsNavigation(next), "a covering modal owns only its own root");
            rig.Order.Remove(cover);
            rig.Order.Remove(window);
            Assert(!rig.Order.OwnsNavigation(root), "removing the surface revokes a cached guard's ownership");
        }

        private const string ReentrantNavigationScenarios = """
            using System;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.EventSystems;
            using UnityEngine.InputSystem.UI;
            using UnityEngine.UI;

            public static partial class NavigationScenarios
            {
                private static Button coveredFocus = null!;

                private static void Cover(bool select = true)
                {
                    var cover = new GameObject("Covering dialog");
                    coveredFocus = Control(cover, "Cover action", 2000f);
                    TopiaForgeDismissStack.SelectionScoped = false;
                    TopiaForgeDismissStack.FocusRoot = cover;
                    TopiaForgeDismissStack.FocusWrapDown = null;
                    if (select) system.SetSelectedGameObject(coveredFocus.gameObject);
                }

                public static void WrapCallbackCanCoverTheSurface()
                {
                    foreach (var missing in new[] { false, true })
                    {
                        Start();
                        var calls = 0;
                        Wrap(() => { calls++; Cover(); return missing ? null : turnOn.gameObject; });
                        Frame(0f, -1f, true);
                        Check(calls == 1 && system.currentSelectedGameObject == coveredFocus.gameObject,
                            "a wrap callback opening a modal prevents both preferred selection and hierarchy fallback beneath it");
                        Check(overlayFooter.Submitted == 0 && notNow.Submitted == 0 && turnOn.Submitted == 0 && coveredFocus.Submitted == 0,
                            "the move's Submit reaches neither the covered surface nor the newly opened modal");
                        Check(coveredFocus.gameObject.TryGetComponent(out TopiaForgeMoveGuard guard),
                            "Tick attaches its guard to the current modal rather than the captured surface");
                    }
                }

                public sealed class LateCover : MonoBehaviour, IMoveHandler
                {
                    public void OnMove(AxisEventData data) => Cover();
                }

                public static void LateMoveCanCoverTheSurface()
                {
                    Start();
                    notNow.gameObject.AddComponent<LateCover>();
                    Frame(0f, -1f, true);
                    Check(system.currentSelectedGameObject == coveredFocus.gameObject && notNow.Submitted == 0 && coveredFocus.Submitted == 0,
                        "a later handler opening a modal prevents final restoration and Submit to the old surface");
                }

                public static void RestoringSelectionCanCoverBeforeSubmit()
                {
                    Start();
                    system.SetSelectedGameObject(turnOn.gameObject);
                    Frame(0f, 0f, false);
                    turnOn.gameObject.AddComponent<LateMove>();
                    system.SelectionChanged = selected =>
                    {
                        if (selected == turnOn.gameObject) Cover(select: false);
                    };
                    Frame(0f, -1f, true);
                    Check(TopiaForgeDismissStack.FocusRoot == coveredFocus.transform.parent!.gameObject,
                        "the restoration's selection handler opened the modal");
                    Check(turnOn.Submitted == 0 && notNow.Submitted == 0 && overlayFooter.Submitted == 0,
                        "ownership is checked again after restoration's selection handlers and before Submit");
                }

                public static void WrapCallbackCanReplaceTheEventSystem()
                {
                    Start();
                    var original = system;
                    EventSystem replacement = null!;
                    Wrap(() =>
                    {
                        replacement = new GameObject("Replacement EventSystem").AddComponent<EventSystem>();
                        replacement.currentInputModule = replacement.gameObject.AddComponent<InputSystemUIInputModule>();
                        replacement.SetSelectedGameObject(turnOn.gameObject);
                        EventSystem.current = replacement;
                        return notNow.gameObject;
                    });
                    Frame(0f, -1f, true);
                    Check(original.currentSelectedGameObject == overlayFooter.gameObject && notNow.Submitted == 0 && overlayFooter.Submitted == 0,
                        "a replaced EventSystem receives no stale fallback, restoration or Submit");
                    Check(replacement.currentSelectedGameObject == turnOn.gameObject && turnOn.Submitted == 0,
                        "the replacement keeps its own selection and receives no carried Submit");
                    Check(turnOn.gameObject.TryGetComponent(out TopiaForgeMoveGuard guard),
                        "Tick refreshes the guard using the replacement EventSystem");
                }

                public static void CoveredGuardLeavesSharedKeysAlone()
                {
                    Start();
                    TopiaForgeInputOwnership.SharedKeysReachTheGame = true;
                    Cover();
                    TopiaForgeNavigation.Contain(notNow.gameObject, new AxisEventData(system) { moveDir = MoveDirection.Down });
                    Check(system.currentSelectedGameObject == coveredFocus.gameObject,
                        "an old guard cannot restore beneath a cover even on a shared gameplay key");
                }

                public static void SelectedWindowSurvivesALateOutsideMove()
                {
                    Start();
                    TopiaForgeDismissStack.SelectionScoped = true;
                    system.SetSelectedGameObject(turnOn.gameObject);
                    Frame(0f, 0f, false);
                    turnOn.gameObject.AddComponent<LateMove>();
                    Frame(0f, -1f, true);
                    Check(system.currentSelectedGameObject == turnOn.gameObject && turnOn.Submitted == 1 && overlayFooter.Submitted == 0,
                        "a selected-window owner is resolved with its prior root while a later handler transiently selects outside it");
                }
            }
            """;
    }
}
