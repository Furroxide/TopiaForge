# Team Name Tags

Enable the sample and the TopiaForge multiplayer provider on each peer. Start a listen-host session and invite at least three guests to see the two teams with two players apiece. The Team column in the session scoreboard lists each player's assignment.

Press **F2** on the host to start the hiding phase. A player sees an in-sight teammate with a team badge and the matching kit identity. Opponents' name tags disappear for both teams. Press **F2** again to restore the normal opponent tags. Try this from a host and a guest, then have a guest join during the hiding phase to see their assignment on arrival. Walls and hidden avatars keep name tags out of view in both phases.

`TeamNameTagsMode` uses the admitted roster and its connection lifetimes. The sample applies `Nametags().Decorate` to teammates and holds a separate addressed `Nametags().Hide` lease for each team. Changing the roster rebuilds the leases with current handles. Leaving the session clears the phase.
