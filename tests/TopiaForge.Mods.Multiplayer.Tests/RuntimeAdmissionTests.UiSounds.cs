using System.Text;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.Internal;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunSoundWire()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        var pack = SoundPack(0.8f);
        var changedPack = SoundPack(0.9f);
        var catalogue = SoundCatalogue(pack);
        using var rig = new ControlRig(207, Sandbox);
        long? now = null;
        using var host = new UiDeliveryEndpoint(rig.Host, () => now ?? rig.Network.Now, author: true, catalogue);
        That(host.Ui.Themes.UseTheme(new UiThemeRef("chrome")).Succeeded, "Choose an independent theme for the surface.");
        var older = rig.AddPeer("Earlier viewer", Sandbox);
        using var legacy = new UiDeliveryEndpoint(older, () => rig.Network.Now, author: false, catalogue);
        OfferUiContract(older, InternalUiPresentationContract.IdentityVersion);
        var peer = rig.AddPeer("Sound viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false, catalogue);
        var bystander = rig.AddPeer("Other viewer", Sandbox);
        using var other = new UiDeliveryEndpoint(bystander, () => rig.Network.Now, author: false, SoundCatalogue(changedPack));
        rig.StartHosting(new InternalHostSettings("Sound cue audience", 6));
        rig.JoinAndWait(older);
        rig.JoinAndWait(peer);
        rig.JoinAndWait(bystander);
        var oldTarget = OverlayTarget(rig, host, older);
        var target = OverlayTarget(rig, host, peer);
        var otherTarget = OverlayTarget(rig, host, bystander);
        var cue = new UiSoundRef(pack.Id, "cue.0");

        That(oldTarget.Ui.PlaySound(cue).ErrorCode == ModErrorCode.Unavailable && legacy.Ui.RemoteSounds.Count == 0,
            "A v4 player cannot receive a SoundCue.");
        That(target.Ui.PlaySound(new UiSoundRef(pack.Id, "missing")).ErrorCode == ModErrorCode.NotFound &&
            target.Ui.PlaySound(new UiSoundRef(pack.Id, cue.SoundId, changedPack.Digest.Span)).ErrorCode == ModErrorCode.InvalidArgument,
            "A missing declaration and a foreign bound descriptor are refused before a send.");
        var localId = rig.Host.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(host.Directory!.TryGet(localId, out var local) && local!.Ui.PlaySound(cue).Succeeded &&
            host.Ui.LocalSounds.SequenceEqual(new[] { cue }), "Locally addressed play takes the normal viewer service with no wire frame.");

        now = rig.Network.Now;
        That(target.Ui.PlaySound(cue).Succeeded && target.Ui.PlaySound(cue).Succeeded &&
            rig.Run(() => guest.Ui.RemoteSounds.Count == 1),
            "The exact v5 recipient receives one cue for simultaneous duplicates.");
        var played = guest.Ui.RemoteSounds.Single();
        That(played.Owner == Sandbox.Id && ReferenceEquals(played.Catalogue, catalogue) &&
            played.Ref.DescriptorDigest.Span.SequenceEqual(pack.Digest.Span) && ReferenceEquals(played.Entry, pack.FindSound(cue.SoundId)) &&
            other.Ui.RemoteSounds.Count == 0 && host.Ui.RemoteSounds.Count == 0 && legacy.Ui.RemoteSounds.Count == 0,
            "The receiver hands only the authenticated owner and exact declared AudioClip metadata to the addressed sink.");

        var signed = Convert.FromHexString(rig.Host.Control.UiPresentationPackageDigest(Sandbox.Id)!);
        Reject(otherTarget.Id.Value, signed, pack.Digest.Span, cue.SoundId);
        Reject(target.Id.Value, new byte[32], pack.Digest.Span, cue.SoundId);
        Reject(target.Id.Value, signed, changedPack.Digest.Span, cue.SoundId);
        Reject(target.Id.Value, signed, pack.Digest.Span, "absent");
        That(otherTarget.Ui.PlaySound(cue).Succeeded, "The host cannot read the remote viewer's local package availability.");
        rig.Run(() => false, maximumMicros: 80_000);
        That(guest.Ui.RemoteSounds.Count == 1 && other.Ui.RemoteSounds.Count == 0,
            "Other copies of a similarly named pack cannot play a valid package's cue.");

        for (var index = 1; index < 16; index++)
            That(target.Ui.PlaySound(new UiSoundRef(pack.Id, "cue." + index)).Succeeded, "The sixteen distinct-cue burst is available.");
        var extra = new UiSoundRef(pack.Id, "cue.16");
        That(target.Ui.PlaySound(extra).ErrorCode == ModErrorCode.RateLimited &&
            rig.Run(() => guest.Ui.RemoteSounds.Count == 16), "A seventeenth cue is refused while all admitted cues arrive.");
        now += 124_999;
        That(target.Ui.PlaySound(extra).ErrorCode == ModErrorCode.RateLimited, "A token cannot refill early.");
        now++;
        That(target.Ui.PlaySound(extra).Succeeded && rig.Run(() => guest.Ui.RemoteSounds.Count == 17),
            "Exactly one token refills after 125 milliseconds.");

        var initial = new UiAnimatedSwitcher("phase", new UiText("Ready"), key: "ready", cue: cue);
        var request = new UiSurfaceRequest("sound-motion", "Sound motion", "", content: initial);
        using var surface = target.Ui.CreateSurface(request).Value!;
        var remote = guest.Ui.Art!.Surfaces;
        That(surface != null && rig.Run(() => remote.ContainsKey(request.Title)) &&
            remote[request.Title].Content is UiAnimatedSwitcher { Key: "ready", Cue: { } received } &&
            received.DescriptorDigest.Span.SequenceEqual(pack.Digest.Span) &&
            remote[request.Title].Theme.Envelope!.ThemeId == "chrome",
            "The retained v5 switcher carries its own pack digest independently of the surface descriptor.");
        var invalid = new UiAnimatedSwitcher("phase", new UiText("Start"), key: "start", cue: new UiSoundRef(pack.Id, "missing"));
        That(surface!.SetContent(invalid).ErrorCode == ModErrorCode.NotFound &&
            ((UiAnimatedSwitcher)remote[request.Title].Content!).Key == "ready",
            "An undeclared cue cannot commit a replacement on either side.");
        var updated = new UiAnimatedSwitcher("phase", new UiText("Start"), key: "start", cue: cue);
        That(surface.SetContent(updated).Succeeded && rig.Run(() => remote[request.Title].Content is UiAnimatedSwitcher { Key: "start" }) &&
            guest.Ui.RemoteSounds.Count == 17 && other.Ui.Art!.Surfaces.Count == 0,
            "A successful retained update carries the new key and creates no separate cue event or recipient leak.");

        guest.Players.Presentation!.Reset();
        rig.Run(() => false, maximumMicros: 100_000);
        That(guest.Ui.RemoteSounds.Count == 0 && guest.Ui.SoundResets > 0, "A Players reset ends the transient sound inbox without replay.");
        Console.WriteLine("K4 SoundCue passed negotiated routing, exact package and pack binding, per-viewer limits and retained revision delivery.");

        void Reject(string audience, ReadOnlySpan<byte> ownerDigest, ReadOnlySpan<byte> descriptorDigest, string soundId)
        {
            var writer = new WorldWireWriter();
            writer.Begin(UiSoundDelivery.EventKind);
            writer.WriteString(string.Empty);
            writer.WriteString(audience);
            UiWireCodec.WriteSoundCue(writer, new UiWireEventEnvelope(Sandbox.Id, ownerDigest, null, new byte[32]),
                new UiSoundRef(pack.Id, soundId, descriptorDigest));
            var previous = guest.Players.Rejected;
            That(host.Players.Channel!.Send(writer.Segment, InternalSystemTarget.Only(target.Id)).Succeeded &&
                rig.Run(() => guest.Players.Rejected == previous + 1), "The viewer rejects an invalid cue before the playback boundary.");
        }
    }

    private static UiThemeDescriptor SoundPack(float gain)
    {
        var entries = Enumerable.Range(0, 17).Select(index => FormattableString.Invariant($$"""
            {"id":"cue.{{index}}","bundlePath":"ui/sounds.bundle","assetName":"cue-{{index}}",
             "licensePath":"LICENSES/demo.txt","category":"notification","label":"Clank","volume":{{gain}}}
            """));
        var json = "{\"schema\":1,\"id\":\"cues\",\"sounds\":[" + string.Join(',', entries) + "]}";
        return UiThemePackParser.Parse(Encoding.UTF8.GetBytes(json)).Value!;
    }

    private static AdmittedUiCatalogue SoundCatalogue(UiThemeDescriptor pack) =>
        new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor>(StringComparer.Ordinal)
        {
            [pack.Id] = pack,
            ["chrome"] = UiThemePackParser.Parse("""{"schema":1,"id":"chrome"}"""u8).Value!,
        });

    private sealed partial class ThemeProbe : IUiSoundService, IRemoteUiSoundReceiver
    {
        internal readonly List<UiSoundRef> LocalSounds = new();
        internal readonly List<(string Owner, AdmittedUiCatalogue Catalogue, UiSoundRef Ref, UiThemeSound Entry)> RemoteSounds = new();
        internal int SoundResets;
        public IUiSoundService Sounds => this;

        OperationResult<bool> IUiSoundService.Play(UiSoundRef sound)
        {
            LocalSounds.Add(sound);
            return UiPresentationTheme.Allowed;
        }

        Task<OperationResult<bool>> IUiSoundService.PreloadAsync(UiSoundRef sound, CancellationToken cancellationToken) =>
            Task.FromResult(UiPresentationTheme.Allowed);

        public OperationResult<bool> PlayRemoteSound(string owner, AdmittedUiCatalogue catalogue, UiSoundRef sound, UiThemeSound entry)
        {
            RemoteSounds.Add((owner, catalogue, sound, entry));
            return UiPresentationTheme.Allowed;
        }

        public void ResetRemoteSounds()
        {
            RemoteSounds.Clear();
            SoundResets++;
        }
    }
}
