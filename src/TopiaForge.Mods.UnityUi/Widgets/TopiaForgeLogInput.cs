using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>The window log has one focus target. Its rows carry no actions or input handlers.</summary>
    internal sealed class TopiaForgeLogInput : Selectable
    {
        private TopiaForgeLogView? log;

        internal void Initialize(TopiaForgeLogView owner, Graphic viewport)
        {
            log = owner;
            targetGraphic = viewport;
            transition = Transition.None;
        }

        public override void OnMove(AxisEventData eventData)
        {
            var movement = eventData.moveDir;
            var horizontal = movement is MoveDirection.Left or MoveDirection.Right;
            var direction = movement switch
            {
                MoveDirection.Up or MoveDirection.Left => -1,
                MoveDirection.Down or MoveDirection.Right => 1,
                _ => 0,
            };
            if (direction != 0 && IsInteractable() && AllowsScroll(direction, horizontal) && log != null &&
                (horizontal ? log.MoveColumns(direction) : log.MoveRows(direction)))
            {
                eventData.Use();
                return;
            }
            base.OnMove(eventData);
        }

        private void LateUpdate() => log?.UpdateViewport();

        private static bool AllowsScroll(int direction, bool horizontal)
        {
            if (!TopiaForgeInputOwnership.SharedKeysReachTheGame) return true;
            // When gameplay still owns navigation keys, only the kit's taken presses can scroll this log.
            TopiaForgeInputOwnership.Direction(out var x, out var y);
            return direction * (horizontal ? x : -y) > 0f;
        }
    }
}
