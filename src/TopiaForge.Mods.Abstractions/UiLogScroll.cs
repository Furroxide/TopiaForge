using System;

namespace TopiaForge.Mods
{
    /// <summary>Shared log viewport and replacement geometry. An offset is the number of visual rows above the viewport.</summary>
    internal static class UiLogScroll
    {
        // Allow a subpixel rounding difference at the newest edge when the native scroll position is a float.
        private const double NewestTolerance = .0001d;

        internal static string ViewportKey(UiLog log, string path) => log.Id is { } id ? "id:" + id : path;

        internal static double NewestOffset(UiLog log) => log.NewestFirst ? 0d : MaximumOffset(log);

        internal static double Clamp(UiLog log, double rowOffset) => double.IsNaN(rowOffset)
            ? NewestOffset(log)
            : Math.Max(0d, Math.Min(rowOffset, MaximumOffset(log)));

        /// <summary>Gets the visual range, including partial boundary rows. A HUD always reveals the newest entries.</summary>
        internal static (int First, int Count) Visible(UiLog log, double rowOffset, bool hud = false)
        {
            var offset = hud ? NewestOffset(log) : Clamp(log, rowOffset);
            var first = (int)Math.Floor(offset);
            var end = Math.Min(log.Entries.Count, (int)Math.Ceiling(offset + log.VisibleRows));
            return (first, end - first);
        }

        /// <summary>Maps a visual row to its author-order entry index.</summary>
        internal static int EntryIndex(UiLog log, int visualIndex) =>
            log.NewestFirst ? log.Entries.Count - 1 - visualIndex : visualIndex;

        /// <summary>Follows newly appended entries at the newest edge or retains the first surviving visible anchor.</summary>
        internal static double Replace(UiLog? previous, UiLog next, double rowOffset, bool hud = false)
        {
            if (hud || previous == null || previous.Entries.Count == 0) return NewestOffset(next);

            var oldOffset = Clamp(previous, rowOffset);
            if (ReferenceEquals(previous, next)) return oldOffset;
            if (Math.Abs(oldOffset - NewestOffset(previous)) <= NewestTolerance && HasNewerEntries(previous, next))
                return NewestOffset(next);

            var reversed = previous.NewestFirst != next.NewestFirst;
            var (first, count) = Visible(previous, oldOffset);
            for (var offset = 0; offset < count; offset++)
            {
                var oldIndex = EntryIndex(previous, first + offset);
                var match = next.FindEntry(previous.Entries[oldIndex], oldIndex);
                if (match < 0) continue;

                var positionInView = first + offset - oldOffset;
                if (reversed) positionInView = next.VisibleRows - 1d - positionInView;
                return Clamp(next, EntryIndex(next, match) - positionInView);
            }

            // With no shared visible entries, preserve the nearest bounded row position.
            return Clamp(next, reversed ? MaximumOffset(previous) - oldOffset : oldOffset);
        }

        private static bool HasNewerEntries(UiLog previous, UiLog next)
        {
            var newest = previous.Entries.Count - 1;
            var match = next.FindEntry(previous.Entries[newest], newest);
            return match >= 0 ? match < next.Entries.Count - 1 : next.Entries.Count > previous.Entries.Count;
        }

        private static int MaximumOffset(UiLog log) => Math.Max(0, log.Entries.Count - log.VisibleRows);
    }
}
