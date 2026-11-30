using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The <c>nativeModes</c> manifest field and the profile decision built from it. The shared cases also run in
    /// <c>packages/launcher_domain/test/native_modes_test.dart</c>, so the launcher and the game decide alike.
    /// </summary>
    internal static class NativeModesPolicyTests
    {
        private const string FirstPartyCaseId = "first-party-release-profile";

        public static void Run(string root)
        {
            DeclaredValuesRoundTrip();
            OmittedValueStaysAbsent();
            WrongJsonTypesAreRefusedBeforeBinding();
            UnknownValuesFailValidation();
            var cases = ReadCases(root);
            RunSharedCases(cases);
            FirstPartyManifestsMatchTheSharedCase(root, cases);
            TemplatesDeclareTheirDefaults(root);
            Console.WriteLine("NativeModesPolicyTests passed (" + cases.Count + " shared cases).");
        }

        /// <summary>
        /// A scaffolded mod starts with the right value: gameplay changes Robotopia's own modes, a framework service and a
        /// UI window do not, and every other template, the asset one included, leaves the value to the cautious inference.
        /// </summary>
        private static void TemplatesDeclareTheirDefaults(string root)
        {
            var expected = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["gameplay"] = "modified",
                ["service"] = "unaffected",
                ["ui"] = "unaffected",
            };
            foreach (var templateFile in Directory.GetFiles(Path.Combine(root, "templates", "mod"), "template.json", SearchOption.AllDirectories))
            {
                var id = Path.GetFileName(Path.GetDirectoryName(templateFile)!)!;
                using var document = JsonDocument.Parse(File.ReadAllText(templateFile));
                var defaults = document.RootElement.GetProperty("manifestDefaults");
                var declared = defaults.TryGetProperty("nativeModes", out var value) ? value.GetString() : null;
                expected.TryGetValue(id, out var want);
                Assert(declared == want, "template " + id + " declares nativeModes " + (declared ?? "nothing") + ", expected "
                    + (want ?? "nothing"));
            }
        }

        private static void DeclaredValuesRoundTrip()
        {
            foreach (var (value, effect) in new[]
            {
                ("unaffected", NativeModesEffect.Unaffected),
                ("modified", NativeModesEffect.Modified),
                ("unsupported", NativeModesEffect.Unsupported),
            })
            {
                var manifest = ModManifestJson.Deserialize(ManifestJson(",\"nativeModes\":\"" + value + "\""));
                Assert(manifest.NativeModes == value, value + " must be read as written");
                Assert(ManifestValidator.Validate(manifest).Count == 0, value + " must validate");
                var package = NativeModesPolicy.Of(manifest);
                Assert(package.Effect == effect && package.Source == NativeModesSource.Declared,
                    value + " must resolve as declared");
                Assert(NativeModesPolicy.WireName(effect) == value, value + " must keep its wire name");
                var written = JsonUtil.SerializeBounded(manifest);
                Assert(written.Contains("\"nativeModes\":\"" + value + "\""), value + " must be written back");
            }
        }

        private static void OmittedValueStaysAbsent()
        {
            var manifest = ModManifestJson.Deserialize(ManifestJson(string.Empty));
            Assert(manifest.NativeModes == null, "an omitted value must stay absent");
            Assert(ManifestValidator.Validate(manifest).Count == 0, "an omitted value must validate");
            Assert(!JsonUtil.SerializeBounded(manifest).Contains("nativeModes"), "an omitted value must not be written");
            Assert(NativeModesPolicy.Of(manifest).IsInferred, "an omitted value must be inferred");
        }

        private static void WrongJsonTypesAreRefusedBeforeBinding()
        {
            foreach (var raw in new[] { "5", "null", "true", "[\"modified\"]", "{\"value\":\"modified\"}" })
            {
                try
                {
                    ModManifestJson.Deserialize(ManifestJson(",\"nativeModes\":" + raw));
                    throw new InvalidOperationException("nativeModes " + raw + " must be refused");
                }
                catch (InvalidDataException error)
                {
                    Assert(error.Message == "Manifest field 'nativeModes' must be a string.",
                        "nativeModes " + raw + " must name the field and the expected type, got: " + error.Message);
                }
            }
        }

        private static void UnknownValuesFailValidation()
        {
            foreach (var value in new[] { string.Empty, "sometimes", "Modified", " modified" })
            {
                var manifest = ModManifestJson.Deserialize(ManifestJson(",\"nativeModes\":" + JsonSerializer.Serialize(value)));
                var errors = ManifestValidator.Validate(manifest);
                Assert(errors.Count(error => error == NativeModesPolicy.InvalidValueMessage) == 1,
                    "'" + value + "' must fail validation once, got: " + string.Join(" | ", errors));
                Assert(JsonUtil.SerializeBounded(manifest).Contains("\"nativeModes\":" + JsonSerializer.Serialize(value)),
                    "'" + value + "' must be written back as declared, not dropped as an omission");
            }
        }

        private static void RunSharedCases(IReadOnlyList<JsonElement> cases)
        {
            Assert(cases.Count > 0, "an empty fixture asserts nothing");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var testCase in cases)
            {
                var id = testCase.GetProperty("id").GetString()!;
                Assert(ids.Add(id), "shared case ids must be unique: " + id);
                var manifests = testCase.GetProperty("packages").EnumerateArray().Select(ManifestFor).ToList();
                var decision = NativeModesPolicy.Resolve(manifests);
                var expect = testCase.GetProperty("expect");

                Assert(NativeModesPolicy.WireName(decision.Effect) == expect.GetProperty("effect").GetString(),
                    id + ": effect " + NativeModesPolicy.WireName(decision.Effect));
                var expectedReasons = expect.GetProperty("reasons").EnumerateArray().Select(item => item.GetString()).ToList();
                Assert(decision.Reasons.Select(package => package.PackageId).SequenceEqual(expectedReasons),
                    id + ": reasons " + string.Join(", ", decision.Reasons.Select(package => package.PackageId)));
                var expectedPackages = expect.GetProperty("packages").EnumerateArray()
                    .Select(item => item.GetProperty("name").GetString() + "=" + item.GetProperty("effect").GetString()
                        + "/" + item.GetProperty("source").GetString())
                    .ToList();
                var actualPackages = decision.Packages
                    .Select(package => package.PackageId + "=" + NativeModesPolicy.WireName(package.Effect)
                        + "/" + NativeModesPolicy.WireName(package.Source))
                    .ToList();
                Assert(actualPackages.SequenceEqual(expectedPackages), id + ": packages " + string.Join(", ", actualPackages));
                Assert(decision.AllowsNativeModes == (decision.Effect != NativeModesEffect.Unsupported),
                    id + ": only an unsupported profile turns the modes off");
            }

            Assert(NativeModesDecision.None.Effect == NativeModesEffect.Unaffected
                    && NativeModesDecision.None.Reasons.Count == 0 && NativeModesDecision.None.AllowsNativeModes,
                "no packages must leave the modes as normal");
        }

        /// <summary>
        /// The shared first-party case describes the shipped manifests. Reading the real files keeps the two from
        /// drifting apart, so the decision the launcher and the game show matches what the release actually loads.
        /// </summary>
        private static void FirstPartyManifestsMatchTheSharedCase(string root, IReadOnlyList<JsonElement> cases)
        {
            var firstParty = cases.Single(item => item.GetProperty("id").GetString() == FirstPartyCaseId);
            var specs = firstParty.GetProperty("packages").EnumerateArray()
                .ToDictionary(spec => spec.GetProperty("name").GetString()!, StringComparer.Ordinal);
            var shipped = Directory.GetFiles(Path.Combine(root, "mods"), "topiaforge.mod.json", SearchOption.AllDirectories)
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                    && !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                .Select(ModManifestJson.LoadFile)
                .Where(manifest => !string.Equals(manifest.Category, "DevTool", StringComparison.Ordinal))
                .ToList();
            Assert(shipped.Count == specs.Count,
                "the first-party case must list every release package: " + shipped.Count + " shipped, " + specs.Count + " listed");
            foreach (var manifest in shipped)
            {
                Assert(specs.TryGetValue(manifest.Id, out var spec), manifest.Id + " is missing from the first-party case");
                Assert(spec.GetProperty("displayName").GetString() == manifest.Name, manifest.Id + ": display name");
                Assert(Optional(spec, "nativeModes") == manifest.NativeModes, manifest.Id + ": declared nativeModes");
                Assert(Optional(spec, "multiplayerMode") == manifest.Multiplayer?.Mode, manifest.Id + ": multiplayer mode");
                var hasContributions = spec.TryGetProperty("contributions", out var contributions) && contributions.GetBoolean();
                var shippedContributions = manifest.Contributions != null
                    && (manifest.Contributions.Worlds.Count + manifest.Contributions.Gamemodes.Count
                        + manifest.Contributions.LaunchTargets.Count) > 0;
                Assert(hasContributions == shippedContributions, manifest.Id + ": contributions");
                Assert(!ManifestValidator.Validate(manifest).Contains(NativeModesPolicy.InvalidValueMessage),
                    manifest.Id + " must declare a valid nativeModes value");
            }

            var decision = NativeModesPolicy.Resolve(shipped);
            Assert(decision.Effect == NativeModesEffect.Modified
                    && decision.Reasons.Select(package => package.PackageId).SequenceEqual(new[]
                    {
                        "io.github.furroxide.topiaforge.gravitygun",
                        "io.github.furroxide.topiaforge.opposite-day",
                    }),
                "only Gravity Gun and Opposite Day may change Robotopia's own modes in the release profile");
        }

        private static ModManifest ManifestFor(JsonElement spec)
        {
            var name = spec.GetProperty("name").GetString()!;
            var manifest = new ModManifest
            {
                SchemaVersion = 6,
                Id = name,
                Name = spec.GetProperty("displayName").GetString()!,
                Version = "1.0.0",
                NativeModes = Optional(spec, "nativeModes"),
            };
            var mode = Optional(spec, "multiplayerMode");
            if (mode != null)
            {
                manifest.Multiplayer = new ModMultiplayerMetadata { Mode = mode };
            }

            if (spec.TryGetProperty("contributions", out var contributions) && contributions.GetBoolean())
            {
                manifest.Contributions = new ModContributions();
                manifest.Contributions.Worlds.Add(new ModWorldDeclaration { Id = name + ".world" });
            }

            return manifest;
        }

        private static IReadOnlyList<JsonElement> ReadCases(string root)
        {
            var path = Path.Combine(root, "tests", "fixtures", "native-modes", "cases.json");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.GetProperty("cases").EnumerateArray().Select(item => item.Clone()).ToList();
        }

        private static string? Optional(JsonElement spec, string property) =>
            spec.TryGetProperty(property, out var value) ? value.GetString() : null;

        private static string ManifestJson(string additionalFields) =>
            "{\"schemaVersion\":6,\"name\":\"example.native-modes\",\"displayName\":\"Example\",\"version\":\"1.0.0\"," +
            "\"author\":{\"name\":\"TopiaForge Tests\"},\"entryAssembly\":\"Example.dll\",\"entryType\":\"Example.Mod\"," +
            "\"supportedGameVersionRange\":\"*\",\"supportedLoaderVersionRange\":\"*\",\"supportedSdkVersionRange\":\"*\"" +
            additionalFields + "}";

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
