using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    /// <summary>Independent turn lifetimes sharing one visible thinking cue for an actor.</summary>
    internal sealed class UiThinkingOccurrences
    {
        private const double MaximumSeconds = 30d;
        private readonly List<Turn> turns = new List<Turn>();

        internal double HidesAt { get; private set; }

        internal IDisposable Begin(double now)
        {
            var turn = new Turn(now + MaximumSeconds);
            turns.Add(turn);
            HidesAt = Math.Max(HidesAt, turn.Deadline);
            return turn;
        }

        internal bool IsActive(double now)
        {
            HidesAt = 0d;
            for (var index = turns.Count - 1; index >= 0; index--)
            {
                var turn = turns[index];
                if (!turn.IsActive(now)) turns.RemoveAt(index);
                else HidesAt = Math.Max(HidesAt, turn.Deadline);
            }
            return turns.Count != 0;
        }

        private sealed class Turn : IDisposable
        {
            private volatile bool ended;

            internal Turn(double deadline) => Deadline = deadline;

            internal double Deadline { get; }
            internal bool IsActive(double now) => !ended && now < Deadline;

            public void Dispose() => ended = true;
        }
    }
}
