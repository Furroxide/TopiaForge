using System.Reflection;
using System.Security.Cryptography;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;
using TopiaForge.Samples.Ui;
using TopiaForge.UiGallery.Pages;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunPairedLobby()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        var palettes = ReadPairedLobbyPalettes();
        using var rig = new ControlRig(253, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true, palettes);
        var readyPeer = rig.AddPeer("Lobby guest", Sandbox);
        using var guest = new UiDeliveryEndpoint(readyPeer, () => rig.Network.Now, author: false, palettes);
        guest.Ui.AllowReplacementTitleOverlap = true;

        rig.StartHosting(new InternalHostSettings("Example Lobby pair", 4));
        using var fake = new FakeModContext();
        var origin = host.Players.Bind(Sandbox.Id, true, fake.Logger, fake.Lifetime, fake.LocalPlayer, host.Ui, new ModInputActivity());
        origin.AppearanceProfile = new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer);
        using var directory = new PlayerDirectory(() => rig.Host.Session.Snapshot, () => 0, origin);
        origin.Directory = directory;
        var session = DispatchProxy.Create<IMultiplayerSession, PairedBallotSessionProxy>();
        var roster = (PairedBallotSessionProxy)session;
        roster.Provider = rig.Host.Session;
        roster.Directory = directory;
        That(fake.Extensions.Register(session).Succeeded, "The paired fixture uses the authenticated host directory.");

        var context = DispatchProxy.Create<IModContext, PairedLobbyContextProxy>();
        var boundary = (PairedLobbyContextProxy)context;
        boundary.Fake = fake;
        boundary.Ui = host.Ui;
        origin.ViewContext = context;
        foreach (var marker in new[] { GalleryRemotePreview.OptInFile, GalleryRemoteLobby.OptInFile })
            That(fake.Files.WriteDataTextAsync(marker, "").GetAwaiter().GetResult().Succeeded, "Arm the ordinary F7 loader entry.");
        var mod = new MultiplayerAcceptanceMod();
        mod.Load(context);
        try
        {
            foreach (var action in new[] { LobbyGalleryFixture.Talk, LobbyGalleryFixture.Chat })
                host.Ui.RegisterActionFixture(new InputActionDefinition(action, action, LobbyGalleryFixture.Defaults(action)!));

            Press();
            That(host.Ui.Art!.Surfaces.Count == 0, "A solo listen host opens no paired Example Lobby.");
            rig.JoinAndWait(readyPeer);
            var local = host.Ui.Art.Surfaces;
            var received = guest.Ui.Art!.Surfaces;
            ArtCanvas? currentHost = null;
            ArtCanvas? currentGuest = null;
            for (var variant = 0; variant < 4; variant++)
            {
                var old = currentGuest;
                Press();
                That(rig.Run(() => received.TryGetValue(ExampleLobbyLayout.Title, out var found) && !ReferenceEquals(found, old)),
                    $"The normal F7 loader entry sends the complete Lobby through the real provider (variant {variant}, " +
                    $"host rejected {host.Players.Rejected}, guest rejected {guest.Players.Rejected}). " +
                    string.Join(" ", fake.Logger.Entries.Select(entry => entry.Message)));
                currentHost = local[ExampleLobbyLayout.Title];
                currentGuest = received[ExampleLobbyLayout.Title];
                var themeId = variant >= 2 ? "survival" : null;
                That(currentGuest.SurfaceKind == (variant % 2 == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Overlay) &&
                    currentGuest.Theme.Envelope is { } envelope && envelope.OwnerPackageId == Sandbox.Id && envelope.ThemeId == themeId &&
                    FindNode<UiSteps>(currentGuest.Content, "lobby.steps").Steps.Count == 3 &&
                    FindNode<UiParticipant>(currentGuest.Content, "lobby.participant.2").Identity?.Id == "sky" &&
                    FindNode<UiKeyGlyph>(currentGuest.Content, "lobby.chat-key").WireDefaults.Count == 1 &&
                    FindNode<UiAnimatedSwitcher>(currentGuest.Content, "lobby.ready.2").Cue!.DescriptorDigest.Span.SequenceEqual(
                        palettes.TryGet(LobbyGalleryFixture.PairedSoundPack, out var sound) ? sound.Digest.Span : default),
                    "The authenticated receiver gets the three steps, exact identity and bound input and sound data.");
                That(UiLayoutTree.TryFind(currentHost.Content, ExampleLobbyLayout.OpenVote, out _, out _) &&
                    !UiLayoutTree.TryFind(currentGuest.Content, ExampleLobbyLayout.OpenVote, out _, out _),
                    "Only the host has the Open map vote action.");
            }

            Act(currentGuest!, ExampleLobbyLayout.ToggleReady);
            That(rig.Run(() => FindNode<UiAnimatedSwitcher>(currentGuest!.Content, "lobby.ready.2").Key == "ready") &&
                ReferenceEquals(currentGuest, received[ExampleLobbyLayout.Title]) &&
                FindNode<UiText>(currentHost!.Content, "lobby.ready-count").Text == "1 ready",
                "The addressed Ready callback updates both retained lobby boards.");
            Act(currentHost!, ExampleLobbyLayout.OpenVote);
            That(rig.Run(() => received.ContainsKey(ExampleLobbyLayout.VoteTitle)), "The host opens the actual OnSelect ballot for both viewers.");
            Act(received[ExampleLobbyLayout.VoteTitle], "ballot.option.1");
            That(rig.Run(() =>
            {
                fake.AdvanceFrame(TimeSpan.FromMilliseconds(110));
                return FindNode<UiText>(currentGuest!.Content, "lobby.map-count.rooftop-yard").Text == "1 vote";
            }) && FindNode<UiText>(currentHost!.Content, "lobby.map-count.rooftop-yard").Text == "1 vote",
                "Only anonymous counts cross the two retained Lobby boards.");

            Act(currentGuest!, ExampleLobbyLayout.Leave);
            That(rig.Run(() => !received.ContainsKey(ExampleLobbyLayout.Title)) && local.ContainsKey(ExampleLobbyLayout.Title),
                "The guest's Leave closes that board and keeps the host board.");

            var observerPeer = rig.AddPeer("Other lobby viewer", Sandbox);
            using var observer = new UiDeliveryEndpoint(observerPeer, () => rig.Network.Now, author: false, palettes);
            rig.JoinAndWait(observerPeer);
            That(rig.Run(() => local.Count == 0 && received.Count == 0),
                "A different ready guest retires the original exact pair and its ballot.");
            Press();
            That(local.Count == 0 && received.Count == 0 && observer.Ui.Art!.Surfaces.Count == 0,
                "An ambiguous ready audience receives no Lobby board.");
            observerPeer.Control.Leave();
            That(rig.Run(() => rig.Host.Session.Snapshot.Participants.Count(row => row.IsConnected) == 2),
                "Only the original ready pair is present again.");
            Press();
            That(rig.Run(() => local.ContainsKey(ExampleLobbyLayout.Title) && received.ContainsKey(ExampleLobbyLayout.Title)),
                "The original guest can open a fresh paired Lobby after the competing observer leaves.");
            readyPeer.Control.Leave();
            That(rig.Run(() => local.Count == 0 && received.Count == 0) && host.Ui.Themes.SelectedTheme == null,
                "A departed pair retires both boards, the map ballot and the scope's palette.");
        }
        finally { mod.Unload(); }
        Console.WriteLine("F7 Example Lobby passed four authenticated palettes and schemes, exact tag 61, retained Ready and ballot, and retirement.");

        void Press()
        {
            fake.Input.SetValue(GalleryRemotePreview.InputAction, 1f);
            fake.AdvanceFrame(TimeSpan.FromMilliseconds(16));
            fake.Input.SetValue(GalleryRemotePreview.InputAction, 0f);
            fake.AdvanceFrame(TimeSpan.Zero);
        }

        static void Act(ArtCanvas surface, string id)
        {
            var button = FindNode<UiButton>(surface.Content, id);
            That(button.Enabled, "The expected lobby control is enabled.");
            button.Activated();
        }
    }

    private static AdmittedUiCatalogue ReadPairedLobbyPalettes()
    {
        var root = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (root != null && !File.Exists(Path.Combine(root.FullName, "TopiaForge.slnx"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("The paired Lobby needs the source fixture.");
        var resources = new Dictionary<string, UiThemeDescriptor>(StringComparer.Ordinal);
        Add("mods/TopiaForge.UiGallery", "survival");
        Add("tests/TopiaForge.MultiplayerAcceptanceMod", LobbyGalleryFixture.PairedSoundPack);
        return new AdmittedUiCatalogue(null, resources);

        void Add(string package, string id)
        {
            var path = Path.Combine(root.FullName, package);
            var result = UiThemePackParser.Parse(File.ReadAllBytes(Path.Combine(path, "ui", "themes", id + ".json")),
                packaged: true, expectedId: id, fileHash: file => SHA256.HashData(File.ReadAllBytes(Path.Combine(path, file))));
            That(result.TryGetValue(out var palette), "Load each exact source-bound Lobby palette. " + result.ErrorMessage);
            resources.Add(id, palette!);
        }
    }
}

public class PairedLobbyContextProxy : DispatchProxy
{
    internal FakeModContext Fake { get; set; } = null!;
    internal IUiService Ui { get; set; } = null!;
    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        method?.Name == "get_Ui" ? Ui : method!.Invoke((IModContext)Fake, args);
}
