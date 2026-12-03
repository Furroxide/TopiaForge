using System;
using System.Linq;
using System.Text;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiArtWireTests
    {
        private static void MotionWire()
        {
            var cue = new UiSoundRef("survival", "wave.start", AssetDigest);
            var switcher = new UiAnimatedSwitcher("switch", new UiText("Prepare"), "phase",
                UiTransition.Typewriter, UiTransition.SlideUp, cue);
            var switchPayload = SwitcherPayload();
            var read = RoundTrip(switcher, switchPayload);
            Check(read is
            {
                Id: "switch", Key: "phase", Enter: UiTransition.Typewriter, Exit: UiTransition.SlideUp,
                Child: UiText { Text: "Prepare" }, Cue.PackId: "survival", Cue.SoundId: "wave.start"
            } &&
                read.Cue.DescriptorDigest.Span.SequenceEqual(AssetDigest),
                "Tag 80 preserves the stable key, exact transition bytes, cue fingerprint and typed text child.");
            Check(RoundTrip(new UiAnimatedSwitcher("switch", null, ""), SwitcherPayload(key: "", enter: 1,
                    exit: 1, cueFlag: 0, childFlag: 0)).Child == null,
                "An empty switcher encodes both optional values as absent.");

            var key = new string('界', 64);
            var layout = new UiColumn(new UiText("One"), new UiText("Two"));
            var stagger = new UiStaggered("stagger", layout, key, UiTransition.Pop, intervalMs: 120);
            var before = StaggerPayload(key, 7, 120, Encode(layout, envelope: null));
            Check(RoundTrip(stagger, before) is { IntervalMs: 120, Transition: UiTransition.Pop, Child: UiColumn } recovered &&
                recovered.Key == key,
                "Tag 81 counts key units rather than bytes and retains the exact permitted layout.");
            Check(UiWireCodec.RequiredContractVersion(new UiColumn(new UiText("Old sibling"), switcher, stagger)) == 5,
                "Older siblings cannot hide the K4 motion gate.");
            var torn = new WorldWireWriter();
            Throws<ArgumentException>(() => UiWireCodec.Write(torn, switcher));
            var authoredCue = new UiAnimatedSwitcher("unprepared", new UiText("Ready"), cue: new UiSoundRef("survival", "wave.start"));
            Throws<ArgumentException>(() => UiWireCodec.Write(torn, authoredCue, envelope: Envelope));
            Check(torn.Length == 0, "Missing ownership or cue admission is refused before any bytes are written.");

            foreach (var bad in new[]
            {
                SwitcherPayload(key: new string('w', 65)), SwitcherPayload(key: "bad\nkey"),
                SwitcherPayload(enter: 9), SwitcherPayload(exit: 9), SwitcherPayload(cueFlag: 2),
                SwitcherPayload(pack: "Invalid"), SwitcherPayload(childFlag: 2), SwitcherPayload(childTag: 0),
                SwitcherPayload(childTag: 2), switchPayload[..^1], switchPayload.Concat(new byte[] { 0 }).ToArray(),
                StaggerPayload("", 8, 40, new byte[] { 2, 0 }), StaggerPayload("", 7, 19, new byte[] { 2, 0 }),
                StaggerPayload("", 7, 121, new byte[] { 2, 0 }), StaggerPayload("", 7, 40, new byte[] { 4, 0 }),
            })
                BadPayload(bad);
            StingerMotionStyle();
            SurfaceMotionWire();
            Console.WriteLine("K4 motion passed exact tags 80 and 81, purpose-specific stinger fields and version 5.");
        }

        private static void SurfaceMotionWire()
        {
            var tree = new UiText("Readiness");
            var stock = new UiSurfaceRequest("overlay", "Readiness", "", UiSurfaceKind.Overlay, 400, 260, tree);
            var explicitDefault = stock.WithTransition(UiTransition.SlideUp, UiTransition.Fade);
            var explicitNone = stock.WithTransition(UiTransition.None, UiTransition.None);
            var stockHud = new UiSurfaceRequest("hud", "Readiness", "", UiSurfaceKind.Hud, 280, 112, tree);
            var clearedHud = stockHud.WithTransition(UiTransition.Pop).WithTransition(UiTransition.None);
            Check(stock.Enter == UiTransition.SlideUp && stock.Exit == UiTransition.Fade && stock.ExplicitTransition == null &&
                explicitDefault.ExplicitTransition == (UiTransition.SlideUp, UiTransition.Fade) &&
                explicitNone.ExplicitTransition == (UiTransition.None, UiTransition.None) &&
                clearedHud.Enter == UiTransition.None && clearedHud.Exit == UiTransition.None && clearedHud.ExplicitTransition == null,
                "Surface getters preserve the implicit overlay separately from either authored pair and normalize HUD None.");
            Check(explicitDefault.WithDismissible(false).WithTheme(new UiThemeRef("survival")).ExplicitTransition ==
                explicitDefault.ExplicitTransition && stockHud.WithTransition(UiTransition.Pop).WithHudAnchor(UiHudAnchor.Left)
                    .WithHudVisibility(UiHudVisibility.Always).Exit == UiTransition.Pop,
                "Copying theme, dismissal and HUD placement preserves authored motion.");
            Throws<ArgumentOutOfRangeException>(() => stock.WithTransition(UiTransition.Typewriter, UiTransition.Fade));
            Throws<ArgumentOutOfRangeException>(() => stockHud.WithTransition(UiTransition.Fade, UiTransition.Typewriter));
            Throws<InvalidOperationException>(() => new UiSurfaceRequest("window", "Window", "").WithTransition(UiTransition.Fade));
            Throws<InvalidOperationException>(() => new UiSurfaceRequest("tool", "Tool", "", UiSurfaceKind.FullscreenTool)
                .WithTransition(UiTransition.None));

            // The K2 composition record is the envelope and tree followed by dismissibility.
            var legacy = Encode(tree, Envelope).Concat(new byte[] { 1 }).ToArray();
            Check(Write(stock, Envelope).SequenceEqual(legacy) &&
                Write(explicitDefault, Envelope).SequenceEqual(legacy.Concat(new byte[] { 3, 1 })) &&
                Write(explicitNone, Envelope).SequenceEqual(legacy.Concat(new byte[] { 0, 0 })) &&
                Write(clearedHud, null).SequenceEqual(Encode(tree, envelope: null)),
                "The implicit overlay preserves exact K2 bytes and an explicitly equal pair still adds the exact v5 trailer.");
            Check(Read(legacy, UiSurfaceKind.Overlay) == null &&
                Read(Write(explicitDefault, Envelope), UiSurfaceKind.Overlay) == (UiTransition.SlideUp, UiTransition.Fade) &&
                Read(Write(explicitNone, Envelope), UiSurfaceKind.Overlay) == (UiTransition.None, UiTransition.None) &&
                Read(Write(stockHud.WithTransition(UiTransition.Pop, UiTransition.SlideLeft), Envelope), UiSurfaceKind.Hud) ==
                    (UiTransition.Pop, UiTransition.SlideLeft),
                "The v5 reader applies authored fields and preserves absent options for a K2 overlay.");
            foreach (var suffix in new byte[][] { new byte[] { 8, 1 }, new byte[] { 1, 8 }, new byte[] { 3 },
                new byte[] { 3, 1, 0 }, new byte[] { 9, 1 } })
                Throws<ArgumentException>(() => Read(legacy.Concat(suffix).ToArray(), UiSurfaceKind.Overlay));
            Throws<ArgumentException>(() => Read(Encode(tree, envelope: null).Concat(new byte[] { 1, 1 }).ToArray(), UiSurfaceKind.Hud));
            Throws<ArgumentException>(() => Read(Encode(tree, Envelope).Concat(new byte[] { 1, 1 }).ToArray(), UiSurfaceKind.Window));
            Throws<ArgumentException>(() => Write(stockHud.WithTransition(UiTransition.Fade), null));

            static byte[] Write(UiSurfaceRequest request, UiWireEnvelope? authority)
            {
                var writer = new WorldWireWriter();
                UiWireCodec.WriteSurfaceComposition(writer, request, request.Content, "", retained: false, authority);
                return writer.Segment.AsSpan().ToArray();
            }

            static (UiTransition, UiTransition)? Read(byte[] bytes, UiSurfaceKind kind)
            {
                var reader = new WorldWireReader();
                reader.Reset(bytes);
                UiWireCodec.ReadWithEnvelope(reader, (_, _) => { }, "", out var authority);
                _ = UiWireCodec.ReadSurfaceDismissible(reader, kind);
                var motion = UiWireCodec.ReadSurfaceTransition(reader, kind, authority);
                UiWireCodec.End(reader);
                return motion;
            }
        }

        private static byte[] SwitcherPayload(string key = "phase", byte enter = 8, byte exit = 3, byte cueFlag = 1,
            string pack = "survival", byte childFlag = 1, byte childTag = 1)
        {
            var writer = new WorldWireWriter();
            writer.WriteByte(80);
            writer.WriteString("switch");
            writer.WriteString(key);
            writer.WriteByte(enter);
            writer.WriteByte(exit);
            writer.WriteByte(cueFlag);
            if (cueFlag != 0)
            {
                writer.WriteString(pack);
                foreach (var value in AssetDigest) writer.WriteByte(value);
                writer.WriteString("wave.start");
            }
            writer.WriteByte(childFlag);
            if (childFlag != 0)
            {
                writer.WriteByte(childTag);
                if (childTag == 1)
                {
                    writer.WriteString("Prepare");
                    writer.WriteByte((byte)UiTextStyle.Body);
                    writer.WriteByte((byte)UiTone.Neutral);
                }
                else if (childTag == 2) writer.WriteVarUInt(0);
            }
            return writer.Segment.AsSpan().ToArray();
        }

        private static byte[] StaggerPayload(string key, byte transition, byte intervalMs, byte[] child)
        {
            var writer = new WorldWireWriter();
            writer.WriteByte(81);
            writer.WriteString("stagger");
            writer.WriteString(key);
            writer.WriteByte(transition);
            writer.WriteByte(intervalMs);
            foreach (var value in child) writer.WriteByte(value);
            return writer.Segment.AsSpan().ToArray();
        }

        private static void StingerMotionStyle()
        {
            var stock = Style("");
            var pop = Style(",\"enter\":\"pop\"");
            var fade = Style(",\"enter\":\"fade\",\"exit\":\"none\"");
            Check(stock.MinimumWireVersion == 3 && stock.Styles["stinger.wave"].Component is { Enter: null, Exit: null } &&
                pop.MinimumWireVersion == 5 && pop.Styles["stinger.wave"].Component is { Enter: UiTransition.Pop, Exit: null } &&
                fade.Styles["stinger.wave"].Component is { Enter: UiTransition.Fade, Exit: UiTransition.None } &&
                !pop.Digest.Span.SequenceEqual(stock.Digest.Span) && !fade.Digest.Span.SequenceEqual(pop.Digest.Span),
                "Only authored stinger motion advances the wire floor and changing either preset changes the descriptor.");
            Check(!Parse(Theme(",\"enter\":\"typewriter\"")).Succeeded &&
                !Parse(Theme(",\"exit\":\"slideup\"")).Succeeded &&
                !Parse(Theme(",\"enter\":\"pop\"", target: "card")).Succeeded,
                "Typewriter, unknown spellings and stinger fields on other targets are rejected.");

            var component = Parse("""
                {"schema":1,"id":"motion-proof","components":{
                  "stinger":{"radius":"card","border":"strong","shadow":"card","enter":"fadeScale"}
                }}
                """).Value!;
            Check(component.MinimumWireVersion == 5 && component.Components[UiThemeTarget.Stinger].Enter == UiTransition.FadeScale,
                "The stock stinger component can opt into a distinct motion preset.");

            static UiThemeDescriptor Style(string extras) => Parse(Theme(extras)).Value!;
            static OperationResult<UiThemeDescriptor> Parse(string package) =>
                UiThemePackParser.Parse(Encoding.UTF8.GetBytes(package));
            static string Theme(string extras, string target = "stinger") =>
                "{\"schema\":1,\"id\":\"motion-proof\",\"styles\":[{\"id\":\"stinger.wave\",\"target\":\"" + target +
                "\",\"radius\":\"card\",\"border\":\"strong\",\"shadow\":\"card\"" + extras + "}]}";
        }
    }
}
