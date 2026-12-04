using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Reflection;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    internal static class PackageIconNativeTests
    {
        internal static void Run()
        {
            var spell = Path.Combine(Path.GetTempPath(), "icon-root");
            Check(IconNativeNode.DirectoryRootPath(Path.Combine(spell, ".") + Path.DirectorySeparatorChar) == Path.GetFullPath(spell), "root spelling is normalized before native admission");
            Identities();
            NativeFlags();
            UnavailableDirectoryIdentity();
            var area = Directory.CreateTempSubdirectory("TopiaForgeNativeIcon-");
            try
            {
                Check(PackageIconFile.Read(Path.Combine(area.FullName, "absent"), "icon.png").Problem == PackageIcon.MissingMessage("icon.png"), "missing root diagnostic");
                var fixture = Path.Combine(Program.FindRepoRoot(), "tests", "fixtures", "package-icons");
                var bytes = File.ReadAllBytes(Path.Combine(fixture, "valid-128.png"));
                var other = File.ReadAllBytes(Path.Combine(fixture, "valid-512.png"));
                AnchoredEnumeration(area, bytes, other);
                SameHandleRead(area, bytes, other);
                ReplacedEntry(area, bytes, other);
                NoFollow(area, bytes);
                Console.WriteLine("PackageIconNativeTests passed (native anchored enumeration, replacement, no-follow, identity, same-handle bytes and cleanup).");
            }
            finally { area.Delete(true); }
        }
        private static void Identities()
        {
            Check(!new IconFileIdentity(1, 0).Available && !new IconFileIdentity(1, ulong.MaxValue).Available, "legacy identity sentinels refused");
            Check(!new IconFileIdentity(1, 0, 0).Available && !new IconFileIdentity(1, ulong.MaxValue, ulong.MaxValue).Available, "extended identity sentinels refused");
            Check(new IconFileIdentity(1, 0, 2).Available && new IconFileIdentity(1, ulong.MaxValue, 2).Available, "all 128 identity bits available");
            Check(!new IconFileIdentity(1, 2, 3).Equals(new IconFileIdentity(1, 2, 4)), "high identity bits compared");
            Check(!new IconFileIdentity(1, 2, 3).Equals(new IconFileIdentity(2, 2, 3)), "volume identity compared");
            Check(!new IconFileIdentity(1, 2).Equals(new IconFileIdentity(1, 2, 0)), "identity formats cannot be mixed");
        }
        private static void NativeFlags()
        {
            Check(LinuxIconNode.OpenFlags(true, Architecture.X64) == 0xb0800 && LinuxIconNode.OpenFlags(false, Architecture.X64) == 0xa0800,
                "Linux x64 no-follow and directory flags");
            Check(LinuxIconNode.OpenFlags(true, Architecture.Arm64) == 0x8c800 && LinuxIconNode.OpenFlags(false, Architecture.Arm64) == 0x88800,
                "Linux arm64 no-follow and directory flags");
            Check(WindowsIconNode.HandleIdentityUnsupported(1) && WindowsIconNode.HandleIdentityUnsupported(50) && WindowsIconNode.HandleIdentityUnsupported(87)
                && !WindowsIconNode.HandleIdentityUnsupported(5) && !WindowsIconNode.HandleIdentityUnsupported(0), "handle identity fallback is unsupported-only");
        }
        private static void UnavailableDirectoryIdentity()
        {
            var path = Path.Combine(Program.FindRepoRoot(), "src", "TopiaForge.ModManager.Core", "PackageIconNative.Windows.cs");
            var method = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(value => value.Identifier.ValueText == "Entries").ToFullString();
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Select(value => MetadataReference.CreateFromFile(value));
            var compilation = CSharpCompilation.Create("IconDirectoryIdentityProbe", new[] { CSharpSyntaxTree.ParseText(IdentityScenario.Replace("/* ENTRIES */", method, StringComparison.Ordinal)) },
                references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var output = new MemoryStream();
            var emitted = compilation.Emit(output);
            if (!emitted.Success) throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics));
            Assembly.Load(output.ToArray()).GetType("IdentityProbe")!.GetMethod("Run")!.Invoke(null, null);
        }
        private const string IdentityScenario = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            enum IconNodeKind { Directory }
            class IconReadFailure : Exception { public IconReadFailure(object value = null) { } }
            enum IconReadProblem { Blocked }
            class IconFileIdentity
            {
                public ulong Volume = 1;
                public IconFileIdentity(ulong volume = 1, ulong low = 2, ulong? high = null) { }
            }
            class IconDirectoryEntry
            {
                public IconDirectoryEntry(object parent, string name, IconFileIdentity id, IconNodeKind kind) { }
            }
            abstract class IconNativeNode { internal abstract IEnumerable<IconDirectoryEntry> Entries(); }
            class WindowsIconNode : IconNativeNode
            {
                bool? extended;
                readonly IntPtr handle = IntPtr.Zero;
                const int EntryLimit = 65536;
                internal int Calls;
                internal WindowsIconNode(bool full) { extended = full; }
                IconNodeKind Kind => IconNodeKind.Directory;
                IconFileIdentity Identity => new();
                IconFileIdentity LegacyIdentity() => new();
                static IconNodeKind Attributes(uint attributes) => IconNodeKind.Directory;
                static void Fail(int code, bool nt) => throw new IconReadFailure();
                struct IoStatus { internal UIntPtr Information; }
                uint NtQueryDirectoryFile(IntPtr h, IntPtr evt, IntPtr apc, IntPtr context, out IoStatus status,
                    byte[] buffer, uint size, int kind, byte single, IntPtr name, byte restart)
                {
                    Calls++; status = default;
                    return kind == 60 ? 0xc0000003u : 0x80000006u;
                }
                /* ENTRIES */
            }
            public static class IdentityProbe
            {
                public static void Run()
                {
                    var full = new WindowsIconNode(true); var refused = false;
                    try { full.Entries().ToList(); } catch (IconReadFailure) { refused = true; }
                    if (!refused || full.Calls != 1) throw new Exception("available full identity cannot be downgraded");
                    var legacy = new WindowsIconNode(false);
                    if (legacy.Entries().Any() || legacy.Calls != 1) throw new Exception("genuine legacy identity still enumerates");
                }
            }
            """;
        private static void WindowsIdentity(string path, IconFileIdentity expected)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
            using var handle = CreateFileW(path, 0x80, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            var info = new byte[24];
            if (!GetFileInformationByHandleEx(handle, 18, info, 24))
            {
                Check(WindowsIconNode.HandleIdentityUnsupported(Marshal.GetLastWin32Error()), "independent identity probe supports this volume");
                return;
            }
            Check(expected.Equals(new IconFileIdentity(BitConverter.ToUInt64(info, 0), BitConverter.ToUInt64(info, 8), BitConverter.ToUInt64(info, 16))),
                "supported native 128-bit identity preserved");
            Console.WriteLine("Native Windows volume supplies 128-bit identities; enumeration and opened handles agree.");
        }
        private static void DirectoryRecords(IconNativeNode parent)
        {
            byte[] Record(byte first)
            {
                var b = new byte[24]; b[0] = 9; b[16] = 24; b[18] = 8; b[19] = first; return b;
            }
            var count = IconNativeNode.EntryLimit - 2;
            Check(LinuxIconNode.ParseRecord(Record(255), parent, parent.Identity, ref count) == null, "non-UTF8 sibling skipped");
            Check(LinuxIconNode.ParseRecord(Record(254), parent, parent.Identity, ref count) == null, "second non-UTF8 sibling skipped");
            var refused = false;
            try { LinuxIconNode.ParseRecord(Record(97), parent, parent.Identity, ref count); }
            catch (IconReadFailure) { refused = true; }
            Check(refused, "undecodable records consume the native directory budget");
            count = 0;
            var entry = LinuxIconNode.ParseRecord(Record(97), parent, parent.Identity, ref count)!;
            Check(entry.Name == "a" && entry.Kind == IconNodeKind.File && entry.Identity.Low == 9 && count == 1, "public dirent64 record layout");
            var shortRecord = Record(97); shortRecord[16] = 23;
            refused = false;
            try { LinuxIconNode.ParseRecord(shortRecord, parent, parent.Identity, ref count); }
            catch (IconReadFailure) { refused = true; }
            Check(refused, "invalid directory record length refused");
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, [Out] byte[] info, uint size);
        private static void AnchoredEnumeration(DirectoryInfo area, byte[] bytes, byte[] other)
        {
            var path = area.CreateSubdirectory("replace-root").FullName;
            File.WriteAllBytes(Path.Combine(path, "original.png"), bytes);
            using var root = IconNativeNode.OpenRoot(path);
            var id = root.Identity;
            Check(root.Kind == IconNodeKind.Directory && id.Available, "native directory metadata");
            WindowsIdentity(path, id);
            DirectoryRecords(root);
            Directory.Move(path, path + "-old"); // Must coexist with the reader's FILE_SHARE_DELETE.
            Directory.CreateDirectory(path);
            File.WriteAllBytes(Path.Combine(path, "replacement.png"), other);
            File.WriteAllBytes(Path.Combine(path, "original.png"), other);
            var entries = root.Entries().ToList();
            Check(entries.Count == 1 && entries[0].Name == "original.png", "enumeration stays on the admitted directory");
            using var child = root.OpenChild(entries[0], false);
            Check(entries[0].Identity.Equals(child.Identity), "native enumerated identity matches opened file");
            Check(PackageIconFile.ReadStream(child).Bytes!.SequenceEqual(bytes), "relative open stays on the admitted directory");
            using var replacement = IconNativeNode.OpenRoot(path);
            Check(!id.Equals(replacement.Identity), "different native directories have different identities");
            Refuses(() => replacement.OpenChild(entries[0], false), "entry cannot be used with a different parent");
        }
        private static void SameHandleRead(DirectoryInfo area, byte[] bytes, byte[] other)
        {
            var path = area.CreateSubdirectory("replace-open-file").FullName;
            var name = Path.Combine(path, "icon.png");
            File.WriteAllBytes(name, bytes);
            using var root = IconNativeNode.OpenRoot(path);
            using var child = root.OpenChild(root.Entries().Single(), false);
            File.Move(name, name + ".old");
            File.WriteAllBytes(name, other);
            Check(PackageIconFile.ReadStream(child).Bytes!.SequenceEqual(bytes), "bytes come from the same opened file handle");
            Check(PackageIconFile.Read(path, "icon.png").Side == 512, "new lookup sees the new ordinary file");
        }
        private static void ReplacedEntry(DirectoryInfo area, byte[] bytes, byte[] other)
        {
            var path = area.CreateSubdirectory("replace-enumerated-file").FullName;
            var name = Path.Combine(path, "icon.png");
            File.WriteAllBytes(name, bytes);
            var disposed = 0;
            var read = 0;
            var root = new ObservedNode(IconNativeNode.OpenRoot(path), () =>
            { File.Move(name, name + ".old"); File.WriteAllBytes(name, other); }, () => disposed++, () => read++);
            var result = PackageIconFile.ReadOpened(root, "icon.png");
            Check(result.Bytes == null && result.Problem == "The icon file could not be read." && read == 0,
                "replacement identity rejected before reading bytes");
            Check(disposed == 2, "native root and child disposed after identity refusal");
        }
        private static void NoFollow(DirectoryInfo area, byte[] bytes)
        {
            var path = area.CreateSubdirectory("no-follow").FullName;
            var outside = area.CreateSubdirectory("outside").FullName;
            File.WriteAllBytes(Path.Combine(outside, "icon.png"), bytes);
            var name = Path.Combine(path, "icon.png");
            File.WriteAllBytes(name, bytes);
            using var root = IconNativeNode.OpenRoot(path);
            var entry = root.Entries().Single();
            File.Delete(name);
            File.CreateSymbolicLink(name, Path.Combine(outside, "icon.png"));
            Refuses(() => root.OpenChild(entry, false), "native final no-follow open");
            File.Delete(name);
            var folder = Directory.CreateDirectory(Path.Combine(path, "nested"));
            var directoryEntry = root.Entries().Single();
            folder.Delete();
            TomatoCakeLauncherFixture.LinkDirectory(folder.FullName, outside);
            Refuses(() => root.OpenChild(directoryEntry, true), "native directory no-follow open");
            Check(PackageIconFile.Read(folder.FullName, "icon.png").Bytes == null, "root link is not admitted");
            Check(PackageIconFile.Read(folder.FullName + Path.DirectorySeparatorChar, "icon.png").Bytes == null, "root link with trailing separator is not admitted");
            Check(PackageIconFile.Read(Path.Combine(folder.FullName, "."), "icon.png").Bytes == null, "root link with dot spelling is not admitted");
            Directory.Delete(folder.FullName);
            File.WriteAllBytes(name, bytes);
            var file = root.Entries().Single();
            Refuses(() => root.OpenChild(file, true), "native file is not a directory");
        }
        private static void Refuses(Func<IconNativeNode> open, string message)
        {
            try { using var node = open(); }
            catch (IconReadFailure) { return; }
            throw new InvalidOperationException(message);
        }
        private static void Check(bool value, string what) { if (!value) throw new InvalidOperationException(what); }

        // Only scheduling is controlled: enumeration, child opens, metadata and byte reads still use the real adapter.
        private sealed class ObservedNode : IconNativeNode
        {
            private readonly IconNativeNode node;
            private readonly Action beforeOpen, disposed, read;
            internal ObservedNode(IconNativeNode node, Action beforeOpen, Action disposed, Action read)
            { this.node = node; this.beforeOpen = beforeOpen; this.disposed = disposed; this.read = read; }
            internal override IconNodeKind Kind => node.Kind;
            internal override IconFileIdentity Identity => node.Identity;
            public override long Length => node.Length;
            internal override IEnumerable<IconDirectoryEntry> Entries() => node.Entries();
            internal override IconNativeNode OpenChild(IconDirectoryEntry entry, bool directory)
            { beforeOpen(); return new ObservedNode(node.OpenChild(entry, directory), () => { }, disposed, read); }
            public override int Read(byte[] buffer, int offset, int count) { read(); return node.Read(buffer, offset, count); }
            protected override void Dispose(bool disposing) { if (disposing) { disposed(); node.Dispose(); } base.Dispose(disposing); }
        }
    }
}
