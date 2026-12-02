using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.Mods.Testing;

namespace TopiaForge.Ui.Ballot.Tests;

internal static partial class Program
{
    private const string LobbyDecorationBundle = "ui/art/decorations.bundle";
    private static readonly Lazy<FakeUiAssetMetadata[]> LobbyDecorationAssets = new(ReadLobbyDecorationAssets);

    private static FakeUiAssetMetadata[] ReadLobbyDecorationAssets()
    {
        var picture = Path.Combine(RepoRoot(), "mods", "TopiaForge.UiGallery");
        var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(picture, LobbyDecorationBundle))));
        var license = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(picture, "LICENSES/ui-decorations-cc0.txt"))));
        const string receipt = "ui/receipts/d4f80bb9419b1e738b14fa97360fea4535c8fe0d70739edd12719d5728b2f3e9.json";
        using var definition = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(picture, receipt)));
        var root = definition.RootElement;
        True(root.GetProperty("bundleSha256").GetString() == hash, "Use the exact shipped decoration bundle.");
        var textures = root.GetProperty("textures");
        return root.GetProperty("sprites").EnumerateArray().Select(sprite =>
        {
            var texture = textures[sprite.GetProperty("texture").GetInt32()];
            var slice = sprite.GetProperty("slice");
            True(sprite.GetProperty("licenseSha256").GetString() == license &&
                texture.GetProperty("format").GetString() == "Alpha8" && texture.GetProperty("mipCount").GetInt32() == 1,
                "Use the observed sprite format and exact CC0 notice.");
            return new FakeUiAssetMetadata(LobbyDecorationBundle, sprite.GetProperty("assetName").GetString()!, hash,
                sprite.GetProperty("width").GetInt32(), sprite.GetProperty("height").GetInt32(),
                (long)texture.GetProperty("width").GetInt32() * texture.GetProperty("height").GetInt32(),
                slice.GetProperty("left").GetInt32(), slice.GetProperty("top").GetInt32(),
                slice.GetProperty("right").GetInt32(), slice.GetProperty("bottom").GetInt32(), isMask: true);
        }).ToArray();
    }
}
