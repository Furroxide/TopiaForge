using TopiaForge.ModManager;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private static void ExactEffectProjectionFrames()
    {
        var hidden = new ViewTarget[] { new(1, "s", "crate") };
        var legacy = new ViewSnapshot("arena", "night", VisionFog.Radius(16), hidden);
        var frames = EffectFrames(legacy);
        That(frames.Select(Convert.ToHexString).SequenceEqual(new[]
        { "0101056172656E61056E69676874000080410001", "010201010173056372617465", "0103" }),
            "Effect-free world-view projection retains its exact pre-K4 frame bytes.");
        var first = EffectOwner("a", 0x11);
        var second = EffectOwner("b", 0x22);
        var withEffects = new ViewSnapshot(legacy.World, legacy.Environment, legacy.Fog, hidden,
        [
            new WorldViewEffectRecord(first, 1, UiScreenEffect.Vignette(UiTone.Danger, .5f, true)),
            new WorldViewEffectRecord(first, 2, UiScreenEffect.Fade(.75f, 0x123), removed: true),
            new WorldViewEffectRecord(second, 130, UiScreenEffect.Tint(UiTone.Accent, .25f, .75f)),
        ]);
        var modern = EffectFrames(withEffects);
        That(modern.Length == 5 && modern[0].AsSpan(0, frames[0].Length).SequenceEqual(frames[0]) &&
            modern[0][^1] == 3 && modern[1].SequenceEqual(frames[1]) && modern[4].SequenceEqual(frames[2]),
            "K4 appends a bounded count while keeping legacy chunks and end unchanged.");
        That(Convert.ToHexString(modern[2]) == "010E010161" + new string('1', 64) + "0100" + new string('0', 64) +
            "540100030000003F0000000001000000" + "540203000000403F0000000000230101" &&
            Convert.ToHexString(modern[3]) == "010E010162" + new string('2', 64) + "0100" + new string('0', 64) +
            "54820101060000803E0000403F00000000",
            "Record 84 fields, unsigned id, float, duration, flags, and one exact package envelope per chunk match golden bytes.");
        That(ReadEffectFrames(modern).Same(withEffects), "The same projection round-trips effects and old fog/hide records.");

        var crowded = new ViewSnapshot("arena", null, null, [], Enumerable.Range(1, 17)
            .Select(id => new WorldViewEffectRecord(first, (ulong)id, UiScreenEffect.Flash())).ToArray());
        var chunks = EffectFrames(crowded);
        That(chunks.Length == 4 && ReadEffectFrames(chunks).Same(crowded), "Seventeen rows split at the bounded sixteen-row limit.");
        var combined = chunks[1].Concat(chunks[2].Skip(71)).ToArray();
        RejectEffectFrame(chunks[0], null, combined, chunks[^1], "seventeenth record in one chunk");
        RejectEffectFrame(modern[0], modern[1], modern[2][..^1], modern[^1], "truncated record");
        RejectEffectFrame(modern[0], modern[1], modern[2].Append((byte)0).ToArray(), modern[^1], "trailing bytes");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 71, 85), modern[^1], "unknown record tag");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 72, 0), modern[^1], "zero lease id");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 73, 4), modern[^1], "unknown effect kind");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 74, 7), modern[^1], "unknown tone");
        var nonFinite = (byte[])modern[2].Clone();
        Convert.FromHexString("0000C07F").CopyTo(nonFinite, 75);
        RejectEffectFrame(modern[0], modern[1], nonFinite, modern[^1], "nonfinite strength");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 83, 2), modern[^1], "noncanonical pulse flag");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 86, 2), modern[^1], "noncanonical removal flag");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 88, 1), modern[^1], "duplicate id");
        RejectEffectFrame(modern[0], modern[1], Change(modern[2], 101, 0x80), modern[^1], "out-of-bound duration");
        RejectEffectFrame(modern[0], null, modern[2], modern[^1], "effect chunk before the hidden targets");
        RejectEffectFrame(modern[0], modern[1], modern[^1], modern[^1], "end before the announced effect records");
        var only = EffectFrames(new ViewSnapshot("arena", null, null, [],
            [new WorldViewEffectRecord(first, 1, UiScreenEffect.Fade())]));
        RejectEffectFrame(only[0], null, only[1].Append((byte)0).ToArray(), only[^1],
            "a malformed final chunk cannot later commit its otherwise complete partial rows");
        var noncanonical = only[1][..72].Concat(new byte[] { 0x81, 0 }).Concat(only[1][73..]).ToArray();
        RejectEffectFrame(only[0], null, noncanonical, only[^1], "an oversized varuint for a short id");
        var reader = new WorldViewWire();
        That(!reader.Read(Change(modern[0], modern[0].Length - 1, 0), out _), "Zero cannot be appended to a legacy begin.");
    }

    private static void EffectProjectionReplayAndAuthentication()
    {
        var session = new MultiplayerSessionId("one");
        var nextSession = new MultiplayerSessionId("two");
        var owner = EffectOwner("a", 0x11);
        var other = EffectOwner("b", 0x22);
        var originalKey = new MultiplayerPlayerKey("first-guest");
        var ready = new WorldEffectAudience(1, owner, [new WorldFlashViewer("viewer", originalKey, 5)]);
        var issued = new HostedWorldEffect(21, owner.OwnerPackageId, null, UiScreenEffect.Flash(), ready);
        That(issued.Addresses("viewer", originalKey, 5) && !issued.Addresses("viewer", originalKey, 6) &&
            !issued.Addresses("viewer", new MultiplayerPlayerKey("replacement"), 5) &&
            !issued.Addresses("late", originalKey, 5),
            "A one-shot follows the admitted identity and ready stream at issue.");
        var viewer = new UiScreenEffects();
        var received = new ReceivedWorldEffects();
        var flash = new WorldViewEffectRecord(owner, 22, UiScreenEffect.Flash(UiTone.Warning));
        var persistent = new WorldViewEffectRecord(other, 23, UiScreenEffect.Fade(.75f, 0));
        var initial = Snapshot(flash, persistent);
        That(!received.CanAccept(session, initial, envelope => envelope.OwnerPackageId == "a") && viewer.LeaseCount == 0,
            "Authentication of every owner precedes any change to the live view.");
        That(received.CanAccept(session, initial, _ => true), "The admitted owner set accepts a complete snapshot.");
        received.Accept(session, initial, viewer, 0);
        viewer.Advance(0);
        That(viewer.Current.FlashesShown == 1 && viewer.Current.FadeOpacity == .75f, "Only a committed snapshot begins the flash.");
        That(!received.CanAccept(session, Snapshot(new WorldViewEffectRecord(owner, 22, UiScreenEffect.Fade(1, 0))), _ => true),
            "A live id cannot change owner or value.");

        received.Accept(session, initial, viewer, 1_000_000);
        viewer.Advance(1_000_000);
        That(viewer.Current.FlashesShown == 1 && !viewer.IsActive(22), "A repeated baseline cannot replay an expired live id.");
        received.Accept(session, Snapshot(new WorldViewEffectRecord(owner, 22, flash.Effect, removed: true), persistent), viewer, 1_000_000);
        received.Accept(session, Snapshot(), viewer, 1_000_000);
        received.Accept(session, initial, viewer, 1_100_000);
        viewer.Advance(1_100_000);
        That(viewer.LeaseCount == 0 && viewer.Current.FlashesShown == 1, "Removal and later reset do not release the receiver replay marks.");
        received.Accept(nextSession, initial, viewer, 2_200_000);
        viewer.Advance(2_200_000);
        That(viewer.Current.FlashesShown == 2 && viewer.Current.FadeOpacity == .75f, "A new authorized session gets an independent identity range.");

        var missed = new ReceivedWorldEffects();
        var binding = new UiScreenEffects();
        missed.Accept(session, initial, null, 0);
        missed.ApplyPersistent(binding, 200_000);
        binding.Advance(200_000);
        missed.Accept(session, initial, binding, 210_000);
        binding.Advance(210_000);
        That(binding.Current.FadeOpacity == .75f && binding.Current.FlashesShown == 0,
            "A viewer that missed the first complete flash can bind later without retroactive paint.");

        static ViewSnapshot Snapshot(params WorldViewEffectRecord[] rows) => new("arena", null, null, [], rows);
    }

    private static UiWireEnvelope EffectOwner(string id, byte digest) =>
        new(id, Enumerable.Repeat(digest, 32).ToArray(), 1, null, new byte[32]);

    private static byte[][] EffectFrames(ViewSnapshot view) =>
        Enumerable.Range(0, WorldViewWire.Steps(view)).Select(step => WorldViewWire.Write(view, step)).ToArray();

    private static ViewSnapshot ReadEffectFrames(byte[][] frames)
    {
        var reader = new WorldViewWire();
        ViewSnapshot? complete = null;
        for (var index = 0; index < frames.Length; index++)
            That(reader.Read(frames[index], out complete) && (complete != null) == (index == frames.Length - 1),
                "Only the explicit end can commit a well-framed projection.");
        return complete!;
    }

    private static void RejectEffectFrame(byte[] begin, byte[]? existingChunk, byte[] bad, byte[] end, string detail)
    {
        var reader = new WorldViewWire();
        That(reader.Read(begin, out var next) && next == null &&
            (existingChunk == null || reader.Read(existingChunk, out next) && next == null) &&
            !reader.Read(bad, out next) && next == null && !reader.Read(end, out next) && next == null,
            "Malformed projection never commits: " + detail + ".");
    }

    private static byte[] Change(byte[] bytes, int index, byte replacement)
    {
        var copy = (byte[])bytes.Clone();
        copy[index] = replacement;
        return copy;
    }
}
