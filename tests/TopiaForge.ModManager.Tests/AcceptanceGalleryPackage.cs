using System;
using System.IO;
using System.Security.Cryptography;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal sealed class AcceptanceGalleryPackage
    {
        private const string ManifestPath = "topiaforge.mod.json";
        internal const string DefinitionPath = "ui/themes/transport-preview.json";
        internal const string SurvivalPath = "ui/themes/survival.json";
        private const string NoticePath = "LICENSES/ui-art.txt";
        private static readonly string ReceiptPath = UiBundleReceipt.PathFor(FoundationArtPages.ArtBundle);
        private const string SoundNotice = "LICENSES/ui-cues-cc0.txt";
        private const string GalleryAudio = "ui/audio/gallery-cues.bundle";
        private const string WaveAudio = "ui/audio/wave-start.bundle";
        private const string DecorationDefinition = "ui/themes/decoration-preview.json";
        private const string DecorationBundle = "ui/art/decorations.bundle";
        private const string DecorationNotice = "LICENSES/ui-decorations-cc0.txt";
        private static readonly string DecorationReceipt = UiBundleReceipt.PathFor(DecorationBundle);

        private readonly string root = Path.Combine(Program.FindRepoRoot(), "tests", "TopiaForge.MultiplayerAcceptanceMod");
        private readonly string gallery = Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery");
        private readonly UiBundleReceipt receipt;

        internal AcceptanceGalleryPackage()
        {
            Manifest = File.ReadAllText(Path.Combine(root, ManifestPath));
            BundleHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, FoundationArtPages.ArtBundle))));
            receipt = UiBundleReceipt.Parse(File.ReadAllBytes(Path.Combine(root, ReceiptPath)), BundleHash);

            var stage = Directory.CreateTempSubdirectory("TopiaForgeGalleryPack-");
            try
            {
                foreach (var file in new[]
                {
                    ManifestPath, DefinitionPath, FoundationArtPages.ArtBundle, NoticePath, ReceiptPath,
                    GalleryRemoteSounds.DefinitionPath, SoundNotice, GalleryAudio, WaveAudio,
                    UiBundleReceipt.PathFor(GalleryAudio), UiBundleReceipt.PathFor(WaveAudio),
                })
                {
                    var target = Path.Combine(stage.FullName, file);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(Path.Combine(root, file), target);
                }
                foreach (var file in new[]
                {
                    SurvivalPath, DecorationDefinition, DecorationBundle, DecorationNotice, DecorationReceipt,
                    SoundNotice, WaveAudio, UiBundleReceipt.PathFor(WaveAudio),
                })
                {
                    var target = Path.Combine(stage.FullName, file);
                    var canonical = Path.Combine(gallery, file);
                    if (File.Exists(target))
                    {
                        if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(canonical)))
                            throw new InvalidOperationException("The paired package must stage the exact Gallery resources.");
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(canonical, target);
                }

                var manifestFile = Path.Combine(stage.FullName, ManifestPath);
                var problems = UiThemePackage.Prepare(stage.FullName, ModManifestJson.LoadFile(manifestFile));
                if (problems.Count != 0) throw new InvalidOperationException(string.Join(" ", problems));
                var admitted = UiThemePackage.Read(stage.FullName, ModManifestJson.LoadFile(manifestFile));
                if (!admitted.TryGetValue(out var assets) || !assets.TryGet(FoundationPages.TransportTheme.Id, out var theme) ||
                    theme.Images.Count != 2 || !assets.TryGetBundle(theme.Images[0], out var bundle) ||
                    !assets.TryGetBundle(theme.Images[1], out var maskBundle) || !ReferenceEquals(bundle, maskBundle))
                    throw new InvalidOperationException("The acceptance package must re-admit its own two verified images. " + admitted.ErrorMessage);
                if (OperatingSystem.IsWindows()) VerifyUnavailableBundle(bundle);
                Descriptor = theme;
                if (!assets.TryGet(GalleryRemoteSounds.PackId, out var sound) ||
                    sound.MinimumWireVersion != UiWireCodec.PolishContractVersion || sound.Sounds.Count != 3)
                    throw new InvalidOperationException("The acceptance sound pack must re-admit all three cue categories.");
                foreach (var cue in sound.Sounds)
                    if (!assets.TryGetBundle(cue, out var audio) || !audio.Receipt.TryGetSound(cue.AssetName, out var native) ||
                        native.Clip is not { Channels: 1, SampleRate: 48000 } ||
                        !string.Equals(native.LicenseSha256, "7da4a58af5766cc1397ce60948e4a28c2d4df379f35a8211efac411c3b1350b1",
                            StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The acceptance sound pack must verify each clip and CC0 receipt.");
                SoundDescriptor = sound;
                if (!assets.TryGet(DecorationGalleryPages.Stock.Id, out var stock) || stock.Images.Count != 3 ||
                    !assets.TryGet(FoundationPages.SurvivalTheme.Id, out var survival) ||
                    survival.Images.Count != 3 || survival.Sounds.Count != 1 || !UiGallerySurvivalTheme.Matches(survival))
                    throw new InvalidOperationException("The staged package must admit both palettes and their exact artwork and sound.");
                DecorationDescriptor = stock;
                SurvivalDescriptor = survival;
            }
            finally { stage.Delete(recursive: true); }
        }

        internal string Manifest { get; }
        internal string BundleHash { get; }
        internal UiThemeDescriptor Descriptor { get; }
        internal UiThemeDescriptor SoundDescriptor { get; }
        internal UiThemeDescriptor DecorationDescriptor { get; }
        internal UiThemeDescriptor SurvivalDescriptor { get; }

        private void VerifyUnavailableBundle(UiAdmittedBundle bundle)
        {
            using (File.Open(bundle.FullPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                if (bundle.ReadVerifiedBytes().ErrorCode != ModErrorCode.Io)
                    throw new InvalidOperationException("An unavailable guest bundle must fail its independent verified read.");
            }
            var opened = bundle.ReadVerifiedBytes();
            if (!opened.TryGetValue(out var bytes) || Convert.ToHexString(SHA256.HashData(bytes)) != BundleHash)
                throw new InvalidOperationException("Releasing the diagnostic handle must restore the exact admitted bundle bytes.");
        }

        internal void Install(FakeUiService ui)
        {
            GalleryDecorationAssets.Install(ui);
            var configured = ui.AddThemeCatalogue(Manifest, path => File.ReadAllText(Path.Combine(
                path is SurvivalPath or DecorationDefinition ? gallery : root, path)));
            if (!configured.Succeeded) throw new InvalidOperationException(configured.ErrorMessage);
            foreach (var image in Descriptor.Images)
            {
                if (!receipt.TryGetSprite(image.AssetName, out var sprite))
                    throw new InvalidOperationException("Each acceptance image must resolve its package artwork receipt.");
                var texture = receipt.Textures[sprite.Texture];
                ui.AddAssetFixture(new FakeUiAssetMetadata(image.BundlePath, image.AssetName, BundleHash,
                    sprite.Width, sprite.Height, texture.DecodedBytes, isMask: texture.IsMask));
            }
        }
    }
}
