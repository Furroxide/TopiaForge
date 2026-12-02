using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiThemePackageVersionTests
    {
        internal static void Run()
        {
            PackAndAdmit("foundation", "", UiWireCodec.FoundationContractVersion, UiKitRelease.K1);
            PackAndAdmit("controls", ""","components":{"statBar":{"radius":"pill","border":"standard","shadow":"none"}}""",
                UiWireCodec.ControlsContractVersion, UiKitRelease.K2);
            PackAndAdmit("palette", ""","identities":[]""", UiWireCodec.IdentityContractVersion, UiKitRelease.K3);
            PackAndAdmit("component", ""","components":{"log":{"radius":"small","border":"none","shadow":"none"}}""",
                UiWireCodec.IdentityContractVersion, UiKitRelease.K3);
            PackAndAdmit("motion", ""","styles":[{"id":"wave","target":"stinger","radius":"card","enter":"pop"}]""",
                UiWireCodec.PolishContractVersion, UiKitRelease.K4);
            GalleryPublishesAnIndependentSurvivalPalette();
        }

        private static void PackAndAdmit(string id, string fields, int contract, string requiredLoader)
        {
            using var stage = new Stage(id, fields);
            var earlierRange = ">=" + UiKitRelease.K1;
            var needsHigherFloor = !VersionUtil.IsAtLeast(UiKitRelease.K1, requiredLoader);
            var expectedError = "ui.themes[1].definition needs TopiaForge " + requiredLoader +
                " or newer. Raise supportedLoaderVersionRange.";

            if (needsHigherFloor)
            {
                stage.WriteManifest(earlierRange);
                var originalManifest = File.ReadAllBytes(stage.ManifestPath);
                var originalTheme = File.ReadAllBytes(stage.ThemePath);
                var refused = UiThemePackage.Prepare(stage.Root, ModManifestJson.LoadFile(stage.ManifestPath));
                Check(refused.Count == 1 && refused[0] == expectedError,
                    "Packing must reject the declared loader range for " + id + " below its exact release floor.");
                Check(File.ReadAllBytes(stage.ManifestPath).AsSpan().SequenceEqual(originalManifest) &&
                    File.ReadAllBytes(stage.ThemePath).AsSpan().SequenceEqual(originalTheme),
                    "A rejected catalogue leaves its input bytes intact.");
            }

            var exactRange = ">=" + requiredLoader;
            stage.WriteManifest(exactRange);
            var prepared = UiThemePackage.Prepare(stage.Root, ModManifestJson.LoadFile(stage.ManifestPath));
            Check(prepared.Count == 0, "The theme packs at its exact loader floor. " + string.Join(" ", prepared));
            var manifest = ModManifestJson.LoadFile(stage.ManifestPath);
            var packagedThemeSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(stage.ThemePath))).ToLowerInvariant();
            Check(manifest.SupportedLoaderVersionRange == exactRange && manifest.Ui?.Themes[1].Sha256 == packagedThemeSha,
                "The packer preserves the declared floor and pins the actual definition bytes.");
            var admitted = UiThemePackage.Read(stage.Root, manifest);
            Check(admitted.Succeeded && admitted.Value!.DefaultId == "baseline" &&
                admitted.Value.TryGet(id, out var theme) && theme.MinimumWireVersion == contract,
                "Admission retains the default selection and resolves the prepared theme's expected contract version.");

            if (needsHigherFloor)
            {
                manifest.SupportedLoaderVersionRange = earlierRange;
                File.WriteAllText(stage.ManifestPath, JsonUtil.Serialize(manifest));
                var refused = UiThemePackage.Read(stage.Root, ModManifestJson.LoadFile(stage.ManifestPath));
                Check(refused.ErrorCode == ModErrorCode.InvalidArgument && refused.ErrorMessage == expectedError,
                    "Admission must reject the declared loader range for " + id + " below its exact release floor.");
            }
        }

        private static void GalleryPublishesAnIndependentSurvivalPalette()
        {
            const string original = "survival";
            const string variant = "survival-identities";
            var root = Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery");
            var catalogue = ModManifestJson.LoadFile(Path.Combine(root, "topiaforge.mod.json")).Ui ??
                throw new InvalidOperationException("Expected the Gallery UI catalogue.");
            var originalEntry = catalogue.Themes.Single(entry => entry.Id == original);
            var variantEntry = catalogue.Themes.Single(entry => entry.Id == variant);
            Check(originalEntry.Definition == "ui/themes/survival.json" &&
                variantEntry.Definition == "ui/themes/survival-identities.json" && catalogue.Default == null,
                "Gallery registers both Survival definitions independently and keeps the existing default selection.");
            var originalBytes = File.ReadAllBytes(Path.Combine(root, originalEntry.Definition));

            var variantBytes = File.ReadAllBytes(Path.Combine(root, variantEntry.Definition));
            using var earlierJson = JsonDocument.Parse(originalBytes);
            using var variantJson = JsonDocument.Parse(variantBytes);
            var earlierFields = earlierJson.RootElement.EnumerateObject()
                .Where(field => field.Name != "id").ToArray();
            Check(variantJson.RootElement.EnumerateObject().Count() == earlierFields.Length + 2 &&
                earlierFields.All(field => JsonElement.DeepEquals(field.Value, variantJson.RootElement.GetProperty(field.Name))),
                "The identity variant inherits the complete Survival theme definition.");
            var legacy = UiThemePackParser.Parse(originalBytes, expectedId: original);
            var themed = UiThemePackParser.Parse(variantBytes, expectedId: variant);
            Check(legacy.Value?.MinimumWireVersion == UiWireCodec.PolishContractVersion && themed.Succeeded &&
                themed.Value!.MinimumWireVersion == UiWireCodec.PolishContractVersion && themed.Value.Identities.Pairs.Count == 6,
                "Both Gallery Survival palettes carry the same K4 wave cue. " + themed.ErrorMessage);
            Check(legacy.Value!.FindSound("wave.start")?.Label == "horn" && themed.Value!.FindSound("wave.start")?.Label == "horn",
                "Both the original and independent identity theme declare the real wave-start sound.");
            var weak = themed.Value!.Identities.WeakPairs;
            Check(weak.Count == 1 && weak[0].FirstId == "mist" && weak[0].SecondId == "violet" &&
                Math.Abs(weak[0].Deuteranopia - 6.1663d) < 0.00005d,
                "The Gallery sample reports the passing Mist/Violet deuteranopia weak pair.");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class Stage : IDisposable
        {
            private readonly string id;
            private readonly string definition;

            internal Stage(string id, string fields)
            {
                this.id = id;
                definition = "ui/themes/" + id + ".json";
                Root = Directory.CreateTempSubdirectory("tf-ui-theme-floor-").FullName;
                var directory = Path.Combine(Root, "ui", "themes");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "baseline.json"), """{"schema":1,"id":"baseline"}""");
                File.WriteAllText(ThemePath, "{\"schema\":1,\"id\":\"" + id + "\"" + fields + "}");
            }

            internal string Root { get; }
            internal string ManifestPath => Path.Combine(Root, "topiaforge.mod.json");
            internal string ThemePath => Path.Combine(Root, definition);

            internal void WriteManifest(string range)
            {
                var manifest = new ModManifest
                {
                    SchemaVersion = ModManifest.CurrentSchemaVersion,
                    Id = "example.theme-floor",
                    Name = "Theme floor fixture",
                    Version = "1.0.0",
                    SupportedLoaderVersionRange = range,
                    Ui = new ModUiCatalogue
                    {
                        Schema = 1,
                        Default = "baseline",
                        Themes = new List<ModUiCatalogueEntry>
                        {
                            new ModUiCatalogueEntry { Id = "baseline", Definition = "ui/themes/baseline.json" },
                            new ModUiCatalogueEntry { Id = id, Definition = definition },
                        },
                    },
                };
                File.WriteAllText(ManifestPath, JsonUtil.Serialize(manifest));
            }

            public void Dispose() => Directory.Delete(Root, recursive: true);
        }
    }
}
