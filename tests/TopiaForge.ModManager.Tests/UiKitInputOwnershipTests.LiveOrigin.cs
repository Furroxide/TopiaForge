namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitInputOwnershipTests
    {
        private const string LiveOriginNavigationScenarios = """
            using UnityEngine;
            using UnityEngine.EventSystems;
            using UnityEngine.InputSystem.UI;
            using UnityEngine.UI;
            using TopiaForge.Mods.UnityUi;

            public static partial class NavigationScenarios
            {
                public sealed class StoppingSystemRow : Button
                {
                    public GameObject? Preferred;

                    public override void OnMove(AxisEventData data)
                    {
                        system.currentInputModule = null;
                        var next = new GameObject("EventSystem awaiting initialization").AddComponent<EventSystem>();
                        next.SetSelectedGameObject(Preferred ?? gameObject);
                        EventSystem.current = next;
                    }
                }

                public static void OldKitMoveCannotWrapWithoutModules() => HandoverWithoutModules(moduleMove: false, sharedKey: false);

                public static void OldModuleMoveCannotWrapWithoutModules() => HandoverWithoutModules(moduleMove: true, sharedKey: false);

                public static void OldSharedMoveCannotRestoreWithoutModules() => HandoverWithoutModules(moduleMove: true, sharedKey: true);

                public static void InitializedReplacementAcceptsFreshMoves() => HandoverWithoutModules(moduleMove: false, sharedKey: false, initialize: true);

                private static void HandoverWithoutModules(bool moduleMove, bool sharedKey, bool initialize = false)
                {
                    Start();
                    TopiaForgeDismissStack.SelectionScoped = sharedKey;
                    var row = new GameObject("Handover row", dialog).AddComponent<StoppingSystemRow>();
                    row.Y = -600f;
                    system.SetSelectedGameObject(row.gameObject);
                    Frame(0f, 0f, false);
                    var calls = 0;
                    if (sharedKey)
                    {
                        row.Preferred = turnOn.gameObject;
                        TopiaForgeInputOwnership.SharedKeysReachTheGame = true;
                        Check(TopiaForgeDismissStack.FocusWrapDown == null, "the shared-key window has no wrapping opt-in");
                    }
                    else Wrap(() => { calls++; return turnOn.gameObject; });
                    if (moduleMove) ModuleMove(row, MoveDirection.Down);
                    else Frame(0f, -1f, true);
                    var next = EventSystem.current!;
                    Check(next != system && next.currentInputModule == null && system.currentInputModule == null,
                        "the move began with a module, then the old system stopped before the replacement initialized");
                    if (!initialize)
                    {
                        Check(calls == 0 && next.currentSelectedGameObject == (row.Preferred ?? row.gameObject)
                            && row.Submitted == 0 && turnOn.Submitted == 0 && overlayFooter.Submitted == 0,
                            "a stale event with no live origin module must not wrap, restore or submit on the replacement");
                        return;
                    }

                    row.gameObject.SetActive(false);
                    next.currentInputModule = next.gameObject.AddComponent<InputSystemUIInputModule>();
                    system = next;
                    var priorCalls = calls;
                    system.SetSelectedGameObject(notNow.gameObject);
                    Frame(0f, 0f, false);
                    Frame(0f, -1f, true);
                    Check(calls == priorCalls + 1 && turnOn.Submitted == 1 && system.currentSelectedGameObject == turnOn.gameObject,
                        "a fresh kit move after initialization wraps and submits exactly once");
                    system.SetSelectedGameObject(notNow.gameObject);
                    Frame(0f, 0f, false);
                    ModuleMove(notNow, MoveDirection.Down);
                    Check(calls == priorCalls + 2 && turnOn.Submitted == 1 && system.currentSelectedGameObject == turnOn.gameObject,
                        "a fresh module move after initialization wraps once without another Submit");
                }

                public static void NoModuleTickStaysInert()
                {
                    Start();
                    system.currentInputModule = null;
                    var calls = 0;
                    Wrap(() => { calls++; return turnOn.gameObject; });
                    Frame(0f, -1f, true);
                    Check(calls == 0 && system.currentSelectedGameObject == notNow.gameObject && notNow.Submitted == 0 && turnOn.Submitted == 0,
                        "an ordinary Tick without a module performs no move, wrap or Submit");
                }
            }
            """;
    }
}
