using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TopiaForge.ModManager.Core
{
    public sealed class PackageIconRead
    {
        internal PackageIconRead(bool declared, byte[]? bytes = null, int side = 0, string? problem = null)
        { Declared = declared; Bytes = bytes; Side = side; Problem = problem; }
        public bool Declared { get; }
        public byte[]? Bytes { get; }
        public int Side { get; }
        public string? Problem { get; }
    }

    /// <summary>Reads an ordinary, exactly named file below a package root, with a header-first byte limit.</summary>
    public static class PackageIconFile
    {
        private const string Unreadable = "The icon file could not be read.";

        public static PackageIconRead Read(string packageRoot, string? iconPath)
        {
            if (string.IsNullOrEmpty(iconPath)) return new PackageIconRead(false);
            try
            {
                if (!PortablePackagePath.TryValidate(iconPath, out _, out _, out _)) return Failure(Unreadable);
                return ReadOpened(IconNativeNode.OpenRoot(packageRoot), iconPath!);
            }
            catch (IconReadFailure ex)
            {
                return Failure(ex.Problem == IconReadProblem.Missing ? PackageIcon.MissingMessage(iconPath!)
                    : ex.Problem == IconReadProblem.Blocked ? LinkMessage(iconPath!) : Unreadable);
            }
            catch (Exception) { return Failure(Unreadable); }
        }

        internal static PackageIconRead ReadOpened(IconNativeNode root, string iconPath)
        {
            var opened = new List<IconNativeNode>();
            try
            {
                var current = root;
                opened.Add(current);
                if (current.Kind != IconNodeKind.Directory || !current.Identity.Available)
                    throw new IconReadFailure(IconReadProblem.Blocked);
                var stored = new List<string>();
                var exact = true;
                var segments = iconPath.Split('/');
                for (var index = 0; index < segments.Length; index++)
                {
                    var segment = segments[index];
                    IconDirectoryEntry? found = null;
                    foreach (var entry in current.Entries())
                    {
                        if (string.Equals(entry.Name, segment, StringComparison.Ordinal)) { found = entry; break; }
                        if (found == null && Key(entry.Name) is string key && string.Equals(key, Key(segment), StringComparison.Ordinal)) found = entry;
                    }
                    if (found == null) return Failure(PackageIcon.MissingMessage(iconPath));
                    var same = string.Equals(found.Name, segment, StringComparison.Ordinal);
                    var directory = index < segments.Length - 1;
                    var expectedKind = directory ? IconNodeKind.Directory : IconNodeKind.File;
                    if (found.Kind != expectedKind && found.Kind != IconNodeKind.Unknown)
                        return Failure(exact && same ? LinkMessage(iconPath) : PackageIcon.MissingMessage(iconPath));
                    IconNativeNode child;
                    try { child = current.OpenChild(found, directory); }
                    catch (IconReadFailure ex) when (ex.Problem == IconReadProblem.Blocked && !(exact && same))
                    { return Failure(PackageIcon.MissingMessage(iconPath)); }
                    opened.Add(child);
                    if (child.Kind != expectedKind) return Failure(exact && same ? LinkMessage(iconPath) : PackageIcon.MissingMessage(iconPath));
                    if (!found.Identity.Equals(child.Identity)) return Failure(Unreadable);
                    exact &= same;
                    stored.Add(found.Name);
                    current = child;
                }
                if (!exact) return Failure("icon names " + iconPath + "; the file is " + string.Join("/", stored)
                    + ". The names must match exactly, letter case and Unicode form included.");
                return ReadStream(current);
            }
            finally { for (var index = opened.Count - 1; index >= 0; index--) opened[index].Dispose(); }
        }

        // Kept separate so a changing stream can prove both growth and truncation without a timing-dependent filesystem race.
        internal static PackageIconRead ReadStream(Stream stream)
        {
            try
            {
                var length = stream.Length;
                var head = new byte[(int)Math.Min(length, PackageIcon.HeaderLength)];
                if (!ReadExactly(stream, head, 0, head.Length) || stream.Length != length) return Failure(Unreadable);
                var header = PackageIcon.CheckHeader(length, head);
                if (!header.IsValid) return Failure(header.Message);
                var bytes = new byte[(int)length];
                Array.Copy(head, bytes, head.Length);
                if (!ReadExactly(stream, bytes, head.Length, bytes.Length - head.Length) || stream.Length != length
                    || stream.ReadByte() != -1) return Failure(Unreadable);
                var check = PackageIcon.Check(bytes);
                return check.IsValid ? new PackageIconRead(true, bytes, (int)check.Width!.Value) : Failure(check.Message);
            }
            catch (Exception) { return Failure(Unreadable); }
        }

        private static bool ReadExactly(Stream stream, byte[] bytes, int offset, int count)
        {
            while (count > 0)
            {
                var read = stream.Read(bytes, offset, count);
                if (read == 0) return false;
                offset += read;
                count -= read;
            }
            return true;
        }

        private static string? Key(string value)
        {
            try
            {
                return value.Normalize(NormalizationForm.FormKC)
                    .Replace("\u0130", "i\u0307").ToLowerInvariant().Replace("\u00DF", "ss")
                    .Replace("\u03C2", "\u03C3").Replace("\u017F", "s").Replace("\u0587", "\u0565\u0582")
                    .Normalize(NormalizationForm.FormKC);
            }
            catch (ArgumentException) { return null; } // An unrelated unnormalizable name cannot hide an exact icon.
        }
        private static string LinkMessage(string path) =>
            "icon must be an ordinary file, not a directory or a link, and not reached through one: " + path;
        private static PackageIconRead Failure(string problem) => new PackageIconRead(true, problem: problem);
    }
}
