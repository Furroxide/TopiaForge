using TopiaForge.ModManager;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private static void ExactNametagProjectionFrames()
    {
        var hidden = new ViewTarget[] { new(1, "s", "crate") };
        var effectOwner = EffectOwner("a", 0x11);
        var decorationOwner = new UiWireEnvelope("a", effectOwner.PackageDigest.Span, 1, "marks",
            Enumerable.Repeat((byte)0x22, 32).ToArray());
        var effects = new[] { new WorldViewEffectRecord(effectOwner, 1, UiScreenEffect.Fade()) };
        var legacy = new ViewSnapshot("arena", "night", VisionFog.Radius(16), hidden, effects);
        var onlyEffects = EffectFrames(legacy);
        var target = new ParticipantId("t");
        var decorated = new NametagDecoration("Role", UiTone.Danger, new UiIdentityRef("p"), UiGlyph.Flag);
        var rows = new WorldNametagRecord[]
        {
            new(effectOwner, 1, null),
            new(effectOwner, 2, [target]),
            new(decorationOwner, 130, target, decorated, removed: true),
        };
        var modern = new ViewSnapshot(legacy.World, legacy.Environment, legacy.Fog, hidden, effects, rows);
        var frames = EffectFrames(modern);
        That(frames.Length == 6 && frames[0].SequenceEqual(onlyEffects[0].Concat(new byte[] { 2, 1 })) &&
            frames[1].SequenceEqual(onlyEffects[1]) && frames[2].SequenceEqual(onlyEffects[2]) && frames[^1].SequenceEqual(onlyEffects[^1]),
            "Name tags append separate bounded counts and preserve complete legacy and record 84 chunks.");
        var packageDigest = new string('1', 64);
        var descriptorDigest = new string('2', 64);
        var defaultHeader = "010E010161" + packageDigest + "0100" + new string('0', 64);
        var themedHeader = "010E010161" + packageDigest + "01056D61726B73" + descriptorDigest;
        That(Convert.ToHexString(frames[3]) == defaultHeader + "5501010000" + "55020001017400",
            "Record 85's exact fields distinguish an all-other lease from a captured target and use the K1 envelope.");
        That(Convert.ToHexString(frames[4]) == themedHeader + "5682010161" + packageDigest + "056D61726B73" +
            descriptorDigest + "017404526F6C65030170011201",
            "Record 86's exact event envelope, badge, tone, identity, marker and removal match golden bytes.");
        That(ReadEffectFrames(frames).Same(modern), "All three v5 records round-trip through a full view alongside fog and avatar hiding.");

        var nameOnly = EffectFrames(new ViewSnapshot("arena", null, null, [], nametags: rows));
        var badCount = Change(nameOnly[0], nameOnly[0].Length - 1, 2);
        RejectNametagChunk(badCount, nameOnly[1], nameOnly[2], nameOnly[^1], "unfulfilled declared decoration count");
        RejectNametagChunk(nameOnly[0], nameOnly[1], Change(nameOnly[2], 80, (byte)'b'), nameOnly[^1], "mismatched event and root author");
        RejectNametagChunk(nameOnly[0], nameOnly[1], Change(nameOnly[2], nameOnly[2].Length - 2, 31), nameOnly[^1], "unknown marker");
        RejectNametagChunk(nameOnly[0], nameOnly[1], Change(nameOnly[2], nameOnly[2].Length - 1, 2), nameOnly[^1], "invalid removal flag");
        RejectNametagChunk(nameOnly[0], nameOnly[1], nameOnly[2][..^1], nameOnly[^1], "truncated decoration");
        RejectNametagChunk(nameOnly[0], nameOnly[1], nameOnly[2].Append((byte)0).ToArray(), nameOnly[^1], "trailing data");
        RejectNametagChunk(nameOnly[0], Change(nameOnly[1], 73, 2), nameOnly[2], nameOnly[^1], "invalid all-others flag");
        RejectNametagChunk(nameOnly[0], Change(nameOnly[1], 77, 1), nameOnly[2], nameOnly[^1], "duplicate lease id");
        RejectNametagChunk(nameOnly[0], Change(nameOnly[1], 78, 1), nameOnly[2], nameOnly[^1], "all-others with explicit targets");

        var maximum = Enumerable.Range(0, 256).Select(i => new ParticipantId("player-" + i)).ToArray();
        var bounded = new ViewSnapshot("arena", null, null, [], nametags: [new(effectOwner, 8, maximum)]);
        That(ReadEffectFrames(EffectFrames(bounded)).Same(bounded), "A wire hide carries 256 unique target ids.");
        var oversized = EffectFrames(new ViewSnapshot("arena", null, null, [], nametags:
            [new(effectOwner, 8, maximum.Append(new ParticipantId("overflow")).ToArray())]));
        RejectNametagChunk(oversized[0], oversized[1], null, oversized[^1], "257 captured target ids");
        var duplicated = EffectFrames(new ViewSnapshot("arena", null, null, [], nametags:
            [new(effectOwner, 8, [target, target])]));
        RejectNametagChunk(duplicated[0], duplicated[1], null, duplicated[^1], "repeated target id");

        var empty = new ViewSnapshot("arena", null, null, [], nametags: [new(effectOwner, 9, [])]);
        var parsed = ReadEffectFrames(EffectFrames(empty));
        That(parsed.Nametags[0].Targets is { Length: 0 }, "An explicitly empty target set never becomes a roster-following hide.");
        var bothCaps = new ViewSnapshot("arena", null, null, [], nametags: Enumerable.Range(1, 512)
            .Select(index => index % 2 == 0 ? new WorldNametagRecord(effectOwner, (ulong)index, null) :
                new WorldNametagRecord(effectOwner, (ulong)index, target, decorated)).ToArray());
        That(ReadEffectFrames(EffectFrames(bothCaps)).Same(bothCaps), "A complete view independently bounds both tables at 256 live records.");
    }

    private static void RejectNametagChunk(byte[] begin, byte[] first, byte[]? second, byte[] end, string reason)
    {
        var reader = new WorldViewWire();
        That(reader.Read(begin, out var pending) && pending == null, "Staged name-tag view has a valid begin.");
        var ready = reader.Read(first, out pending);
        if (ready && second != null) ready = reader.Read(second, out pending);
        That(pending == null && !(ready && reader.Read(end, out pending)) && pending == null,
            "The rejected name-tag projection never commits: " + reason + ".");
    }
}
