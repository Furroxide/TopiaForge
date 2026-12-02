using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    /// <summary>Reads participant UI facts from the provider after its frame pump, for this process alone.</summary>
    internal sealed class UiParticipantReadoutSource : IUiParticipantVoice
    {
        private readonly UiParticipantReadouts readouts = new UiParticipantReadouts();
        private readonly HashSet<ParticipantId> listenerMutes = new HashSet<ParticipantId>(MultiplayerSessionSnapshot.MaximumParticipantCount);
        private IInternalMultiplayerControl? provider;
        private IInternalVoiceService? playback;
        private bool muteAll;
        private bool voiceOff = true;
        private bool transmitting;

        internal void Observe(IInternalMultiplayerControl? control)
        {
            if (!ReferenceEquals(provider, control))
            {
                readouts.Observe(null, false);
                provider = control;
            }

            try
            {
                var role = control?.Role ?? InternalSessionRole.Solo;
                var roster = control as IInternalUiParticipantRoster;
                var sample = roster is IInternalUiParticipantRosterView view
                    ? view.CurrentRoster
                    : UiParticipantRoster.FromSnapshot(control?.SessionSnapshot, roster?.ParticipantListGeneration ?? 0);
                // Older joined providers cannot identify a retained list when IDs are reused by a different host.
                readouts.ObserveRoster(sample, role == InternalSessionRole.ListenHost,
                    retainDeparted: role != InternalSessionRole.Client || roster != null);

                if (sample.Participants == null || sample.State == MultiplayerSessionState.Ended) control = null;
            }
            catch (Exception)
            {
                readouts.Observe(null, false);
                ReadVoice(null);
                return;
            }

            ReadVoice(control);
        }

        internal UiParticipantReadout Read(UiParticipant node) => readouts.Read(node, this);

        private void ReadVoice(IInternalMultiplayerControl? control)
        {
            listenerMutes.Clear();
            muteAll = false;
            playback = null;
            voiceOff = true;
            transmitting = false;
            try
            {
                var voice = control?.Voice;
                if (voice == null) return;
                var state = voice.TransmitState;
                var available = voice.Enabled && state != InternalVoiceTransmitState.NotOffered &&
                    state != InternalVoiceTransmitState.NotConnected && state != InternalVoiceTransmitState.Failed;
                muteAll = voice.GetListenerMutes(listenerMutes);
                playback = voice;
                voiceOff = !available;
                transmitting = state == InternalVoiceTransmitState.Transmitting;
            }
            catch (Exception)
            {
                // An unavailable provider cannot leave a partially copied set of mutes in the readout.
                listenerMutes.Clear();
                muteAll = false;
            }
        }

        bool IUiParticipantVoice.VoiceOff => voiceOff;

        bool IUiParticipantVoice.IsTransmitting => transmitting;

        bool IUiParticipantVoice.IsMutedByYou(ParticipantId participant) => muteAll || listenerMutes.Contains(participant);

        bool IUiParticipantVoice.IsHostMuted(ParticipantId participant)
        {
            try
            {
                return provider?.IsServerMuted(participant) == true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        bool IUiParticipantVoice.IsHeard(ParticipantId participant)
        {
            try
            {
                return playback?.IsSpeaking(participant) == true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
