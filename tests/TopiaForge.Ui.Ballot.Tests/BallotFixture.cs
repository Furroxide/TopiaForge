using System.Reflection;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.Ui.Ballot.Tests;

internal sealed class BallotFixture : IDisposable
{
    private readonly MultiplayerTestRig network = MultiplayerTestRig.CreateListenServer();

    internal BallotFixture(bool host = true)
    {
        var session = host ? network.Server.Session : network.AddRemoteClient("test-guest").Session;
        var service = DispatchProxy.Create<IMultiplayerSession, DirectorySession>();
        var proxy = (DirectorySession)service;
        proxy.Session = session;
        proxy.Players = Players;
        Require(Context.Extensions.Register(service));
    }

    internal FakeModContext Context { get; } = new FakeModContext();
    internal FakePlayerDirectory Players { get; } = new FakePlayerDirectory();
    internal IPlayer Local => Players.Local!;
    internal IPlayer Join(string id, string name) => Players.Add(new ParticipantId(id), name);

    internal BallotRequest Request(double delay = 30d, string id = "location.vote") =>
        new BallotRequest(id, "Choose a location", new[]
        {
            new BallotOption("harbor", "Harbor", "Wide paths near the docks"),
            new BallotOption("garden", "Garden", "Sheltered paths between the beds"),
        }, Context.Ui.ClockTime + delay);

    internal IBallot Open(BallotRequest request, params IPlayer[] selected) =>
        Require(Ballots.Open(Context, request, selected.Length == 0 ? null : selected));

    internal FakeUiService Ui(IPlayer player) => Players.State(player.Id).Ui;

    internal FakeUiSurface Surface(IPlayer player, string id = "location.vote") =>
        Ui(player).Surfaces.Single(surface => surface.Id == id);

    internal void Advance(double seconds) => Context.AdvanceFrame(TimeSpan.FromSeconds(seconds));

    internal static T Require<T>(OperationResult<T> result) where T : notnull
    {
        if (!result.TryGetValue(out var value)) throw new InvalidOperationException(result.ErrorCode + " " + result.ErrorMessage);
        return value;
    }

    public void Dispose()
    {
        Context.Dispose();
        Context.AssertNoLeaks();
        Players.Dispose();
        network.Dispose();
    }
}

// The real public test session supplies authority and lifecycle facts. This projection
// joins it to the separately configurable FakePlayerDirectory and its targeted UI fakes.
public class DirectorySession : DispatchProxy
{
    internal IMultiplayerSession Session { get; set; } = null!;
    internal IPlayerDirectory Players { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.Name == "get_Players" ? Players : targetMethod!.Invoke(Session, args);
}
