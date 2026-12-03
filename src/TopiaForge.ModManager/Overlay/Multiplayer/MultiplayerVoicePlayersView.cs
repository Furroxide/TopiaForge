using System.Collections.Generic;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager.Sessions
{
    /// <summary>
    /// VOICE's players: the viewer's participant readouts, host badge, and a MUTE or UNMUTE button for each other player.
    /// Live rows keep their controls when the viewer sees a new name. Synthetic screens can supply plain-text labels.
    /// </summary>
    internal sealed class MultiplayerVoicePlayersView
    {
        private readonly IVoiceScreen screen;
        private readonly CreateMultiplayerParticipantRow? participants;
        private readonly TopiaForgeLabel note;
        private readonly TopiaForgeContainer list;
        private readonly List<Row> rows = new List<Row>();
        private IReadOnlyList<VoicePlayerRow>? shown;

        internal MultiplayerVoicePlayersView(TopiaForgeContainer parent, IVoiceScreen screen,
            CreateMultiplayerParticipantRow? participants = null)
        {
            this.screen = screen;
            this.participants = participants;
            note = MultiplayerViewKit.Note(parent, screen.PlayersNote);
            list = parent.Column(TopiaForgeGap.Xs);
            Tick();
        }

        internal void Tick()
        {
            var visible = screen.PlayersVisible;
            note.SetText(screen.PlayersNote);
            note.SetShown(!visible);
            list.SetShown(visible);
            var players = screen.Players;
            if (!ReferenceEquals(players, shown)) Reconcile(players);
            for (var index = 0; index < rows.Count; index++) rows[index].Bind(screen);
        }

        private void Reconcile(IReadOnlyList<VoicePlayerRow> players)
        {
            var previous = shown;
            shown = players;
            if (participants != null && SameControls(previous, players)) return;

            list.Host.Clear(list);
            rows.Clear();
            foreach (var player in players) rows.Add(new Row(list, screen, player, participants));
        }

        private static bool SameControls(IReadOnlyList<VoicePlayerRow>? left, IReadOnlyList<VoicePlayerRow> right)
        {
            if (left == null || left.Count != right.Count) return false;
            for (var index = 0; index < left.Count; index++)
            {
                var before = left[index];
                var after = right[index];
                if (before.Key != after.Key || before.IsHost != after.IsHost || before.CanMute != after.CanMute) return false;
            }

            return true;
        }

        private sealed class Row
        {
            private readonly string key;
            private readonly IMultiplayerParticipantRow? participant;
            private readonly TopiaForgeTalkIndicator? talking;
            private readonly TopiaForgeButton mute;

            internal Row(TopiaForgeContainer parent, IVoiceScreen screen, VoicePlayerRow player,
                CreateMultiplayerParticipantRow? participants)
            {
                key = player.Key;
                var row = parent.Row(TopiaForgeGap.Sm);
                row.FixedHeight(TopiaForgeTokens.ControlHeight);
                if (participants != null)
                {
                    participant = participants(row, pooled: false);
                    participant.Bind(key);
                }
                else
                {
                    talking = row.TalkIndicator();
                    row.Label(player.Name, TopiaForgeTextStyle.Body).PlainText().Ellipsis().Flex(1f, 0f);
                }
                if (player.IsHost) row.Badge("HOST", TopiaForgeTone.Primary);
                mute = row.Button("MUTE", () => screen.ToggleMute(key), TopiaForgeButtonStyle.Outline);
                mute.SetEnabled(player.CanMute);
                Bind(screen);
            }

            internal void Bind(IVoiceScreen screen)
            {
                var muted = screen.IsMuted(key);
                participant?.Refresh(selected: false);
                talking?.SetState(muted ? TopiaForgeTalkState.Muted : screen.IsSpeaking(key) ? TopiaForgeTalkState.Talking : TopiaForgeTalkState.Idle);
                mute.SetText(muted ? "UNMUTE" : "MUTE");
            }
        }
    }
}
