using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.ModManager.TestDoubles;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private const string SpeechKind = "robotkit.presentation-test";
    private static readonly string SpeechVoice = new('a', 64);
    private const string ProbeLine = "Relay ready";
    private static readonly string[] ProbeTags = { "Route", "Ready" };

    internal static void RunRobotCaptionWire()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        MaximumRobotCaptionFrame();
        ReopenedChallengeNeedsPresentation();
        SpokenNameSurvivesPaletteChange();
        using var rig = new ControlRig(7718, Sandbox);
        var theme = UiThemePackParser.Parse(Encoding.UTF8.GetBytes("{\"schema\":1,\"id\":\"radio\"}")).Value!;
        var catalogue = new AdmittedUiCatalogue(theme.Id, new Dictionary<string, UiThemeDescriptor> { [theme.Id] = theme });
        using var host = new SpeechEndpoint(rig, rig.Host, catalogue);
        using var previous = new SpeechEndpoint(rig, rig.AddPeer("Previous speech reader", Sandbox), catalogue, legacy: true);
        using var v3 = new SpeechEndpoint(rig, rig.AddPeer("V3 speech reader", Sandbox), catalogue, legacy: true);
        using var updated = new SpeechEndpoint(rig, rig.AddPeer("Updated speech reader", Sandbox), catalogue);
        using var late = new SpeechEndpoint(rig, rig.AddPeer("Later listener", Sandbox), catalogue);
        OfferUiContract(v3.Peer, 3);
        OfferUiContract(previous.Peer, 4);
        OfferUiContract(late.Peer, 4);

        var robot = host.Spawn();
        That(host.Owner.SetCaptionSpeaker(robot, SpeechKind, new UiSpeaker("<b>Guide</b>", new UiIdentityRef("sky"))).Succeeded,
            "The authoritative body has a literal speaker name and chosen palette identity.");
        rig.StartHosting(new InternalHostSettings("Speech presentation", 8));
        rig.JoinAndWait(v3.Peer);
        rig.JoinAndWait(previous.Peer);
        rig.JoinAndWait(updated.Peer);
        That(rig.Run(() => updated.Link.CountSent(78) == 1 && previous.Link.CountSent(72) > 0 && v3.Link.CountSent(72) > 0),
            "The updated v5 stream offers once, and both older streams send Ready.");
        rig.Run(() => false, maximumMicros: 1_200_000);
        var newId = updated.Peer.Control.SessionSnapshot.LocalParticipantId!.Value;
        var previousId = previous.Peer.Control.SessionSnapshot.LocalParticipantId!.Value;
        var oldId = v3.Peer.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(rig.Host.Control.UiContractVersionOf(oldId) == 3 && rig.Host.Control.UiContractVersionOf(previousId) == 4 &&
            rig.Host.Control.UiContractVersionOf(newId) == 5 && v3.Peer.Control.LocalUiContractVersion == 3 &&
            previous.Peer.Control.LocalUiContractVersion == 4 && updated.Peer.Control.LocalUiContractVersion == 5,
            "Real authenticated offers carry the exact v3, v4 and v5 capabilities.");
        That(v3.Link.OfferAttempts == 0 && previous.Link.CountSent(78) == 0 && updated.Link.CountSent(78) == 1 &&
            updated.Link.CountSent(72) >= 2,
            "Type 78 stays singular across Ready renewals and v3 sends no offer.");
        var (_, offeredWorld, offeredChallenge, offeredStamp, offeredEntity) = SpeechHeader(updated.Link.Last(78));
        var (_, readyWorld, readyChallenge, readyStamp, readyEntity) = SpeechHeader(updated.Link.Sent.First(entry => entry.Type == 72).Bytes);
        That(offeredEntity == 0 && readyEntity == 0 && offeredWorld == readyWorld && offeredChallenge == readyChallenge &&
            offeredStamp == readyStamp && updated.Link.Last(78).Length == 53,
            "The additional offer exactly binds the first accepted Ready without extending its bytes.");

        var rejected = host.World.Channel.Discarded;
        That(previous.Link.Inject(updated.Link.Last(78), InternalSystemTarget.Host), "The wrong peer submits a mismatched offer.");
        That(v3.Link.Inject(OfferFor(v3.Link.Last(72)), InternalSystemTarget.Host), "V3 submits a correctly shaped but unnegotiated offer.");
        That(rig.Run(() => host.World.Channel.Discarded >= rejected + 2), "Both wrong gate and unnegotiated v3 are rejected.");
        var playing = host.Owner.SayWithCaptionTagsAsync(robot, SpeechKind, ProbeLine, ProbeTags, default);
        That(rig.Run(() => previous.Factory.Plays == 1 && v3.Factory.Plays == 1 && updated.Factory.Plays == 1 &&
            updated.Ui.RobotNotes.Count == 1), "The old readers play and only the offered stream begins a remote caption.");
        var line = updated.Ui.RobotNotes.Single();
        That(line is
        {
            Thinking: false, Owner: "io.example.sandbox", Request.Text: ProbeLine, Request.Speaker.Name: "<b>Guide</b>",
            Request.Speaker.Identity.Id: "sky"
        } && line.Request.Tags.SequenceEqual(ProbeTags) && ReferenceEquals(line.Palette, theme) &&
            ReferenceEquals(line.Request.Source, updated.Factory.Replica),
            "The same eligible playback carries the exact attested theme, literal speaker, two tags and viewer-side body.");
        That(!playing.IsCompleted && previous.Ui.RobotNotes.Count == 0 && v3.Ui.RobotNotes.Count == 0 &&
            previous.Link.OldReaderRefusals == 0 && v3.Link.OldReaderRefusals == 0,
            "The old complete-frame reader accepts both older line frames without a private suffix.");
        var oldLine = host.Link.Last(73, oldId);
        var previousLine = host.Link.Last(73, previousId);
        var currentLine = host.Link.Last(73, newId);
        That(IsOldLine(oldLine) && IsOldLine(previousLine) && !IsOldLine(currentLine) &&
            currentLine.Length > oldLine.Length && currentLine.Length <= RobotSpeechWire.MaximumBytes,
            "The actual delivered 73 frames contain an exact legacy prefix and suffix only on the new stream.");
        var currentReader = OpenLine(currentLine, out var currentText);
        var decoded = UiWireCodec.ReadRobotCaption(currentReader, currentText, out var envelope);
        That(envelope.ThemeId == theme.Id && envelope.DescriptorDigest.Span.SequenceEqual(theme.Digest.Span) &&
            Convert.ToHexString(envelope.PackageDigest.Span).Equals(rig.Host.Control.UiPresentationPackageDigest(Sandbox.Id), StringComparison.OrdinalIgnoreCase) &&
            decoded.Tags.SequenceEqual(ProbeTags), "Raw bytes match the authenticated roster and exact author descriptor.");
        var malformed = currentLine.Concat(new byte[] { 0 }).ToArray();
        var freshNonce = SpeechHeader(currentLine).Nonce + 1;
        BinaryPrimitives.WriteUInt64LittleEndian(malformed.AsSpan(44, 8), freshNonce);
        var clientRejected = updated.World.Channel.Discarded;
        That(host.Link.Inject(malformed, InternalSystemTarget.Only(newId)) &&
            rig.Run(() => updated.World.Channel.Discarded > clientRejected) && updated.Factory.Plays == 1,
            "Trailing presentation bytes are rejected without starting playback.");
        var forged = (byte[])currentLine.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(forged.AsSpan(44, 8), freshNonce);
        var suffix = OpenLine(forged, out _);
        var digestOffset = forged.Length - suffix.Remaining + 1 + Encoding.UTF8.GetByteCount(Sandbox.Id);
        forged[digestOffset] ^= 1;
        clientRejected = updated.World.Channel.Discarded;
        That(host.Link.Inject(forged, InternalSystemTarget.Only(newId)) &&
            rig.Run(() => updated.World.Channel.Discarded > clientRejected) && updated.Factory.Plays == 1,
            "An unadmitted package suffix never reaches a viewer.");

        var first = host.Owner.BeginThinkingCaption(robot, SpeechKind);
        That(first != null && rig.Run(() => updated.Ui.RobotNotes.Count == 2) &&
            updated.Ui.RobotNotes[1] is { Thinking: true, Request.Speaker.Name: "<b>Guide</b>" } &&
            line.Lease.Releases == 0, "Thinking and active spoken caption coexist from the same viewer body.");
        var settled = AllocationProbe.Measure("real provider caption and thinking maintenance", () =>
        {
            host.World.Speech.Tick();
            updated.World.Speech.Tick();
        }, 4096, 64);
        That(settled == 0, "Steady speech and thinking maintenance allocates 0 B. Measured " + settled);
        rig.JoinAndWait(late.Peer);
        var lateId = late.Peer.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(rig.Host.Control.UiContractVersionOf(lateId) == 4 && late.Peer.Control.LocalUiContractVersion == 4,
            "The current host still admits an offered v4 speech stream.");
        That(rig.Run(() => late.Link.CountSent(78) == 1 && host.Link.ReceivedOffers.Contains(lateId)),
            "The host receives the later listener's fresh handshake before the end is sent.");
        first!.Dispose();
        That(rig.Run(() => updated.Ui.RobotNotes[1].Lease.Releases == 1) &&
            host.Link.CountSent(77, newId) == 2 && host.Link.CountSent(77, lateId) == 0 &&
            host.Link.CountSent(77, oldId) == 0 && host.Link.CountSent(77, previousId) == 0 && late.Ui.RobotNotes.Count == 0,
            "The end reaches exactly the prior start audience, without replay or speech-reader upgrades by UI version alone.");
        var thinking = host.Link.Sent.Where(entry => entry.Type == 77).Select(entry => SpeechHeader(entry.Bytes)).ToArray();
        That(thinking[0] == thinking[1], "Start and end share the exact world, challenge, entity and occurrence nonce.");

        rig.Run(() => false, maximumMicros: 1_150_000);
        That(host.Owner.SetCaptionSpeaker(robot, SpeechKind, null).Succeeded, "Restoring the default speaker succeeds.");
        var second = host.Owner.BeginThinkingCaption(robot, SpeechKind);
        That(second != null && rig.Run(() => late.Ui.RobotNotes.Count == 1 && updated.Ui.RobotNotes.Count == 3) &&
            late.Ui.RobotNotes[0].Request.Speaker?.Name == "Robot",
            "A fresh thinking occurrence reaches the new audience using the existing Robot default.");
        var startBefore = updated.Link.CountSent(78);
        var generation = host.World.Channel.GetGeneration(newId);
        That(rig.Host.Control.ReplaceSession().Succeeded &&
            rig.Run(() => updated.Ui.RobotResets > 0 && updated.Ui.RobotNotes[2].Lease.Releases == 1 &&
                host.World.Channel.GetGeneration(newId) != generation), "A real session replacement retires earlier playback and thinking scopes.");
        That(line.Lease.Releases == 1 && updated.Ui.RobotNotes.Count == 3, "Retirement releases speech and never replays a caption.");
        second!.Dispose();
        That(rig.Run(() => updated.Link.CountSent(78) == startBefore + 1) && updated.Ui.RobotNotes[2].Lease.Releases == 1,
            "The replacement stream makes a new offer without replaying the retired presentation.");

        Console.WriteLine("Robot speech passed real v3, earlier v4 and offered v4/v5 framing, roster, fixed thinking audience, replacement and 4,096 iterations at 0 B.");
    }

    private static void ReopenedChallengeNeedsPresentation()
    {
        using var rig = new ControlRig(7719, Sandbox);
        var theme = UiThemePackParser.Parse(Encoding.UTF8.GetBytes("{\"schema\":1,\"id\":\"radio\"}")).Value!;
        var catalogue = new AdmittedUiCatalogue(theme.Id, new Dictionary<string, UiThemeDescriptor> { [theme.Id] = theme });
        using var host = new SpeechEndpoint(rig, rig.Host, catalogue);
        using var listener = new SpeechEndpoint(rig, rig.AddPeer("Renewed challenge", Sandbox), catalogue);
        var robot = host.Spawn();
        rig.StartHosting(new InternalHostSettings("Rapid speech challenge", 3));
        rig.JoinAndWait(listener.Peer);
        var id = listener.Peer.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(rig.Run(() => listener.Link.CountSent(78) == 1 && host.Link.ReceivedOffers.Contains(id)),
            "The initial offer reached the host.");
        var first = SpeechHeader(listener.Link.Last(78));
        var now = rig.Network.Now;
        listener.SceneVersion++;
        That(rig.Run(() => listener.Link.CountSent(78) == 2), "Same-stream scene change sends a new Ready and one matching offer.");
        rig.Run(() => false, 120_000);
        var second = SpeechHeader(listener.Link.Last(78));
        That(first.World == second.World && first.Challenge != second.Challenge, "A new challenge can keep the same stream and world id.");
        _ = host.Owner.SayWithCaptionTagsAsync(robot, SpeechKind, ProbeLine, ProbeTags, default);
        That(rig.Run(() => listener.Factory.Plays == 1), "The legacy line still plays after the rapid challenge.");
        That(rig.Network.Now - now < 500_000 && listener.Ui.RobotNotes.Count == 1 && !IsOldLine(host.Link.Last(73, id)),
            "A ready challenge within the old handshake burst must still acquire captions.");

        listener.SceneVersion++;
        That(rig.Run(() => listener.Link.CountSent(78) == 3), "A second rapid scene transition emits one new offer.");
        rig.Run(() => false, 150_000);
        var starts = host.Link.CountSent(73, id);
        using (host.Owner.BeginThinkingCaption(robot, SpeechKind))
            That(host.Link.CountSent(77, id) == 0,
                "Until a matching Ready is admitted, the latched offer cannot authorize thinking.");
        rig.Run(() => false, 1_100_000);
        _ = host.Owner.SayWithCaptionTagsAsync(robot, SpeechKind, ProbeLine, ProbeTags, default);
        That(rig.Run(() => listener.Factory.Plays == 2) && listener.Ui.RobotNotes.Count == 2 &&
            host.Link.CountSent(73, id) == starts + 1 && !IsOldLine(host.Link.Last(73, id)) && listener.Link.CountSent(78) == 3,
            "A paced Ready renewal establishes caption framing without making a second offer for the same challenge.");
    }

    private static void SpokenNameSurvivesPaletteChange()
    {
        using var rig = new ControlRig(7720, Sandbox);
        var original = UiThemePackParser.Parse(Encoding.UTF8.GetBytes("""{"schema":1,"id":"radio"}""")).Value!;
        var replacement = UiThemePackParser.Parse(Encoding.UTF8.GetBytes("""
            {"schema":1,"id":"relay","identities":[{"id":"pine","name":"Pine","number":1,"color":"#286352","pattern":"stripes"}]}
            """)).Value!;
        var catalogue = new AdmittedUiCatalogue(original.Id, new Dictionary<string, UiThemeDescriptor>
        {
            [original.Id] = original,
            [replacement.Id] = replacement,
        });
        using var host = new SpeechEndpoint(rig, rig.Host, catalogue);
        using var listener = new SpeechEndpoint(rig, rig.AddPeer("Palette viewer", Sandbox), catalogue);
        var robot = host.Spawn();
        That(host.Owner.SetCaptionSpeaker(robot, SpeechKind, new UiSpeaker("Guide", new UiIdentityRef("sky"))).Succeeded,
            "The initial active palette provides sky.");
        That(host.Ui.PresentationThemeScope!.UseTheme(new UiThemeRef(replacement.Id)).Succeeded,
            "The owning display can change to a palette without sky.");
        rig.StartHosting(new InternalHostSettings("Speech palette change", 3));
        rig.JoinAndWait(listener.Peer);
        var id = listener.Peer.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(rig.Run(() => host.Link.ReceivedOffers.Contains(id)), "The local provider admits the speech offer.");
        _ = host.Owner.SayWithCaptionTagsAsync(robot, SpeechKind, ProbeLine, ProbeTags, default);
        That(rig.Run(() => listener.Factory.Plays == 1) && listener.Ui.RobotNotes.Count == 1,
            "Changing the author's palette keeps playback and the automatic named caption.");
        var note = listener.Ui.RobotNotes.Single();
        That(note.Request.Speaker is { Name: "Guide", Identity: null } && note.Request.Tags.SequenceEqual(ProbeTags) &&
            ReferenceEquals(note.Palette, replacement) && !IsOldLine(host.Link.Last(73, id)),
            "The new authenticated theme preserves the name and tags without its former swatch.");
    }

    private static void MaximumRobotCaptionFrame()
    {
        var owner = new string('m', 128);
        var kind = new string('k', 128);
        var id = new string('a', 64);
        var name = new string('界', 32);
        var text = new string('界', 512);
        var tags = new[] { new string('界', 24), new string('好', 24) };
        var sha = Enumerable.Repeat((byte)0xa2, 32).ToArray();
        var descriptor = Enumerable.Repeat((byte)0xb3, 32).ToArray();
        var request = new UiCaptionRequest(text, new UiSpeaker(name, new UiIdentityRef(id))).WithTags(tags);
        var writer = new WorldWireWriter(2560);
        RobotSpeechWire.Header(writer, 73, 9, new string('1', 32), 22, uint.MaxValue);
        writer.WriteUInt64(17);
        writer.WriteString(owner);
        writer.WriteString(kind);
        writer.WriteString(SpeechVoice);
        writer.WriteString(text);
        That(writer.Length == 1928, "The legacy prefix covers maximum legal UTF-8 text and identifiers.");
        UiWireCodec.WriteRobotCaption(writer, new UiWireEventEnvelope(owner, sha, id, descriptor), request);
        That(writer.Length == 2496 && writer.Length == 1928 + RobotSpeechWire.MaximumPresentationBytes,
            "Both bounded portions fit the unchanged 2,560-byte speech cap.");
        var bytes = writer.Segment.ToArray();
        var reader = OpenLine(bytes, out var rawText);
        var roundTrip = UiWireCodec.ReadRobotCaption(reader, rawText, out var read);
        That(roundTrip.Text == text && roundTrip.Speaker!.Equals(request.Speaker),
            "The maximum envelope round-trips full readable text and speaker.");
        That(roundTrip.Tags.SequenceEqual(tags) && read.OwnerPackageId == owner && read.ThemeId == id &&
            read.PackageDigest.Span.SequenceEqual(sha) && read.DescriptorDigest.Span.SequenceEqual(descriptor),
            "Exact bounded theme identity and both maximum tags round-trip.");
        Console.WriteLine("Maximum speech 73 frame 2496 bytes SHA-256 " + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    private static byte[] OfferFor(byte[] readiness)
    {
        var (_, world, challenge, stamp, _) = SpeechHeader(readiness);
        var writer = new WorldWireWriter(128);
        RobotSpeechWire.Header(writer, 78, world, challenge, stamp, 0);
        return writer.Segment.ToArray();
    }

    private static (byte Type, ulong World, string Challenge, ulong Nonce, ulong Entity) SpeechHeader(byte[] bytes)
    {
        var reader = new WorldWireReader();
        reader.Reset(bytes);
        if (!reader.TryReadHeader(out var type) || !reader.TryReadByte(out var version) || version != 3 ||
            !reader.TryReadUInt64(out var world) || !reader.TryReadString(32, out var challenge) ||
            !reader.TryReadUInt64(out var nonce) || !reader.TryReadVarUInt(uint.MaxValue, out var entity))
            throw new InvalidOperationException("The observed speech header is malformed.");
        return (type, world, challenge, nonce, entity);
    }

    private static WorldWireReader OpenLine(byte[] bytes, out string text)
    {
        var reader = new WorldWireReader();
        reader.Reset(bytes);
        if (!reader.TryReadHeader(out var type) || type != 73 || !reader.TryReadByte(out var version) || version != 3 ||
            !reader.TryReadUInt64(out var world) || world == 0 || !reader.TryReadString(32, out var challenge) || challenge.Length != 32 ||
            !reader.TryReadUInt64(out var nonce) || nonce == 0 || !reader.TryReadVarUInt(uint.MaxValue, out var entity) || entity == 0 ||
            !reader.TryReadUInt64(out _) || !reader.TryReadString(128, out _) || !reader.TryReadString(128, out _) ||
            !reader.TryReadString(64, out var voice) || voice.Length != 64 || !reader.TryReadString(2048, out text))
            throw new InvalidOperationException("The legacy prefix is invalid.");
        return reader;
    }

    private static bool IsOldLine(byte[] bytes) => OpenLine(bytes, out _).AtEnd;

    private sealed class SpeechEndpoint : IDisposable
    {
        private readonly FakeModLifetime lifetime = new();
        private readonly FakeWorldScene scene = new();
        private readonly FakeSceneData yard;

        internal SpeechEndpoint(ControlRig rig, ControlPeer peer, AdmittedUiCatalogue catalogue, bool legacy = false)
        {
            Peer = peer;
            var runtime = peer.Composition;
            runtime.Disconnect();
            yard = scene.AddScene("Yard");
            var replication = new MultiplayerReplication(runtime);
            World = NetworkWorld.Install(runtime, replication, scene, () => rig.Network.Now, _ => null);
            World.SceneLoaded(yard.Handle);
            var presence = MultiplayerPresence.Install(runtime, replication, new FakePresenceBackend { RecordTrails = false }, () => rig.Network.Now);
            presence.RunningWorld = static () => "world-one";
            presence.SceneVersion = () => SceneVersion;
            presence.RunningSpawn = static () => TransformState.Identity;
            var players = MultiplayerPlayers.Install(runtime, presence);
            replication.Players = players;
            players.PresentationReferences = replication;
            Ui = new ThemeProbe(lifetime, catalogue);
            var audio = new FakeAudioService(lifetime);
            players.Presentation = new MultiplayerPresentation(players, () => new PresentationSink(Ui, audio));
            peer.Runtime.Inventory.Packages.Single(package => package.Manifest.Id == Sandbox.Id).Manifest.AdmittedUi = catalogue;
            Factory = new SpeechFactory(scene, yard);
            Owner = replication.Bind(Sandbox.Id, new ModNetProfile(ModNetworkClass.Shared, ModExecutionContext.GamemodeServer), lifetime);
            Owner.Ui = Ui;
            That(Owner.RegisterReplicaFactory(SpeechKind, Factory).Succeeded && runtime.Connect(), "The real provider attaches the robot world.");
            ref var channel = ref WorldEndpoint(World.Channel);
            Link = new SpeechTap(channel!, legacy);
            channel = Link;
        }

        internal int SceneVersion = 1;
        internal ControlPeer Peer { get; }
        internal NetworkWorld World { get; }
        internal RuntimeReplication Owner { get; }
        internal SpeechFactory Factory { get; }
        internal SpeechTap Link { get; }
        internal ThemeProbe Ui { get; }

        internal IEntity Spawn()
        {
            var request = new InternalSpawnDescriptor(SpeechKind, TransformState.Identity, Array.Empty<byte>());
            var made = Owner.RequestSpawn(request, () => Factory.CreateReplica(request));
            That(made.Succeeded && made.Value != null, "The authority ledger records the host robot.");
            return made.Value!;
        }

        public void Dispose() => lifetime.Dispose();
    }

    private sealed class SpeechFactory(FakeWorldScene scene, FakeSceneData yard) : IInternalReplicaFactory, IInternalSpeechProvider
    {
        internal IEntity? Replica { get; private set; }
        internal int Plays { get; private set; }

        public OperationResult<IEntity> CreateReplica(InternalSpawnDescriptor descriptor)
        {
            var at = descriptor.Transform.Position;
            Replica = scene.Add(yard, descriptor.Kind, null, true, false, new NetVector3(at.X, at.Y, at.Z)).Entity;
            return OperationResult<IEntity>.Success(Replica);
        }

        public void ReleaseReplica(IEntity replica)
        {
            if (replica is FakeWorldEntity value) value.Object.Destroy();
        }

        public bool IsSpeechVisible(IEntity entity, bool canonical) => entity.IsAlive;
        public OperationResult<string> VoiceIdentity(IEntity entity) => OperationResult<string>.Success(SpeechVoice);

        public Task<OperationResult<bool>> PlaySpeechAsync(IEntity entity, string voice, string text, CancellationToken token)
        {
            if (voice != SpeechVoice || text != ProbeLine) return Task.FromResult(OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "Speech fixture did not match."));
            Plays++;
            var completion = new TaskCompletionSource<OperationResult<bool>>();
            token.Register(() => completion.TrySetResult(OperationResult<bool>.Failure(ModErrorCode.Cancelled, "Playback ended.")));
            return completion.Task;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "channel")]
    private static extern ref IInternalSystemChannel? WorldEndpoint(NetworkWorldChannel channel);

    private sealed class SpeechTap(IInternalSystemChannel inner, bool legacy) : IInternalSystemChannel
    {
        internal readonly List<SpeechFrame> Sent = new();
        internal readonly HashSet<ParticipantId> ReceivedOffers = new();
        internal int OldReaderRefusals { get; private set; }
        internal int OfferAttempts { get; private set; }

        public InternalSystemChannelKind Kind => inner.Kind;
        public bool IsOpen => inner.IsOpen;
        public ulong Generation => inner.Generation;
        public ulong GetGeneration(ParticipantId peer) => inner.GetGeneration(peer);
        public bool CanSend(InternalSystemTarget target, int payloadBytes) => inner.CanSend(target, payloadBytes);
        public OperationResult<int> SendDatagram(ArraySegment<byte> payload, InternalSystemTarget target) => inner.SendDatagram(payload, target);
        public bool TryReceiveDatagram(out InternalSystemDatagram datagram) => inner.TryReceiveDatagram(out datagram);
        public InternalSystemChannelStatistics GetStatistics() => inner.GetStatistics();
        public void Dispose() => inner.Dispose();

        public OperationResult<int> Send(ArraySegment<byte> payload, InternalSystemTarget target, ICollection<ParticipantId>? skipped = null)
        {
            var bytes = payload.AsSpan();
            var type = bytes.Length >= 2 ? bytes[1] : 0;
            if (type == 78)
            {
                OfferAttempts++;
                if (legacy) return OperationResult<int>.Failure(ModErrorCode.Unavailable, "Earlier reader does not send an offer.");
            }
            var result = inner.Send(payload, target, skipped);
            if (result.Succeeded && result.Value > 0 && type is >= 72 and <= 78)
                Sent.Add(new SpeechFrame(target, (byte)type, bytes.ToArray()));
            return result;
        }

        public bool TryReceive(out InternalSystemMessage message)
        {
            while (inner.TryReceive(out message))
            {
                var type = message.Payload.Length < 2 ? 0 : message.Payload[1];
                if (type == 78) ReceivedOffers.Add(message.Sender);
                if (!legacy || type is not (73 or 77) ||
                    message.Payload[1] == 73 && IsOldLine(message.Payload)) return true;
                OldReaderRefusals++;
            }
            return false;
        }

        internal bool Inject(byte[] bytes, InternalSystemTarget target) =>
            inner.Send(new ArraySegment<byte>(bytes), target).TryGetValue(out var sent) && sent == 1;
        internal byte[] Last(byte type, ParticipantId? peer = null) =>
            Sent.Last(entry => entry.Type == type && (peer == null || entry.Target.Participant.Equals(peer.Value))).Bytes;
        internal int CountSent(byte type, ParticipantId? peer = null) =>
            Sent.Count(entry => entry.Type == type && (peer == null || entry.Target.Participant.Equals(peer.Value)));
    }

    private readonly record struct SpeechFrame(InternalSystemTarget Target, byte Type, byte[] Bytes);

    private sealed partial class ThemeProbe : IRemoteRobotCaptionReceiver
    {
        internal readonly List<RobotNote> RobotNotes = new();
        internal int RobotResets { get; private set; }

        public IDisposable BeginRemoteRobotCaption(string ownerPackageId, UiCaptionRequest request, IEntity source,
            UiThemeDescriptor? identityPalette, bool thinking)
        {
            That(ReferenceEquals(source, request.Source), "The resolved body is also the replacement key.");
            var lease = new RobotCaptionLease();
            RobotNotes.Add(new RobotNote(ownerPackageId, request, identityPalette, thinking, lease));
            return lease;
        }

        public void ResetRemoteRobotCaptions()
        {
            RobotResets++;
            foreach (var note in RobotNotes) note.Lease.Dispose();
        }
    }

    private sealed record RobotNote(string Owner, UiCaptionRequest Request, UiThemeDescriptor? Palette, bool Thinking, RobotCaptionLease Lease);

    private sealed class RobotCaptionLease : IDisposable
    {
        internal int Releases { get; private set; }

        public void Dispose()
        {
            if (Releases == 0) Releases++;
        }
    }
}
