using System;
using TopiaForge.ModManager.Sessions;
using TopiaForge.ModManager.Voice;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Binds one retained native participant view to the current viewer and the row's opaque player key.</summary>
    internal sealed class MultiplayerParticipantRow : IMultiplayerParticipantRow
    {
        private readonly TopiaForgeContainer parent;
        private readonly Func<UiParticipant, UiParticipantReadout> read;
        private readonly Transform? pooledRow;
        private UiParticipant? participant;
        private TopiaForgeParticipantView? view;
        private string? nameFrom;
        private string name = string.Empty;

        internal MultiplayerParticipantRow(TopiaForgeContainer parent, Func<UiParticipant, UiParticipantReadout> read, bool pooled)
        {
            this.parent = parent;
            this.read = read;
            if (pooled) pooledRow = parent.Rect.parent;
        }

        public string? ParticipantKey => participant?.Participant;

        public void Bind(string participantKey)
        {
            if (ParticipantKey == participantKey) return;
            participant = UiParticipants.For(new ParticipantId(participantKey), style: UiParticipantStyle.Row);
            view ??= new TopiaForgeParticipantView(parent, participant, UiPaintRole.Sunken)
                .FixedHeight(TopiaForgeParticipantView.MinimumHeight).Flex(1f, 1f);
            Refresh(selected: false);
        }

        public void Refresh(bool selected)
        {
            if (view == null || !parent.Go.activeInHierarchy ||
                pooledRow != null && pooledRow.TryGetComponent<CanvasGroup>(out var group) && group.enabled && group.alpha <= 0f)
                return;

            var readout = read(participant!);
            if (!string.Equals(nameFrom, readout.Name, StringComparison.Ordinal))
            {
                nameFrom = readout.Name;
                name = HostText.ForDisplay(nameFrom, MultiplayerParticipant.MaximumDisplayNameLength);
                if (name.Length == 0) name = VoiceText.UnnamedPlayer;
            }

            var state = readout.State == UiParticipantTalkState.Unknown ? name : readout.StateLabel ?? string.Empty;
            view.Update(name, name, state, readout.State);
            view.SetBackdrop(selected ? UiPaintRole.Selected : UiPaintRole.Sunken);
            var rect = view.Rect.rect;
            view.SetVisible(view.Arrange(rect.width, rect.height));
        }
    }
}
