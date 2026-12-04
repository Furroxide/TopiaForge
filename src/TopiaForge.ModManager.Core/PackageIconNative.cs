using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace TopiaForge.ModManager.Core
{
    internal enum IconNodeKind { Blocked, File, Directory, Unknown }
    internal enum IconReadProblem { Unreadable, Missing, Blocked }
    internal sealed class IconReadFailure : IOException
    {
        internal IconReadFailure(IconReadProblem problem = IconReadProblem.Unreadable) { Problem = problem; }
        internal IconReadProblem Problem { get; }
    }

    internal readonly struct IconFileIdentity : IEquatable<IconFileIdentity>
    {
        internal IconFileIdentity(ulong volume, ulong low, ulong? high = null) { Volume = volume; Low = low; High = high; }
        internal ulong Volume { get; }
        internal ulong Low { get; }
        internal ulong? High { get; }
        internal bool Available => High.HasValue
            ? (Low != 0 || High.Value != 0) && (Low != ulong.MaxValue || High.Value != ulong.MaxValue)
            : Low != 0 && Low != ulong.MaxValue;
        public bool Equals(IconFileIdentity other) => Available && other.Available
            && Volume == other.Volume && Low == other.Low && High == other.High;
    }

    internal sealed class IconDirectoryEntry
    {
        internal IconDirectoryEntry(IconNativeNode parent, string name, IconFileIdentity identity, IconNodeKind kind)
        { Parent = parent; Name = name; Identity = identity; Kind = kind; }
        internal IconNativeNode Parent { get; }
        internal string Name { get; }
        internal IconFileIdentity Identity { get; }
        internal IconNodeKind Kind { get; }
    }

    /// <summary>A private directory capability and its same-handle byte stream. No descendant pathname is reopened.</summary>
    internal abstract class IconNativeNode : Stream
    {
        internal const int EntryLimit = 65536;
        internal abstract IconNodeKind Kind { get; }
        internal abstract IconFileIdentity Identity { get; }
        internal abstract IEnumerable<IconDirectoryEntry> Entries();
        internal abstract IconNativeNode OpenChild(IconDirectoryEntry entry, bool directory);
        internal static IconNativeNode OpenRoot(string root)
        {
            var arch = RuntimeInformation.ProcessArchitecture;
            if (arch != Architecture.X64 && arch != Architecture.Arm64) throw new IconReadFailure();
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return WindowsIconNode.Root(root);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return LinuxIconNode.Root(root);
            throw new IconReadFailure();
        }
        internal static string DirectoryRootPath(string root)
        {
            if (root.IndexOf('\0') >= 0) throw new IconReadFailure();
            var path = Path.GetFullPath(root);
            var minimum = Path.GetPathRoot(path)!.Length;
            while (path.Length > minimum && (path[path.Length - 1] == Path.DirectorySeparatorChar || path[path.Length - 1] == Path.AltDirectorySeparatorChar))
                path = path.Substring(0, path.Length - 1);
            return path;
        }
        protected void CheckEntry(IconDirectoryEntry entry)
        {
            if (!ReferenceEquals(entry.Parent, this) || !entry.Identity.Available || string.IsNullOrEmpty(entry.Name)
                || entry.Name == "." || entry.Name == ".." || entry.Name.IndexOfAny(new[] { '/', '\\', '\0' }) >= 0)
                throw new IconReadFailure();
        }
        internal static IconNodeKind Attributes(uint attributes) => (attributes & (0x400 | 0x40)) != 0
            ? IconNodeKind.Blocked : (attributes & 0x10) != 0 ? IconNodeKind.Directory : IconNodeKind.File;
        protected static int CopyRead(byte[] buffer, int offset, int count, Func<IntPtr, int> read)
        {
            if (buffer == null || offset < 0 || count < 0 || count > buffer.Length - offset || count > PackageIcon.MaxBytes)
                throw new IconReadFailure();
            if (count == 0) return 0;
            var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                var result = read(IntPtr.Add(pin.AddrOfPinnedObject(), offset));
                if (result < 0 || result > count) throw new IconReadFailure();
                return result;
            }
            finally { pin.Free(); }
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
