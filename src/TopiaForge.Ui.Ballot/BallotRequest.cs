using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.Ui.Ballot
{
    /// <summary>Determines whether choosing an option immediately casts the vote.</summary>
    [RequiresTopiaForge(BallotRelease.Version)]
    public enum BallotConfirmation
    {
        /// <summary>Cast the vote when a voter selects an option.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        OnSelect = 0,

        /// <summary>Keep the selection private to that voter until they confirm.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        SelectThenConfirm = 1
    }

    /// <summary>Determines how a ballot resolves equally supported leading options.</summary>
    [RequiresTopiaForge(BallotRelease.Version)]
    public enum BallotTieBreak
    {
        /// <summary>Choose one of the tied leading options at random.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        Random = 0,

        /// <summary>Report no winner when the leading options are tied.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        NoWinner = 1
    }

    /// <summary>One immutable choice in a ballot.</summary>
    [RequiresTopiaForge(BallotRelease.Version)]
    public sealed class BallotOption
    {
        /// <summary>Creates a choice with a unique result id and a plain-text label.</summary>
        /// <param name="id">The ordinal option id returned to host code.</param>
        /// <param name="label">The option's visible label.</param>
        /// <param name="detail">Optional explanatory text for the option.</param>
        /// <param name="image">Optional package-local artwork.</param>
        /// <param name="identity">Optional palette swatch beside the label, independent of the image.</param>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotOption(string id, string label, string? detail = null, UiImageRef? image = null,
            UiIdentityRef? identity = null)
        {
            Id = BallotRequest.RequireText(id, nameof(id));
            Label = BallotRequest.RequireText(label, nameof(label));
            Detail = detail;
            Image = image;
            Identity = identity;
        }

        internal string Id { get; }
        internal string Label { get; }
        internal string? Detail { get; }
        internal UiImageRef? Image { get; }
        internal UiIdentityRef? Identity { get; }
    }

    /// <summary>An immutable ballot declaration. Methods that set options return copies.</summary>
    [RequiresTopiaForge(BallotRelease.Version)]
    public sealed class BallotRequest
    {
        /// <summary>Creates a ballot with two to twelve uniquely identified options.</summary>
        /// <param name="id">The mod-local id of each targeted ballot surface.</param>
        /// <param name="title">The title shown to the voters.</param>
        /// <param name="options">The options in display and final count order.</param>
        /// <param name="closesAt">The finite deadline on <see cref="IUiService.ClockTime"/>.</param>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotRequest(string id, string title, IEnumerable<BallotOption> options, double closesAt)
        {
            Id = RequireText(id, nameof(id));
            Title = RequireText(title, nameof(title));
            if (!double.IsFinite(closesAt) || closesAt < 0d)
                throw new ArgumentOutOfRangeException(nameof(closesAt));
            if (options == null) throw new ArgumentNullException(nameof(options));

            var choices = new List<BallotOption>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var option in options)
            {
                if (choices.Count == 12 || option == null || !ids.Add(option.Id))
                    throw new ArgumentException("A ballot needs two to twelve options with distinct ids.", nameof(options));
                choices.Add(option);
            }
            if (choices.Count < 2)
                throw new ArgumentException("A ballot needs at least two options.", nameof(options));
            Options = choices.AsReadOnly();
            ClosesAt = closesAt;
        }

        private BallotRequest(BallotRequest source, string? skipLabel = null, BallotConfirmation? confirmation = null,
            bool? changeAllowed = null, BallotTieBreak? tieBreak = null, int? seed = null,
            bool? votersShown = null, UiSurfaceKind? kind = null)
        {
            Id = source.Id;
            Title = source.Title;
            Options = source.Options;
            ClosesAt = source.ClosesAt;
            SkipLabel = skipLabel ?? source.SkipLabel;
            Confirmation = confirmation ?? source.Confirmation;
            ChangeAllowed = changeAllowed ?? source.ChangeAllowed;
            TieBreak = tieBreak ?? source.TieBreak;
            Seed = tieBreak.HasValue ? seed : source.Seed;
            VotersShown = votersShown ?? source.VotersShown;
            Kind = kind ?? source.Kind;
        }

        /// <summary>Returns a copy with a separate skip choice using the supplied label.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotRequest WithSkip(string label) => new BallotRequest(this, skipLabel: RequireText(label, nameof(label)));

        /// <summary>Returns a copy that uses the supplied confirmation mode.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotRequest WithConfirmation(BallotConfirmation confirmation)
        {
            if (confirmation is not (BallotConfirmation.OnSelect or BallotConfirmation.SelectThenConfirm))
                throw new ArgumentOutOfRangeException(nameof(confirmation));
            return new BallotRequest(this, confirmation: confirmation);
        }

        /// <summary>Returns a copy that allows or prevents voters from changing a cast vote.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotRequest WithChangeAllowed(bool allowed) => new BallotRequest(this, changeAllowed: allowed);

        /// <summary>Returns a copy with the supplied tie rule and optional random seed.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotRequest WithTieBreak(BallotTieBreak tieBreak, int? seed = null)
        {
            if (tieBreak is not (BallotTieBreak.Random or BallotTieBreak.NoWinner))
                throw new ArgumentOutOfRangeException(nameof(tieBreak));
            return new BallotRequest(this, tieBreak: tieBreak, seed: seed);
        }

        /// <summary>Returns a copy that optionally shows who voted, keeping every choice private.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotRequest WithVotersShown(bool shown) => new BallotRequest(this, votersShown: shown);

        /// <summary>Returns a copy presented as an overlay or a window.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public BallotRequest WithPresentation(UiSurfaceKind kind)
        {
            if (kind is not (UiSurfaceKind.Overlay or UiSurfaceKind.Window))
                throw new ArgumentOutOfRangeException(nameof(kind));
            return new BallotRequest(this, kind: kind);
        }

        internal string Id { get; }
        internal string Title { get; }
        internal IReadOnlyList<BallotOption> Options { get; }
        internal double ClosesAt { get; }
        internal string? SkipLabel { get; }
        internal BallotConfirmation Confirmation { get; }
        internal bool ChangeAllowed { get; } = true;
        internal BallotTieBreak TieBreak { get; }
        internal int? Seed { get; }
        internal bool VotersShown { get; }
        internal UiSurfaceKind Kind { get; } = UiSurfaceKind.Overlay;

        internal static string RequireText(string value, string parameter)
        {
            if (value == null) throw new ArgumentNullException(parameter);
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Nonblank text is required.", parameter);
            return value;
        }
    }

    internal static class BallotRelease
    {
        internal const string Version = "0.2.0";
    }
}
