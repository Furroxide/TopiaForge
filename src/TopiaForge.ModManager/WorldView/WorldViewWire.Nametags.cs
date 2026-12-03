using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal readonly struct WorldNametagRecord : IEquatable<WorldNametagRecord>
    {
        internal WorldNametagRecord(UiWireEnvelope envelope, ulong id, ParticipantId[]? targets, bool removed = false)
        { Envelope = envelope; Id = id; Targets = targets; Target = default; Decoration = null; Removed = removed; }

        internal WorldNametagRecord(UiWireEnvelope envelope, ulong id, ParticipantId target, NametagDecoration decoration, bool removed = false)
        { Envelope = envelope; Id = id; Targets = null; Target = target; Decoration = decoration; Removed = removed; }

        internal UiWireEnvelope Envelope { get; }
        internal ulong Id { get; }
        // A null list on a hide follows the roster. An empty list is a captured empty set.
        internal ParticipantId[]? Targets { get; }
        internal ParticipantId Target { get; }
        internal NametagDecoration? Decoration { get; }
        internal bool Removed { get; }

        internal WorldNametagRecord Removal() => Decoration is { } decoration
            ? new WorldNametagRecord(Envelope, Id, Target, decoration, removed: true)
            : new WorldNametagRecord(Envelope, Id, Targets, removed: true);

        public bool Equals(WorldNametagRecord other) => Removed == other.Removed && Continues(other) && other.Continues(this);
        public override bool Equals(object? other) => other is WorldNametagRecord record && Equals(record);
        public override int GetHashCode() => Id.GetHashCode();

        // A captured explicit set can lose a departed incarnation. It cannot acquire another name.
        internal bool Continues(WorldNametagRecord previous)
        {
            if (Id != previous.Id || !UiPresentationTheme.SameEnvelope(Envelope, previous.Envelope)) return false;
            if (Decoration is { } decorated)
                return previous.Decoration is { } former && Target.Equals(previous.Target) &&
                    decorated.Badge == former.Badge && decorated.BadgeTone == former.BadgeTone &&
                    Equals(decorated.Identity, former.Identity) && decorated.Marker == former.Marker;
            if (previous.Decoration != null || (Targets == null) != (previous.Targets == null)) return false;
            if (Targets != null)
                foreach (var target in Targets)
                    if (Array.IndexOf(previous.Targets!, target) < 0) return false;
            return true;
        }

        internal int BoundedWireBytes
        {
            get
            {
                // The longest special record is a decoration with both envelope identity and all optional fields.
                if (Decoration != null) return 512;
                var size = 15;
                if (Targets != null)
                    foreach (var target in Targets)
                        size += 2 + Encoding.UTF8.GetByteCount(target.Value);
                return size;
            }
        }
    }

    internal sealed partial class ViewSnapshot
    {
        internal readonly WorldNametagRecord[] Nametags;
        private int[]? nametagChunks;

        internal int[] NametagChunks
        {
            get
            {
                if (Nametags.Length == 0) return Array.Empty<int>();
                if (nametagChunks != null) return nametagChunks;
                var starts = new List<int>();
                for (var index = 0; index < Nametags.Length;)
                {
                    var first = index++;
                    starts.Add(first);
                    var bytes = WorldViewWire.MaximumEnvelopeBytes + Nametags[first].BoundedWireBytes;
                    while (index < Nametags.Length && index - first < WorldViewWire.TargetsPerChunk &&
                        UiPresentationTheme.SameEnvelope(Nametags[first].Envelope, Nametags[index].Envelope))
                    {
                        bytes += Nametags[index].BoundedWireBytes;
                        if (bytes > WorldViewWire.MaximumMessageBytes) break;
                        index++;
                    }
                }
                return nametagChunks = starts.ToArray();
            }
        }
    }

    internal sealed partial class WorldViewWire
    {
        internal const int MaximumEnvelopeBytes = 272;
        private const byte NametagHideTag = 85;
        private const byte NametagDecorationTag = 86;
        private int nametagPosition;
        private int nametagHides;
        private int nametagDecorations;

        private bool ReadExtensionCounts(out int effects, out int hides, out int decorations)
        {
            effects = hides = decorations = 0;
            if (reader.AtEnd) return true;
            if (!reader.TryReadInt32(UiScreenEffects.MaximumLeases, out effects)) return false;
            if (reader.AtEnd) return effects != 0;
            return reader.TryReadInt32(NametagLimits.MaximumLeasesPerViewer, out hides) &&
                reader.TryReadInt32(NametagLimits.MaximumLeasesPerViewer, out decorations) &&
                hides + decorations != 0 && reader.AtEnd;
        }

        private static void WriteExtensionCounts(WorldWireWriter writer, ViewSnapshot view)
        {
            if (view.Effects.Length == 0 && view.Nametags.Length == 0) return;
            writer.WriteVarUInt((ulong)view.Effects.Length);
            if (view.Nametags.Length == 0) return;
            var hides = 0;
            foreach (var record in view.Nametags) if (record.Decoration == null) hides++;
            writer.WriteVarUInt((ulong)hides);
            writer.WriteVarUInt((ulong)(view.Nametags.Length - hides));
        }

        private bool ReadExtensionChunk(ViewSnapshot view)
        {
            try
            {
                var envelope = UiWireCodec.ReadEnvelope(reader);
                if (reader.AtEnd) return false;
                return effectPosition < view.Effects.Length
                    ? ReadEffects(view, envelope)
                    : ReadNametags(view, envelope);
            }
            catch (ArgumentException) { return false; }
            catch (FormatException) { return false; }
            catch (InvalidDataException) { return false; }
        }

        private bool ReadNametags(ViewSnapshot view, UiWireEnvelope envelope)
        {
            if (nametagPosition != 0 && view.Nametags[0].Envelope.Generation != envelope.Generation) return false;
            var end = Math.Min(nametagPosition + TargetsPerChunk, view.Nametags.Length);
            do
            {
                if (nametagPosition >= end || !reader.TryReadByte(out var tag) ||
                    !reader.TryReadVarUInt(ulong.MaxValue, out var lease) || lease == 0 ||
                    (nametagPosition != 0 && view.Nametags[nametagPosition - 1].Id >= lease)) return false;

                WorldNametagRecord record;
                if (tag == NametagHideTag)
                {
                    if (nametagHides-- == 0 || envelope.ThemeId != null ||
                        !ReadBoolean(out var all) || !reader.TryReadInt32(NametagLimits.MaximumPlayers, out var count) ||
                        all && count != 0) return false;

                    ParticipantId[]? targets = all ? null : count == 0 ? Array.Empty<ParticipantId>() : new ParticipantId[count];
                    for (var index = 0; index < count; index++)
                        if (!ReadNametagParticipant(out targets![index]) ||
                            Array.IndexOf(targets, targets[index], 0, index) >= 0) return false;
                    if (!ReadBoolean(out var removed)) return false;
                    record = new WorldNametagRecord(envelope, lease, targets, removed);
                }
                else if (tag == NametagDecorationTag)
                {
                    if (nametagDecorations-- == 0 || !ReadDecoration(envelope, lease, out record)) return false;
                }
                else return false;

                view.Nametags[nametagPosition++] = record;
            }
            while (!reader.AtEnd);
            return true;
        }

        private bool ReadDecoration(UiWireEnvelope envelope, ulong lease, out WorldNametagRecord record)
        {
            record = default;
            var author = UiWireCodec.ReadEventEnvelope(reader);
            if (author.OwnerPackageId != envelope.OwnerPackageId || author.ThemeId != envelope.ThemeId ||
                !author.PackageDigest.Span.SequenceEqual(envelope.PackageDigest.Span) ||
                !author.DescriptorDigest.Span.SequenceEqual(envelope.DescriptorDigest.Span) ||
                !ReadNametagParticipant(out var target) ||
                !reader.TryReadString(NametagDecoration.MaximumBadgeLength * 4, out var badge) ||
                !reader.TryReadByte(out var tone) || tone > (byte)UiTone.Accent ||
                !reader.TryReadString(64, out var identity) || !ReadBoolean(out var hasMarker)) return false;

            byte marker = 0;
            if (hasMarker && (!reader.TryReadByte(out marker) || marker > (byte)UiGlyph.Play)) return false;
            if (!ReadBoolean(out var removed)) return false;
            var decoration = new NametagDecoration(badge.Length == 0 ? null : badge, (UiTone)tone,
                identity.Length == 0 ? null : new UiIdentityRef(identity), hasMarker ? (UiGlyph)marker : (UiGlyph?)null);
            record = new WorldNametagRecord(envelope, lease, target, decoration, removed);
            return true;
        }

        private bool ReadBoolean(out bool value)
        {
            var valid = reader.TryReadByte(out var flag) && flag <= 1;
            value = flag != 0;
            return valid;
        }

        private bool ReadNametagParticipant(out ParticipantId participant)
        {
            participant = default;
            if (!reader.TryReadString(UiWireValidation.MaximumParticipantIdBytes, out var id)) return false;
            participant = new ParticipantId(id);
            return true;
        }

        private static void WriteNametags(WorldWireWriter writer, ViewSnapshot view, int index)
        {
            var first = view.NametagChunks[index];
            var end = index + 1 == view.NametagChunks.Length ? view.Nametags.Length : view.NametagChunks[index + 1];
            writer.WriteByte(WorldMessages.Version);
            UiWireCodec.WriteEnvelope(writer, view.Nametags[first].Envelope);
            for (var position = first; position < end; position++)
            {
                var record = view.Nametags[position];
                writer.WriteByte(record.Decoration == null ? NametagHideTag : NametagDecorationTag);
                writer.WriteVarUInt(record.Id);
                if (record.Decoration is { } decoration)
                {
                    UiWireCodec.WriteEventEnvelope(writer, record.Envelope);
                    writer.WriteString(record.Target.Value);
                    writer.WriteString(decoration.Badge ?? string.Empty);
                    writer.WriteByte((byte)decoration.BadgeTone);
                    writer.WriteString(decoration.Identity?.Id ?? string.Empty);
                    writer.WriteByte(decoration.Marker.HasValue ? (byte)1 : (byte)0);
                    if (decoration.Marker is { } marker) writer.WriteByte((byte)marker);
                }
                else
                {
                    writer.WriteByte(record.Targets == null ? (byte)1 : (byte)0);
                    writer.WriteVarUInt((ulong)(record.Targets?.Length ?? 0));
                    if (record.Targets != null)
                        foreach (var target in record.Targets) writer.WriteString(target.Value);
                }
                writer.WriteByte(record.Removed ? (byte)1 : (byte)0);
            }
        }
    }
}
