using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    internal static class PackageIconVolumeTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var core = Path.Combine(root, "src", "TopiaForge.ModManager.Core");
            var windows = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(core, "PackageIconNative.Windows.cs"))).GetRoot();
            var imports = windows.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(method => method.Modifiers.Any(SyntaxKind.ExternKeyword)).ToArray();
            // Execute the entire production Windows class and shared identity types. Only native entry points are replaced.
            var subject = windows.RemoveNodes(imports, SyntaxRemoveOptions.KeepNoTrivia)!.ToFullString()
                .Replace("internal sealed class WindowsIconNode", "internal sealed partial class WindowsIconNode", StringComparison.Ordinal);
            var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("IconVolumeProbe", new[]
            {
                CSharpSyntaxTree.ParseText(subject),
                CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(core, "PackageIconNative.cs"))),
                CSharpSyntaxTree.ParseText(Scenario),
            }, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var output = new MemoryStream();
            var result = compilation.Emit(output);
            if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics));
            Assembly.Load(output.ToArray()).GetType("TopiaForge.ModManager.Core.VolumeProbe")!.GetMethod("Run")!.Invoke(null, null);
            ReadOnlyNative(root);
            Console.WriteLine("PackageIconVolumeTests passed (filesystem capability, malformed results, inherited volume and read-only native metadata).");
        }

        private static void ReadOnlyNative(string repo)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
            var fixture = Path.Combine(repo, "tests", "fixtures", "package-icons");
            using var root = IconNativeNode.OpenRoot(fixture);
            var identity = root.Identity;
            var name = (string)typeof(WindowsIconNode).GetMethod("FileSystemName", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(root, null)!;
            if (string.IsNullOrEmpty(name)) throw new InvalidOperationException("native filesystem identification is available");
            var entry = root.Entries().Single(value => value.Name == "valid-128.png");
            using var file = root.OpenChild(entry, false);
            if (!entry.Identity.Equals(file.Identity) || identity.Volume != file.Identity.Volume
                || !PackageIconFile.ReadStream(file).Bytes!.SequenceEqual(File.ReadAllBytes(Path.Combine(fixture, entry.Name))))
                throw new InvalidOperationException("read-only native volume and bytes agree");
            Console.WriteLine("Read-only native filesystem identification and icon bytes passed.");
        }

        private const string Scenario = """
            using System;
            using System.Linq;
            using System.Runtime.InteropServices;
            using System.Text;
            namespace TopiaForge.ModManager.Core
            {
                sealed class SafeFileHandle : IDisposable
                {
                    internal readonly IntPtr Value;
                    internal SafeFileHandle(IntPtr value, bool owns) { Value = value; }
                    internal bool IsInvalid => false;
                    internal IntPtr DangerousGetHandle() => Value;
                    internal void DangerousAddRef(ref bool added) { added = true; }
                    internal void DangerousRelease() { }
                    public void Dispose() { }
                }
                static class LinuxIconNode { internal static IconNativeNode Root(string root) => throw new IconReadFailure(); }
                sealed class VolumeFacts
                {
                    internal string Name = "FAT32";
                    internal uint Volume = 3, Status;
                    internal bool Full;
                    internal int FullError = 50, Queries, WideQueries, ReportedCount = -1, ReportedLength = -1;
                }
                internal sealed partial class WindowsIconNode
                {
                    internal static VolumeFacts RootFacts = new(), ChildFacts = new();
                    internal static int ChildOpens;
                    static VolumeFacts Facts(SafeFileHandle h) => h.Value == new IntPtr(1) ? RootFacts : ChildFacts;
                    internal static WindowsIconNode Make() => new(new SafeFileHandle(new IntPtr(1), true));
                    private static SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template) => new(new IntPtr(1), true);
                    private static bool GetFileInformationByHandle(SafeFileHandle h, byte[] info)
                    {
                        BitConverter.GetBytes(Facts(h).Volume).CopyTo(info, 28); info[48] = 9; return true;
                    }
                    private static uint GetFileType(SafeFileHandle h) => 1;
                    private static bool GetFileInformationByHandleEx(SafeFileHandle h, int kind, byte[] info, uint count)
                    {
                        var facts = Facts(h); facts.WideQueries++;
                        if (!facts.Full) { Marshal.SetLastPInvokeError(facts.FullError); return false; }
                        BitConverter.GetBytes((ulong)facts.Volume).CopyTo(info, 0); info[8] = 9; info[16] = 4; return true;
                    }
                    private static uint NtQueryVolumeInformationFile(SafeFileHandle h, out IoStatus status, byte[] info, uint size, int kind)
                    {
                        VolumeProbe.Check(h.Value == new IntPtr(1) || h.Value == new IntPtr(2), "filesystem query uses the admitted handle");
                        VolumeProbe.Check(kind == 5 && size == info.Length, "filesystem attribute query class and bound");
                        var facts = Facts(h); facts.Queries++;
                        var name = Encoding.Unicode.GetBytes(facts.Name);
                        BitConverter.GetBytes(facts.ReportedLength < 0 ? name.Length : facts.ReportedLength).CopyTo(info, 8);
                        Array.Copy(name, 0, info, 12, Math.Min(name.Length, info.Length - 12));
                        status = new IoStatus { Information = (UIntPtr)(uint)(facts.ReportedCount < 0 ? 12 + name.Length : facts.ReportedCount) };
                        return facts.Status;
                    }
                    private static uint NtCreateFile(out IntPtr h, uint access, ref ObjectAttributes attrs, out IoStatus status,
                        IntPtr allocation, uint fileAttrs, uint share, uint disposition, uint options, IntPtr ea, uint eaLength)
                    { ChildOpens++; h = new IntPtr(2); status = default; return 0; }
                    private static uint NtQueryDirectoryFile(SafeFileHandle h, IntPtr evt, IntPtr apc, IntPtr context, out IoStatus status,
                        byte[] bytes, uint length, int kind, byte single, IntPtr name, byte restart) { status = default; return 0x80000006; }
                    private static bool ReadFile(SafeFileHandle h, IntPtr bytes, uint count, out uint read, IntPtr overlapped) { read = 0; return false; }
                }
                public static class VolumeProbe
                {
                    internal static void Check(bool value, string what) { if (!value) throw new Exception(what); }
                    static IconFileIdentity Accept(Func<IconFileIdentity> action, string what)
                    { try { return action(); } catch (IconReadFailure error) { throw new Exception(what, error); } }
                    static void Refuses(Action action, string what)
                    { try { action(); } catch (IconReadFailure) { return; } throw new Exception(what); }
                    static WindowsIconNode Root(VolumeFacts facts)
                    { WindowsIconNode.RootFacts = facts; WindowsIconNode.ChildFacts = new(); WindowsIconNode.ChildOpens = 0; return WindowsIconNode.Make(); }
                    public static void Run()
                    {
                        foreach (var name in new[] { "FAT32", "NTFS", "FAT", "exFAT" })
                        {
                            var facts = new VolumeFacts { Name = name };
                            using var root = Root(facts);
                            var id = Accept(() => root.Identity, "compatible filesystem retains genuine legacy identity: " + name);
                            Check(!id.High.HasValue && facts.Queries == 1, "compatible filesystem retains genuine legacy identity: " + name);
                            _ = root.Identity;
                            Check(facts.Queries == 1, "validated filesystem decision retained on the same handle");
                        }
                        foreach (var name in new[] { "ReFS", "refs", "OtherFS", "", "NTFS\0" })
                        {
                            var facts = new VolumeFacts { Name = name };
                            using var root = Root(facts);
                            Refuses(() => { _ = root.Identity; }, "incompatible or unavailable filesystem refused: " + name);
                            Refuses(() => { _ = root.Identity; }, "failed validation never becomes a trusted decision");
                        }
                        using (var failed = Root(new VolumeFacts { Status = 0xc00000bb }))
                            Refuses(() => { _ = failed.Identity; }, "failed filesystem identification refused");
                        foreach (var facts in new[]
                        {
                            new VolumeFacts { ReportedCount = 11 }, new VolumeFacts { ReportedCount = 129 },
                            new VolumeFacts { ReportedLength = 9 }, new VolumeFacts { ReportedLength = 0 }, new VolumeFacts { ReportedCount = 16 },
                        })
                        {
                            using var root = Root(facts);
                            Refuses(() => { _ = root.Identity; }, "malformed or truncated filesystem identification refused");
                        }
                        using (var denied = Root(new VolumeFacts { FullError = 5 }))
                        {
                            Refuses(() => { _ = denied.Identity; }, "access denial does not allow legacy fallback");
                            Check(WindowsIconNode.RootFacts.Queries == 0, "filesystem gate follows only unsupported full identity");
                        }
                        using (var full = Root(new VolumeFacts { Full = true, Name = "ReFS", Status = 0xc00000bb }))
                            Check(full.Identity.High.HasValue && WindowsIconNode.RootFacts.Queries == 0, "full identity remains independent of legacy compatibility");
                        foreach (var same in new[] { true, false })
                        {
                            using var root = Root(new VolumeFacts());
                            var id = root.Identity;
                            WindowsIconNode.ChildFacts = new VolumeFacts { Volume = same ? 3u : 4u, Name = "", Status = 0xc00000bb };
                            using var child = root.OpenChild(new IconDirectoryEntry(root, "icon.png", id, IconNodeKind.File), false);
                            if (same) Check(Accept(() => child.Identity, "same-volume child inherits the validated decision").Equals(id), "same-volume child inherits the validated decision");
                            else Refuses(() => { _ = child.Identity; }, "different-volume child cannot inherit legacy compatibility");
                            Check(WindowsIconNode.ChildFacts.Queries == 0 && WindowsIconNode.ChildFacts.WideQueries == 0,
                                "inherited decision is used only within its validated volume");
                        }
                        using (var root = Root(new VolumeFacts()))
                        {
                            _ = root.Identity;
                            Refuses(() => { using var child = root.OpenChild(new IconDirectoryEntry(root, "icon.png", new IconFileIdentity(4, 9), IconNodeKind.File), false); },
                                "entry volume must match the validated parent");
                            Check(WindowsIconNode.ChildOpens == 0, "bad ancestry refused before opening a child");
                        }
                        Console.WriteLine("Synthetic native filesystem and volume controls passed.");
                    }
                }
            }
            """;
    }
}
