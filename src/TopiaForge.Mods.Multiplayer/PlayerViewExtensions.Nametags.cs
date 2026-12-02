using System;
using System.Collections.Generic;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods
{
    public static partial class PlayerViewExtensions
    {
        /// <summary>Captures up to 256 viewers from one player scope for atomic name-tag changes.</summary>
        /// <param name="players">The viewers, captured now and addressed only while their handles remain current.</param>
        /// <exception cref="ArgumentNullException"><paramref name="players"/> is null.</exception>
        /// <exception cref="ArgumentException">The audience has a null player or more than 256 entries.</exception>
        [RequiresTopiaForge(UiKitRelease.K4)]
        public static INametagView Nametags(this IEnumerable<IPlayer> players)
        {
            if (players == null) throw new ArgumentNullException(nameof(players));
            if (!TryCaptureNametagPlayers(players, out var snapshot))
                throw new ArgumentException("Supply at most 256 non-null viewers.", nameof(players));
            return RemotePlayer.NametagsFor(snapshot);
        }

        internal static bool TryCaptureNametagPlayers(IEnumerable<IPlayer> players, out IPlayer[] snapshot)
        {
            var captured = new List<IPlayer>();
            var count = 0;
            foreach (var player in players)
            {
                if (player == null || ++count > NametagLimits.MaximumPlayers)
                {
                    snapshot = Array.Empty<IPlayer>();
                    return false;
                }
                if (!captured.Contains(player)) captured.Add(player);
            }
            snapshot = captured.ToArray();
            return true;
        }
    }
}
