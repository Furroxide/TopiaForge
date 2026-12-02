using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.Ui.Ballot.Tests;

internal static partial class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--write-lobby-goldens")
        {
            File.WriteAllText(args[1], CaptureLobbyManifest(), new System.Text.UTF8Encoding(false));
            return 0;
        }
        if (args.Length == 1 && args[0] == "--identity-options")
        {
            BallotSwatchesAndOptionalArt();
            return 0;
        }
        if (args.Length == 1 && args[0] == "--lobby-only")
        {
            LobbyReadinessAndVoting();
            LobbyLeavesAndSettles();
            BallotGalleryLocksEachChoiceIndependently();
            return 0;
        }
        var tests = new Action[]
        {
            AuthorityAndAudience, ValidateWithinBounds, RollBackOpen, AnonymousCoalescedCounts,
            ConfirmationAndHud, ConfirmationWithChange, DeadlineAndExplicitClose, SeededTiesAndSkip, LeaversAndScopeStop,
            AccessibleProfiles, PublicApi, AtRest, LobbyReadinessAndVoting, LobbyLeavesAndSettles,
            BallotGalleryLocksEachChoiceIndependently, BallotSwatchesAndOptionalArt, LobbyGoldens
        };
        var failures = 0;
        foreach (var test in tests)
        {
            try
            {
                test();
                Console.WriteLine("PASS " + test.Method.Name);
            }
            catch (Exception error)
            {
                failures++;
                Console.Error.WriteLine("FAIL " + test.Method.Name + Environment.NewLine + error);
            }
        }
        return failures == 0 ? 0 : 1;
    }

    private static void AuthorityAndAudience()
    {
        using (var guest = new BallotFixture(host: false))
        {
            var opened = Ballots.Open(guest.Context, guest.Request());
            Equal(ModErrorCode.NotAuthoritative, opened.ErrorCode);
            Equal(0, guest.Ui(guest.Local).Surfaces.Count);
        }
        using var host = new BallotFixture();
        var first = host.Join("avery", "Avery");
        var excluded = host.Join("kit", "Kit");
        var selected = new[] { first, host.Local };
        using var ballot = host.Open(host.Request().WithPresentation(UiSurfaceKind.Window), selected);
        Equal(0, host.Ui(excluded).Surfaces.Count);
        Equal(UiSurfaceKind.Window, host.Surface(first).Request.Kind);
        Equal(UiSurfaceKind.Window, host.Surface(host.Local).Request.Kind);
        Equal("0 of 2 voted ·", Text(host.Surface(first), "ballot.participation"));
        True(host.Surface(first).TryGetCountdownSeconds("ballot.countdown", out var remaining) && remaining == 30);
        var joined = host.Join("fern", "Fern");
        Equal(0, host.Ui(joined).Surfaces.Count);
        Equal(ModErrorCode.InvalidArgument,
            Ballots.Open(host.Context, host.Request(), new[] { first, first }).ErrorCode);
        Equal(ModErrorCode.InvalidArgument,
            Ballots.Open(host.Context, host.Request(), Array.Empty<IPlayer>()).ErrorCode);
    }

    private static void ValidateWithinBounds()
    {
        using var fixture = new BallotFixture();
        var options = Enumerable.Range(0, 13).Select(index => new BallotOption("id" + index, "Option " + index)).ToArray();
        Throws<ArgumentException>(() => new BallotRequest("vote", "Vote", options, 30d));
        Throws<ArgumentException>(() => new BallotRequest("vote", "Vote", options.Take(1), 30d));
        Throws<ArgumentException>(() => new BallotRequest("vote", "Vote", new[] { options[0], options[0] }, 30d));
        Throws<ArgumentOutOfRangeException>(() => new BallotRequest("vote", "Vote", options.Take(2), double.NaN));
        Throws<ArgumentOutOfRangeException>(() => fixture.Request().WithPresentation(UiSurfaceKind.Hud));
        Throws<ArgumentOutOfRangeException>(() => fixture.Request().WithConfirmation((BallotConfirmation)2));
        Throws<ArgumentOutOfRangeException>(() => fixture.Request().WithTieBreak((BallotTieBreak)2));

        for (var index = 1; index < 64; index++) fixture.Join("voter-" + index, "Voter " + index);
        using (var ballot = fixture.Open(new BallotRequest("large", "Large ballot", options.Take(12), 30)))
        {
            Equal(12, ballot.Counts.Count);
            Equal("0 of 64 voted ·", Text(fixture.Surface(fixture.Local, "large"), "ballot.participation"));
        }
        fixture.Join("sixty-fifth", "Extra");
        Equal(ModErrorCode.InvalidArgument, Ballots.Open(fixture.Context, fixture.Request()).ErrorCode);
        Equal(0, fixture.Ui(fixture.Local).Surfaces.Count);
    }

    private static void RollBackOpen()
    {
        using var fixture = new BallotFixture();
        var remote = fixture.Join("avery", "Avery");
        var occupied = new UiSurfaceRequest("location.vote", "Existing window", "");
        using var existing = BallotFixture.Require(remote.Ui.CreateSurface(occupied));
        var opened = Ballots.Open(fixture.Context, fixture.Request());
        Equal(ModErrorCode.Conflict, opened.ErrorCode);
        Equal(0, fixture.Ui(fixture.Local).Surfaces.Count);
        Equal(0, fixture.Context.Scheduler.PendingCount);
        True(ReferenceEquals(existing, fixture.Surface(remote)));
        existing.Dispose();
        using var recovered = fixture.Open(fixture.Request());
        True(recovered.IsOpen);
    }

    private static void AnonymousCoalescedCounts()
    {
        using var fixture = new BallotFixture();
        var avery = fixture.Join("avery", "Avery");
        var drew = fixture.Join("drew", "Drew");
        using var ballot = fixture.Open(fixture.Request().WithVotersShown(true));
        var host = fixture.Surface(fixture.Local);
        var guest = fixture.Surface(avery);
        var undecided = fixture.Surface(drew);
        Equal(UiSurfaceKind.Overlay, host.Request.Kind);
        True(!host.Request.Dismissible);
        host.DismissFromPlayer();
        True(host.IsShown);
        Click(host, "ballot.option.0");
        Click(guest, "ballot.option.1");
        Equal(2, ballot.Voted);
        Sequence(new[] { 1, 1 }, ballot.Counts);
        Equal("0 of 3 voted ·", Text(host, "ballot.participation"));
        fixture.Advance(0.099);
        Equal("0 of 3 voted ·", Text(guest, "ballot.participation"));
        fixture.Advance(0.002);
        Equal("2 of 3 voted ·", Text(undecided, "ballot.participation"));
        Equal("1 vote", Text(host, "ballot.count.0"));
        Equal("1 vote", Text(guest, "ballot.count.1"));
        True(!undecided.TryFindNode("ballot.count.0", out _));

        foreach (var surface in new[] { host, guest, undecided })
        {
            var captured = surface.Capture(new UiCaptureViewport(1920, 1080));
            var labels = captured.Nodes.Select(node => node.Text).ToArray();
            True(labels.Contains("Avery") && labels.Contains("Sam") && !labels.Contains("Drew"));
            True(!labels.Any(text => (text.Contains("Avery") || text.Contains("Sam")) &&
                (text.Contains("Harbor") || text.Contains("Garden"))), "A capture associates a voter with a choice.");
            AssertAccessible(captured);
        }
        True(Card(host, 0).Selected && !Card(host, 1).Selected);
        True(!Card(guest, 0).Selected && Card(guest, 1).Selected);
        True(!Card(undecided, 0).Selected && !Card(undecided, 1).Selected);

        Click(guest, "ballot.option.0");
        Sequence(new[] { 2, 0 }, ballot.Counts);
        Equal("1 vote", Text(host, "ballot.count.0"));
        fixture.Advance(0.1);
        Equal("2 votes", Text(host, "ballot.count.0"));
        Equal("0 votes", Text(guest, "ballot.count.1"));
        True(!fixture.Context.Ui.Surfaces.Any(), "The ballot published an untargeted surface.");
    }

    private static void ConfirmationAndHud()
    {
        using var fixture = new BallotFixture();
        var remote = fixture.Join("avery", "Avery");
        using var ballot = fixture.Open(fixture.Request().WithSkip("Abstain")
            .WithConfirmation(BallotConfirmation.SelectThenConfirm).WithChangeAllowed(false));
        var host = fixture.Surface(fixture.Local);
        var guest = fixture.Surface(remote);
        True(!host.ActivateButton("ballot.confirm").Succeeded);
        Click(host, "ballot.option.0");
        Equal(0, ballot.Voted);
        True(Card(host, 0).Selected && !Card(guest, 0).Selected);
        Click(host, "ballot.confirm");
        Equal(1, ballot.Voted);
        True(!host.IsShown);
        var hud = fixture.Surface(fixture.Local);
        Equal(UiSurfaceKind.Hud, hud.Request.Kind);
        True(!hud.TryFindNode("ballot.confirm", out _) && !hud.TryFindNode("ballot.option.0", out _));
        fixture.Advance(0.101);
        Equal("1 vote", Text(hud, "ballot.count.0"));
        AssertAccessible(hud.Capture(new UiCaptureViewport(1920, 1080)));

        var raised = 0;
        var observedFinalState = false;
        ballot.Closed += result =>
        {
            raised++;
            observedFinalState = !ballot.IsOpen && ReferenceEquals(result, ballot.Result) && !hud.IsShown && !guest.IsShown;
        };
        Click(guest, "ballot.skip");
        Equal(1, ballot.Voted);
        Click(guest, "ballot.confirm");
        Equal(1, raised);
        True(observedFinalState);
        Equal("harbor", ballot.Result!.WinnerOptionId);
        True(!ballot.Result.Skipped && ballot.Result.Choices[remote.Id] == null);
        Equal(false, BallotFixture.Require(ballot.Close()));
        ballot.Dispose();
        Equal(1, raised);
    }

    private static void DeadlineAndExplicitClose()
    {
        using (var timed = new BallotFixture())
        {
            using var ballot = timed.Open(timed.Request(delay: 2));
            timed.Advance(1);
            True(ballot.IsOpen);
            timed.Advance(1);
            True(!ballot.IsOpen);
            Equal(null, ballot.Result!.WinnerOptionId);
            Equal(ModErrorCode.InvalidArgument, Ballots.Open(timed.Context, timed.Request(delay: 0)).ErrorCode);
        }
        using (var concurrent = new BallotFixture())
        {
            using var ballot = concurrent.Open(concurrent.Request(delay: 1));
            concurrent.Context.Time.AdvanceFrame(1);
            Click(concurrent.Surface(concurrent.Local), "ballot.option.0");
            True(!ballot.IsOpen && ballot.Voted == 0);
        }
        using (var shortDeadline = new BallotFixture())
        {
            using var ballot = shortDeadline.Open(shortDeadline.Request(delay: 0.00000001));
            shortDeadline.Advance(0);
            True(ballot.IsOpen);
            shortDeadline.Advance(0.001);
            True(!ballot.IsOpen);
        }
        using (var lateDeparture = new BallotFixture())
        {
            var other = lateDeparture.Join("avery", "Avery");
            using var ballot = lateDeparture.Open(lateDeparture.Request(delay: 1));
            Click(lateDeparture.Surface(other), "ballot.option.0");
            lateDeparture.Context.Time.AdvanceFrame(1);
            lateDeparture.Players.Remove(other.Id);
            True(!ballot.IsOpen);
            Equal(2, ballot.Result!.Eligible);
            Equal("harbor", ballot.Result.Choices[other.Id]);
        }
        using var fixture = new BallotFixture();
        using var manual = fixture.Open(fixture.Request());
        var raised = 0;
        manual.Closed += _ => throw new InvalidOperationException("fixture callback");
        manual.Closed += _ => raised++;
        Equal(true, BallotFixture.Require(manual.Close()));
        Equal(1, raised);
        Equal(0, fixture.Context.Scheduler.PendingCount);
        Equal(0, fixture.Ui(fixture.Local).Surfaces.Count);
    }

    private static void SeededTiesAndSkip()
    {
        using var fixture = new BallotFixture();
        var remote = fixture.Join("avery", "Avery");
        var template = fixture.Request().WithSkip("Abstain").WithPresentation(UiSurfaceKind.Window);
        var order = new[] { "harbor", "garden" };
        foreach (var seed in new[] { 1, 2, 1 })
        {
            using var tied = fixture.Open(template.WithTieBreak(BallotTieBreak.Random, seed));
            Click(fixture.Surface(fixture.Local), "ballot.option.0");
            Click(fixture.Surface(remote), "ballot.option.1");
            BallotFixture.Require(tied.Close());
            Equal(order[new Random(seed).Next(2)], tied.Result!.WinnerOptionId);
        }

        using (var noWinner = fixture.Open(template.WithTieBreak(BallotTieBreak.NoWinner)))
        {
            Click(fixture.Surface(fixture.Local), "ballot.option.0");
            Click(fixture.Surface(remote), "ballot.option.1");
            BallotFixture.Require(noWinner.Close());
            True(noWinner.Result!.WinnerOptionId == null && !noWinner.Result.Skipped);
        }
        using var skip = fixture.Open(template);
        Click(fixture.Surface(fixture.Local), "ballot.skip");
        Click(fixture.Surface(remote), "ballot.skip");
        BallotFixture.Require(skip.Close());
        True(skip.Result!.Skipped && skip.Result.WinnerOptionId == null);
        Equal(2, skip.Result.Voted);
        Sequence(new[] { 0, 0 }, skip.Result.Counts);
    }

    private static void ConfirmationWithChange()
    {
        using var fixture = new BallotFixture();
        var request = fixture.Request().WithConfirmation(BallotConfirmation.SelectThenConfirm);
        using var ballot = fixture.Open(request);
        var voter = fixture.Surface(fixture.Local);
        Click(voter, "ballot.option.0");
        Click(voter, "ballot.confirm");
        Click(voter, "ballot.option.1");
        Sequence(new[] { 1, 0 }, ballot.Counts);
        Click(voter, "ballot.confirm");
        Sequence(new[] { 0, 1 }, ballot.Counts);
        True(ballot.IsOpen && voter.IsShown);
    }

    private static void LeaversAndScopeStop()
    {
        using var fixture = new BallotFixture();
        var remote = fixture.Join("avery", "Avery");
        using var ballot = fixture.Open(fixture.Request().WithVotersShown(true));
        var leaving = fixture.Surface(remote);
        Click(leaving, "ballot.option.1");
        fixture.Advance(0.101);
        True(fixture.Players.Remove(remote.Id));
        fixture.Advance(0.101);
        Sequence(new[] { 0, 0 }, ballot.Counts);
        Equal("0 of 1 voted ·", Text(fixture.Surface(fixture.Local), "ballot.participation"));
        True(!leaving.IsShown);
        var rejoined = fixture.Join("avery", "Avery");
        Equal(0, fixture.Ui(rejoined).Surfaces.Count);

        Click(fixture.Surface(fixture.Local), "ballot.option.0");
        var raised = 0;
        ballot.Closed += _ => raised++;
        fixture.Context.Dispose();
        Equal(1, raised);
        Equal(1, ballot.Result!.Eligible);
        Equal(1, ballot.Result.Choices.Count);
        True(!ballot.Result.Choices.ContainsKey(remote.Id));
        Equal(0, fixture.Ui(fixture.Local).Surfaces.Count);
        Equal(0, fixture.Context.Scheduler.PendingCount);
    }

    private static void AtRest()
    {
        using var fixture = new BallotFixture();
        using var ballot = fixture.Open(fixture.Request());
        var surface = fixture.Surface(fixture.Local);
        var tree = surface.Content;
        var frame = TimeSpan.FromMilliseconds(1);
        for (var index = 0; index < 1024; index++) fixture.Context.AdvanceFrame(frame);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 4096; index++) fixture.Context.AdvanceFrame(frame);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        True(ReferenceEquals(tree, surface.Content));
        Equal(1, fixture.Context.Scheduler.PendingCount);
        Equal(0L, allocated);
        Console.WriteLine($"Open ballot at rest: {allocated} bytes across 4,096 fake frames.");
    }

    private static void Click(FakeUiSurface surface, string id) => True(BallotFixture.Require(surface.ActivateButton(id)));

    private static UiCard Card(FakeUiSurface surface, int index)
    {
        True(surface.TryFindNode("ballot.card." + index, out var node));
        return (UiCard)node!;
    }

    private static string Text(FakeUiSurface surface, string id)
    {
        True(surface.TryFindNode(id, out var node), "Missing node " + id);
        return ((UiText)node!).Text;
    }

    private static void AssertAccessible(UiTreeCapture capture)
    {
        var issues = capture.CheckAccessibility();
        True(issues.Count == 0, string.Join("; ", issues.Select(issue => issue.Kind + " " + issue.Path)));
    }

    private static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual) =>
        True(expected.SequenceEqual(actual), "Expected [" + string.Join(", ", expected) + "], got [" + string.Join(", ", actual) + "].");

    private static void Equal<T>(T expected, T actual) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), "Expected " + expected + ", got " + actual + ".");

    private static void True(bool ok, string message = "Expected a true condition.")
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
    }
}
