using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TopiaForge.GameCompat;

namespace TopiaForge.GameCompat.Extractor
{
    internal static class ManifestLoader
    {
        public const string BaselineRelativePath = "baselines/gamecode.surface.baseline.json";
        private const int MaxManifestBytes = 1024 * 1024;
        private const int MaxManifestFiles = 256;

        public static List<(BindingManifest manifest, string path)> LoadAll(string repoRoot)
        {
            var result = new List<(BindingManifest, string)>();
            var dir = Path.Combine(repoRoot, "bindings");
            if (!Directory.Exists(dir))
            {
                return result;
            }

            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("The GameCompat bindings directory must not be a symbolic link: " + dir);
            }

            var files = Directory.GetFiles(dir, "*.gamebindings.json")
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();
            if (files.Count > MaxManifestFiles)
            {
                throw new InvalidDataException(
                    "The GameCompat binding set exceeds the " + MaxManifestFiles + " file safety limit.");
            }

            foreach (var file in files)
            {
                var json = ExtractorFileIo.ReadStableUtf8(
                    file,
                    MaxManifestBytes,
                    "GameCompat binding manifest");
                result.Add((BindingManifest.Parse(json), file));
            }

            return result;
        }

        public static IReadOnlyList<BindingManifest> Manifests(string repoRoot) =>
            LoadAll(repoRoot).Select(x => x.manifest).ToList();

        public static string? FindDataRoot() =>
            FindDataRoot(AppContext.BaseDirectory, Directory.GetCurrentDirectory());

        internal static string? FindDataRoot(string executableDirectory, string workingDirectory)
        {
            // A packaged checker owns its declarations, including when a game or the
            // package itself happens to be inside another TopiaForge checkout.
            if (Directory.Exists(Path.Combine(executableDirectory, "bindings")))
            {
                return executableDirectory;
            }

            foreach (var start in new[] { executableDirectory, workingDirectory })
            {
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "TopiaForge.slnx")))
                    {
                        return dir.FullName;
                    }
                }
            }

            return null;
        }
    }
}
