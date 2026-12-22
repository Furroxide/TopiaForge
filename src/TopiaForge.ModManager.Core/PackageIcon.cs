using System;
using System.Globalization;

namespace TopiaForge.ModManager.Core
{
    /// <summary>Why an icon breaks the contract. A check reports the first one, in this order.</summary>
    public enum PackageIconProblem
    {
        /// <summary>The icon meets the contract.</summary>
        None,

        /// <summary>The file does not start with the 8-byte PNG signature, or is shorter.</summary>
        NotPng,

        /// <summary>The file starts with the signature but ends before the IHDR chunk does.</summary>
        Truncated,

        /// <summary>The first chunk is not an IHDR chunk with 13 bytes of data.</summary>
        NotIhdr,

        /// <summary>The width and the height differ.</summary>
        NotSquare,

        /// <summary>The side is under <see cref="PackageIcon.MinSide"/> pixels.</summary>
        TooSmall,

        /// <summary>The side is over <see cref="PackageIcon.MaxSide"/> pixels.</summary>
        TooLarge,

        /// <summary>The file is over <see cref="PackageIcon.MaxBytes"/> bytes.</summary>
        TooManyBytes,
    }

    /// <summary>The answer for one icon: valid, or exactly one problem.</summary>
    public sealed class PackageIconCheck
    {
        internal PackageIconCheck(PackageIconProblem problem, string message, long? width, long? height)
        {
            Problem = problem;
            Message = message;
            Width = width;
            Height = height;
        }

        /// <summary>The first rule the icon breaks, or <see cref="PackageIconProblem.None"/>.</summary>
        public PackageIconProblem Problem { get; }

        /// <summary>The problem in plain words, as <c>topiaforge check package</c> prints it, or empty when valid.</summary>
        public string Message { get; }

        /// <summary>The width from the IHDR chunk, or null when the check stopped before reading it.</summary>
        public long? Width { get; }

        /// <summary>The height from the IHDR chunk, or null when the check stopped before reading it.</summary>
        public long? Height { get; }

        public bool IsValid => Problem == PackageIconProblem.None;
    }

    /// <summary>
    /// The package icon contract: the PNG a manifest's <c>icon</c> names, checked on its header before anything decodes
    /// it. Mirrors <c>package_icon.dart</c> in <c>packages/launcher_domain</c>; the cases under
    /// <c>tests/fixtures/package-icons</c> run against both checkers.
    /// </summary>
    public static class PackageIcon
    {
        /// <summary>Where an icon conventionally lives in a package.</summary>
        public const string ConventionalPath = "assets/icon.png";

        /// <summary>The smallest side, in pixels.</summary>
        public const int MinSide = 128;

        /// <summary>The largest side, in pixels.</summary>
        public const int MaxSide = 512;

        /// <summary>The largest icon file, 256 KiB.</summary>
        public const int MaxBytes = 262144;

        /// <summary>The bytes a check reads: the PNG signature and the whole IHDR chunk.</summary>
        public const int HeaderLength = 33;

        private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] Ihdr = { 0x49, 0x48, 0x44, 0x52 };

        /// <summary>Checks a whole icon file.</summary>
        public static PackageIconCheck Check(ReadOnlySpan<byte> bytes) => CheckHeader(bytes.Length, bytes);

