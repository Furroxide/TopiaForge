using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>
    /// The dismiss stack's order and what its surfaces take from the game, Unity-free. One Back press dismisses the topmost
    /// live surface. Loader trust prompts take priority. Within each priority, the highest band wins, then the latest pushed.
    /// Every live surface claims Back plus what it was pushed with.
    /// A surface's root is what it shows in: a surface whose root is gone (destroyed with a scene, or by the game or another
    /// mod) or hidden claims nothing and is never dismissed, so no way out of a surface leaves the game's input taken. A
    /// surface pushed without a root is always live.
    /// </summary>
    internal sealed class TopiaForgeDismissOrder
    {
        private readonly List<ITopiaForgeDismissable> surfaces = new List<ITopiaForgeDismissable>();
        private readonly List<TopiaForgeInputClaim> claims = new List<TopiaForgeInputClaim>();
        private readonly List<object?> roots = new List<object?>();
        private readonly List<Func<object?>?> wrapDown = new List<Func<object?>?>();
        private readonly List<bool> removeOnBack = new List<bool>();
        private readonly TopiaForgeBackPress back = new TopiaForgeBackPress();
        private readonly Func<object, bool> isLive;
        private readonly Func<object, bool> holdsSelection;
        private readonly Func<ITopiaForgeDismissable, bool> isTrust;

        /// <summary>
        /// Creates an empty order. <paramref name="isLive"/> says whether a root still exists and shows;
        /// <paramref name="holdsSelection"/> whether the EventSystem selection is one of a root's controls.
        /// The optional <paramref name="isTrust"/> identifies loader-owned trust prompts.
        /// </summary>
        public TopiaForgeDismissOrder(Func<object, bool> isLive, Func<object, bool> holdsSelection,
            Func<ITopiaForgeDismissable, bool>? isTrust = null)
        {
            this.isLive = isLive ?? throw new ArgumentNullException(nameof(isLive));
            this.holdsSelection = holdsSelection ?? throw new ArgumentNullException(nameof(holdsSelection));
            this.isTrust = isTrust ?? (_ => false);
        }

        /// <summary>Gets how many surfaces are on the stack, live or not.</summary>
        public int Count => surfaces.Count;

        /// <summary>
        /// Puts a surface on top of the stack, or gives one already on it, in its place, the claim and root it is pushed with
        /// now. Returns whether the surface was new.
        /// </summary>
        public bool Push(ITopiaForgeDismissable surface, TopiaForgeInputClaim claim, object? root)
            => Push(surface, claim, root, removesOnBack: true);

        internal bool Push(ITopiaForgeDismissable surface, TopiaForgeInputClaim claim, object? root, bool removesOnBack)
            => Push(surface, claim, root, removesOnBack, null);

        internal bool Push(ITopiaForgeDismissable surface, TopiaForgeInputClaim claim, object? root, bool removesOnBack,
            Func<object?>? wrapDown)
        {
            if (surface == null)
            {
                throw new ArgumentNullException(nameof(surface));
            }

            var index = surfaces.IndexOf(surface);
            if (index >= 0)
            {
                claims[index] = claim;
                roots[index] = root;
                removeOnBack[index] = removesOnBack;
                this.wrapDown[index] = wrapDown;
                return false;
            }

            surfaces.Add(surface);
            claims.Add(claim);
            roots.Add(root);
            removeOnBack.Add(removesOnBack);
            this.wrapDown.Add(wrapDown);
            return true;
        }

        /// <summary>Takes a surface off the stack. Returns whether it was on it.</summary>
        public bool Remove(ITopiaForgeDismissable surface)
        {
            var index = surfaces.IndexOf(surface);
            if (index < 0)
            {
                return false;
            }

            RemoveAt(index);
            return true;
        }

        /// <summary>Gets whether a surface is on the stack.</summary>
        public bool Contains(ITopiaForgeDismissable surface) => surfaces.IndexOf(surface) >= 0;

        /// <summary>Gets the surface one Back press dismisses: the topmost live one, or null.</summary>
        public ITopiaForgeDismissable? Top()
        {
            var index = TopIndex();
            return index < 0 ? null : surfaces[index];
        }

        /// <summary>
        /// One frame of Back. <paramref name="held"/> is whether any way of reading Back holds it now, and
        /// <paramref name="pressedThisFrame"/> whether any reported a press this frame. A press that starts while nothing held
        /// Back takes the topmost live surface off the stack and returns it to be dismissed, so one that throws as it closes
        /// has still given Back up; otherwise this returns null. Call it every frame, the stack empty or not, so a key still
        /// held when a surface opens never counts as a press.
        /// </summary>
        public ITopiaForgeDismissable? TakeOnBack(bool held, bool pressedThisFrame)
        {
            if (!back.Tick(held, pressedThisFrame))
            {
                return null;
            }

            var index = TopIndex();
            if (index < 0)
            {
                return null;
            }

            var surface = surfaces[index];
            if (removeOnBack[index]) RemoveAt(index);
            return surface;
        }

        /// <summary>
        /// Gets what the live surfaces take from the game now, resolved: Back, Navigation, SharedNavigation and Keyboard only.
        /// A surface that takes navigation whatever is selected also takes the keys the game's menus share with its gameplay;
        /// a window takes navigation only while one of its controls is selected, and never those keys.
        /// </summary>
        public TopiaForgeInputClaim Claims()
        {
            var result = TopiaForgeInputClaim.None;
            for (var index = 0; index < surfaces.Count; index++)
            {
                if (IsLive(index))
                {
                    result |= Resolve(index);
                }
            }

            return result;
        }

        /// <summary>
        /// Gets whether a live surface holds the player's focus outright: one that takes navigation whatever is selected (the
        /// manager overlay, a modal, a fullscreen tool) or the keyboard (a key capture). A window holds it only in part.
        /// </summary>
        public bool HoldsFocus()
        {
            for (var index = 0; index < surfaces.Count; index++)
            {
                if (IsLive(index) && (claims[index] & (TopiaForgeInputClaim.Navigation | TopiaForgeInputClaim.Keyboard)) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gets the root of the topmost live navigation owner. A Back-only window does not block it, but a keyboard capture
        /// above it leaves the keys to itself, and so does any surface in the modal band or above, whatever it claims: nothing
        /// beneath a modal moves or submits. The kit moves and submits only inside the returned root.
        /// </summary>
        public object? FocusRoot()
        {
            var top = FocusIndex();
            return top >= 0 ? roots[top] : null;
        }

        internal Func<object?>? FocusWrapDown(object? selectionRoot = null)
        {
            var top = FocusIndex(selectionRoot);
            return top >= 0 && (selectionRoot == null || ReferenceEquals(roots[top], selectionRoot)) ? wrapDown[top] : null;
        }

        internal bool OwnsNavigation(object selectionRoot)
        {
            var top = FocusIndex(selectionRoot);
            return top >= 0 && ReferenceEquals(roots[top], selectionRoot);
        }

        private int FocusIndex(object? selectionRoot = null)
        {
            var top = -1;
            for (var index = 0; index < surfaces.Count; index++)
            {
                if (IsLive(index)
                    && (TopiaForgeLayerPriority.Rank(surfaces[index].Band) >= TopiaForgeLayerPriority.Rank(TopiaForgeLayerBand.Modal)
                        || (Resolve(index, selectionRoot) & (TopiaForgeInputClaim.Navigation | TopiaForgeInputClaim.Keyboard)) != 0)
                    && IsAbove(index, top))
                {
                    top = index;
                }
            }

            return top >= 0 && (Resolve(top, selectionRoot) & TopiaForgeInputClaim.Navigation) != 0 ? top : -1;
        }

        /// <summary>Empties the stack and forgets a held Back, as the kit's teardown does.</summary>
        public void Clear()
        {
            surfaces.Clear();
            claims.Clear();
            roots.Clear();
            removeOnBack.Clear();
            wrapDown.Clear();
            back.Reset();
        }

        private TopiaForgeInputClaim Resolve(int index, object? selectionRoot = null)
        {
            var claim = claims[index];
            var resolved = TopiaForgeInputClaim.Back | (claim & (TopiaForgeInputClaim.Navigation | TopiaForgeInputClaim.Keyboard));
            if ((claim & TopiaForgeInputClaim.Navigation) != 0)
            {
                resolved |= TopiaForgeInputClaim.SharedNavigation;
            }

            var root = roots[index];
            if ((claim & TopiaForgeInputClaim.NavigationWhileSelected) != 0 && root != null
                && (holdsSelection(root) || ReferenceEquals(root, selectionRoot)))
            {
                resolved |= TopiaForgeInputClaim.Navigation;
            }

            return resolved;
        }

        private bool IsLive(int index)
        {
            var root = roots[index];
            return root == null || isLive(root);
        }

        private int TopIndex()
        {
            var top = -1;
            for (var index = 0; index < surfaces.Count; index++)
            {
                if (IsLive(index) && IsAbove(index, top))
                {
                    top = index;
                }
            }

            return top;
        }

        private bool IsAbove(int index, int top)
        {
            if (top < 0) return true;
            var candidate = surfaces[index];
            var current = surfaces[top];
            var trust = isTrust(candidate);
            return trust != isTrust(current)
                ? trust
                : TopiaForgeLayerPriority.Rank(candidate.Band) >= TopiaForgeLayerPriority.Rank(current.Band);
        }

        private void RemoveAt(int index)
        {
            surfaces.RemoveAt(index);
            claims.RemoveAt(index);
            roots.RemoveAt(index);
            removeOnBack.RemoveAt(index);
            wrapDown.RemoveAt(index);
        }
    }
}
