using System;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        internal static void WriteSoundCue(IUiWireWriter writer, UiWireEventEnvelope envelope, UiSoundRef sound)
        {
            if (sound.DescriptorDigest.Length != 32) throw Bad();
            WriteEventEnvelope(writer, envelope);
            WriteSoundReference(writer, sound);
        }

        internal static UiSoundRef ReadSoundCue(IUiWireReader reader, out UiWireEventEnvelope envelope)
        {
            envelope = ReadEventEnvelope(reader);
            var sound = ReadSoundReference(reader);
            End(reader);
            return sound;
        }

        private static void WriteSoundReference(IUiWireWriter writer, UiSoundRef sound)
        {
            writer.WriteString(sound.PackId);
            WriteDigest(writer, sound.DescriptorDigest.Span);
            writer.WriteString(sound.SoundId);
        }

        private static UiSoundRef ReadSoundReference(IUiWireReader reader)
        {
            var pack = Text(reader, 64);
            Span<byte> digest = stackalloc byte[32];
            ReadDigest(reader, digest);
            return new UiSoundRef(pack, Text(reader, 64), digest);
        }
    }
}
