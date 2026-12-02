using System;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        internal static void WriteMarkerUpsert(IUiWireWriter writer, UiWireEventEnvelope envelope, ulong markerId,
            UiWorldMarkerRequest request, InternalNetRef target, ReadOnlySpan<byte> imagePackDigest)
        {
            if (markerId == 0 || target.IsSpecified != (request.Entity != null) ||
                !UiWorldMarkerProjection.IsValidTarget(request, target.Kind == InternalNetRefKind.Player) ||
                (request.Image == null ? !imagePackDigest.IsEmpty : !IsMarkerPackDigest(imagePackDigest)))
                throw Bad();

            WriteEventEnvelope(writer, envelope);
            writer.WriteVarUInt(markerId);
            writer.WriteByte((byte)target.Kind);
            if (target.IsSpecified) writer.WriteString(target.Value!);
            else
            {
                writer.WriteSingle(request.Position.X);
                writer.WriteSingle(request.Position.Y);
                writer.WriteSingle(request.Position.Z);
            }

            writer.WriteString(request.Label);
            Flag(writer, request.Image != null);
            if (request.Image is { } image)
            {
                writer.WriteString(image.PackId);
                WriteDigest(writer, imagePackDigest);
                writer.WriteString(image.ImageId);
            }
            else writer.WriteByte((byte)request.Glyph);
            writer.WriteByte((byte)request.Tone);
            writer.WriteString(request.Identity?.Id ?? string.Empty);
            writer.WriteSingle(request.MaximumDistance);
            Flag(writer, request.DistanceShown);
            Flag(writer, request.EdgeArrow);
            Flag(writer, request.ThroughWalls);
        }

        internal static UiWorldMarkerRequest ReadMarkerUpsert(IUiWireReader reader, out UiWireEventEnvelope envelope,
            out ulong markerId, out InternalNetRef target, out ReadOnlyMemory<byte> imagePackDigest)
        {
            envelope = ReadEventEnvelope(reader);
            markerId = ReadMarkerId(reader);
            target = default;
            var position = Vec3.Zero;
            var targetKind = (InternalNetRefKind)Byte(reader, (byte)InternalNetRefKind.Player);
            if (targetKind == InternalNetRefKind.None)
                position = new Vec3(Number(reader), Number(reader), Number(reader));
            else
                target = new InternalNetRef(targetKind, Text(reader, InternalReplicationLimits.MaximumReferenceLength));

            var label = Text(reader, 32);
            UiImageRef? image = null;
            var glyph = UiGlyph.Flag;
            imagePackDigest = default;
            if (Byte(reader, 1) != 0)
            {
                var pack = ReadMarkerString(reader, 64);
                var digest = new byte[32];
                ReadDigest(reader, digest);
                if (!IsMarkerPackDigest(digest)) throw Bad();
                imagePackDigest = digest;
                image = new UiImageRef(pack, ReadMarkerString(reader, 64));
            }
            else
                glyph = (UiGlyph)Byte(reader, (byte)UiGlyph.Play);

            var tone = (UiTone)Byte(reader, (byte)UiTone.Accent);
            var identity = ReadMarkerString(reader, 64);
            var maximumDistance = Number(reader);
            var distanceShown = Byte(reader, 1) != 0;
            var edgeArrow = Byte(reader, 1) != 0;
            var throughWalls = Byte(reader, 1) != 0;
            End(reader);
            if (throughWalls && target.Kind == InternalNetRefKind.Player) throw Bad();

            // The receiver attaches its resolved local entity only after admitting the complete frame.
            return UiWorldMarkerRequest.At(position, label, glyph)
                .WithImage(image).WithTone(tone)
                .WithIdentity(identity.Length == 0 ? null : new UiIdentityRef(identity))
                .WithMaximumDistance(maximumDistance).WithDistanceShown(distanceShown)
                .WithEdgeArrow(edgeArrow).WithThroughWalls(throughWalls);
        }

        internal static void WriteMarkerRemove(IUiWireWriter writer, UiWireEventEnvelope envelope, ulong markerId)
        {
            if (markerId == 0) throw Bad();
            WriteEventEnvelope(writer, envelope);
            writer.WriteVarUInt(markerId);
        }

        internal static ulong ReadMarkerRemove(IUiWireReader reader, out UiWireEventEnvelope envelope)
        {
            envelope = ReadEventEnvelope(reader);
            var markerId = ReadMarkerId(reader);
            End(reader);
            return markerId;
        }

        private static ulong ReadMarkerId(IUiWireReader reader)
        {
            var markerId = Id(reader);
            return markerId == 0 ? throw Bad() : markerId;
        }

        private static string ReadMarkerString(IUiWireReader reader, int maximumBytes) =>
            reader.TryReadString(maximumBytes, out var text) ? text : throw Bad();

        private static bool IsMarkerPackDigest(ReadOnlySpan<byte> digest)
        {
            if (digest.Length != 32) return false;
            foreach (var value in digest)
                if (value != 0) return true;
            return false;
        }
    }
}
