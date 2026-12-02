using System;
using System.Collections.Generic;
using System.Threading;

namespace TopiaForge.Mods
{
    /// <summary>A bounded, scrollable log of plain-text entries. HUDs show only the newest rows.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiLog : UiNode
    {
        internal const int MaximumEntries = 512;
        internal const int MaximumVisibleRows = 20;

        private readonly Dictionary<string, int>? entriesById;
        private readonly string?[] elapsedLabels;

        /// <summary>Creates a log that retains scroll by entry id when its content is replaced.</summary>
        /// <param name="entries">Zero to 512 entries in oldest-to-newest author order, copied without sorting.</param>
        /// <param name="origin">Finite seconds subtracted from each timestamp before formatting its static label.</param>
        /// <param name="visibleRows">The viewport height in rows, from 1 to 20.</param>
        /// <param name="newestFirst">Whether to reverse the visual order.</param>
        /// <param name="id">The optional id of this composition node.</param>
        /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The origin is nonfinite or a row or entry bound is exceeded.</exception>
        /// <exception cref="ArgumentException">An entry is null, entry ids are duplicated, or the node id is invalid.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiLog(IEnumerable<UiLogEntry> entries, double origin = 0, int visibleRows = 6,
            bool newestFirst = false, string? id = null) : base(id)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            if (!double.IsFinite(origin)) throw new ArgumentOutOfRangeException(nameof(origin));
            if (visibleRows < 1 || visibleRows > MaximumVisibleRows) throw new ArgumentOutOfRangeException(nameof(visibleRows));

            var copy = new List<UiLogEntry>();
            foreach (var entry in entries)
            {
                if (copy.Count == MaximumEntries)
                    throw new ArgumentOutOfRangeException(nameof(entries), "A log allows at most 512 entries.");
                if (entry == null) throw new ArgumentException("A log entry cannot be null.", nameof(entries));
                if (entry.Id is { } key)
                {
                    entriesById ??= new Dictionary<string, int>(StringComparer.Ordinal);
                    if (!entriesById.TryAdd(key, copy.Count))
                        throw new ArgumentException("Log entry ids must be unique within the log.", nameof(entries));
                }

                copy.Add(entry);
            }

            Entries = copy.Count == 0 ? Array.Empty<UiLogEntry>() : copy.AsReadOnly();
            elapsedLabels = copy.Count == 0 ? Array.Empty<string?>() : new string?[copy.Count];
            Origin = origin;
            VisibleRows = visibleRows;
            NewestFirst = newestFirst;
        }

        /// <summary>Gets the immutable entries in oldest-to-newest author order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<UiLogEntry> Entries { get; }

        /// <summary>Gets the origin of the log's elapsed-time labels.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public double Origin { get; }

        /// <summary>Gets the number of rows available in the viewport.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public int VisibleRows { get; }

        /// <summary>Gets whether the oldest-to-newest entries draw in reverse.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool NewestFirst { get; }

        /// <summary>Formats a row's static elapsed label on first use and reuses it across unchanged paints.</summary>
        internal string ElapsedAt(int entryIndex)
        {
            ref var saved = ref elapsedLabels[entryIndex];
            var existing = Volatile.Read(ref saved);
            if (existing != null) return existing;

            var formatted = UiLogFormatting.Elapsed(Entries[entryIndex].At, Origin);
            return Interlocked.CompareExchange(ref saved, formatted, null) ?? formatted;
        }

        internal int FindEntry(UiLogEntry entry, int preferredIndex)
        {
            if (entry.Id is { } id)
                return entriesById != null && entriesById.TryGetValue(id, out var index) ? index : -1;

            // Preserve reused immutable entries even if multiple unkeyed entries have identical text and times.
            for (var index = 0; index < Entries.Count; index++)
                if (ReferenceEquals(entry, Entries[index])) return index;

            // A copy received over the wire has no object identity. Prefer its original author position when possible.
            if ((uint)preferredIndex < (uint)Entries.Count && entry.SameUnkeyedContent(Entries[preferredIndex])) return preferredIndex;
            for (var index = 0; index < Entries.Count; index++)
                if (entry.SameUnkeyedContent(Entries[index])) return index;

            return -1;
        }
    }
}