        /// <summary>
        /// Checks an icon file of <paramref name="length"/> bytes from its first bytes, so a caller need not read a large
        /// file. <paramref name="firstBytes"/> holds at least the first <see cref="HeaderLength"/> bytes, or the whole file
        /// when it is shorter. Only those bytes are read, and nothing is decoded.
        /// </summary>
        public static PackageIconCheck CheckHeader(long length, ReadOnlySpan<byte> firstBytes)
        {
            if (length < 0 || firstBytes.Length < Math.Min(length, HeaderLength) || firstBytes.Length > length)
            {
                throw new ArgumentException(
                    FormattableString.Invariant(
                        $"Pass the first {HeaderLength} bytes of the icon file, or all of a shorter one, and its length."),
                    nameof(firstBytes));
            }

            if (length < Signature.Length || !firstBytes.Slice(0, Signature.Length).SequenceEqual(Signature))
            {
                return new PackageIconCheck(PackageIconProblem.NotPng,
                    "The icon must be a PNG file; it does not start with the PNG signature.", null, null);
            }

            if (length < HeaderLength)
            {
                return new PackageIconCheck(PackageIconProblem.Truncated,
                    FormattableString.Invariant($"The icon must have a complete PNG header; it ends after {length} bytes."),
                    null, null);
            }

            var chunkLength = ReadUInt32(firstBytes, 8);
            if (chunkLength != 13 || !firstBytes.Slice(12, 4).SequenceEqual(Ihdr))
            {
                return new PackageIconCheck(PackageIconProblem.NotIhdr, FirstChunkMessage(firstBytes, chunkLength), null, null);
            }

            long width = ReadUInt32(firstBytes, 16);
            long height = ReadUInt32(firstBytes, 20);
            PackageIconCheck Answer(PackageIconProblem problem, string message) =>
                new PackageIconCheck(problem, message, width, height);
            if (width != height)
            {
                return Answer(PackageIconProblem.NotSquare,
                    FormattableString.Invariant($"The icon must be square; it is {width} × {height}."));
            }

            if (width < MinSide)
            {
                return Answer(PackageIconProblem.TooSmall, FormattableString.Invariant(
                    $"The icon must be at least {MinSide} × {MinSide} pixels; it is {width} × {height}."));
            }

            if (width > MaxSide)
            {
                return Answer(PackageIconProblem.TooLarge, FormattableString.Invariant(
                    $"The icon must be at most {MaxSide} × {MaxSide} pixels; it is {width} × {height}."));
            }

            if (length > MaxBytes)
            {
                return Answer(PackageIconProblem.TooManyBytes,
                    "The icon must be at most " + Grouped(MaxBytes) + " bytes; it is " + Grouped(length) + " bytes.");
            }

            return Answer(PackageIconProblem.None, string.Empty);
        }

        /// <summary>The reason given when the file the manifest names is not there.</summary>
        public static string MissingMessage(string path) => "The icon file " + path + " is missing.";

        /// <summary>The name the shared cases use for <paramref name="problem"/>.</summary>
        public static string WireName(PackageIconProblem problem)
        {
            switch (problem)
            {
                case PackageIconProblem.NotPng:
                    return "not-png";
                case PackageIconProblem.Truncated:
                    return "truncated";
                case PackageIconProblem.NotIhdr:
                    return "not-ihdr";
                case PackageIconProblem.NotSquare:
                    return "not-square";
                case PackageIconProblem.TooSmall:
                    return "too-small";
                case PackageIconProblem.TooLarge:
                    return "too-large";
                case PackageIconProblem.TooManyBytes:
                    return "too-many-bytes";
                default:
                    return "none";
            }
        }

        private static string FirstChunkMessage(ReadOnlySpan<byte> header, uint chunkLength)
        {
            const string rule = "The icon must start with a 13-byte IHDR chunk;";
            var type = header.Slice(12, 4);
            foreach (var unit in type)
            {
                if ((unit < 0x41 || unit > 0x5A) && (unit < 0x61 || unit > 0x7A))
                {
                    return rule + " its first chunk has an invalid type.";
                }
            }

            var name = new string(new[] { (char)type[0], (char)type[1], (char)type[2], (char)type[3] });
            return rule + " it starts with a " + Grouped(chunkLength) + "-byte " + name + " chunk.";
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> bytes, int offset) =>
            ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];

        /// <summary><paramref name="value"/> with a comma between each group of three digits.</summary>
        private static string Grouped(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
    }
}
