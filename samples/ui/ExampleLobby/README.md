# Example lobby

The lobby shows the current players, their talk state and readiness, and the map vote's anonymous totals. Ready changes the badge on the existing player row. Leave closes the example.

Copy all three C# files into a mod that references `TopiaForge.Ui.Ballot`. The sample takes the names of two actions registered by that mod and a feedback cue declared in one of its own theme packs.

```csharp
using TopiaForge.Mods;
using TopiaForge.Samples.Ui;

if (context.TryGetMultiplayer(out var session) && session?.Players.Local is { } local)
{
    var opened = ExampleLobby.Open(context, new[] { local }, UiSurfaceKind.Window,
        pushToTalk.Name, chat.Name, new UiSoundRef("lobby-sounds", "ready"));
    if (!opened.Succeeded) context.Logger.Warn(opened.ErrorMessage);
}
```

Use `UiSurfaceKind.Overlay` for the HUD scheme. Choose a theme that contains the default seven identities. The sample uses the actual player directory, so the eighth row has no identity. Replace the fixed 72% joining example with your map download progress when integrating a real transfer.

The mod owns voice, chat and session actions. The two key glyphs display the current bindings. The host opens the map vote from the board, and the deadline uses the host's UI clock. Pass explicit current player handles to `ExampleLobby.Open` to show the same roster on their screens. Each viewer controls their own Ready and Leave state, and only the host can start a vote.
