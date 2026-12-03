using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiParticipantContractTests
    {
        internal static void Run(bool report)
        {
            IdentityAndSpeakerValues();
            FactoriesKeepTheParticipantOpaque();
            SpeakerFactoryCapturesBoundedPlainText();
            IdentityTintUsesPreparedMaskGeometry();
            FakeViewersResolveTheirOwnRosterAndMutes();
            IdentityAdmissionIsTransactional();
            RequiresK3OnTheNewSurface();
            if (report) Console.WriteLine("K3 participant contracts passed for opaque identities, speaker snapshots, and verified mask tints.");
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ReadParticipant")]
        private static extern UiParticipantReadout ReadParticipant(FakeUiService service, UiParticipant participant);

        private static void FakeViewersResolveTheirOwnRosterAndMutes()
        {
            using var hostLifetime = new FakeModLifetime();
            using var bystanderLifetime = new FakeModLifetime();
            using var targetLifetime = new FakeModLifetime();
            var host = new FakeUiService(hostLifetime);
            var bystander = new FakeUiService(bystanderLifetime);
            var target = new FakeUiService(targetLifetime);
            var hostId = new ParticipantId("test-host");
            var targetId = new ParticipantId("test-runner");
            var bystanderId = new ParticipantId("test-viewer");
            const string name = "<b>Runner</b>";
            host.SetParticipant(hostId, "Host", isLocal: true, isHost: true);
            host.SetParticipant(targetId, name);
            bystander.SetParticipant(hostId, "Host", isHost: true);
            bystander.SetParticipant(bystanderId, "Viewer", isLocal: true);
            bystander.SetParticipant(targetId, name);
            target.SetParticipant(targetId, name, isLocal: true);
            var chip = UiParticipants.For(targetId, new UiIdentityRef("sky"));
            foreach (var viewer in new[] { host, bystander, target })
            {
                viewer.SetHeard(targetId, true);
                viewer.SetMutedByHost(targetId, true);
            }

            Require(ReadParticipant(host, chip) is { Name: name, State: UiParticipantTalkState.MutedByHost } &&
                ReadParticipant(target, chip) is { DisplayName: name + " (you)", State: UiParticipantTalkState.MutedByHost } &&
                ReadParticipant(bystander, chip) is { Name: name, State: UiParticipantTalkState.Talking },
                "The same immutable chip uses three local views, including private host mute and literal names.");

            bystander.SetMutedByYou(targetId, true);
            Require(ReadParticipant(bystander, chip).State == UiParticipantTalkState.MutedByYou,
                "A bystander's own mute precedes hearing another participant.");
            target.SetMutedByHost(targetId, false);
            target.SetVoiceOff(true);
            Require(ReadParticipant(target, chip).State == UiParticipantTalkState.VoiceOff,
                "The local voice-off preference precedes transmitting.");
            bystander.RemoveParticipant(targetId);
            var hiddenState = UiParticipants.For(targetId, showTalkState: false);
            Require(ReadParticipant(bystander, hiddenState) is { Name: name, State: UiParticipantTalkState.Left, StateLabel: "Left" },
                "Departing keeps the last roster name and Left even when other talk states are hidden.");
            bystander.SetParticipant(targetId, "Runner returned");
            Require(ReadParticipant(bystander, chip) is { Name: "Runner returned", State: UiParticipantTalkState.Idle },
                "A new roster entry uses its current name and voice sample.");
            bystander.SetParticipant(targetId, "\u200E\u200E");
            Require(ReadParticipant(bystander, chip) is { Name: "Unnamed player", DisplayName: "Unnamed player" },
                "A valid roster name made only of removed format controls still produces a visible and semantic name.");
            bystander.SetParticipant(targetId, "Runner returned");
            var readout = default(UiParticipantReadout);
            var bytes = AllocationProbe.Measure("fake participant viewer lookup",
                () => readout = ReadParticipant(bystander, chip), frames: 10_000, warmups: 128);
            Require(bytes == 0 && readout.State == UiParticipantTalkState.Idle, "Settled fake participant lookups allocate zero bytes.");
        }

        private static void IdentityAdmissionIsTransactional()
        {
            using var lifetime = new FakeModLifetime();
            var service = new FakeUiService(lifetime);
            var participant = new ParticipantId("private-fixture-id");
            var sky = UiParticipants.For(participant, new UiIdentityRef("sky"), id: "roster-chip");
            var absent = UiParticipants.For(participant, new UiIdentityRef("missing-entry"));
            var invalidTree = new UiColumn(new UiNode[] { new UiText("Roster"), new UiPadding(absent, new UiInsets(UiSpace.Sm)) });
            var refused = service.CreateSurface(new UiSurfaceRequest("invalid-roster", "Roster", "", content: invalidTree));
            Require(refused.ErrorCode == ModErrorCode.InvalidArgument &&
                !refused.ErrorMessage.Contains(participant.Value, StringComparison.Ordinal),
                "An unknown identity anywhere in a new tree is rejected without recording the participant id.");
            var valid = service.CreateSurface(new UiSurfaceRequest("roster", "Roster", "", content: sky));
            var surface = valid.Value as FakeUiSurface ?? throw new InvalidOperationException(valid.ErrorMessage);
            Require(surface.SetContent(invalidTree).ErrorCode == ModErrorCode.InvalidArgument &&
                ReferenceEquals(surface.Content, sky),
                "Rejected replacement keeps the previously admitted content.");

            const string palette = """
                {"schema":1,"id":"test-palette",
                "identities":[{"id":"mist","name":"Mist","number":1,"color":"#6EA8FE","pattern":"stripes"}]}
                """;
            var declared = service.AddThemeFixture(palette);
            Require(declared.Succeeded, declared.ErrorMessage);
            Require(service.Themes.UseTheme(new UiThemeRef("test-palette")).Succeeded, "A later palette change keeps the tree admitted.");
            Require(surface.SetContent(sky).Succeeded, "Retained content can refresh after its identity becomes unknown.");
            service.CompletePendingThemeRegistrations();
            var fallback = service.Capture("roster", new UiCaptureViewport(1920, 1080));
            Require(System.Linq.Enumerable.Any(fallback.Nodes, node =>
                    node is { Id: "roster-chip", Identity: "sky", IdentityNumber: null, UsedFallback: true } &&
                    node.SemanticLabel == "Unknown player") &&
                System.Linq.Enumerable.Any(fallback.Nodes, node => node is { Kind: "IdentityNumber", Text: "?" }) &&
                !System.Linq.Enumerable.Any(fallback.Nodes, node => node.Kind == "IdentityPattern") &&
                fallback.CheckAccessibility().Count == 0,
                "The retained chip paints a question-mark fallback and preserves a semantic label.");
            var replacement = UiParticipants.For(participant, new UiIdentityRef("sky"));
            Require(surface.SetContent(replacement).ErrorCode == ModErrorCode.InvalidArgument,
                "A new composition checks the current declared palette.");
            var custom = UiParticipants.For(participant, new UiIdentityRef("mist"));
            Require(surface.SetContent(custom).Succeeded, "A new identity can resolve against the selected palette before its assets load.");
            var image = UiImage.IdentityTinted(new UiImageRef("fixture", "mask"), "Marker", new UiIdentityRef("sky"), 36, 36);
            Require(surface.SetContent(image).ErrorCode == ModErrorCode.InvalidArgument,
                "A tinted image checks its palette before resolving package-owned mask art.");
        }

        private static void IdentityAndSpeakerValues()
        {
            var blue = new UiIdentityRef("team.sky_1");
            var same = new UiIdentityRef("team.sky_1");
            Require(blue.Id == "team.sky_1" && blue.Equals(same) && blue.Equals((object)same) &&
                blue.GetHashCode() == same.GetHashCode() && !blue.Equals(new UiIdentityRef("team.sky-1")),
                "Palette ids compare ordinally and equal ids have equal hashes.");
            Require(new UiIdentityRef(new string('x', 64)).Id.Length == 64, "Palette ids support the full K1 bound.");
            foreach (var invalid in new[] { null, "", " ", ".sky", "Sky", "team/sky", "topiaforge.sky", new string('a', 65) })
                Reject<ArgumentException>(() => new UiIdentityRef(invalid!), "id");

            const string literal = "<b>Sam  R</b>";
            var speaker = new UiSpeaker(literal, blue);
            var equal = new UiSpeaker(literal, same);
            Require(speaker.Name == literal && ReferenceEquals(speaker.Identity, blue) && speaker.Equals(equal) &&
                speaker.Equals((object)equal) && speaker.GetHashCode() == equal.GetHashCode() &&
                !speaker.Equals(new UiSpeaker(literal)) && !speaker.Equals(new UiSpeaker("<b>sam  R</b>", same)),
                "A speaker's plain text and identity are stored unchanged and compared as values.");

            var full = new string('s', 30) + "\U0001F44B";
            Require(new UiSpeaker(full).Name == full, "A complete Unicode scalar fits at the 32-unit name bound.");
            Reject<ArgumentNullException>(() => new UiSpeaker(null!), "name");
            foreach (var invalid in new[] { "", "  ", new string('s', 33), "Sa\nm", "Sa\u2028m", "Sa\u202Em", "Sa\uD800" })
                Reject<ArgumentException>(() => new UiSpeaker(invalid), "name");
        }

        private static void FactoriesKeepTheParticipantOpaque()
        {
            var participant = new ParticipantId("Provider:Sam-\u00C9 7 ");
            var direct = UiParticipants.For(participant);
            Require(ReferenceEquals(direct.Participant, participant.Value) &&
                direct is { Id: null, Style: UiParticipantStyle.Chip, ShowTalkState: true, Identity: null },
                "The default chip retains the exact opaque participant identity and uses approved defaults.");
            var longId = new ParticipantId(new string('\u00E9', 128));
            Require(UiParticipants.For(longId).Participant == longId.Value,
                "The local node preserves a valid opaque id independently of UTF-8 wire limits.");

            var player = DispatchProxy.Create<IPlayer, PlayerProbe>();
            var probe = (PlayerProbe)(object)player;
            probe.Participant = participant;
            var identity = new UiIdentityRef("sky");
            var row = UiParticipants.For(player, identity, UiParticipantStyle.Row, showTalkState: false, id: "score-row");
            Require(row is { Id: "score-row", Style: UiParticipantStyle.Row, ShowTalkState: false } &&
                ReferenceEquals(row.Identity, identity) && ReferenceEquals(row.Participant, participant.Value) &&
                probe.IdReads == 1 && probe.NameReads == 0,
                "The player overload stores only the exact id and authored presentation options.");
            Require((int)UiParticipantStyle.Chip == 0 && (int)UiParticipantStyle.Row == 1 && (int)UiParticipantStyle.Compact == 2 &&
                (int)UiParticipantTalkState.Idle == 0 && (int)UiParticipantTalkState.Talking == 1 &&
                (int)UiParticipantTalkState.MutedByYou == 2 && (int)UiParticipantTalkState.MutedByHost == 3 &&
                (int)UiParticipantTalkState.VoiceOff == 4 && (int)UiParticipantTalkState.Left == 5 &&
                (int)UiParticipantTalkState.Unknown == 6, "The style and talk state values match the agreed integers.");

            Reject<ArgumentException>(() => UiParticipants.For(default(ParticipantId)), "participant");
            Reject<ArgumentNullException>(() => UiParticipants.For((IPlayer)null!), "player");
            Reject<ArgumentOutOfRangeException>(() => UiParticipants.For(participant, style: (UiParticipantStyle)3), "style");
            Reject<ArgumentException>(() => UiParticipants.For(participant, id: "  "), "id");
            Reject<ArgumentException>(() => new UiParticipant("opaque\0id", null, UiParticipantStyle.Chip, true, null), "participant");
            probe.Participant = default;
            Reject<ArgumentException>(() => UiParticipants.For(player), "participant");
        }

        private static void SpeakerFactoryCapturesBoundedPlainText()
        {
            var player = DispatchProxy.Create<IPlayer, PlayerProbe>();
            var probe = (PlayerProbe)(object)player;
            var identity = new UiIdentityRef("orange");
            probe.DisplayName = " \t<b>Sam</b>  \u202E\uD800";
            var snapshot = UiParticipants.Speaker(player, identity);
            Require(snapshot.Name == "<b>Sam</b> \uFFFD" && ReferenceEquals(snapshot.Identity, identity) &&
                probe.NameReads == 1 && probe.IdReads == 0,
                "A speaker captures one sanitized name while leaving markup literal and reading no other player data.");
            probe.DisplayName = "Later";
            Require(snapshot.Name == "<b>Sam</b> \uFFFD" && UiParticipants.Speaker(player).Name == "Later",
                "A previously captured speaker keeps its original name.");

            var prefix = new string('s', 30);
            probe.DisplayName = prefix + "\U0001F44Bmore";
            Require(UiParticipants.Speaker(player).Name == prefix + "\u2026",
                "Truncation at the 32-unit limit keeps a whole Unicode scalar and appends an ellipsis.");
            probe.DisplayName = prefix + "\U0001F44B";
            Require(ReferenceEquals(UiParticipants.Speaker(player).Name, probe.DisplayName),
                "A clean name already within bounds keeps every original UTF-16 unit.");
            probe.DisplayName = "\u200E\u200E";
            Require(UiParticipants.Speaker(player).Name == "Unnamed player",
                "A roster name with no visible text produces a valid speaker snapshot.");
            Reject<ArgumentNullException>(() => UiParticipants.Speaker(null!), "player");
        }

        private static void IdentityTintUsesPreparedMaskGeometry()
        {
            var image = new UiImageRef("survival", "crate");
            var legacy = new UiImage(image, "Crate", null, 64);
            Require(legacy is { Width: null, Height: 64f, Tint: null, IdentityTint: null } &&
                UiImageFrame.Resolve(legacy, 16, 16, isMask: false).Width == 16f &&
                typeof(UiImage).GetConstructors().Length == 1,
                "The positional K1 construction still compiles and keeps the same size and untinted presentation.");
            var toneTinted = new UiImage(image, "Crate", tint: UiTone.Primary);
            Require(UiImageFrame.Resolve(toneTinted, 12, 18, isMask: true).Height == 18f,
                "The identity badge size limit leaves the original mask tone tint usable.");

            var identity = new UiIdentityRef("sky");
            var marked = UiImage.IdentityTinted(image, "Crate", identity, height: 36f, fit: UiImageFit.Cover, id: "mask");
            var prepared = UiImageFrame.Resolve(marked, 36, 18, isMask: true);
            Require(marked is { Width: null, Height: 36f, Id: "mask", Tint: null, Fit: UiImageFit.Cover } &&
                ReferenceEquals(marked.IdentityTint, identity) && prepared.Width == 36f && prepared.Height == 36f,
                "An identity mask can resolve an omitted axis to the exact badge size floor.");
            Reject<ArgumentException>(() => UiImageFrame.Resolve(marked, 36, 36, isMask: false), "image");
            Reject<ArgumentException>(() => UiImageFrame.Resolve(marked, 35, 36, isMask: true), "image");
            var shortMask = UiImage.IdentityTinted(image, "Crate", identity, width: 36, height: 35);
            Reject<ArgumentException>(() => UiImageFrame.Resolve(shortMask, 36, 36, isMask: true), "image");
            Reject<ArgumentNullException>(() => UiImage.IdentityTinted(image, "Crate", null!), "identity");
            Reject<ArgumentException>(() => UiImage.IdentityTinted(image, "Crate", identity, decorative: true), "semanticLabel");

            var digest = new byte[32];
            digest[0] = 7;
            var normalized = marked.WithWireMetadata(36, 64, digest);
            digest[0] = 8;
            Require(normalized is { Width: 36f, Height: 64f, Tint: null, SemanticLabel: "Crate", Id: "mask", Fit: UiImageFit.Cover } &&
                ReferenceEquals(normalized.IdentityTint, identity) && normalized.PackDescriptorDigest.Span[0] == 7,
                "Image normalization preserves identity, authored presentation and immutable pack metadata.");
            Reject<ArgumentException>(() => new UiImage(image, "Crate", 36f, 36f, UiImageFit.Contain,
                UiTone.Primary, false, null, digest, identity), "identityTint");
        }

        private static void RequiresK3OnTheNewSurface()
        {
            foreach (var type in new[] { typeof(UiIdentityRef), typeof(UiSpeaker), typeof(UiParticipant), typeof(UiParticipantStyle),
                typeof(UiParticipantTalkState), typeof(UiParticipants) })
            {
                Require(HasK3(type), "Each new type carries its K3 release gate.");
                foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (member is MethodInfo { IsSpecialName: true } or FieldInfo { IsSpecialName: true }) continue;
                    Require(HasK3(member), "Each new safe member carries its K3 release gate.");
                }
            }
            Require(typeof(UiParticipant).GetConstructors().Length == 0 &&
                typeof(UiParticipant).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Length == 3 &&
                HasK3(typeof(UiImage).GetMethod(nameof(UiImage.IdentityTinted))!) &&
                HasK3(typeof(UiImage).GetProperty(nameof(UiImage.IdentityTint))!),
                "The participant node exposes presentation options and identity masks are released with K3.");
        }

        private static bool HasK3(MemberInfo member) =>
            member.GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3;

        private static void Reject<T>(Action action, string parameter) where T : ArgumentException
        {
            try { action(); }
            catch (T exception) when (exception.ParamName == parameter) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name + " for " + parameter + ".");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public class PlayerProbe : DispatchProxy
        {
            internal ParticipantId Participant { get; set; }
            internal string DisplayName { get; set; } = "Sam";
            internal int IdReads { get; private set; }
            internal int NameReads { get; private set; }

            protected override object? Invoke(MethodInfo? method, object?[]? args)
            {
                switch (method?.Name)
                {
                    case "get_Id": IdReads++; return Participant;
                    case "get_DisplayName": NameReads++; return DisplayName;
                    default: throw new InvalidOperationException("A participant factory read live player state.");
                }
            }
        }
    }
}
