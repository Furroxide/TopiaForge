using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.Testing
{
    /// <summary>One caption observed by the fake viewer, recorded when it first appeared.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class FakeCaption
    {
        internal FakeCaption(UiCaptionRequest request, double shownAt)
        {
            Request = request;
            ShownAt = shownAt;
        }

        /// <summary>Gets the immutable caption request used for the presentation.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionRequest Request { get; }

        /// <summary>Gets the fake clock time at which the viewer first saw it.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public double ShownAt { get; }
    }

    /// <summary>A snapshot of the visible caption band, speech bubbles and waiting count.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiCaptionCapture
    {
        internal UiCaptionCapture(List<UiCapturedCaption> band, List<UiCapturedCaption> bubbles, int queued)
        {
            Band = band.Count == 0 ? Array.Empty<UiCapturedCaption>() : band.AsReadOnly();
            Bubbles = bubbles.Count == 0 ? Array.Empty<UiCapturedCaption>() : bubbles.AsReadOnly();
            Queued = queued;
        }

        /// <summary>Gets the visible band captions in top-to-bottom order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<UiCapturedCaption> Band { get; }

        /// <summary>Gets the visible speech bubbles in delivery order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<UiCapturedCaption> Bubbles { get; }

        /// <summary>Gets the number of delivered captions waiting for a display slot.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public int Queued { get; }
    }

    /// <summary>A single visible page of a fake caption.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiCapturedCaption
    {
        internal UiCapturedCaption(string? speaker, string? identity, UiCaptionKind kind, string first, string? second,
            int page, int pages, IReadOnlyList<string> tags, double hidesAt, string? direction, bool thinking, bool listening)
        {
            Speaker = speaker;
            Identity = identity;
            Kind = kind;
            Lines = Array.AsReadOnly(second == null ? new[] { first } : new[] { first, second });
            Page = page;
            Pages = pages;
            Tags = tags;
            HidesAt = hidesAt;
            Direction = direction;
            Thinking = thinking;
            Listening = listening;
        }

        /// <summary>Gets the visible speaker name, if any.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? Speaker { get; }

        /// <summary>Gets the visible speaker identity ID, if any.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? Identity { get; }

        /// <summary>Gets the caption's semantic kind.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCaptionKind Kind { get; }

        /// <summary>Gets the at most two visible lines of the current page.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<string> Lines { get; }

        /// <summary>Gets the one-based index of the current page.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public int Page { get; }

        /// <summary>Gets the total number of pages.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public int Pages { get; }

        /// <summary>Gets the visible caption tags in display order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Gets the current page's deadline in fake seconds, or positive infinity while listening.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public double HidesAt { get; }

        /// <summary>Gets Left, Right or Behind for an offscreen source, or null when no direction is shown.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? Direction { get; }

        /// <summary>Gets whether the viewer sees a pending robot conversation turn.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool Thinking { get; }

        /// <summary>Gets whether the viewer sees an active local voice recording.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public bool Listening { get; }
    }
}
