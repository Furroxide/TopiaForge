using System;
using System.Globalization;

namespace TopiaForge.Mods
{
    /// <summary>Classifies a switch from the last committed tree, independent of tree position.</summary>
    internal readonly struct UiSwitcherChange
    {
        private UiSwitcherChange(bool enters, bool exits)
        {
            Enters = enters;
            Exits = exits;
        }

        internal bool Enters { get; }
        internal bool Exits { get; }
        internal bool HasVisibleChange => Enters || Exits;

        internal static UiSwitcherChange Between(UiNode? previousRoot, UiAnimatedSwitcher current)
        {
            if (!UiLayoutTree.TryFind(previousRoot, current.Id!, out var found, out _) ||
                found is not UiAnimatedSwitcher previous) return default;

            var enters = current.Child != null;
            var exits = previous.Child != null;
            if (enters == exits && string.Equals(previous.Key, current.Key, StringComparison.Ordinal))
                return default;
            return new UiSwitcherChange(enters, exits);
        }
    }

    /// <summary>Tracks the last visible key of one retained stagger id.</summary>
    internal struct UiStaggerState
    {
        private string? lastVisibleKey;

        internal bool TryStart(string key, bool visible)
        {
            if (!visible || string.Equals(lastVisibleKey, key, StringComparison.Ordinal)) return false;
            lastVisibleKey = key;
            return true;
        }
    }

    internal static class UiStaggerTiming
    {
        internal const int MaximumAnimatedChildren = 24;

        /// <summary>One position per direct child. Positions after the cap share the last start time.</summary>
        internal static int DelayMs(int sourceIndex, int intervalMs) =>
            Math.Min(sourceIndex, MaximumAnimatedChildren - 1) * intervalMs;

        internal static UiTransitionSample Sample(in UiTransitionPlan entrance, int sourceIndex, int intervalMs,
            float elapsedMs, bool reducedMotion, float intensity)
        {
            if (reducedMotion || !(intensity > 0f)) return UiTransitionSample.Visible;
            var itemTime = elapsedMs - DelayMs(sourceIndex, intervalMs);
            if (itemTime < 0f) return UiTransitionSample.PendingEntrance;
            return sourceIndex < MaximumAnimatedChildren
                ? entrance.Sample(itemTime, reducedMotion: false, intensity) : UiTransitionSample.Visible;
        }
    }

    /// <summary>Text-element boundaries prepared once for a literal typewriter child.</summary>
    internal sealed class UiTypewriterText
    {
        private readonly int[] boundaries;
        private readonly int utf16Length;

        internal UiTypewriterText(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            utf16Length = text.Length;
            boundaries = StringInfo.ParseCombiningCharacters(text);
        }

        internal int CharacterCount => boundaries.Length;

        /// <summary>Returns the exclusive UTF-16 end of the requested prefix without copying its text.</summary>
        internal int VisibleEnd(int characters)
        {
            if ((uint)characters > (uint)boundaries.Length) throw new ArgumentOutOfRangeException(nameof(characters));
            return characters == boundaries.Length ? utf16Length : boundaries[characters];
        }
    }
}
