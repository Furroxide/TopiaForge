using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    /// <summary>Distinguishes a spoken line from a description of a meaningful sound.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public enum UiCaptionKind
    {
        /// <summary>A spoken line, with optional speaker identification.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Speech = 0,

        /// <summary>A sound description, displayed in brackets without a speaker label.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Sound = 1,
    }

    /// <summary>Describes a caption to show to one viewer.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiCaptionRequest
    {
        internal const int MaximumTextLength = 512;
        internal const int MaximumTagLength = 24;
        internal const int MaximumTags = 2;
        internal const double MaximumMinimumDuration = 15d;

        /// <summary>Creates an untargeted caption with no tags and the standard reading time.</summary>
        /// <param name="text">The 1 to 512 UTF-16 units of text after single-paragraph sanitization.</param>
        /// <param name="speaker">Optional speaker identification for a spoken line.</param>
        /// <param name="kind">Whether the text describes speech or a meaningful sound.</param>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        /// <exception cref="ArgumentException">The sanitized text is blank or exceeds its length limit.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The kind is outside its defined range.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionRequest(string text, UiSpeaker? speaker = null, UiCaptionKind kind = UiCaptionKind.Speech)
            : this(Sanitize(text, MaximumTextLength, nameof(text)), speaker, kind, Array.Empty<string>(), null, 0d)
        {
            if ((uint)kind > (uint)UiCaptionKind.Sound) throw new ArgumentOutOfRangeException(nameof(kind));
        }

        private UiCaptionRequest(string text, UiSpeaker? speaker, UiCaptionKind kind, IReadOnlyList<string> tags,
            IEntity? source, double minimumDuration)
        {
            Text = text;
            Speaker = speaker;
            Kind = kind;
            Tags = tags;
            Source = source;
            MinimumDuration = minimumDuration;
        }

        /// <summary>Returns a caption with up to two plain-text tags of 1 to 24 UTF-16 units each.</summary>
        /// <param name="tags">Tags in display order, or null to clear them.</param>
        /// <exception cref="ArgumentException">There are too many tags or a sanitized tag is blank or too long.</exception>
        /// <exception cref="ArgumentNullException">A tag is null.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionRequest WithTags(IEnumerable<string>? tags) =>
            new UiCaptionRequest(Text, Speaker, Kind, SnapshotTags(tags), Source, MinimumDuration);

        /// <summary>Returns a caption anchored to the supplied entity for bubble and direction placement.</summary>
        /// <param name="source">The source entity, or null to clear its anchor.</param>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionRequest WithSource(IEntity? source) =>
            new UiCaptionRequest(Text, Speaker, Kind, Tags, source, MinimumDuration);

        /// <summary>Returns a caption whose minimum reading time is divided across its pages.</summary>
        /// <param name="seconds">The minimum total time in seconds, from 0 to 15 inclusive.</param>
        /// <exception cref="ArgumentOutOfRangeException">The duration is nonfinite or outside that range.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionRequest WithMinimumDuration(double seconds)
        {
            if (!double.IsFinite(seconds) || seconds < 0d || seconds > MaximumMinimumDuration)
                throw new ArgumentOutOfRangeException(nameof(seconds), "A caption minimum must be from 0 to 15 seconds.");
            return new UiCaptionRequest(Text, Speaker, Kind, Tags, Source, seconds);
        }

        /// <summary>Gets the literal, single-paragraph caption text.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string Text { get; }

        /// <summary>Gets the optional speaker identification.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiSpeaker? Speaker { get; }

        /// <summary>Gets whether the caption describes speech or sound.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionKind Kind { get; }

        /// <summary>Gets the immutable tags in display order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Gets the optional source entity that anchors the caption.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IEntity? Source { get; }

        /// <summary>Gets the requested minimum reading time in seconds, or zero for the standard timing.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public double MinimumDuration { get; }

        internal static IReadOnlyList<string> SnapshotTags(IEnumerable<string>? tags)
        {
            if (tags == null) return Array.Empty<string>();

            using var enumerator = tags.GetEnumerator();
            if (!enumerator.MoveNext()) return Array.Empty<string>();
            var first = Sanitize(enumerator.Current, MaximumTagLength, nameof(tags));
            if (!enumerator.MoveNext()) return Array.AsReadOnly(new[] { first });
            var second = Sanitize(enumerator.Current, MaximumTagLength, nameof(tags));
            if (enumerator.MoveNext()) throw new ArgumentException("A caption accepts up to two tags.", nameof(tags));
            return Array.AsReadOnly(new[] { first, second });
        }

        private static string Sanitize(string? value, int maximum, string parameter)
        {
            if (value == null) throw new ArgumentNullException(parameter);

            // Leave room for the sanitizer to remove a split surrogate and a boundary space while truncating.
            // This keeps every overlong paragraph detectable without retaining the rest of its text.
            var safe = UiPlainText.Sanitize(value, maximum + 3);
            if (safe.Length == 0 || safe.Length > maximum)
                throw new ArgumentException($"Caption text must contain 1 to {maximum} UTF-16 units.", parameter);
            return safe;
        }
    }
}
