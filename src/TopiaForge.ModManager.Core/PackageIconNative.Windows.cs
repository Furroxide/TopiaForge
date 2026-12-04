using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TopiaForge.ModManager.Core
{
    internal sealed class WindowsIconNode : IconNativeNode
    {
        private readonly SafeFileHandle handle;
        private bool? extended;
        private ulong? legacyVolume;
        private WindowsIconNode(SafeFileHandle handle, bool? extended = null, ulong? legacyVolume = null)
        { this.handle = handle; this.extended = extended; this.legacyVolume = legacyVolume; }
        internal static WindowsIconNode Root(string root)
        {
            var path = DirectoryRootPath(root);
            if (!path.StartsWith("\\\\?\\", StringComparison.Ordinal))
                path = path.StartsWith("\\\\", StringComparison.Ordinal) ? "\\\\?\\UNC\\" + path.Substring(2) : "\\\\?\\" + path;
            // Admit only the root by path. Root ancestors are outside this capability.
            var opened = CreateFileW(path, 0x00100081, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            var error = Marshal.GetLastWin32Error();
            if (opened.IsInvalid) { opened.Dispose(); Fail(error); }
            return new WindowsIconNode(opened);
        }
        private byte[] Information()
        {
            var bytes = new byte[52];
            if (!GetFileInformationByHandle(handle, bytes) || GetFileType(handle) != 1) throw new IconReadFailure();
            return bytes;
        }
        internal override IconNodeKind Kind => Attributes(BitConverter.ToUInt32(Information(), 0));
        public override long Length
        {
            get { var b = Information(); return checked((long)(((ulong)BitConverter.ToUInt32(b, 32) << 32) | BitConverter.ToUInt32(b, 36))); }
        }
        internal static bool HandleIdentityUnsupported(int error) => error == 1 || error == 50 || error == 87;
        private IconFileIdentity LegacyIdentity()
        {
            var b = Information();
            var id = new IconFileIdentity(BitConverter.ToUInt32(b, 28), ((ulong)BitConverter.ToUInt32(b, 44) << 32) | BitConverter.ToUInt32(b, 48));
            if (!id.Available) throw new IconReadFailure();
            if (legacyVolume.HasValue)
            {
                if (id.Volume != legacyVolume.Value) throw new IconReadFailure();
            }
            else
            {
                if (!CompatibleLegacyFileSystem(FileSystemName())) throw new IconReadFailure();
                legacyVolume = id.Volume;
            }
            return id;
        }
        private static bool CompatibleLegacyFileSystem(string name) =>
            string.Equals(name, "NTFS", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "FAT", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "FAT32", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "exFAT", StringComparison.OrdinalIgnoreCase);
        private string FileSystemName()
        {
            // FileFsAttributeInformation identifies this handle's filesystem, without a volume pathname lookup.
            var bytes = new byte[128];
            var code = NtQueryVolumeInformationFile(handle, out var status, bytes, (uint)bytes.Length, 5);
            if (code != 0) throw new IconReadFailure();
            var count = checked((int)status.Information.ToUInt64());
            if (count < 12 || count > bytes.Length) throw new IconReadFailure();
            var length = checked((int)BitConverter.ToUInt32(bytes, 8));
            if (length == 0 || length % 2 != 0 || length > count - 12) throw new IconReadFailure();
            var chars = new char[length / 2];
            for (var index = 0; index < chars.Length; index++) chars[index] = (char)BitConverter.ToUInt16(bytes, 12 + index * 2);
            return new string(chars);
        }
        private ulong? LegacyVolumeFor(IconDirectoryEntry entry)
        {
            if (entry.Identity.High.HasValue) return null;
            if (extended != false || !legacyVolume.HasValue || legacyVolume.Value != entry.Identity.Volume) throw new IconReadFailure();
            return legacyVolume;
        }
        internal override IconFileIdentity Identity
        {
            get
            {
                if (extended == false) return LegacyIdentity();
                var bytes = new byte[24];
                if (!GetFileInformationByHandleEx(handle, 18, bytes, 24))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (extended == null && HandleIdentityUnsupported(error))
                    { var legacy = LegacyIdentity(); extended = false; return legacy; }
                    throw new IconReadFailure();
                }
                var id = new IconFileIdentity(BitConverter.ToUInt64(bytes, 0), BitConverter.ToUInt64(bytes, 8), BitConverter.ToUInt64(bytes, 16));
                if (!id.Available) throw new IconReadFailure();
                extended = true;
                return id;
            }
        }
        internal override IEnumerable<IconDirectoryEntry> Entries()
        {
            if (Kind != IconNodeKind.Directory) throw new IconReadFailure(IconReadProblem.Blocked);
            var parentId = Identity;
            var first = true;
            var observed = 0;
            var buffer = new byte[65536];
            while (true)
            {
                var code = NtQueryDirectoryFile(handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var status,
                    buffer, (uint)buffer.Length, extended == true ? 60 : 37, 0, IntPtr.Zero, first ? (byte)1 : (byte)0);
                // An available full handle identity must never be downgraded to fit a weaker directory result.
                first = false;
                if (code == 0x80000006) yield break;
                if (code != 0) Fail(unchecked((int)code), nt: true);
                var count = checked((int)status.Information.ToUInt64());
                var nameOffset = extended == true ? 88 : 104;
                if (count < nameOffset || count > buffer.Length) throw new IconReadFailure();
                var offset = 0;
                while (true)
                {
                    if (++observed > EntryLimit || offset > count - nameOffset) throw new IconReadFailure();
                    var next = checked((int)BitConverter.ToUInt32(buffer, offset));
                    var bytes = checked((int)BitConverter.ToUInt32(buffer, offset + 60));
                    if (bytes <= 0 || bytes % 2 != 0 || bytes > count - offset - nameOffset) throw new IconReadFailure();
                    var chars = new char[bytes / 2];
                    for (var i = 0; i < chars.Length; i++) chars[i] = (char)BitConverter.ToUInt16(buffer, offset + nameOffset + i * 2);
                    var name = new string(chars);
                    var id = extended == true
                        ? new IconFileIdentity(parentId.Volume, BitConverter.ToUInt64(buffer, offset + 72), BitConverter.ToUInt64(buffer, offset + 80))
                        : new IconFileIdentity(parentId.Volume, BitConverter.ToUInt64(buffer, offset + 96));
                    if (name != "." && name != "..") yield return new IconDirectoryEntry(this, name, id, Attributes(BitConverter.ToUInt32(buffer, offset + 56)));
                    if (next == 0) break;
                    if (next < nameOffset + bytes || next % 8 != 0 || next > count - offset) throw new IconReadFailure();
                    offset += next;
                }
            }
        }
        internal override IconNativeNode OpenChild(IconDirectoryEntry entry, bool directory)
        {
            CheckEntry(entry);
            var inheritedVolume = LegacyVolumeFor(entry);
            var text = Marshal.StringToHGlobalUni(entry.Name);
            var namePointer = IntPtr.Zero;
            try
            {
                namePointer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
                var name = new UnicodeString { Length = checked((ushort)(entry.Name.Length * 2)), MaximumLength = checked((ushort)((entry.Name.Length + 1) * 2)), Buffer = text };
                Marshal.StructureToPtr(name, namePointer, false);
                var attributes = new ObjectAttributes { Length = (uint)Marshal.SizeOf<ObjectAttributes>(), RootDirectory = handle.DangerousGetHandle(), ObjectName = namePointer, Attributes = 0x1000 };
                var added = false;
                try
                {
                    handle.DangerousAddRef(ref added);
                    var code = NtCreateFile(out var raw, 0x00100081, ref attributes, out _, IntPtr.Zero, 0, 7, 1,
                        0x20u | (directory ? 1u : 0x40u), IntPtr.Zero, 0);
                    var opened = new SafeFileHandle(raw, true);
                    if (code != 0 || opened.IsInvalid)
                    { opened.Dispose(); if (code != 0) Fail(unchecked((int)code), nt: true); throw new IconReadFailure(); }
                    return new WindowsIconNode(opened, entry.Identity.High.HasValue, inheritedVolume);
                }
                finally { if (added) handle.DangerousRelease(); }
            }
            finally { Marshal.FreeHGlobal(namePointer); Marshal.FreeHGlobal(text); }
        }
        public override int Read(byte[] buffer, int offset, int count) => CopyRead(buffer, offset, count, pointer =>
        {
            if (!ReadFile(handle, pointer, (uint)count, out var read, IntPtr.Zero)) throw new IconReadFailure();
            return checked((int)read);
        });
        protected override void Dispose(bool disposing) { if (disposing) handle.Dispose(); base.Dispose(disposing); }
        private static void Fail(int error, bool nt = false)
        {
            var code = unchecked((uint)error);
            if ((!nt && (code == 2 || code == 3)) || (nt && (code == 0xc0000034 || code == 0xc000003a || code == 0xc000000f)))
                throw new IconReadFailure(IconReadProblem.Missing);
            if ((!nt && code == 267) || (nt && (code == 0xc000050b || code == 0xc0000103 || code == 0xc00000ba)))
                throw new IconReadFailure(IconReadProblem.Blocked);
            throw new IconReadFailure();
        }
        [StructLayout(LayoutKind.Sequential)] private struct UnicodeString { internal ushort Length, MaximumLength; internal IntPtr Buffer; }
        [StructLayout(LayoutKind.Sequential)] private struct ObjectAttributes { internal uint Length; internal IntPtr RootDirectory, ObjectName; internal uint Attributes; internal IntPtr SecurityDescriptor, SecurityQualityOfService; }
        [StructLayout(LayoutKind.Sequential)] private struct IoStatus { internal IntPtr Status; internal UIntPtr Information; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandle(SafeFileHandle handle, [Out] byte[] info);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, [Out] byte[] info, uint size);
        [DllImport("kernel32.dll")] private static extern uint GetFileType(SafeFileHandle handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadFile(SafeFileHandle handle, IntPtr buffer, uint count, out uint read, IntPtr overlapped);
        [DllImport("ntdll.dll")] private static extern uint NtCreateFile(out IntPtr handle, uint access, ref ObjectAttributes attributes, out IoStatus status, IntPtr allocation, uint fileAttributes, uint share, uint disposition, uint options, IntPtr ea, uint eaLength);
        [DllImport("ntdll.dll")] private static extern uint NtQueryVolumeInformationFile(SafeFileHandle handle, out IoStatus status, [Out] byte[] buffer, uint length, int kind);
        [DllImport("ntdll.dll")] private static extern uint NtQueryDirectoryFile(SafeFileHandle handle, IntPtr evt, IntPtr apc, IntPtr context, out IoStatus status, [Out] byte[] buffer, uint length, int kind, byte single, IntPtr name, byte restart);
    }
}
