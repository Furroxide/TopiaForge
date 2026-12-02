using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    /// <summary>An immutable timestamped line in a presentation log.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiLogEntry
    {
        internal const int MaximumTextLength = 256;
        internal const int MaximumTags = 2;
        internal const int MaximumIdLength = 128;

        /// <summary>Creates a log entry with a finite timestamp and up to two semantic tags.</summary>
        /// <param name="at">Seconds on the same clock as the log's origin.</param>
        /// <param name="text">The literal entry text. The log folds it to one line and truncates it to 256 UTF-16 units.</param>
        /// <param name="speaker">An optional name and identity snapshot.</param>
        /// <param name="tone">The semantic foreground tone of the entry text.</param>
        /// <param name="tags">Optional tags copied in the supplied order.</param>
        /// <param name="id">An optional stable id of 1 to 128 units, unique within its log.</param>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The timestamp is nonfinite, the tone is undefined, or there are too many tags.</exception>
        /// <exception cref="ArgumentException">The sanitized text is empty, the id is invalid, or a tag is null.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiLogEntry(double at, string text, UiSpeaker? speaker = null, UiTone tone = UiTone.Neutral,
            IEnumerable<UiLogTag>? tags = null, string? id = null)
        {
            if (!double.IsFinite(at)) throw new ArgumentOutOfRangeException(nameof(at));
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (!Enum.IsDefined(typeof(UiTone), tone)) throw new ArgumentOutOfRangeException(nameof(tone));
            if (id != null && (string.IsNullOrWhiteSpace(id) || id.Length > MaximumIdLength))
                throw new ArgumentException("A log entry id must contain 1 to 128 characters.", nameof(id));

            var clean = UiPlainText.Sanitize(text, MaximumTextLength);
            if (clean.Length == 0)
                throw new ArgumentException("A log entry needs visible text.", nameof(text));

            At = at;
            Text = clean;
            Speaker = speaker;
            Tone = tone;
            Tags = CopyTags(tags);
            Id = id;
        }

        /// <summary>Gets the original timestamp in seconds.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public double At { get; }

        /// <summary>Gets the sanitized single-line text.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string Text { get; }

        /// <summary>Gets the optional speaker snapshot.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiSpeaker? Speaker { get; }

        /// <summary>Gets the semantic text tone.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiTone Tone { get; }

        /// <summary>Gets the immutable tags in author order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<UiLogTag> Tags { get; }

        /// <summary>Gets the optional stable scroll anchor id.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? Id { get; }

        internal bool SameUnkeyedContent(UiLogEntry other)
        {
            if (other.Id != null || At != other.At || Text != other.Text || Tone != other.Tone ||
                !Equals(Speaker, other.Speaker) || Tags.Count != other.Tags.Count)
                return false;

            for (var index = 0; index < Tags.Count; index++)
                if (!Tags[index].Equals(other.Tags[index])) return false;

            return true;
        }

        private static IReadOnlyList<UiLogTag> CopyTags(IEnumerable<UiLogTag>? tags)
        {
            if (tags == null) return Array.Empty<UiLogTag>();
            var copy = new List<UiLogTag>(MaximumTags);
            foreach (var tag in tags)
            {
                if (copy.Count == MaximumTags)
                    throw new ArgumentOutOfRangeException(nameof(tags), "A log entry allows at most two tags.");
                if (tag == null) throw new ArgumentException("A log tag cannot be null.", nameof(tags));
                copy.Add(tag);
            }

            return copy.Count == 0 ? Array.Empty<UiLogTag>() : copy.AsReadOnly();
        }
    }
}
