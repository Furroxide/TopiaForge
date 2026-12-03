using System;
using System.IO;
using System.Linq;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiSoundPackageTests
    {
        internal static void Run()
        {
            var repoRoot = Program.FindRepoRoot();
            CheckPackage(Path.Combine(repoRoot, "mods", "TopiaForge.UiGallery"), "gallery-sounds", "switch.click", "soft click", "switch-click");
            CheckPackage(Path.Combine(repoRoot, "mods", "TopiaForge.Zombies"), "survival", "wave.start", "horn", "horn");
            Console.WriteLine("The shipped Gallery and Zombies bundles passed package preparation, clip receipts and exact license admission.");
        }

        private static void CheckPackage(string source, string packId, string soundId, string label, string asset)
        {
            const string manifestName = "topiaforge.mod.json";
            var stage = Directory.CreateTempSubdirectory("tf-kit-sound-");
            try
            {
                foreach (var name in new[] { "ui", "LICENSES" })
                    foreach (var file in Directory.EnumerateFiles(Path.Combine(source, name), "*", SearchOption.AllDirectories))
                    {
                        var target = Path.Combine(stage.FullName, Path.GetRelativePath(source, file));
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(file, target);
                    }

                var manifestPath = Path.Combine(stage.FullName, manifestName);
                File.Copy(Path.Combine(source, manifestName), manifestPath);
                var original = ModManifestJson.LoadFile(manifestPath);
                var earlier = ModManifestJson.LoadFile(manifestPath);
                earlier.SupportedLoaderVersionRange = ">=0.1.0";
                var earlyProblems = UiThemePackage.Prepare(stage.FullName, earlier);
                Check(earlyProblems.Count == 1 && earlyProblems[0].Contains("needs TopiaForge " + UiKitRelease.K4, StringComparison.Ordinal),
                    "The actual audio pack cannot be admitted below K4.");

                var problems = UiThemePackage.Prepare(stage.FullName, original);
                Check(problems.Count == 0, "The shipped " + packId + " catalogue packs. " + string.Join(" ", problems));
                var packaged = ModManifestJson.LoadFile(manifestPath);
                var admitted = UiThemePackage.Read(stage.FullName, packaged).Value!;
                Check(admitted.TryGet(packId, out var theme) && theme.MinimumWireVersion == UiWireCodec.PolishContractVersion &&
                    theme.FindSound(soundId)?.Label == label,
                    "The shipped descriptor retains its exact accessible label.");
                var entry = theme.FindSound(soundId)!;
                Check(entry.AssetName == asset && admitted.TryGetBundle(entry, out var bundle) &&
                    bundle.Receipt.TryGetSound(asset, out var facts) && facts.Clip.SampleCount > 0 &&
                    facts.LicenseSha256.Length == 64,
                    "The shipped cue binds typed native clip and license metadata.");

                File.AppendAllText(Path.Combine(stage.FullName, entry.LicensePath), "Fixture alteration");
                var tampered = UiThemePackage.Read(stage.FullName, packaged);
                Check(!tampered.Succeeded && tampered.ErrorMessage.Contains("license", StringComparison.OrdinalIgnoreCase),
                    "The exact bundled sound's license receipt refuses changed bytes.");
            }
            finally
            {
                stage.Delete(recursive: true);
            }
        }

        private static void Check(bool valid, string reason)
        {
            if (!valid) throw new InvalidOperationException(reason);
        }
    }
}
