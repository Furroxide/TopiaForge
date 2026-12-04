using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace TopiaForge.ModManager.Core
{
    /// <summary>Linux x64/arm64 public dirent64 and fixed statx UAPI; no libc stat layout is assumed.</summary>
    internal sealed class LinuxIconNode : IconNativeNode
    {
        private readonly Descriptor handle;
        private LinuxIconNode(int fd) { handle = new Descriptor(fd); }
        internal static int OpenFlags(bool directory, Architecture architecture) => 0x80000 | 0x800
            | (architecture == Architecture.Arm64 ? 0x8000 : 0x20000)
            | (directory ? architecture == Architecture.Arm64 ? 0x4000 : 0x10000 : 0);
        internal static LinuxIconNode Root(string root)
        {
            var fd = open(DirectoryRootPath(root), OpenFlags(true, RuntimeInformation.ProcessArchitecture));
            if (fd < 0) Fail(Marshal.GetLastWin32Error());
            return new LinuxIconNode(fd);
        }
        private byte[] Information()
        {
            var info = new byte[256];
            // AT_EMPTY_PATH binds metadata to the descriptor. TYPE, INO and SIZE must all be supplied.
            if (statx(handle, "", 0x1000, 0x301, info) != 0) Fail(Marshal.GetLastWin32Error());
            if ((BitConverter.ToUInt32(info, 0) & 0x301) != 0x301) throw new IconReadFailure();
            return info;
        }
        internal override IconNodeKind Kind
        {
            get { var mode = BitConverter.ToUInt16(Information(), 28) & 0xf000; return mode == 0x4000 ? IconNodeKind.Directory : mode == 0x8000 ? IconNodeKind.File : IconNodeKind.Blocked; }
        }
        internal override IconFileIdentity Identity
        {
            get
            {
                var b = Information();
                var id = new IconFileIdentity(((ulong)BitConverter.ToUInt32(b, 136) << 32) | BitConverter.ToUInt32(b, 140), BitConverter.ToUInt64(b, 32));
                if (!id.Available) throw new IconReadFailure();
                return id;
            }
        }
        public override long Length => checked((long)BitConverter.ToUInt64(Information(), 40));
        internal override IEnumerable<IconDirectoryEntry> Entries()
        {
            if (Kind != IconNodeKind.Directory) throw new IconReadFailure(IconReadProblem.Blocked);
            var parentId = Identity;
            // fdopendir owns a separate anchored open description, never the traversal descriptor.
            var duplicate = openat(handle, ".", OpenFlags(true, RuntimeInformation.ProcessArchitecture));
            if (duplicate < 0) Fail(Marshal.GetLastWin32Error());
            using var enumerationHandle = new Descriptor(duplicate);
            var directory = fdopendir(duplicate);
            if (directory == IntPtr.Zero) Fail(Marshal.GetLastWin32Error());
            enumerationHandle.SetHandleAsInvalid(); // Ownership passed to closedir.
            try
            {
                var observed = 0;
                var errno = __errno_location();
                while (true)
                {
                    Marshal.WriteInt32(errno, 0);
                    var item = readdir64(directory);
                    var error = Marshal.ReadInt32(errno);
                    if (item == IntPtr.Zero) { if (error != 0) Fail(error); yield break; }
                    var length = (ushort)Marshal.ReadInt16(item, 16);
                    if (length <= 19) throw new IconReadFailure();
                    var record = new byte[length];
                    Marshal.Copy(item, record, 0, record.Length);
                    var entry = ParseRecord(record, this, parentId, ref observed);
                    if (entry != null) yield return entry;
                }
            }
            finally { closedir(directory); }
        }
        internal static IconDirectoryEntry? ParseRecord(byte[] record, IconNativeNode parent, IconFileIdentity parentId, ref int observed)
        {
            // Every native record is charged, including undecodable names and dot entries.
            if (++observed > EntryLimit) throw new IconReadFailure();
            if (record.Length <= 19 || BitConverter.ToUInt16(record, 16) != record.Length) throw new IconReadFailure();
            var end = Array.IndexOf(record, (byte)0, 19);
            if (end < 0) throw new IconReadFailure();
            string name;
            try { name = new UTF8Encoding(false, true).GetString(record, 19, end - 19); }
            catch (DecoderFallbackException) { return null; }
            if (name == "." || name == "..") return null;
            var type = record[18];
            var kind = type == 4 ? IconNodeKind.Directory : type == 8 ? IconNodeKind.File : type == 0 ? IconNodeKind.Unknown : IconNodeKind.Blocked;
            return new IconDirectoryEntry(parent, name, new IconFileIdentity(parentId.Volume, BitConverter.ToUInt64(record, 0)), kind);
        }
        internal override IconNativeNode OpenChild(IconDirectoryEntry entry, bool directory)
        {
            CheckEntry(entry);
            var child = openat(handle, entry.Name, OpenFlags(directory, RuntimeInformation.ProcessArchitecture));
            if (child < 0) Fail(Marshal.GetLastWin32Error());
            return new LinuxIconNode(child);
        }
        public override int Read(byte[] buffer, int offset, int count) => CopyRead(buffer, offset, count, pointer =>
            checked((int)read(handle, pointer, (UIntPtr)(uint)count).ToInt64()));
        protected override void Dispose(bool disposing) { if (disposing) handle.Dispose(); base.Dispose(disposing); }
        private static void Fail(int error)
        {
            if (error == 2) throw new IconReadFailure(IconReadProblem.Missing);
            if (error == 20 || error == 40) throw new IconReadFailure(IconReadProblem.Blocked);
            throw new IconReadFailure();
        }
        private sealed class Descriptor : SafeHandle
        {
            internal Descriptor(int fd) : base(new IntPtr(-1), true) { SetHandle(new IntPtr(fd)); }
            public override bool IsInvalid => handle.ToInt64() < 0;
            protected override bool ReleaseHandle() => close(handle.ToInt32()) == 0;
        }
        [DllImport("libc.so.6", SetLastError = true)] private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
        [DllImport("libc.so.6", SetLastError = true)] private static extern int openat(Descriptor parent, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);
        [DllImport("libc.so.6")] private static extern int close(int fd);
        [DllImport("libc.so.6", SetLastError = true)] private static extern IntPtr fdopendir(int fd);
        [DllImport("libc.so.6")] private static extern IntPtr readdir64(IntPtr dir);
        [DllImport("libc.so.6")] private static extern int closedir(IntPtr dir);
        [DllImport("libc.so.6")] private static extern IntPtr __errno_location();
        [DllImport("libc.so.6", SetLastError = true)] private static extern int statx(Descriptor fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, [Out] byte[] info);
        [DllImport("libc.so.6", SetLastError = true)] private static extern IntPtr read(Descriptor fd, IntPtr buffer, UIntPtr count);
    }
}
