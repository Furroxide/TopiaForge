using System.Security.Cryptography;
using System.Text.Json.Nodes;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests;

internal static partial class Program
{
    private const string DecorationBundle = "ui/art/decorations.bundle";
    private const string SoundBundle = "ui/audio/wave-start.bundle";
    private const string DecorationNotice = "LICENSES/ui-decorations-cc0.txt";
    private const string SoundNotice = "LICENSES/ui-cues-cc0.txt";
    private const string Sound = """
        {"id":"wave.start","bundlePath":"ui/audio/wave-start.bundle","assetName":"horn","licensePath":"LICENSES/ui-cues-cc0.txt",
         "category":"notification","label":"Horn","volume":0.8}
        """;
    private const string Stinger = """
        {"id":"horn","target":"stinger","radius":"card","enter":"pop","exit":"fade","cue":"wave.start"}
        """;

    private static void AdmitsSealedMixedPackage(string artworkSource, string soundSource)
    {
        var bundle = File.ReadAllBytes(Path.Combine(artworkSource, DecorationBundle));
        var decorationReceipt = File.ReadAllBytes(Path.Combine(artworkSource, UiBundleReceipt.PathFor(DecorationBundle)));
        const string bundleDigest = "e6734a35e8d86cb844c579a3780cc25b2306dd312e362a09faed6f97b09c8eb5";
        Check(Hash(bundle) == bundleDigest);
        Check(Hash(decorationReceipt) == "e3a35673f7f4b5f2dcb20f23312703740bc3893d1c56f2e362c047ac281a2a81");
        var receipt = UiBundleReceipt.Parse(decorationReceipt, bundleDigest.ToUpperInvariant());
        Check(receipt.Textures.Count == 1 && receipt.Textures[0].IsMask);
        Check(receipt.TryGetSprite("panel", out var panel) && panel.Texture == 0 && panel.Width == 24 &&
            panel.Height == 24 && panel.Slice!.Value.Equals(new UiThemeSlice(4, 4, 4, 4)));
        Check(receipt.TryGetSprite("band-diagonal", out var band) && band.Texture == 0 && band.Width == 24 && band.Height == 12);
        Check(receipt.TryGetSprite("dots", out var dots) && dots.Texture == 0 && dots.Width == 16 && dots.Height == 16);

        var sound = File.ReadAllBytes(Path.Combine(soundSource, SoundBundle));
        var audioReceipt = File.ReadAllBytes(Path.Combine(soundSource, UiBundleReceipt.PathFor(SoundBundle)));
        const string soundDigest = "396da3297a87db78e9983400e082a148f320839049197b17a9afc56b6801e269";
        Check(Hash(sound) == soundDigest);
        var recordedAudio = UiBundleReceipt.Parse(audioReceipt, soundDigest.ToUpperInvariant());
        Check(recordedAudio.TryGetSound("horn", out var clip) && clip.Clip.SampleRate == 48_000);

        var staging = Directory.CreateTempSubdirectory("TopiaForgeDecorationTests-");
        try
        {
            var root = staging.FullName;
            Install(root, artworkSource, DecorationBundle, DecorationNotice, UiBundleReceipt.PathFor(DecorationBundle));
            Install(root, soundSource, SoundBundle, SoundNotice, UiBundleReceipt.PathFor(SoundBundle));
            var definitionFile = Path.Combine(root, "ui", "decor.json");
            var manifestFile = Path.Combine(root, "topiaforge.mod.json");
            const string manifest = """
                {"schemaVersion":6,"name":"example.decor","displayName":"Decoration test","version":"1.0.0",
                 "author":{"name":"TopiaForge"},"entryAssembly":"Example.dll","entryType":"Example.Mod",
                 "supportedGameVersionRange":">=0.0.2640 <0.0.2700","supportedSdkVersionRange":">=0.2.0 <0.3.0",
                 "supportedLoaderVersionRange":">=0.2.0 <0.3.0",
                 "ui":{"schema":1,"default":"decor","themes":[{"id":"decor","definition":"ui/decor.json"}]}}
                """;
            // The declaration omits ordinary sprite facts. Packaging completes them from its sealed receipts.
            var rawArt = string.Join(",", new[] { Artwork, Band, Dot }.Select(WithoutImageFacts));
            var definition = Theme($"{FramedCard},{FramedBadge},{BandedCard},{DottedCard},{Stinger}",
                images: rawArt, fields: ",\"sounds\":[" + Sound + "]");
            File.WriteAllText(manifestFile, manifest);
            File.WriteAllText(definitionFile, definition);
            var receiptFile = Path.Combine(root, UiBundleReceipt.PathFor(DecorationBundle));
            var tampered = JsonNode.Parse(decorationReceipt)!.AsObject();
            var tamperedPanel = tampered["sprites"]!.AsArray().Single(item => (string?)item!["assetName"] == "panel");
            tamperedPanel!["slice"]!["top"] = 5;
            File.WriteAllText(receiptFile, tampered.ToJsonString());
            var rejected = UiThemePackage.Prepare(root, ModManifestJson.LoadFile(manifestFile));
            Check(rejected.Count == 1 && rejected[0].Contains("Declared slice borders differ", StringComparison.Ordinal),
                rejected.Count == 0 ? "Mismatched sealed border was admitted." : rejected[0]);
            Check(File.ReadAllText(manifestFile) == manifest && File.ReadAllText(definitionFile) == definition);
            File.WriteAllBytes(receiptFile, decorationReceipt);

            var problems = UiThemePackage.Prepare(root, ModManifestJson.LoadFile(manifestFile));
            Check(problems.Count == 0, string.Join(" ", problems));
            var installed = UiThemePackage.Read(root, ModManifestJson.LoadFile(manifestFile));
            Check(installed.Value != null, installed.ErrorMessage);
            Check(installed.Value!.TryGet("decor", out var parsed) && parsed!.MinimumWireVersion == 5);
            Check(parsed!.Images.Count == 3 && parsed.Images[0].PixelWidth == 24 && parsed.Images[0].IsMask == true);
            Check(parsed.Styles["frame"].Decoration!.Image.Slice!.Value.Equals(new UiThemeSlice(4, 4, 4, 4)));
            Check(parsed.Sounds.Count == 1 && parsed.FindSound("wave.start")!.AssetName == "horn");
            Check(parsed.Styles["horn"].Component.Cue == "wave.start");

            var composed = Parse(Theme($"{FramedCard},{Stinger}", fields: ",\"sounds\":[" + Sound + "]"));
            var changedAudio = Parse(Theme($"{FramedCard},{Stinger}", fields: ",\"sounds\":[" + Sound.Replace("0.8", "0.7") + "]"));
            var changedDecoration = Parse(Theme($"{FramedCard},{Stinger}", images: Artwork.Replace("\"left\":4", "\"left\":5"),
                fields: ",\"sounds\":[" + Sound + "]"));
            Check(Digest(composed) != Digest(changedAudio) && Digest(composed) != Digest(changedDecoration));
            Console.WriteLine("Checked sealed decoration atlas and real sound receipt through package preparation and readback.");
        }
        finally
        {
            var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var candidate = Path.GetFullPath(staging.FullName);
            Check(candidate.StartsWith(temp + "TopiaForgeDecorationTests-", StringComparison.OrdinalIgnoreCase));
            staging.Delete(recursive: true);
        }
    }

    private static string WithoutImageFacts(string json)
    {
        var value = JsonNode.Parse(json)!.AsObject();
        value.Remove("pixelWidth");
        value.Remove("pixelHeight");
        value.Remove("isMask");
        return value.ToJsonString();
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Install(string root, string source, params string[] relative)
    {
        foreach (var path in relative)
        {
            var target = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(source, path), target);
        }
    }
}
