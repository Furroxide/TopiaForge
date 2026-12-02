using System;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        private static void WriteEventEnvelope(IUiWireWriter writer, UiWireEventEnvelope envelope) =>
            WriteEventIdentity(writer, envelope.OwnerPackageId, envelope.PackageDigest.Span, envelope.ThemeId, envelope.DescriptorDigest.Span);

        internal static void WriteEventEnvelope(IUiWireWriter writer, UiWireEnvelope envelope) =>
            WriteEventIdentity(writer, envelope.OwnerPackageId, envelope.PackageDigest.Span, envelope.ThemeId, envelope.DescriptorDigest.Span);

        private static void WriteEventIdentity(IUiWireWriter writer, string owner, ReadOnlySpan<byte> digest, string? theme,
            ReadOnlySpan<byte> descriptor)
        {
            writer.WriteString(owner);
            WriteDigest(writer, digest);
            writer.WriteString(theme ?? string.Empty);
            WriteDigest(writer, descriptor);
        }

        internal static UiWireEventEnvelope ReadEventEnvelope(IUiWireReader reader)
        {
            if (!reader.TryReadString(128, out var owner)) throw Bad();
            Span<byte> packageDigest = stackalloc byte[32];
            ReadDigest(reader, packageDigest);
            if (!reader.TryReadString(64, out var theme)) throw Bad();
            Span<byte> descriptorDigest = stackalloc byte[32];
            ReadDigest(reader, descriptorDigest);
            return new UiWireEventEnvelope(owner, packageDigest, theme.Length == 0 ? null : theme, descriptorDigest);
        }
    }
}
