using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The package icon contract. The shared cases also run in <c>packages/launcher_domain/test/package_icon_test.dart</c>,
    /// so the launcher and the game give the same answer for every icon. Every first-party icon must meet the contract.
    /// </summary>
    internal static class PackageIconTests
    {
        public static void Run(string root)
        {
            var fixtures = Path.Combine(root, "tests", "fixtures", "package-icons");
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixtures, "cases.json")));
            var cases = document.RootElement.GetProperty("cases").EnumerateArray().ToList();
            ContractMatchesTheSharedCases(document.RootElement);
            RunSharedCases(fixtures, cases);
            WholeFileAndHeaderAgree(fixtures, cases);
            RefusesAHeaderThatDoesNotMatchItsLength(fixtures);
            var firstParty = FirstPartyIconsMeetTheContract(root);
            TheFirstPartyCheckCatchesBadIcons(fixtures);
            Console.WriteLine("PackageIconTests passed (" + cases.Count + " shared cases, " + firstParty
                + " first-party icons).");
        }

        /// <summary>
        /// Every first-party manifest that declares an <c>icon</c> must name a file in its own mod folder that meets the
        /// contract. First-party mods carry no icons yet, so this passes with none and fails on the first bad one.
        /// </summary>
        internal static int FirstPartyIconsMeetTheContract(string root) => AssertIconsMeetTheContract(
            Directory.GetFiles(Path.Combine(root, "mods"), "topiaforge.mod.json", SearchOption.AllDirectories)
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                    && !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)));

        private static int AssertIconsMeetTheContract(IEnumerable<string> manifestPaths)
        {
            var icons = 0;
            foreach (var manifestPath in manifestPaths.OrderBy(path => path, StringComparer.Ordinal))
            {
                var manifest = ModManifestJson.LoadFile(manifestPath);
                if (string.IsNullOrEmpty(manifest.Icon)) continue;
                var folder = Path.GetFullPath(Path.GetDirectoryName(manifestPath)!);
                var path = Path.GetFullPath(Path.Combine(folder, manifest.Icon.Replace('/', Path.DirectorySeparatorChar)));
                Assert(path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal),
                    manifest.Id + ": the icon " + manifest.Icon + " must be inside the mod folder");
                Assert(File.Exists(path), manifest.Id + ": " + PackageIcon.MissingMessage(manifest.Icon));
                Assert((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0,
                    manifest.Id + ": the icon " + manifest.Icon + " must be an ordinary file, not a link");
                var check = CheckFile(path);
                Assert(check.IsValid, manifest.Id + ": " + check.Message);
                icons++;
            }

            return icons;
        }

        /// <summary>The first-party check fails on a missing icon and on one that breaks the contract.</summary>
        private static void TheFirstPartyCheckCatchesBadIcons(string fixtures)
        {
            var owned = Directory.CreateTempSubdirectory("TopiaForgePackageIcons-");
            try
            {
                string Mod(string name, string? iconFixture)
                {
                    var folder = owned.CreateSubdirectory(name);
                    File.WriteAllText(Path.Combine(folder.FullName, "topiaforge.mod.json"), ManifestJson(name));
                    if (iconFixture != null)
                    {
                        File.Copy(Path.Combine(fixtures, iconFixture),
                            Path.Combine(folder.CreateSubdirectory("assets").FullName, "icon.png"));
                    }

                    return Path.Combine(folder.FullName, "topiaforge.mod.json");
                }

                var good = Mod("example.good-icon", "valid-128.png");
                Assert(AssertIconsMeetTheContract(new[] { good }) == 1, "a valid icon must pass");
                Fails(() => AssertIconsMeetTheContract(new[] { good, Mod("example.square", "not-square-300x200.png") }),
                    "example.square: The icon must be square; it is 300 × 200.");
                Fails(() => AssertIconsMeetTheContract(new[] { Mod("example.missing", null) }),
                    "example.missing: The icon file assets/icon.png is missing.");
            }
            finally
            {
                try { owned.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private static void ContractMatchesTheSharedCases(JsonElement document)
        {
            var contract = document.GetProperty("contract");
            Assert(PackageIcon.ConventionalPath == contract.GetProperty("conventionalPath").GetString(), "conventional path");
            Assert(PackageIcon.MinSide == contract.GetProperty("minSide").GetInt32(), "smallest side");
            Assert(PackageIcon.MaxSide == contract.GetProperty("maxSide").GetInt32(), "largest side");
            Assert(PackageIcon.MaxBytes == contract.GetProperty("maxBytes").GetInt32(), "largest file");
            Assert(PackageIcon.HeaderLength == contract.GetProperty("headerLength").GetInt32(), "header length");
            var missing = document.GetProperty("missing");
            Assert(PackageIcon.MissingMessage(missing.GetProperty("path").GetString()!)
                    == missing.GetProperty("message").GetString(),
                "missing message");
        }

        private static void RunSharedCases(string fixtures, IReadOnlyList<JsonElement> cases)
        {
            Assert(cases.Count > 0, "an empty fixture asserts nothing");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var problems = new HashSet<string>(StringComparer.Ordinal);
            foreach (var testCase in cases)
            {
                var id = testCase.GetProperty("id").GetString()!;
                Assert(ids.Add(id), "shared case ids must be unique: " + id);
                var expect = testCase.GetProperty("expect");
                var check = testCase.TryGetProperty("file", out var file)
                    ? PackageIcon.Check(File.ReadAllBytes(Path.Combine(fixtures, file.GetString()!)))
                    : PackageIcon.CheckHeader(testCase.GetProperty("length").GetInt64(),
                        Convert.FromHexString(testCase.GetProperty("headerHex").GetString()!));
                if (expect.TryGetProperty("valid", out var valid) && valid.GetBoolean())
                {
                    Assert(check.IsValid && check.Problem == PackageIconProblem.None && check.Message.Length == 0,
                        id + ": must be valid, got " + check.Message);
                }
                else
                {
                    var problem = expect.GetProperty("problem").GetString()!;
                    problems.Add(problem);
                    Assert(!check.IsValid && PackageIcon.WireName(check.Problem) == problem,
                        id + ": problem " + PackageIcon.WireName(check.Problem) + ", expected " + problem);
                    Assert(check.Message == expect.GetProperty("message").GetString(), id + ": message " + check.Message);
                }

                Assert(check.Width == Optional(expect, "width") && check.Height == Optional(expect, "height"),
                    id + ": size " + check.Width + " × " + check.Height);
            }

            foreach (PackageIconProblem problem in Enum.GetValues(typeof(PackageIconProblem)))
            {
                Assert(problem == PackageIconProblem.None || problems.Contains(PackageIcon.WireName(problem)),
                    "the shared cases must cover " + problem);
            }
        }

        private static void WholeFileAndHeaderAgree(string fixtures, IReadOnlyList<JsonElement> cases)
        {
            foreach (var testCase in cases.Where(item => item.TryGetProperty("file", out _)))
            {
                var path = Path.Combine(fixtures, testCase.GetProperty("file").GetString()!);
                var whole = PackageIcon.Check(File.ReadAllBytes(path));
                var header = CheckFile(path);
                Assert(whole.Problem == header.Problem && whole.Message == header.Message,
                    testCase.GetProperty("id").GetString() + ": the whole file and its header disagree");
            }
        }

        private static void RefusesAHeaderThatDoesNotMatchItsLength(string fixtures)
        {
            var bytes = File.ReadAllBytes(Path.Combine(fixtures, "valid-128.png"));
            foreach (var (length, header) in new[]
            {
                ((long)bytes.Length, bytes.AsSpan(0, 32).ToArray()),
                (10L, bytes),
                (-1L, Array.Empty<byte>()),
            })
            {
                try
                {
                    PackageIcon.CheckHeader(length, header);
                    throw new InvalidOperationException("a " + header.Length + "-byte header for " + length
                        + " bytes must be refused");
                }
                catch (ArgumentException)
                {
                }
            }
        }

        /// <summary>Reads only a file's length and its header, the way a host avoids reading a large file.</summary>
        private static PackageIconCheck CheckFile(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var header = new byte[(int)Math.Min(stream.Length, PackageIcon.HeaderLength)];
            stream.ReadExactly(header);
            return PackageIcon.CheckHeader(stream.Length, header);
        }

        private static void Fails(Action action, string message)
        {
            try
            {
                action();
            }
            catch (InvalidOperationException error) when (error.Message == message)
            {
                return;
            }

            throw new InvalidOperationException("expected the failure: " + message);
        }

        private static long? Optional(JsonElement expect, string property) =>
            expect.TryGetProperty(property, out var value) ? value.GetInt64() : null;

        private static string ManifestJson(string id) =>
            "{\"schemaVersion\":6,\"name\":\"" + id + "\",\"displayName\":\"Example\",\"version\":\"1.0.0\"," +
            "\"author\":{\"name\":\"TopiaForge Tests\"},\"entryAssembly\":\"Example.dll\",\"entryType\":\"Example.Mod\"," +
            "\"supportedGameVersionRange\":\"*\",\"supportedLoaderVersionRange\":\"*\",\"supportedSdkVersionRange\":\"*\"," +
            "\"icon\":\"assets/icon.png\"}";

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
