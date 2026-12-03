using System;

namespace TopiaForge.Mods
{
    /// <summary>Identifies a bounded, theme-timed presentation transition.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public enum UiTransition
    {
        /// <summary>Switches directly to the end state.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        None = 0,

        /// <summary>Fades the entering or exiting content.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Fade = 1,

        /// <summary>Fades and scales the entrance and fades the exit.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        FadeScale = 2,

        /// <summary>Moves upward while fading.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        SlideUp = 3,

        /// <summary>Moves downward while fading.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        SlideDown = 4,

        /// <summary>Moves left while fading.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        SlideLeft = 5,

        /// <summary>Moves right while fading.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        SlideRight = 6,

        /// <summary>Fades and scales the entrance with a bounded settle, and fades the exit.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Pop = 7,

        /// <summary>Reveals an entering text node and fades its exit.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        Typewriter = 8,
    }

    /// <summary>Switches the current child on a committed key or presence change.</summary>
    /// <remarks>
    /// The first committed child appears immediately. Equal keys update a present child in place.
    /// Only the current child contributes layout and accessibility. An outgoing copy is inert
    /// and clipped to the new arrangement. An exit settles immediately when that area is zero.
    /// </remarks>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class UiAnimatedSwitcher : UiNode
    {
        /// <summary>Creates a keyed switcher whose positions and sizes snap to the current layout.</summary>
        /// <param name="id">The stable required id shared by revisions of this switcher.</param>
        /// <param name="child">The current child, or null when empty.</param>
        /// <param name="key">An ordinal key of up to 64 plain-text units.</param>
        /// <param name="enter">The entrance preset.</param>
        /// <param name="exit">The exit preset, or null to use the entrance preset's exit form.</param>
        /// <param name="cue">An optional package-local sound reference for a committed switch.</param>
        /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="key"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The id or key is invalid, or a typewriter entrance has a present child other than <see cref="UiText"/>.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">A transition is outside the declared presets.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiAnimatedSwitcher(string id, UiNode? child, string key = "",
            UiTransition enter = UiTransition.Fade, UiTransition? exit = null, UiSoundRef? cue = null)
            : base(id ?? throw new ArgumentNullException(nameof(id)))
        {
            UiMotionInput.CheckKey(key);
            UiMotionInput.CheckPreset(enter, nameof(enter));
            UiMotionInput.CheckPreset(exit ?? enter, nameof(exit));
            if (enter == UiTransition.Typewriter && child is not (null or UiText))
                throw new ArgumentException("A typewriter entrance requires a text child.", nameof(child));

            Child = child;
            Key = key;
            Enter = enter;
            Exit = exit ?? enter;
            Cue = cue;
        }

        /// <summary>Gets the child participating in layout and accessibility, or null when empty.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiNode? Child { get; }

        /// <summary>Gets the key compared ordinally to the previous committed key.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string Key { get; }

        /// <summary>Gets the preset to apply in its enter form.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiTransition Enter { get; }

        /// <summary>Gets the preset to apply in its exit form.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiTransition Exit { get; }

        /// <summary>Gets the optional package-local sound reference for a committed switch.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiSoundRef? Cue { get; }
    }

    /// <summary>Plays a staggered entrance for the direct children of a layout.</summary>
    /// <remarks>
    /// The first 24 children animate in source order. Later children appear with the 24th start,
    /// at most 2,760 milliseconds after the first, or 920 milliseconds at the default interval.
    /// Each entrance can take up to another 500 milliseconds to settle.
    /// Reduced motion and zero motion intensity show all children immediately.
    /// </remarks>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public sealed class UiStaggered : UiNode
    {
        /// <summary>Creates a stagger that begins on first visibility and again on a committed key change.</summary>
        /// <param name="id">The stable required id shared by revisions of this stagger.</param>
        /// <param name="child">A row, column, wrap, or grid whose direct children enter in source order.</param>
        /// <param name="key">An ordinal key of up to 64 plain-text units.</param>
        /// <param name="transition">The preset for each animated entrance.</param>
        /// <param name="intervalMs">The interval between entrances, from 20 to 120 milliseconds.</param>
        /// <exception cref="ArgumentNullException">The id, child, or key is null.</exception>
        /// <exception cref="ArgumentException">The id, child layout type, or key is invalid.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The interval or transition is invalid for a stagger.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiStaggered(string id, UiLayoutNode child, string key = "",
            UiTransition transition = UiTransition.FadeScale, int intervalMs = 40)
            : base(id ?? throw new ArgumentNullException(nameof(id)))
        {
            if (child == null) throw new ArgumentNullException(nameof(child));
            if (child is not (UiRow or UiColumn or UiWrap or UiGrid))
                throw new ArgumentException("A stagger requires a row, column, wrap or grid.", nameof(child));

            UiMotionInput.CheckKey(key);
            UiMotionInput.CheckPreset(transition, nameof(transition), UiTransition.Pop);
            if (intervalMs < 20 || intervalMs > 120) throw new ArgumentOutOfRangeException(nameof(intervalMs));
            Child = child;
            Key = key;
            Transition = transition;
            IntervalMs = intervalMs;
        }

        /// <summary>Gets the layout whose direct children enter in source order.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiLayoutNode Child { get; }

        /// <summary>Gets the key compared ordinally to the last visible key.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public string Key { get; }

        /// <summary>Gets the entrance preset applied to the animated children.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public UiTransition Transition { get; }

        /// <summary>Gets the interval in milliseconds between adjacent animated entrances.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public int IntervalMs { get; }
    }

    internal static class UiMotionInput
    {
        internal const int MaximumKeyLength = 64;

        internal static void CheckKey(string key)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (key.Length > MaximumKeyLength || !UiPlainText.IsSingleLine(key, allowBlank: true))
                throw new ArgumentException("A motion key must contain at most 64 units of plain text.", nameof(key));
        }

        internal static void CheckPreset(UiTransition value, string parameter, UiTransition maximum = UiTransition.Typewriter)
        {
            if ((uint)value > (uint)maximum) throw new ArgumentOutOfRangeException(parameter);
        }
    }
}
