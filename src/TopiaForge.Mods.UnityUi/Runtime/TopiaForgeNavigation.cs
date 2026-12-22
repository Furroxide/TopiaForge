using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>
    /// The kit's own keyboard and controller navigation while the topmost surface takes it from the game. Unity's UI module
    /// reads the Input System actions the game's menus read, so it sees none of the presses TopiaForge takes: this sends the
    /// kit's selection what the module would have, a move and a submit (TopiaForgeNavigationDriver, with the module's own
    /// repeat delay and rate). Back stays the dismiss stack's. A legacy UI module reads its own keys, so it is left alone,
    /// but no move leaves the surface, whoever sends it: the control selected inside it carries a guard that undoes a move
    /// out of it, such as one Unity's module makes on a key the game still holds from before the surface opened.
    /// Nothing here allocates per frame. Main thread only.
    /// </summary>
    internal static class TopiaForgeNavigation
    {
        private static readonly TopiaForgeNavigationDriver Driver = new TopiaForgeNavigationDriver();
        private static readonly List<Selectable> Controls = new List<Selectable>();
        private static EventSystem? events;
        private static AxisEventData? move;
        private static BaseEventData? submit;
        private static GameObject? guarded;
        private static GameObject? guardedRoot;

        internal static void Tick(float deltaSeconds)
        {
            var root = TopiaForgeDismissStack.FocusRoot;
            var system = EventSystem.current;
            Navigate(root, system, deltaSeconds);
            system = EventSystem.current;
            Guard(system != null ? system.currentSelectedGameObject : null, TopiaForgeDismissStack.FocusRoot);
        }

        /// <summary>
        /// Undoes a move that took the selection out of the surface taking navigation, whoever sent it: the guard on the
        /// control that had the selection calls it after that control's own move handler picked the next one. The surface is
        /// the one that control was selected in at the last frame: a window takes navigation only while one of its controls
        /// is selected, so once the move has taken the selection out, it claims nothing any more. While the keys the game's
        /// menus share with its gameplay reach the game, as W, A, S and D do under a window in a level, Unity's UI module
        /// moves on them too: then a move the kit did not send is undone inside the surface as well, so walking never moves a
        /// window's selection, nor carries it onto a text field.
        /// </summary>
        internal static void Contain(GameObject moved, AxisEventData? eventData)
        {
            var root = ReferenceEquals(moved, guarded) && guardedRoot != null ? guardedRoot : TopiaForgeDismissStack.FocusRoot;
            var system = EventSystem.current;
            if (root == null || system == null || !IsInside(moved, root) || !OwnsNavigation(root, system))
            {
                return;
            }

            // An earlier move handler can replace the active EventSystem before this guard runs.
            var originModule = eventData?.currentInputModule;
            if (eventData != null && (originModule == null || !ReferenceEquals(originModule, system.currentInputModule))) return;

            var now = system.currentSelectedGameObject;
            if (!ReferenceEquals(eventData, move) && TopiaForgeInputOwnership.SharedKeysReachTheGame)
            {
                system.SetSelectedGameObject(moved);
                return;
            }

            var wrapDown = TopiaForgeDismissStack.WrapDownFor(root);
            if (wrapDown != null && eventData != null && !eventData.used
                && (eventData.moveDir == MoveDirection.Down || eventData.moveDir == MoveDirection.Up)
                && (ReferenceEquals(now, moved) || !IsSelectableInside(now, root)))
            {
                // Unity searches every canvas. An outside control can be closer even while this surface
                // still has a control in the requested direction; reach that control before wrapping.
                var next = DirectionalControl(root, moved, eventData.moveDir == MoveDirection.Up);
                if (next != null)
                {
                    system.SetSelectedGameObject(next);
                    return;
                }
                var target = eventData.moveDir == MoveDirection.Down ? wrapDown() as GameObject : null;
                // The callback can synchronously open another surface or replace the EventSystem.
                if (!OwnsNavigation(root, system)) return;
                if (!IsSelectableInside(target, root)) target = EdgeControl(root, eventData.moveDir == MoveDirection.Up);
                if (target != null)
                {
                    system.SetSelectedGameObject(target);
                    return;
                }
            }

            if (!IsInside(now, root))
            {
                system.SetSelectedGameObject(moved);
            }
        }

        private static void Navigate(GameObject? root, EventSystem? system, float deltaSeconds)
        {
            var module = system != null ? system.currentInputModule as InputSystemUIInputModule : null;
            TopiaForgeInputOwnership.Direction(out var x, out var y);
            if (root == null || system == null || module == null)
            {
                Driver.Tick(false, false, false, x, y, false, deltaSeconds, 0f, 0f);
                return;
            }

            var selected = system.currentSelectedGameObject;
            var inSurface = IsInside(selected, root);
            var step = Driver.Tick(
                true,
                inSurface,
                inSurface && IsTyping(selected!),
                x,
                y,
                TopiaForgeInputOwnership.SubmitPressedThisFrame,
                deltaSeconds,
                module.moveRepeatDelay,
                module.moveRepeatRate,
                root);
            if (step.IsEmpty)
            {
                return;
            }

            if (step.SelectFirst)
            {
                SelectFirst(system, root);
                return;
            }

            Prepare(system);
            if (step.Move != TopiaForgeMoveDirection.None && selected != null)
            {
                move!.Reset();
                move.moveDir = ToUnity(step.Move);
                move.moveVector = new Vector2(x, y);
                // A click can select a control in this frame, before the usual end-of-frame guard.
                Guard(selected, root);
                ExecuteEvents.Execute(selected, move, ExecuteEvents.moveHandler);
                if (!OwnsNavigation(root, system)) return;
                // A later move handler can run after the guard. Contain its final selection before
                // Submit without repeating navigation or invoking the wrap callback a second time.
                if (!IsInside(system.currentSelectedGameObject, root))
                {
                    system.SetSelectedGameObject(selected);
                }
            }

            var target = system.currentSelectedGameObject;
            if (step.Submit && target != null && OwnsNavigation(root, system))
            {
                submit!.Reset();
                ExecuteEvents.Execute(target, submit, ExecuteEvents.submitHandler);
            }
        }

        private static bool OwnsNavigation(GameObject root, EventSystem system)
        {
            // Resolve with the prior root: a selected window still owns a move while Unity's
            // automatic navigation transiently selects outside it. A covering surface takes over.
            return ReferenceEquals(EventSystem.current, system) && TopiaForgeDismissStack.OwnsNavigation(root);
        }

        internal static void Reset()
        {
            events = null;
            move = null;
            submit = null;
            guarded = null;
            guardedRoot = null;
            Controls.Clear();
            Driver.Tick(false, false, false, 0f, 0f, false, 0f, 0f, 0f);
        }

        private static void Guard(GameObject? selected, GameObject? root)
        {
            // Remembers the control selected inside the surface taking navigation, and that surface; the control carries the
            // guard, added once, so a move any sender makes from it stays inside.
            if (root == null || selected == null || !IsInside(selected, root))
            {
                guarded = null;
                guardedRoot = null;
                return;
            }

            guardedRoot = root;
            if (ReferenceEquals(selected, guarded))
            {
                return;
            }

            guarded = selected;
            if (!selected.TryGetComponent(out TopiaForgeMoveGuard _))
            {
                selected.AddComponent<TopiaForgeMoveGuard>();
            }
        }

        private static void Prepare(EventSystem system)
        {
            if (!ReferenceEquals(events, system) || move == null || submit == null)
            {
                events = system;
                move = new AxisEventData(system);
                submit = new BaseEventData(system);
            }
        }

        private static void SelectFirst(EventSystem system, GameObject root)
        {
            root.GetComponentsInChildren(false, Controls);
            for (var index = 0; index < Controls.Count; index++)
            {
                var control = Controls[index];
                if (control != null && control.IsInteractable() && control.navigation.mode != Navigation.Mode.None)
                {
                    system.SetSelectedGameObject(control.gameObject);
                    break;
                }
            }

            Controls.Clear();
        }

        private static bool IsSelectableInside(GameObject? target, GameObject root)
        {
            return IsInside(target, root) && target!.TryGetComponent(out Selectable control)
                && control.IsActive() && control.IsInteractable() && control.navigation.mode != Navigation.Mode.None;
        }

        private static GameObject? EdgeControl(GameObject root, bool last)
        {
            root.GetComponentsInChildren(false, Controls);
            GameObject? target = null;
            for (var index = last ? Controls.Count - 1 : 0; index >= 0 && index < Controls.Count; index += last ? -1 : 1)
            {
                var control = Controls[index];
                if (control != null && IsSelectableInside(control.gameObject, root))
                {
                    target = control.gameObject;
                    break;
                }
            }
            Controls.Clear();
            return target;
        }

        private static GameObject? DirectionalControl(GameObject root, GameObject from, bool up)
        {
            var origin = ControlCenter(from);
            var direction = from.transform.TransformDirection(up ? Vector3.up : Vector3.down);
            root.GetComponentsInChildren(false, Controls);
            GameObject? target = null;
            var best = 0f;
            for (var index = 0; index < Controls.Count; index++)
            {
                var control = Controls[index];
                if (control == null || control.gameObject == from || !IsSelectableInside(control.gameObject, root)) continue;
                var offset = ControlCenter(control.gameObject) - origin;
                var forward = Vector3.Dot(direction, offset);
                if (forward <= 0f) continue;
                var score = forward / offset.sqrMagnitude;
                if (score <= best) continue;
                best = score;
                target = control.gameObject;
            }
            Controls.Clear();
            return target;
        }

        private static Vector3 ControlCenter(GameObject target)
        {
            var rect = target.transform as RectTransform;
            return rect != null ? rect.TransformPoint(rect.rect.center) : target.transform.position;
        }

        private static bool IsInside(GameObject? target, GameObject root)
        {
            return target != null && target.activeInHierarchy && target.transform.IsChildOf(root.transform);
        }

        private static bool IsTyping(GameObject selected)
        {
            return (selected.TryGetComponent(out TMP_InputField text) && text.isFocused)
                || (selected.TryGetComponent(out InputField legacy) && legacy.isFocused);
        }

        private static MoveDirection ToUnity(TopiaForgeMoveDirection direction)
        {
            switch (direction)
            {
                case TopiaForgeMoveDirection.Left:
                    return MoveDirection.Left;
                case TopiaForgeMoveDirection.Up:
                    return MoveDirection.Up;
                case TopiaForgeMoveDirection.Right:
                    return MoveDirection.Right;
                case TopiaForgeMoveDirection.Down:
                    return MoveDirection.Down;
                default:
                    return MoveDirection.None;
            }
        }
    }

    /// <summary>
    /// Keeps a move from a control inside the surface taking navigation inside it, whoever sends it: Unity's UI module on a
    /// key the game still holds, the kit's legacy module, or the kit's own navigation. Unity sends a move to each handler on
    /// the selected control in turn, and this one is added after the control's own, so it sees where that move went.
    /// </summary>
    internal sealed class TopiaForgeMoveGuard : MonoBehaviour, IMoveHandler
    {
        /// <summary>Undoes the move if it left the surface, or if it came from a key the window leaves to gameplay.</summary>
        public void OnMove(AxisEventData eventData)
        {
            TopiaForgeNavigation.Contain(gameObject, eventData);
        }
    }
}
