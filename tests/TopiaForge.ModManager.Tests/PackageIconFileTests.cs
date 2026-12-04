using System;
using System.IO;
using System.Linq;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    internal static class PackageIconFileTests
    {
        internal static void Run()
        {
            var root = Directory.CreateTempSubdirectory("TopiaForgeIconRead-");
            try
            {
                var assets = root.CreateSubdirectory("assets");
                var bytes = File.ReadAllBytes(Path.Combine(Program.FindRepoRoot(), "tests", "fixtures", "package-icons", "valid-128.png"));
                File.WriteAllBytes(Path.Combine(assets.FullName, "icon.png"), bytes);
                var valid = PackageIconFile.Read(root.FullName, "assets/icon.png");
                Check(valid.Declared && valid.Side == 128 && valid.Bytes!.SequenceEqual(bytes) && valid.Problem == null, "valid file");
                foreach (var missing in new string?[] { null, "" })
                {
                    var result = PackageIconFile.Read(root.FullName, missing);
                    Check(!result.Declared && result.Bytes == null && result.Side == 0 && result.Problem == null, "undeclared");
                }
                Problem(root, "assets/missing.png", "The icon file assets/missing.png is missing.");
                Problem(root, "Assets/icon.png", "icon names Assets/icon.png; the file is assets/icon.png. The names must match exactly, letter case and Unicode form included.");
                Problem(root, "assets/Icon.png", "icon names assets/Icon.png; the file is assets/icon.png. The names must match exactly, letter case and Unicode form included.");
                Problem(root, "assets", "icon must be an ordinary file, not a directory or a link, and not reached through one: assets");
                File.WriteAllBytes(Path.Combine(assets.FullName, "e\u0301.png"), bytes);
                Problem(root, "assets/é.png", "icon names assets/é.png; the file is assets/e\u0301.png. The names must match exactly, letter case and Unicode form included.");
                File.WriteAllBytes(Path.Combine(assets.FullName, "straße.png"), bytes);
                Problem(root, "assets/STRASSE.png", "icon names assets/STRASSE.png; the file is assets/straße.png. The names must match exactly, letter case and Unicode form included.");
                File.WriteAllBytes(Path.Combine(assets.FullName, "bad.png"), new byte[33]);
                Problem(root, "assets/bad.png", PackageIcon.Check(new byte[33]).Message);
                var oddNames = root.CreateSubdirectory("odd-names");
                File.WriteAllBytes(Path.Combine(oddNames.FullName, "a\uFFFE.tmp"), Array.Empty<byte>());
                File.WriteAllBytes(Path.Combine(oddNames.FullName, "z.png"), bytes);
                Check(PackageIconFile.Read(oddNames.FullName, "z.png").Bytes?.SequenceEqual(bytes) == true,
                    "an unnormalizable sibling cannot hide an exact icon");
                foreach (var invalid in new[] { "../secret.png", root.FullName, "assets\\icon.png", "assets/../../secret.png", "C:/secret.png", "assets/\nicon.png" })
                    Problem(root, invalid, "The icon file could not be read.");
                var link = Path.Combine(root.FullName, "linked");
                // The same helper exercises a junction on Windows and a symlink elsewhere.
                TomatoCakeLauncherFixture.LinkDirectory(link, assets.FullName);
                Problem(root, "linked/icon.png", "icon must be an ordinary file, not a directory or a link, and not reached through one: linked/icon.png");
                Directory.Delete(link);
                var fileLink = Path.Combine(assets.FullName, "linked.png");
                File.CreateSymbolicLink(fileLink, Path.Combine(assets.FullName, "icon.png"));
                Problem(root, "assets/linked.png", "icon must be an ordinary file, not a directory or a link, and not reached through one: assets/linked.png");
                File.Delete(fileLink);
                using var oversize = new Probe(bytes, PackageIcon.MaxBytes + 1);
                var tooLarge = PackageIconFile.ReadStream(oversize);
                Check(tooLarge.Bytes == null && tooLarge.Problem == PackageIcon.CheckHeader(PackageIcon.MaxBytes + 1, bytes.AsSpan(0, 33)).Message
                    && oversize.ReadCount == 33, "oversize never reads beyond the header");
                foreach (var difference in new[] { -1, 1 })
                {
                    using var changing = new Probe(bytes, bytes.Length, difference);
                    Check(PackageIconFile.ReadStream(changing).Problem == "The icon file could not be read.", "changed length " + difference);
                }
                using var shortRead = new Probe(bytes.Take(40).ToArray(), bytes.Length);
                Check(PackageIconFile.ReadStream(shortRead).Problem == "The icon file could not be read.", "truncation during read");
                using var trailing = new Probe(bytes.Concat(new byte[] { 1 }).ToArray(), bytes.Length);
                Check(PackageIconFile.ReadStream(trailing).Problem == "The icon file could not be read.", "extra byte despite unchanged length");
                using var growingHeader = new GrowingHeader(bytes);
                Check(PackageIconFile.ReadStream(growingHeader).Problem == "The icon file could not be read."
                    && growingHeader.Position == 8, "growth during a short header is unreadable, without reading the body");
                Console.WriteLine("PackageIconFileTests passed (names, links, bounded reads, changing length and diagnostics).");
            }
            finally { root.Delete(recursive: true); }
        }
        private static void Problem(DirectoryInfo root, string path, string expected)
        {
            var result = PackageIconFile.Read(root.FullName, path);
            Check(result.Declared && result.Bytes == null && result.Side == 0 && result.Problem == expected, "refusal: " + expected);
            Check(!result.Problem!.Contains(root.FullName, StringComparison.Ordinal) && !result.Problem.Contains("C:/", StringComparison.Ordinal), "no absolute path");
        }
        private static void Check(bool value, string what) { if (!value) throw new InvalidOperationException(what); }
        private sealed class Probe(byte[] bytes, long length, int difference = 0) : MemoryStream(bytes)
        {
            internal int ReadCount;
            public override long Length => length + (Position >= 33 ? difference : 0);
            public override int Read(byte[] buffer, int offset, int count)
            {
                var read = base.Read(buffer, offset, Math.Min(7, count));
                ReadCount += read;
                return read;
            }
        }
        private sealed class GrowingHeader(byte[] bytes) : MemoryStream(bytes)
        {
            public override long Length => Position == 0 ? 8 : base.Length;
        }
    }
}
