using System;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakePlayerDirectory
    {
        private sealed partial class FakeTargetUi
        {
            private static readonly OperationResult<bool> SoundUnsupported = OperationResult<bool>.Failure(
                ModErrorCode.Unavailable, "This player does not support UI sound cues.");

            public OperationResult<bool> PlaySound(UiSoundRef sound)
            {
                if (sound == null) throw new ArgumentNullException(nameof(sound));
                if (!owner.Allowed(id)) return Refused<bool>();
                var viewer = owner.State(id);
                if (id.Value != "local" && viewer.UiContractVersion < UiWireCodec.PolishContractVersion)
                    return SoundUnsupported;
                return viewer.Ui.ShowTargetedSound(owner.State(new ParticipantId("local")).Ui, sound, id.Value);
            }
        }
    }
}
