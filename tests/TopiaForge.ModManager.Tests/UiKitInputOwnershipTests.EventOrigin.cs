namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitInputOwnershipTests
    {
        private const string EventOriginNavigationScenarios = """
            using UnityEngine;
            using UnityEngine.EventSystems;
            using UnityEngine.InputSystem.UI;
            using UnityEngine.UI;
            using TopiaForge.Mods.UnityUi;

            public static partial class NavigationScenarios
            {
                public sealed class ReplacingMove : Button
                {
                    public GameObject? Preferred;

                    public override void OnMove(AxisEventData data)
                    {
                        var next = new GameObject("Replacement EventSystem").AddComponent<EventSystem>();
                        next.currentInputModule = next.gameObject.AddComponent<InputSystemUIInputModule>();
                        next.SetSelectedGameObject(Preferred ?? gameObject);
                        EventSystem.current = next;
                    }
                }

                private static ReplacingMove ReplacementRow()
                {
                    var active = new GameObject("Switching row", dialog).AddComponent<ReplacingMove>();
                    active.Y = -600f;
                    system.SetSelectedGameObject(active.gameObject);
                    Frame(0f, 0f, false);
                    return active;
                }

                public static void KitMoveKeepsReplacementFocus() => MoveKeepsReplacementFocus(moduleMove: false);

                public static void ModuleMoveKeepsReplacementFocus() => MoveKeepsReplacementFocus(moduleMove: true);

                private static void MoveKeepsReplacementFocus(bool moduleMove)
                {
                    Start();
                    var active = ReplacementRow();
                    var calls = 0;
                    Wrap(() => { calls++; return turnOn.gameObject; });
                    if (moduleMove) ModuleMove(active, MoveDirection.Down);
                    else Frame(0f, -1f, true);
                    Check(EventSystem.current != system && EventSystem.current!.currentSelectedGameObject == active.gameObject && calls == 0,
                        "a move from the previous EventSystem cannot wrap the replacement's valid selection or invoke its stale callback");
                    Check(active.Submitted == 0 && turnOn.Submitted == 0 && notNow.Submitted == 0 && overlayFooter.Submitted == 0,
                        "the EventSystem handover carries no Submit into the replacement or the previous selection");
                }

                public static void SharedKeyMoveKeepsReplacementFocus()
                {
                    Start();
                    TopiaForgeDismissStack.SelectionScoped = true;
                    var active = ReplacementRow();
                    active.Preferred = turnOn.gameObject;
                    TopiaForgeInputOwnership.SharedKeysReachTheGame = true;
                    Check(TopiaForgeDismissStack.FocusWrapDown == null, "the ordinary window has no wrapping opt-in");
                    ModuleMove(active, MoveDirection.Down);
                    Check(EventSystem.current != system && EventSystem.current!.currentSelectedGameObject == turnOn.gameObject,
                        "a stale shared-key event cannot restore the old row over the replacement's chosen control");
                }
            }
            """;
    }
}
