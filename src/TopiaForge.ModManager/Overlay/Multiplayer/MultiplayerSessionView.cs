using System;
using System.Collections.Generic;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager.Sessions
{
    /// <summary>
    /// SESSION's kit view: the session, the invite and a button that copies its code, a virtualized player table shown once the
    /// host has listed its players, the host's kick, ban and mute, and "End session for everyone" or "Leave server".
    /// </summary>
    internal sealed class MultiplayerSessionView : IMultiplayerSubView
    {
        private const float ParticipantRowHeight = 48f; // The readout's height plus both table row insets.

        private readonly UiHost host;
        private readonly ISessionScreen screen;
        private readonly CreateMultiplayerParticipantRow? participants;
        private readonly List<IMultiplayerParticipantRow> participantCells = new List<IMultiplayerParticipantRow>();
        private readonly TopiaForgeLabel title;
        private readonly TopiaForgeLabel subtitle;
        private readonly TopiaForgeLabel invite;
        private readonly TopiaForgeContainer inviteActions;
        private readonly TopiaForgeContainer list;
        private readonly TopiaForgeButton kick;
        private readonly TopiaForgeButton ban;
        private readonly TopiaForgeButton mute;
        private readonly TopiaForgeButton end;
        private readonly TopiaForgeButton leave;
        private TopiaForgeTableView<PlayerRow>? table;
        private TopiaForgeLabel? note;
        private IReadOnlyList<PlayerRow>? shownPlayers;
        private bool shownVisible;

        internal MultiplayerSessionView(UiHost host, TopiaForgeContainer parent, ISessionScreen screen,
            CreateMultiplayerParticipantRow? participants = null)
        {
            this.host = host;
            this.screen = screen;
            this.participants = participants;
            title = parent.Label(screen.Title, TopiaForgeTextStyle.Heading).PlainText().Ellipsis();
            subtitle = MultiplayerViewKit.Note(parent, screen.Subtitle);
            invite = MultiplayerViewKit.Note(parent, screen.InviteText);

            // The host shares the invite code by pasting it, never by copying it out by hand.
            inviteActions = parent.Row(TopiaForgeGap.Sm);
            inviteActions.FixedHeight(TopiaForgeTokens.ControlHeight);
            inviteActions.Button("COPY INVITE CODE", screen.CopyInvite, TopiaForgeButtonStyle.Outline);
            inviteActions.Spacer().Flex(1f, 0f);
            parent.SectionHeader("PLAYERS");
            list = parent.Column(TopiaForgeGap.Xs);
            list.Flex(1f, 1f);
            BuildList();

            var actions = parent.Row(TopiaForgeGap.Sm);
            actions.FixedHeight(TopiaForgeTokens.ControlHeight);
            kick = actions.Button("KICK", screen.Kick, TopiaForgeButtonStyle.Outline);
            ban = actions.Button("BAN", screen.Ban, TopiaForgeButtonStyle.Danger);
            mute = actions.Button("MUTE", screen.ToggleMute, TopiaForgeButtonStyle.Ghost);
            actions.Spacer().Flex(1f, 0f);
            end = actions.Button("END SESSION FOR EVERYONE", screen.EndForEveryone, TopiaForgeButtonStyle.Danger);
            leave = actions.Button("LEAVE SERVER", screen.Leave, TopiaForgeButtonStyle.Danger);
            Tick();
        }

        public void Tick()
        {
            title.SetText(screen.Title);
            subtitle.SetText(screen.Subtitle);
            invite.SetText(screen.InviteText);
            inviteActions.SetShown(screen.CanCopyInvite);
            if (screen.PlayersVisible != shownVisible)
            {
                host.Clear(list);
                BuildList();
            }

            if (table != null && !ReferenceEquals(screen.Players, shownPlayers))
            {
                shownPlayers = screen.Players;
                table.SetItems(shownPlayers);
            }

            var selected = table?.SelectedItem?.Key;
            for (var index = 0; index < participantCells.Count; index++)
            {
                var cell = participantCells[index];
                cell.Refresh(selected != null && cell.ParticipantKey == selected);
            }

            note?.SetText(screen.PlayersNote);
            kick.SetEnabled(screen.CanKick);
            ban.SetEnabled(screen.CanBan);
            mute.SetEnabled(screen.CanMute);
            mute.SetText(screen.IsSelectedMuted ? "UNMUTE" : "MUTE");
            end.SetVisible(screen.CanEnd);
            end.SetEnabled(screen.CanEnd);
            leave.SetVisible(screen.CanLeave);
            leave.SetEnabled(screen.CanLeave);
        }

        /// <summary>Players show once the host has listed them; before that, only why.</summary>
        private void BuildList()
        {
            shownVisible = screen.PlayersVisible;
            table = null;
            note = null;
            shownPlayers = null;
            participantCells.Clear();
            if (!shownVisible)
            {
                note = MultiplayerViewKit.Note(list, screen.PlayersNote);
                return;
            }

            var name = participants == null
                ? TopiaForgeTableColumn<PlayerRow>.Text("NAME", row => row.Name).Sortable()
                : TopiaForgeTableColumn<PlayerRow>.Custom("NAME", AddParticipantCell, (cell, row) => cell.Bind(row.Key))
                    .SortBy(row => row.Name, StringComparer.OrdinalIgnoreCase);
            var columns = new[]
            {
                name.Flex(2f),
                TopiaForgeTableColumn<PlayerRow>.Text("ROLE", row => row.RoleText).Width(96f).Sortable(),
                TopiaForgeTableColumn<PlayerRow>.Custom("PING", cell => cell.SignalBars().ShowMilliseconds(), BindPing).Width(120f).SortBy(row => row.PingMilliseconds ?? int.MaxValue),
                TopiaForgeTableColumn<PlayerRow>.Text("MUTED", row => row.Muted ? "Muted" : string.Empty).Width(96f)
            };
            var rowHeight = participants == null ? TopiaForgeTokens.ListRowHeight : ParticipantRowHeight;
            table = list.TableView(columns, rowHeight).Keyed(row => row.Key).EmptyText("No other players yet.");
            table.OnSelected(index =>
            {
                var players = screen.Players;
                screen.Select(index >= 0 && index < players.Count ? players[index].Key : null);
            });
        }

        private IMultiplayerParticipantRow AddParticipantCell(TopiaForgeContainer parent)
        {
            var cell = participants!(parent, pooled: true);
            participantCells.Add(cell);
            return cell;
        }

        private static void BindPing(TopiaForgeSignalBars bars, PlayerRow row)
        {
            if (row.PingMilliseconds.HasValue) bars.SetPing(row.PingMilliseconds.Value);
            else bars.SetUnknown();
        }
    }
}
