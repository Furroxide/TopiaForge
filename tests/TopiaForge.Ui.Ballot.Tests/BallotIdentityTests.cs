using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.Ui.Ballot.Tests;

internal static partial class Program
{
    private static void BallotSwatchesAndOptionalArt()
    {
        using var fixture = new BallotFixture();
        var guest = fixture.Join("swatch-guest", "Swatch voter");
        var other = fixture.Join("swatch-observer", "Other player");
        var localUi = fixture.Ui(fixture.Local);
        var guestUi = fixture.Ui(guest);
        foreach (var ui in new[] { localUi, guestUi })
        {
            InstallBallotArt(ui);
            BallotFixture.Require(ui.ApplyAccessibility(new UiAccessibilityPreferences(true, 2f, true)));
        }

        using var ballot = BallotFixture.Require(BallotGalleryPage.Open(fixture.Context, new[] { fixture.Local, guest },
            UiSurfaceKind.Overlay, locked: true, includeArt: true));
        foreach (var player in new[] { fixture.Local, guest })
        {
            fixture.Ui(player).CompletePendingThemeRegistrations();
            var surface = fixture.Surface(player, BallotGalleryPage.BallotId);
            var capture = surface.Capture(LobbyViewport);
            AssertAccessible(capture);
            var bare = capture.Nodes.Single(node => node.Id == "ballot.identity.0");
            var besideArt = capture.Nodes.Single(node => node.Id == "ballot.identity.1");
            True(bare is { Width: 72, Height: 72, SemanticLabel: "Sky, 2", IdentityNumber: 2,
                    IdentityPattern: "stripes", IsRendered: true } &&
                besideArt is { Width: 72, Height: 72, SemanticLabel: "Blue, 5", IdentityNumber: 5,
                    IdentityPattern: "chevrons", IsRendered: true }, "Both options get readable, meaningful swatches at 2×.");
            var art = capture.Nodes.Single(node => node.Kind == nameof(UiImage));
            True(art.IsRendered && !art.UsedFallback && art.Identity == null &&
                art.Id == "ballot.image.1",
                "Only the illustrated option has a real full-color image and the image itself carries no identity tint.");
            True(capture.Nodes.All(node => node.Id != "ballot.identity.2"), "The plain option adds no swatch.");
        }

        var remote = fixture.Surface(guest, BallotGalleryPage.BallotId);
        Click(remote, "ballot.option.1");
        Click(remote, "ballot.confirm");
        var hud = fixture.Surface(guest, BallotGalleryPage.BallotId).Capture(LobbyViewport);
        AssertAccessible(hud);
        True(ballot.Voted == 1 && hud.Nodes.Any(node => node.Id == "ballot.identity.1" && node.IsRendered) &&
            hud.Nodes.All(node => node.Kind != nameof(UiImage)) && fixture.Ui(other).Surfaces.Count == 0,
            "The addressed confirmation HUD retains the swatch when the optional artwork leaves the composition.");
        VerifyFullIdentityBallot();
    }

    private static void VerifyFullIdentityBallot()
    {
        using var fixture = new BallotFixture();
        var guest = fixture.Join("full-swatch-ballot", "Second voter");
        foreach (var voter in new[] { fixture.Local, guest })
            BallotFixture.Require(fixture.Ui(voter).ApplyAccessibility(new UiAccessibilityPreferences(true, 2f, true)));
        var identity = new UiIdentityRef("sky");
        var options = Enumerable.Range(1, 12).Select(index => new BallotOption("stop-" + index, "Stop " + index, identity: identity));
        const string ballotId = "full-swatch-ballot";
        var request = new BallotRequest(ballotId, "Choose a stop", options, 30d)
            .WithChangeAllowed(false).WithPresentation(UiSurfaceKind.Overlay);
        using var ballot = fixture.Open(request);
        var initial = fixture.Surface(fixture.Local, ballotId);
        AssertAccessible(initial.Capture(LobbyViewport));
        Click(initial, "ballot.option.0");
        var receipt = fixture.Ui(fixture.Local).Surfaces.SingleOrDefault(surface => surface.Id == ballotId);
        True(receipt != null, "The largest legal Ballot can enter its HUD. " +
            string.Join(" | ", fixture.Context.Logger.Entries.Select(entry => entry.Message)));
        var locked = receipt!.Capture(LobbyViewport);
        AssertAccessible(locked);
        True(ballot.Voted == 1 && locked.Nodes.Count(node => node.Kind == nameof(UiIdentitySwatch) && node.IsRendered) == 12,
            "The largest legal Ballot retains all its identities in the locked HUD at two times scale.");
    }

    private static void InstallBallotArt(FakeUiService ui)
    {
        var gallery = Path.Combine(RepoRoot(), "mods", "TopiaForge.UiGallery");
        const string relativeBundle = "ui/art/preview.bundle";
        var bundle = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(gallery, relativeBundle))));
        var receiptName = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(relativeBundle))).ToLowerInvariant();
        using var receipt = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(gallery, "ui", "receipts", receiptName + ".json")));
        var payload = receipt.RootElement;
        True(string.Equals(payload.GetProperty("bundleSha256").GetString(), bundle, StringComparison.OrdinalIgnoreCase),
            "The illustration fixture uses the exact committed Gallery bundle receipt.");
        var sprite = payload.GetProperty("sprites").EnumerateArray().Single(row => row.GetProperty("assetName").GetString() == "preview-card");
        var texture = payload.GetProperty("textures")[sprite.GetProperty("texture").GetInt32()];
        Equal("RGBA32", texture.GetProperty("format").GetString());
        var width = sprite.GetProperty("width").GetInt32();
        var height = sprite.GetProperty("height").GetInt32();
        BallotFixture.Require(ui.AddThemeFixture(File.ReadAllText(Path.Combine(gallery, "ui", "themes", "preview-art.json"))));
        ui.AddAssetFixture(new FakeUiAssetMetadata(relativeBundle, "preview-card", bundle, width, height,
            texture.GetProperty("width").GetInt32() * texture.GetProperty("height").GetInt32() * 4));
        var mask = payload.GetProperty("sprites").EnumerateArray().Single(row => row.GetProperty("assetName").GetString() == "preview-mark");
        var maskTexture = payload.GetProperty("textures")[mask.GetProperty("texture").GetInt32()];
        Equal("Alpha8", maskTexture.GetProperty("format").GetString());
        ui.AddAssetFixture(new FakeUiAssetMetadata(relativeBundle, "preview-mark", bundle, mask.GetProperty("width").GetInt32(),
            mask.GetProperty("height").GetInt32(), maskTexture.GetProperty("width").GetInt32() * maskTexture.GetProperty("height").GetInt32(),
            isMask: true));
    }
}
