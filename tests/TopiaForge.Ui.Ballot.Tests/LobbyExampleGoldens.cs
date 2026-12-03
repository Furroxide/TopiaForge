using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.Samples.Ui;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.Ui.Ballot.Tests;

internal static partial class Program
{
    private const string LobbyManifestPath = "tests/fixtures/ui-kit/k4-ballot-lobby-captures.json";
    private static readonly JsonSerializerOptions LobbyJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n",
    };

    private static void LobbyGoldens()
    {
        var expected = File.ReadAllText(Path.Combine(RepoRoot(), LobbyManifestPath));
        var generated = CaptureLobbyManifest();
        if (expected == generated) return;
        using var prior = JsonDocument.Parse(expected);
        using var current = JsonDocument.Parse(generated);
        var earlier = prior.RootElement.GetProperty("cases");
        foreach (var profile in current.RootElement.GetProperty("cases").EnumerateObject())
            True(earlier.TryGetProperty(profile.Name, out var row) && JsonElement.DeepEquals(row, profile.Value),
                "The Ballot or Example Lobby capture changed for " + profile.Name + ".");
        True(false, "The Ballot and Example Lobby manifest metadata or profile coverage changed.");
    }

    private static string CaptureLobbyManifest()
    {
        var cases = new SortedDictionary<string, SortedDictionary<string, CaptureReceipt>>(StringComparer.Ordinal);
        foreach (var sample in new[] { false, true })
        foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Overlay })
        foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
        foreach (var scale in new[] { 1f, 2f })
        foreach (var high in new[] { false, true })
        foreach (var reduced in new[] { false, true })
        {
            var viewport = new UiCaptureViewport(width, height);
            var profile = new UiAccessibilityPreferences(high, scale, reduced);
            var name = FormattableString.Invariant($"{(sample ? "survival" : "kit")}/{(kind == UiSurfaceKind.Window ? "paper" : "hud")}/{width}x{height}/{scale}x/{(high ? "contrast" : "normal")}/{(reduced ? "reduced" : "full")}");
            var states = new SortedDictionary<string, CaptureReceipt>(StringComparer.Ordinal);
            void Record(string state, FakeUiSurface surface)
            {
                var capture = surface.Capture(viewport);
                var issues = capture.CheckAccessibility();
                True(issues.Count == 0, name + "/" + state + " " +
                    string.Join(", ", issues.Select(issue => $"{issue.Kind} {issue.Path}")));
                var nodes = capture.Nodes;
                if (state == "host/retained-identity-fallback")
                {
                    var missing = nodes.Where(node => node.Kind == nameof(UiIdentitySwatch)).ToArray();
                    True(missing.Length == 2 && missing.All(node => node is
                        { ThemeId: "survival-identities", UsedFallback: true, SemanticLabel: "Unknown identity", IsRendered: true }),
                        name + " retained switches resolve the actual theme and show both neutral swatches.");
                }
                var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(nodes, LobbyJson)));
                states.Add(state, new CaptureReceipt(hash, nodes.Count, nodes.Count(node => node.IsRendered)));
            }

            CaptureLocalLobby(true, kind, profile, sample, viewport, Record);
            CaptureLocalLobby(false, kind, profile, sample, viewport, Record);
            CapturePairedLobby(kind, profile, sample, Record);
            CapturePairedBallot(kind, profile, sample, Record);
            cases.Add(name, states);
        }

        Console.WriteLine($"K4 Ballot and Example Lobby verified {cases.Count} profiles and {cases.Values.Sum(value => value.Count)} trees.");
        return JsonSerializer.Serialize(new { schema = 1, caseCount = cases.Count, cases }, LobbyJson) + "\n";
    }

    private static void CapturePairedLobby(UiSurfaceKind kind, UiAccessibilityPreferences profile, bool sample,
        Action<string, FakeUiSurface> record)
    {
        using var fixture = new BallotFixture();
        var host = fixture.Local;
        var guest = fixture.Join("paired-lobby-guest", "Paired guest");
        var hostUi = PrepLobbyViewer(fixture, host, sample);
        var guestUi = PrepLobbyViewer(fixture, guest, sample);
        BallotFixture.Require(hostUi.ApplyAccessibility(profile));
        BallotFixture.Require(guestUi.ApplyAccessibility(profile));
        using var lobby = BallotFixture.Require(LobbyGalleryPages.OpenLobby(fixture.Context, new[] { host, guest }, kind, LobbyCue));
        var front = fixture.Surface(host, ExampleLobby.SurfaceId);
        var remote = fixture.Surface(guest, ExampleLobby.SurfaceId);
        True(front.TryFindNode(ExampleLobby.OpenVote, out _) && !remote.TryFindNode(ExampleLobby.OpenVote, out _) &&
            remote.TryFindNode("lobby.steps", out var steps) && steps is UiSteps { Steps.Count: 3 },
            "The addressed Lobby keeps the three steps and the host-only vote action.");

        Settle();
        record("host-paired/lobby", front);
        record("guest-paired/lobby", remote);
        Click(remote, ExampleLobby.ToggleReady);
        Settle();
        Equal("1 ready", Text(front, "lobby.ready-count"));
        Equal("1 ready", Text(remote, "lobby.ready-count"));
        record("host-paired/lobby-ready", front);
        record("guest-paired/lobby-ready", remote);

        void Settle()
        {
            hostUi.AdvanceMotion(1_000);
            guestUi.AdvanceMotion(1_000);
        }
    }

    private static void CaptureLocalLobby(bool host, UiSurfaceKind kind, UiAccessibilityPreferences profile, bool sample,
        UiCaptureViewport viewport, Action<string, FakeUiSurface> record)
    {
        using var fixture = new BallotFixture(host);
        var players = new List<IPlayer> { fixture.Local };
        for (var index = 2; index <= 8; index++)
            players.Add(fixture.Join("player-" + index, "Test player " + index));

        var ui = PrepLobbyViewer(fixture, fixture.Local, sample);
        BallotFixture.Require(ui.ApplyAccessibility(profile));
        ui.SetHeard(players[1].Id, true);
        using var lobby = BallotFixture.Require(LobbyGalleryPages.OpenLobby(fixture.Context, new[] { fixture.Local }, kind, LobbyCue));
        var surface = fixture.Surface(fixture.Local, ExampleLobby.SurfaceId);
        var viewer = host ? "host-local" : "guest-local";
        ui.AdvanceMotion(1000);
        var settled = surface.Capture(viewport);
        for (var index = 1; index <= 8; index++)
        {
            var id = "lobby.participant." + index;
            True(surface.TryFindNode(id, out var node) && node is UiParticipant { Style: UiParticipantStyle.Row, ShowTalkState: true } participant &&
                (participant.Identity == null) == (index == 8),
                "The authored public rows assign kit identities only to the first seven actual player handles.");
            var captured = settled.Nodes.SingleOrDefault(row => row.Id == id);
            if (kind == UiSurfaceKind.Window && profile.UiScale == 1f)
                True(captured?.IsRendered == true, "All eight actual player rows paint in the full-size Paper lobby.");
            if (captured != null)
                True(captured.SemanticLabel == players[index - 1].DisplayName && captured.IdentityNumber == (index == 8 ? (int?)null : index),
                    "The resolved participant uses the viewer's current name and exact default palette number.");
        }
        True(LobbyRow(settled, "lobby.talk-key").KeyLabel == "V" && LobbyRow(settled, "lobby.chat-key").KeyLabel == "T",
            "Both examples resolve the viewer's registered talk and chat controls.");
        True(surface.TryFindNode("lobby.download", out var joining) && joining is UiProgress { Fraction: .72f },
            "The joining example retains its readable progress indicator.");
        record(viewer + "/lobby", surface);

        Click(surface, ExampleLobby.ToggleReady);
        var toggled = surface.Capture(viewport);
        True(toggled.Nodes.Any(row => (row.Text == "Ready" || row.SemanticLabel == "Ready") && row.IsInert != true &&
            (row.TransitionPhase == null) == profile.ReducedMotion),
            "Ready uses keyed motion and settles immediately under reduced motion. "
            + string.Join(", ", toggled.Nodes.Where(row => row.TransitionPhase != null || row.Text == "Ready" || row.SemanticLabel == "Ready")
                .Select(row => $"{row.Id}/{row.Kind}/{row.Text}/{row.SemanticLabel}/{row.TransitionPhase}/{row.IsRendered}")));
        record(viewer + "/ready", surface);
        ui.AdvanceMotion(1000);
        record(viewer + "/ready-settled", surface);

        if (!host) return;
        Click(surface, ExampleLobby.OpenVote);
        var vote = fixture.Surface(fixture.Local, ExampleLobby.VoteId);
        Click(vote, "ballot.option.1");
        fixture.Advance(.12);
        record("host-local/map-ballot", vote);
    }

    private static void CapturePairedBallot(UiSurfaceKind kind, UiAccessibilityPreferences profile, bool sample,
        Action<string, FakeUiSurface> record)
    {
        using var fixture = new BallotFixture();
        var guest = fixture.Join("paired", "Paired voter");
        foreach (var player in new[] { fixture.Local, guest })
            BallotFixture.Require(PrepLobbyViewer(fixture, player, sample, includeBallotArt: true).ApplyAccessibility(profile));
        using var ballot = BallotFixture.Require(BallotGalleryPage.Open(fixture.Context, new[] { fixture.Local, guest },
            kind, locked: true, includeArt: true));
        foreach (var player in new[] { fixture.Local, guest })
            fixture.Ui(player).CompletePendingThemeRegistrations();
        var host = fixture.Surface(fixture.Local, BallotGalleryPage.BallotId);
        var remote = fixture.Surface(guest, BallotGalleryPage.BallotId);
        record("host/ballot-baseline", host);
        record("addressed-guest/ballot-baseline", remote);
        Click(remote, "ballot.option.2");
        record("addressed-guest/selection", remote);
        Click(remote, "ballot.confirm");
        var receipt = fixture.Surface(guest, BallotGalleryPage.BallotId);
        fixture.Advance(.12);
        record("addressed-guest/final-hud", receipt);
        record("host/ballot-remaining", host);
        var hostUi = fixture.Ui(fixture.Local);
        BallotFixture.Require(hostUi.Themes.UseTheme(new UiThemeRef("survival-identities")));
        hostUi.CompletePendingThemeRegistrations();
        record("host/retained-identity-fallback", host);
    }

    private readonly record struct CaptureReceipt(string Digest, int Groups, int Rendered);
}
