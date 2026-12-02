namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        private const byte ParticipantTag = 60;
        private const byte IdentityImageTag = 63;
        private const byte IdentitySwatchTag = 87;

        private static void WriteIdentitySwatch(IUiWireWriter writer, UiIdentitySwatch swatch)
        {
            LayoutHeader(writer, IdentitySwatchTag, swatch);
            writer.WriteString(swatch.Identity.Id);
        }

        private static void WriteParticipant(IUiWireWriter writer, UiParticipant participant)
        {
            LayoutHeader(writer, ParticipantTag, participant);
            writer.WriteString(participant.Participant);
            writer.WriteString(participant.Identity?.Id ?? string.Empty);
            writer.WriteByte((byte)participant.Style);
            Flag(writer, participant.ShowTalkState);
        }

        private sealed partial class Decoder
        {
            private UiIdentitySwatch ReadIdentitySwatch()
            {
                var id = LayoutId();
                return new UiIdentitySwatch(new UiIdentityRef(AssetId()), id);
            }

            private UiParticipant ReadParticipant()
            {
                var id = LayoutId();
                if (!r.TryReadString(UiWireValidation.MaximumParticipantIdBytes, out var participant)) throw Bad();
                var identityId = AssetId();
                var identity = identityId.Length == 0 ? null : new UiIdentityRef(identityId);
                var style = (UiParticipantStyle)Byte(r, (byte)UiParticipantStyle.Compact);
                return new UiParticipant(participant, identity, style, Present(), id);
            }
        }
    }
}
