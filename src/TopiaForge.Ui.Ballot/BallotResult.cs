using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TopiaForge.Mods;

namespace TopiaForge.Ui.Ballot
{
    /// <summary>The final host-only result of a ballot.</summary>
    [RequiresTopiaForge(BallotRelease.Version)]
    public sealed class BallotResult
    {
        internal BallotResult(string? winner, bool skipped, int[] counts, int voted, int eligible,
            Dictionary<ParticipantId, string?> choices)
        {
            WinnerOptionId = winner;
            Skipped = skipped;
            Counts = Array.AsReadOnly((int[])counts.Clone());
            Voted = voted;
            Eligible = eligible;
            Choices = new ReadOnlyDictionary<ParticipantId, string?>(choices);
        }

        /// <summary>Gets the winning option id, or null when skip wins or no option wins.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public string? WinnerOptionId { get; }

        /// <summary>Gets whether skip received strictly more votes than every option.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public bool Skipped { get; }

        /// <summary>Gets the final anonymous vote counts in option order.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public IReadOnlyList<int> Counts { get; }

        /// <summary>Gets how many eligible voters cast a vote or skipped.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public int Voted { get; }

        /// <summary>Gets the number of eligible voters at closing, excluding leavers.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public int Eligible { get; }

        /// <summary>Gets the private votes of eligible participants. A null choice represents skip.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        public IReadOnlyDictionary<ParticipantId, string?> Choices { get; }
    }

    /// <summary>A host-owned ballot and its targeted voter surfaces.</summary>
    [RequiresTopiaForge(BallotRelease.Version)]
    public interface IBallot : IDisposable
    {
        /// <summary>Gets whether voting is still open.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        bool IsOpen { get; }

        /// <summary>Gets the current number of eligible voters who cast a choice, including skip.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        int Voted { get; }

        /// <summary>Gets the current anonymous vote counts in option order.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        IReadOnlyList<int> Counts { get; }

        /// <summary>Gets the final result after the ballot closes.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        BallotResult? Result { get; }

        /// <summary>Raised once on closing, after the ballot exposes its final result.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        event Action<BallotResult>? Closed;

        /// <summary>Closes the ballot. A successful value of false means it was already closed.</summary>
        [RequiresTopiaForge(BallotRelease.Version)]
        OperationResult<bool> Close();
    }
}
