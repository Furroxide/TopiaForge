using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal readonly struct WorldViewEffectRecord : IEquatable<WorldViewEffectRecord>
    {
        internal WorldViewEffectRecord(UiWireEnvelope envelope, ulong leaseId, UiScreenEffect effect, bool removed = false)
        {
            Envelope = envelope;
            LeaseId = leaseId;
            Effect = effect;
            Removed = removed;
        }

        internal UiWireEnvelope Envelope { get; }
        internal ulong LeaseId { get; }
        internal UiScreenEffect Effect { get; }
        internal bool Removed { get; }

        public bool Equals(WorldViewEffectRecord other) => Removed == other.Removed && SameLease(other);

        internal bool SameLease(WorldViewEffectRecord other) => LeaseId == other.LeaseId &&
            SameOrigin(Envelope, other.Envelope) && Effect.Kind == other.Effect.Kind && Effect.Tone == other.Effect.Tone &&
            Effect.Strength == other.Effect.Strength && Effect.Desaturation == other.Effect.Desaturation &&
            Effect.Pulse == other.Effect.Pulse && Effect.DurationMs == other.Effect.DurationMs;

        public override bool Equals(object? obj) => obj is WorldViewEffectRecord other && Equals(other);
        public override int GetHashCode() => LeaseId.GetHashCode();

        internal static bool SameOrigin(UiWireEnvelope first, UiWireEnvelope second) => ReferenceEquals(first, second) ||
            (first.Generation == second.Generation && first.OwnerPackageId == second.OwnerPackageId &&
                first.PackageDigest.Span.SequenceEqual(second.PackageDigest.Span));
    }

    internal sealed partial class ViewSnapshot
    {
        internal readonly WorldViewEffectRecord[] Effects;
        private int[]? effectChunks;

        internal int[] EffectChunks
        {
            get
            {
                if (Effects.Length == 0) return Array.Empty<int>();
                if (effectChunks != null) return effectChunks;
                var starts = new List<int>();
                for (var index = 0; index < Effects.Length;)
                {
                    var first = index++;
                    starts.Add(first);
                    while (index < Effects.Length && index - first < WorldViewWire.EffectsPerChunk &&
                        WorldViewEffectRecord.SameOrigin(Effects[first].Envelope, Effects[index].Envelope)) index++;
                }
                return effectChunks = starts.ToArray();
            }
        }
    }

    internal sealed partial class WorldViewWire
    {
        private const byte EffectTag = 84;
        internal const int EffectsPerChunk = 16;
        private int effectPosition;

        private bool ReadEffects(ViewSnapshot view, UiWireEnvelope owner)
        {
            if (owner.ThemeId != null || reader.AtEnd ||
                (effectPosition != 0 && view.Effects[0].Envelope.Generation != owner.Generation)) return false;

            var end = Math.Min(effectPosition + EffectsPerChunk, view.Effects.Length);
            do
            {
                if (effectPosition >= end || !reader.TryReadByte(out var tag) || tag != EffectTag ||
                    !reader.TryReadVarUInt(ulong.MaxValue, out var leaseId) || leaseId == 0 ||
                    (effectPosition != 0 && view.Effects[effectPosition - 1].LeaseId >= leaseId) ||
                    !reader.TryReadByte(out var kind) || !reader.TryReadByte(out var tone) ||
                    !reader.TryReadSingle(out var strength) || !reader.TryReadSingle(out var desaturation) ||
                    !reader.TryReadByte(out var pulse) || pulse > 1 ||
                    !reader.TryReadByte(out var low) || !reader.TryReadByte(out var high) ||
                    !reader.TryReadByte(out var removed) || removed > 1 ||
                    !UiScreenEffect.TryCreate((UiScreenEffectKind)kind, (UiTone)tone, strength, desaturation,
                        pulse != 0, low | high << 8, out var effect)) return false;
                view.Effects[effectPosition++] = new WorldViewEffectRecord(owner, leaseId, effect, removed != 0);
            }
            while (!reader.AtEnd);
            return true;
        }

        private static void WriteEffects(WorldWireWriter writer, ViewSnapshot view, int index)
        {
            var first = view.EffectChunks[index];
            var end = index + 1 == view.EffectChunks.Length ? view.Effects.Length : view.EffectChunks[index + 1];
            writer.WriteByte(WorldMessages.Version);
            UiWireCodec.WriteEnvelope(writer, view.Effects[first].Envelope);
            for (var position = first; position < end; position++)
            {
                var record = view.Effects[position];
                var effect = record.Effect;
                writer.WriteByte(EffectTag);
                writer.WriteVarUInt(record.LeaseId);
                writer.WriteByte((byte)effect.Kind);
                writer.WriteByte((byte)effect.Tone);
                writer.WriteSingle(effect.Strength);
                writer.WriteSingle(effect.Desaturation);
                writer.WriteByte(effect.Pulse ? (byte)1 : (byte)0);
                writer.WriteByte((byte)effect.DurationMs);
                writer.WriteByte((byte)(effect.DurationMs >> 8));
                writer.WriteByte(record.Removed ? (byte)1 : (byte)0);
            }
        }
    }
}
