using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>The production cache against a decoder seam: no Unity runtime or image decoder is invoked.</summary>
    internal static class PackageIconTextureTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var path = Path.Combine(root, "src", "TopiaForge.ModManager", "FrontDoor", "PackageIconTextures.cs");
            var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(p => !Path.GetFileName(p).StartsWith("Unity", StringComparison.Ordinal))
                .Select(p => MetadataReference.CreateFromFile(p)).ToList();
            if (!refs.Any(r => r.FilePath == typeof(PackageIconFile).Assembly.Location)) refs.Add(MetadataReference.CreateFromFile(typeof(PackageIconFile).Assembly.Location));
            var compilation = CSharpCompilation.Create("PackageIconTextureProbe", new[]
            {
                CSharpSyntaxTree.ParseText(File.ReadAllText(path)), CSharpSyntaxTree.ParseText(Scenario),
            }, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var stream = new MemoryStream();
            var result = compilation.Emit(stream);
            if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics));
            var assembly = Assembly.Load(stream.ToArray());
            assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, new object[] { root });
            Console.WriteLine("PackageIconTextureTests passed (decode, dimensions, caching, diagnostics and destruction).");
        }

        private const string Scenario = """
            using System;
            using System.IO;
            using System.Collections.Generic;
            using TopiaForge.ModManager;
            using UnityEngine;
            namespace UnityEngine
            {
                public class Object
                {
                    public static readonly List<Object> Destroyed = new();
                    public static void Destroy(Object value) { if (Destroyed.Contains(value)) throw new Exception("destroyed twice"); Destroyed.Add(value); }
                }
                public enum TextureFormat { RGBA32 }
                public enum TextureWrapMode { Repeat, Clamp }
                public enum FilterMode { Point, Bilinear }
                public enum HideFlags { None, DontSave }
                public sealed class Texture2D : Object
                {
                    public static readonly List<Texture2D> Made = new();
                    public Texture2D(int width, int height, TextureFormat format, bool mipChain)
                    { if (width != 2 || height != 2 || format != TextureFormat.RGBA32 || mipChain) throw new Exception("texture options"); Made.Add(this); }
                    public static bool FailSetup;
                    private TextureWrapMode wrap;
                    public string name = "";
                    public TextureWrapMode wrapMode { get => wrap; set { if (FailSetup) throw new IOException("native setup failure"); wrap = value; } }
                    public FilterMode filterMode; public HideFlags hideFlags;
                    public int width = 128, height = 128;
                }
                public static class ImageConversion
                {
                    public static string Mode = "valid";
                    public static int Calls;
                    public static bool LoadImage(Texture2D texture, byte[] bytes, bool markNonReadable = false)
                    {
                        Calls++;
                        if (!markNonReadable || texture.name != "TopiaForge package icon" || texture.wrapMode != TextureWrapMode.Clamp
                            || texture.filterMode != FilterMode.Bilinear || texture.hideFlags != HideFlags.DontSave) throw new Exception("decode settings");
                        if (Mode == "throw") throw new IOException("private path must not escape");
                        if (Mode == "width") texture.width = 129;
                        if (Mode == "height") texture.height = 129;
                        return Mode != "fail" && bytes.Length != 33;
                    }
                }
            }
            public static class Probe
            {
                public static void Run(string repo)
                {
                    var root = Directory.CreateTempSubdirectory("TopiaForgeTextures-");
                    try
                    {
                        var bytes = File.ReadAllBytes(Path.Combine(repo, "tests", "fixtures", "package-icons", "valid-128.png"));
                        File.WriteAllBytes(Path.Combine(root.FullName, "icon.png"), bytes);
                        File.WriteAllBytes(Path.Combine(root.FullName, "head.png"), bytes[..33]);
                        var lines = new List<string>(); var attempts = 0;
                        var cache = new PackageIconTextures(id => { attempts++; return (root.FullName, id == "none" ? null : id == "head" ? "head.png" : "icon.png"); }, lines.Add);
                        var first = cache.Get("Valid");
                        Check(first != null && ReferenceEquals(first, cache.Get("VALID")) && attempts == 1, "one hit attempt, ignoring case");
                        Check(cache.Get("none") == null && cache.Get("NONE") == null && lines.Count == 0, "undeclared silently cached");
                        Check(cache.Get("head") == null && cache.Get("HEAD") == null && lines.Count == 1, "header-only fails decode once");
                        foreach (var mode in new[] { "fail", "throw", "width", "height" })
                        {
                            ImageConversion.Mode = mode;
                            Check(cache.Get(mode) == null && cache.Get(mode.ToUpperInvariant()) == null, "decode failure cached: " + mode);
                        }
                        Check(lines.Count == 5 && lines.TrueForAll(line => line.StartsWith("Package icon for ", StringComparison.Ordinal)
                            && line.EndsWith(" not shown: The icon could not be decoded.", StringComparison.Ordinal)), "one path-free warning each");
                        Check(UnityEngine.Object.Destroyed.Count == 5, "every rejected texture destroyed");
                        Texture2D.FailSetup = true;
                        var made = Texture2D.Made.Count; var destroyed = UnityEngine.Object.Destroyed.Count;
                        Check(cache.Get("setup") == null && cache.Get("SETUP") == null, "setup failure cached");
                        Check(Texture2D.Made.Count == made + 1 && UnityEngine.Object.Destroyed.Count == destroyed + 1,
                            "setup failure destroys the constructed texture");
                        Check(lines.Count == 6, "setup failure warns once");
                        Texture2D.FailSetup = false;
                        cache.Dispose(); cache.Dispose();
                        Check(UnityEngine.Object.Destroyed.Count == Texture2D.Made.Count, "all textures destroyed exactly once");
                        Check(cache.Get("later") == null && attempts == 8, "disposed cache never creates");
                        using var missing = new PackageIconTextures(_ => null, _ => throw new Exception("unexpected warning"));
                        Check(missing.Get("missing") == null, "absent loaded package");
                        using var throwingLog = new PackageIconTextures(_ => (root.FullName, "head.png"), _ => throw new Exception("bad logger"));
                        Check(throwingLog.Get("head") == null, "logger failure cannot escape");
                    }
                    finally { root.Delete(true); }
                }
                private static void Check(bool value, string what) { if (!value) throw new Exception(what); }
            }
            """;
    }
}
