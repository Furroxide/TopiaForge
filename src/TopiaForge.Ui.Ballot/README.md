# TopiaForge.Ui.Ballot

Create targeted votes from a TopiaForge mod that declares the Multiplayer runtime provider. Open the ballot on the host. Pass a deadline from `context.Ui.ClockTime` and either the intended voters or the current player directory.

```csharp
var request = new BallotRequest("location.vote", "Choose a location", new[]
{
    new BallotOption("harbor", "Harbor"),
    new BallotOption("garden", "Garden")
}, context.Ui.ClockTime + 20).WithSkip("Abstain");

var opened = Ballots.Open(context, request);
if (opened.TryGetValue(out var ballot))
    ballot.Closed += result => OfferLocation(result.WinnerOptionId);
```

Only host code can read individual choices from the final result. Voters see anonymous counts. A skip choice is recorded as null in the result and can win only with more votes than every option. Disposing an open ballot closes it, as does stopping its owning mod scope.

## Example lobby

The package includes [the Example Lobby source](examples/ExampleLobby/README.md). It uses the player directory, readiness badges and a map ballot with anonymous counts. The source also lives in `samples/ui/ExampleLobby` in the repository.
