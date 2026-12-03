using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.Samples.Ui;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.Ui.Ballot.Tests;

internal static partial class Program
{
    private static readonly UiSoundRef LobbyCue = new("gallery-sounds", "switch.click");
    private static readonly UiCaptureViewport LobbyViewport = new(1920, 1080);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "FollowInput")]
    private static extern void AttachLobbyInput(FakeUiService service, FakeInputService input, string ownerId);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_AuthorInputDefaults")]
    private static extern void SetLobbyDefaults(FakeUiService service, Func<string, IReadOnlyList<InputBinding>?> defaults);

    private static void LobbyReadinessAndVoting()
    {
        using var fixture = new BallotFixture();
        var local = fixture.Local;
        var opponent = fixture.Join("lobby-guest", "Lobby guest");
        var ui = PrepLobbyViewer(fixture, local, sample: false);
        ui.SetMutedByYou(opponent.Id, true);

        using var lobby = BallotFixture.Require(LobbyGalleryPages.OpenLobby(fixture.Context, new[] { local },
            UiSurfaceKind.Window, LobbyCue));
        var board = fixture.Surface(local, ExampleLobby.SurfaceId);
        ui.AdvanceMotion(1000);
        Equal(0, ui.PlayedSounds.Count);
        Equal(0, fixture.Ui(opponent).Surfaces.Count);
        True(board.TryFindNode(ExampleLobby.OpenVote, out _), "The host can arm the local map vote.");
        Equal("Muted", LobbyRow(board.Capture(LobbyViewport), "lobby.participant.2").StateText);

        Click(board, ExampleLobby.ToggleReady);
        Equal("1 ready", Text(board, "lobby.ready-count"));
        True(board.TryFindNode("lobby.ready.1", out var switched) &&
            switched is UiAnimatedSwitcher { Key: "ready", Child: UiBadge { Text: "Ready" } },
            "Ready changes the retained badge's key and text on the established surface.");
        Equal(1, ui.PlayedSounds.Count);
        True(ui.PlayedSounds[0].SoundId == LobbyCue.SoundId, "The committed ready revision uses the declared feedback cue.");
        ui.AdvanceMotion(1000);

        Click(board, ExampleLobby.OpenVote);
        var vote = fixture.Surface(local, ExampleLobby.VoteId);
        Equal(0, fixture.Ui(opponent).Surfaces.Count);
        True(vote.TryFindNode("ballot.skip", out var skip) &&
            skip is UiButton { Label: ExampleLobby.SkipLabel }, "The map ballot exposes its authored Skip choice.");
        True(!vote.TryFindNode("ballot.confirm", out _), "Lobby voting is immediate OnSelect.");
        Equal(ExampleLobby.TieNote, Text(board, "lobby.tie-rule"));
        Click(vote, "ballot.option.0");
        fixture.Advance(.12);
        Equal("1 vote", Text(board, "lobby.map-count.night-market"));
        Click(vote, "ballot.option.1");
        fixture.Advance(.12);
        Equal("No votes yet", Text(board, "lobby.map-count.night-market"));
        Equal("1 vote", Text(board, "lobby.map-count.rooftop-yard"));
        fixture.Advance(30);
        Equal("Next map · Rooftop yard", Text(board, "lobby.vote-status"));
        True(!vote.IsVisible, "The actual ballot deadline retires the voter's surface.");

        Click(board, ExampleLobby.Leave);
        True(!board.IsVisible && !lobby.IsShowing && opponent.IsPresent,
            "Leave retires the example and keeps the underlying network session running.");
    }

    private static void LobbyLeavesAndSettles()
    {
        using var fixture = new BallotFixture(host: false);
        var local = fixture.Local;
        var departing = fixture.Join("reusable", "Former seat");
        var ui = PrepLobbyViewer(fixture, local, sample: false);
        ui.SetHeard(departing.Id, true);
        using var lobby = BallotFixture.Require(LobbyGalleryPages.OpenLobby(fixture.Context, new[] { local },
            UiSurfaceKind.Window, LobbyCue));
        var board = fixture.Surface(local, ExampleLobby.SurfaceId);
        True(!board.TryFindNode(ExampleLobby.OpenVote, out _), "A guest-local lobby cannot arm a host vote.");
        ui.AdvanceMotion(1000);
        Equal("Talking", LobbyRow(board.Capture(LobbyViewport), "lobby.participant.2").StateText);
        Click(board, ExampleLobby.ToggleReady);
        True(fixture.Players.Remove(departing.Id));
        var replacement = fixture.Join("reusable", "New seat");
        ui.SetParticipant(replacement.Id, replacement.DisplayName);
        fixture.Advance(.12);
        True(lobby.IsShowing && board.IsVisible &&
            !board.TryFindNode("lobby.ready.2", out _) && board.TryFindNode("lobby.ready.3", out var replacementBadge) &&
            replacementBadge is UiAnimatedSwitcher { Key: "waiting" } &&
            fixture.Ui(replacement).Surfaces.Count == 0,
            "A replacement roster entry gets a new stable seat without inheriting a readiness key or a surface.");
        Equal("1 ready", Text(board, "lobby.ready-count"));
        ui.AdvanceMotion(1000);
        var tree = board.Content;
        var frame = TimeSpan.FromMilliseconds(1);
        for (var index = 0; index < 1024; index++) fixture.Context.AdvanceFrame(frame);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 4096; index++) fixture.Context.AdvanceFrame(frame);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        True(ReferenceEquals(tree, board.Content), "The settled lobby keeps the committed tree reference.");
        Equal(0L, allocated);
        Console.WriteLine("Example lobby at rest allocated 0 B over 4,096 advancing fake frames.");
    }

    private static void BallotGalleryLocksEachChoiceIndependently()
    {
        using var fixture = new BallotFixture();
        var host = fixture.Local;
        var guest = fixture.Join("target", "Test voter");
        var bystander = fixture.Join("bystander", "Observer");
        using var ballot = BallotFixture.Require(BallotGalleryPage.Open(fixture.Context, new[] { host, guest },
            UiSurfaceKind.Overlay, locked: true));
        var first = fixture.Surface(host, BallotGalleryPage.BallotId);
        var other = fixture.Surface(guest, BallotGalleryPage.BallotId);
        True(!first.Request.Dismissible && !other.Request.Dismissible, "Both addressed voters get the real interactive overlay.");
        Click(first, "ballot.option.0");
        Equal(0, ballot.Voted);
        Click(first, "ballot.confirm");
        var receipt = fixture.Surface(host, BallotGalleryPage.BallotId);
        Equal(UiSurfaceKind.Hud, receipt.Request.Kind);
        Equal(1, ballot.Voted);
        True(other.IsVisible && fixture.Ui(bystander).Surfaces.Count == 0,
            "Only the committed voter changes layer while the other addressed guest still votes.");
        fixture.Advance(.12);
        True(other.Capture(LobbyViewport).Nodes.All(row => !row.Text.Contains(host.DisplayName, StringComparison.Ordinal)),
            "The paired Ballot recipe keeps the host's full choice out of the guest's captured text.");
        Click(other, "ballot.option.0");
        Click(other, "ballot.confirm");
        True(ballot.Result?.WinnerOptionId == "north" && !ballot.IsOpen,
            "Two confirmed votes close the actual generic Ballot.");
    }

    private static FakeUiService PrepLobbyViewer(BallotFixture fixture, IPlayer player, bool sample, bool includeBallotArt = false)
    {
        var ui = fixture.Ui(player);
        foreach (var asset in LobbyDecorationAssets.Value) ui.AddAssetFixture(asset);
        var definitions = Path.Combine(RepoRoot(), "mods", "TopiaForge.UiGallery", "ui", "themes");
        BallotFixture.Require(ui.AddThemeFixture(File.ReadAllText(Path.Combine(definitions, "gallery-sounds.json"))));
        BallotFixture.Require(ui.AddThemeFixture(File.ReadAllText(Path.Combine(definitions, "survival.json"))));
        if (includeBallotArt)
        {
            BallotFixture.Require(ui.AddThemeFixture(File.ReadAllText(Path.Combine(definitions, "survival-identities.json"))));
            InstallBallotArt(ui);
        }

        BallotFixture.Require(ui.Themes.UseTheme(sample ? new UiThemeRef("survival") : null));
        ui.CompletePendingThemeRegistrations();
        foreach (var subject in fixture.Players.Players)
            ui.SetParticipant(subject.Id, subject.DisplayName, subject.Id.Equals(player.Id), subject.IsLocal);
        var bindings = new FakeInputService(fixture.Context.Lifetime);
        True(LobbyGalleryPages.RegisterBindings(bindings));
        AttachLobbyInput(ui, bindings, "testing");
        SetLobbyDefaults(ui, name => name == LobbyGalleryPages.Talk ? LobbyTalkDefaults :
            name == LobbyGalleryPages.Chat ? LobbyChatDefaults : null);
        return ui;
    }

    private static readonly InputBinding[] LobbyTalkDefaults = { InputBinding.Key("V") };
    private static readonly InputBinding[] LobbyChatDefaults = { InputBinding.Key("T") };

    private static UiCapturedNode LobbyRow(UiTreeCapture capture, string id) =>
        capture.Nodes.Single(row => row.Id == id && row.IsInert != true);

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "TopiaForge.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Cannot locate TopiaForge.slnx for the gallery fixtures.");
    }
}
