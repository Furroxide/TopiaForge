using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiNametagFakeTests
    {
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_UiContractVersion")]
        private static extern void SetVersion(FakePlayerState player, int version);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IdentityLabel")]
        private static extern string? IdentityLabel(FakeNametagState state);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IdentityColor")]
        private static extern UiThemeColor? IdentityColor(FakeNametagState state);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IdentityPattern")]
        private static extern UiIdentityPattern? IdentityPattern(FakeNametagState state);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ReadNametag")]
        private static extern bool ReadNametag(FakePlayerDirectory players, ParticipantId viewer, ParticipantId target,
            out bool hidden, out NametagDecoration? decoration, out UiIdentityEntry? identity, out float scale);

        internal static int Run()
        {
            DecorationKeepsBoundedLiteralText();
            AudienceAndTargetSnapshotsKeepTheirIncarnations();
            LatestWholeDecorationUsesItsScopePalette();
            HiddenTagsNeverExposeDecoration();
            AuthorityNegotiationAndLeaseCapsAreTransactional();
            Console.WriteLine("Passed five fake name-tag scenarios.");
            return 5;
        }

        private static void DecorationKeepsBoundedLiteralText()
        {
            var defaults = new NametagDecoration();
            Require(defaults.Badge == null && defaults.BadgeTone == UiTone.Accent && defaults.Identity == null &&
                defaults.Marker == null, "The default name-tag decoration is empty.");
            const string literal = "<b>Relay</b>";
            var labelled = new NametagDecoration(literal, UiTone.Primary, new UiIdentityRef("sky"), UiGlyph.Flag);
            Require(labelled.Badge == literal && labelled.BadgeTone == UiTone.Primary && labelled.Identity?.Id == "sky" &&
                labelled.Marker == UiGlyph.Flag, "Badge text is literal and all optional fields survive construction.");
            Reject<ArgumentException>(() => new NametagDecoration(literal + "!"), "Thirteen badge units are refused.");
            Reject<ArgumentException>(() => new NametagDecoration(" "), "A supplied badge has visible text.");
            Reject<ArgumentException>(() => new NametagDecoration("Row\nline"), "A badge is a single line.");
            Reject<ArgumentException>(() => new NametagDecoration("A\u202eB"), "Bidi controls cannot spoof neighbouring text.");
            Reject<ArgumentException>(() => new NametagDecoration("\uD800"), "An isolated UTF-16 surrogate is invalid.");
            Reject<ArgumentOutOfRangeException>(() => new NametagDecoration(badgeTone: (UiTone)200), "An unknown tone is refused.");
            Reject<ArgumentOutOfRangeException>(() => new NametagDecoration(marker: (UiGlyph)200), "An unknown glyph is refused.");
        }

        private static void AudienceAndTargetSnapshotsKeepTheirIncarnations()
        {
            using var players = new FakePlayerDirectory();
            var host = players.Local!;
            var viewer = Add(players, "viewer", 0f);
            var outsider = Add(players, "outsider", 0f);
            var target = Add(players, "subject", 8f);
            var other = Add(players, "other", 12f);
            var audience = new IPlayer[] { host, viewer, viewer };
            var view = audience.Nametags();
            audience[1] = outsider;
            audience[2] = outsider;
            var targets = new IPlayer[] { target, target };
            var enumerations = 0;
            IEnumerable<IPlayer> EnumerateTargets()
            {
                enumerations++;
                foreach (var player in targets) yield return player;
            }

            using var hide = Take(view.Hide(EnumerateTargets()));
            targets[0] = other;
            targets[1] = other;
            Require(enumerations == 1 && Tag(players, host, target).HiddenByLease && Tag(players, viewer, target).HiddenByLease &&
                Tag(players, outsider, target).Shown && Tag(players, host, other).Shown,
                "Audiences and target lists are captured once with private delivery to the original viewers.");

            Require(players.Remove(target.Id), "The original target leaves.");
            var replacement = Add(players, "subject", 8f);
            Require(Tag(players, host, replacement).Shown && Tag(players, viewer, replacement).Shown &&
                view.Decorate(target, new NametagDecoration("Old")).ErrorCode == ModErrorCode.NotFound,
                "Fixed target snapshots and retired handles cannot retarget a replacement with the same id.");

            using var all = Take(view.Hide());
            var future = Add(players, "future", 9f);
            Require(Tag(players, host, future).HiddenByLease && Tag(players, viewer, future).HiddenByLease &&
                Tag(players, outsider, future).Shown && !Tag(players, host, host).Shown && !Tag(players, host, host).HiddenByLease,
                "A null target list includes later arrivals and excludes each viewer's own tag.");

            players.SetLineOfSight(viewer.Id, future.Id, clear: false);
            Require(players.Remove(viewer.Id) && all.IsActive && hide.IsActive && Tag(players, host, future).HiddenByLease,
                "A departing viewer retires its membership while the other audience member keeps both leases.");
            var rejoined = Add(players, "viewer", 0f);
            Require(Tag(players, rejoined, future).Shown && view.Hide(new[] { future }).ErrorCode == ModErrorCode.NotFound,
                "A rejoined viewer starts clear and the old audience never addresses its new handle.");
            players.ReplaceGeneration();
            Require(!hide.IsActive && !all.IsActive && !Tag(players, host, future).HiddenByLease &&
                host.Nametags.Hide().ErrorCode == ModErrorCode.NotFound, "Generation replacement retires every old audience lease and handle.");
        }

        private static void LatestWholeDecorationUsesItsScopePalette()
        {
            using var players = new FakePlayerDirectory();
            var host = players.Local!;
            var viewer = Add(players, "viewer", 0f);
            var spectator = Add(players, "spectator", 0f);
            var target = Add(players, "subject", 8f);
            var ownerUi = players.State(host.Id).Ui;
            var json = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery", "ui", "themes", "survival-identities.json"));
            GalleryDecorationAssets.Install(ownerUi);
            Require(ownerUi.AddThemeFixture(json).Succeeded && ownerUi.Themes.UseTheme(new UiThemeRef("survival-identities")).Succeeded,
                "The real author scope selects the repo sample palette.");

            var firstDecoration = new NametagDecoration("Relay", UiTone.Success, new UiIdentityRef("pine"), UiGlyph.Flag);
            using var first = Take(viewer.Nametags.Decorate(target, firstDecoration));
            var firstTag = Tag(players, viewer, target);
            Require(firstTag.Shown && ReferenceEquals(firstTag.Decoration, firstDecoration) && IdentityLabel(firstTag) == "4" &&
                IdentityColor(firstTag)?.Equals(new UiThemeColor(0x28, 0x63, 0x52)) == true &&
                IdentityPattern(firstTag) == UiIdentityPattern.Stripes && Tag(players, spectator, target).Decoration == null,
                "The viewer resolves the author's palette and the other viewer sees no addressed decoration.");

            var unknown = new NametagDecoration(identity: new UiIdentityRef("unlisted"));
            using var second = Take(viewer.Nametags.Decorate(target, unknown));
            var fallback = Tag(players, viewer, target);
            Require(ReferenceEquals(fallback.Decoration, unknown) && fallback.Decoration?.Badge == null &&
                fallback.Decoration?.Marker == null && IdentityLabel(fallback) == "?" &&
                IdentityColor(fallback)?.Equals(UiIdentityPresentation.UnknownColor) == true,
                "The newest whole lease keeps a grey question-mark fallback and inherits no older slots.");
            second.Dispose();
            Require(ReferenceEquals(Tag(players, viewer, target).Decoration, firstDecoration), "Releasing the newest lease reveals the earlier live whole decoration.");

            var thirdDecoration = new NametagDecoration(marker: UiGlyph.Star);
            using var third = Take(viewer.Nametags.Decorate(target, thirdDecoration));
            first.Dispose();
            Require(ReferenceEquals(Tag(players, viewer, target).Decoration, thirdDecoration), "Out-of-order disposal leaves the newer decoration intact.");
            third.Dispose();
            Require(Tag(players, viewer, target).Decoration == null, "Once every lease is released no older decoration can reappear.");
        }

        private static void HiddenTagsNeverExposeDecoration()
        {
            using var players = new FakePlayerDirectory();
            var viewer = Add(players, "viewer", 0f);
            var spectator = Add(players, "spectator", 0f);
            var target = Add(players, "subject", 1f);
            var decoration = new NametagDecoration("Relay", identity: new UiIdentityRef("sky"));
            using var address = Take(new[] { viewer, spectator }.Nametags().Decorate(target, decoration));
            var viewerUi = players.State(viewer.Id).Ui;
            Require(viewerUi.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, uiScale: 2f)).Succeeded &&
                Tag(players, viewer, target).TextScale == 2f, "The scaled viewer retains its full label scale nearby.");
            Place(players, target, 39f);
            Require(Tag(players, viewer, target).Shown && Tag(players, viewer, target).TextScale == 2f,
                "A far tag keeps the same scale until it fades out.");
            Place(players, target, 40f);
            Require(!Tag(players, viewer, target).Shown && Tag(players, viewer, target).Decoration == null, "At 40 metres the tag and decoration are hidden.");
            Place(players, target, .6f);
            Require(!Tag(players, viewer, target).Shown, "The near hidden distance is honoured.");
            Place(players, target, 8f);

            players.SetLineOfSight(viewer.Id, target.Id, clear: false);
            Require(!Tag(players, viewer, target).Shown && Tag(players, viewer, target).Decoration == null &&
                Tag(players, spectator, target).Shown, "A wall hides the tag and decoration solely for the blocked viewer.");
            players.SetLineOfSight(viewer.Id, target.Id, clear: true);
            Require(Tag(players, viewer, target).Shown, "Restoring line of sight reveals the live lease.");

            using var hiddenAvatar = Take(viewer.View.Hide(target.Entity!));
            Require(!Tag(players, viewer, target).Shown && Tag(players, viewer, target).Decoration == null &&
                !Tag(players, viewer, target).HiddenByLease && Tag(players, spectator, target).Shown,
                "The actual viewer hide set suppresses a hidden avatar and its live name-tag decoration.");
            hiddenAvatar.Dispose();
            Require(ReferenceEquals(Tag(players, viewer, target).Decoration, decoration), "Changing the avatar hide set restores the current decoration.");

            using var hide = Take(viewer.Nametags.Hide(new[] { target }));
            Require(Tag(players, viewer, target).HiddenByLease && Tag(players, viewer, target).Decoration == null &&
                ReferenceEquals(Tag(players, spectator, target).Decoration, decoration), "A private name-tag hide masks only its addressed viewer.");
            hide.Dispose();

            var nameplate = target.Appearance.SetNameplate(visible: false).Value!;
            Require(!Tag(players, viewer, target).Shown && Tag(players, viewer, target).Decoration == null &&
                !Tag(players, spectator, target).Shown, "Global nameplate visibility applies to every viewer and any decoration.");
            nameplate.Dispose();
            Require(Tag(players, viewer, target).Shown && Tag(players, spectator, target).Shown, "Nameplate retirement restores visibility.");

            var settled = AllocationProbe.Measure("settled fake name-tag lookup", () =>
            {
                if (!ReadNametag(players, viewer.Id, target.Id, out var hidden, out var current, out var identity, out var scale) ||
                    hidden || !ReferenceEquals(current, decoration) || identity?.Id != "sky" || scale != 2f)
                    throw new InvalidOperationException("The settled tag derivation changed.");
            }, frames: 4096, warmups: 64);
            Require(settled == 0, "Settled name-tag derivation allocates no bytes.");
            Console.WriteLine("Settled name tags allocated " + settled + " B over 4096 resolved reads.");
        }

        private static void AuthorityNegotiationAndLeaseCapsAreTransactional()
        {
            using var players = new FakePlayerDirectory();
            using var otherDirectory = new FakePlayerDirectory();
            using var context = new FakeModContext();
            var host = players.Local!;
            var legacy = Add(players, "legacy", 0f);
            var other = Add(players, "other", 0f);
            var target = Add(players, "subject", 8f);
            var decoration = new NametagDecoration("Relay");
            players.IsAuthoritative = false;
            Require(host.Nametags.Hide().ErrorCode == ModErrorCode.NotAuthoritative &&
                other.Nametags.Decorate(target, decoration).ErrorCode == ModErrorCode.NotAuthoritative,
                "Participant code cannot change even its own viewer's tag rules.");
            players.IsAuthoritative = true;
            new FakeRobotKit(context.Lifetime).Agents.RunAsGuest(() => Require(host.Nametags.Hide().ErrorCode == ModErrorCode.NotAuthoritative,
                "A guest-origin callback cannot use the host audience."));

            SetVersion(players.State(legacy.Id), 4);
            var mixed = new[] { host, legacy }.Nametags();
            Require(mixed.Hide(new[] { target }).ErrorCode == ModErrorCode.Unavailable &&
                mixed.Decorate(target, decoration).ErrorCode == ModErrorCode.Unavailable &&
                Tag(players, host, target).Shown && Tag(players, host, target).Decoration == null,
                "A v4 addressed recipient refuses the whole batch before any viewer is changed.");
            Require(host.Nametags.Hide(new[] { otherDirectory.Local! }).ErrorCode == ModErrorCode.InvalidArgument &&
                new[] { host, otherDirectory.Local! }.Nametags().Decorate(target, decoration).ErrorCode == ModErrorCode.InvalidArgument &&
                host.Nametags.Hide(Enumerable.Repeat(target, 257)).ErrorCode == ModErrorCode.InvalidArgument,
                "Foreign handles and a list longer than 256 are refused.");
            Reject<ArgumentException>(() => Enumerable.Repeat(host, 257).Nametags(), "An audience bounds its captured enumeration.");

            var hides = new List<IViewLease>();
            var decorations = new List<IViewLease>();
            for (var index = 0; index < 256; index++)
            {
                hides.Add(Take(host.Nametags.Hide(new[] { target })));
                decorations.Add(Take(host.Nametags.Decorate(target, decoration)));
            }

            var full = new[] { other, host }.Nametags();
            Require(full.Hide(new[] { target }).ErrorCode == ModErrorCode.RateLimited &&
                full.Decorate(target, decoration).ErrorCode == ModErrorCode.RateLimited &&
                Tag(players, other, target).Shown && Tag(players, other, target).Decoration == null,
                "Each viewer has independent 256-live hide and decoration limits with atomic group refusal.");
            hides[0].Dispose();
            decorations[0].Dispose();
            var newHide = Take(full.Hide(new[] { target }));
            var newDecoration = Take(full.Decorate(target, decoration));
            Require(Tag(players, other, target).HiddenByLease && newDecoration.IsActive, "Both released slots can be used by a group again.");
            players.Dispose();
            Require(!newHide.IsActive && !newDecoration.IsActive && hides.All(lease => !lease.IsActive) &&
                decorations.All(lease => !lease.IsActive) && !Tag(players, host, target).Shown, "Ending the scope releases all tracked leases.");
        }

        private static FakeNametagState Tag(FakePlayerDirectory players, IPlayer viewer, IPlayer target) => players.GetNametag(viewer.Id, target.Id);

        private static IPlayer Add(FakePlayerDirectory players, string id, float distance)
        {
            var player = players.Add(new ParticipantId(id), id);
            Place(players, player, distance);
            return player;
        }

        private static void Place(FakePlayerDirectory players, IPlayer player, float distance)
        {
            var state = players.State(player.Id);
            var position = new Vec3(distance, 0f, 0f);
            state.Player.Snapshot = new PlayerSnapshot(position, new Ray(position, new Vec3(0f, 0f, 1f)));
            state.Entity ??= new FakeEntity(player.Id.Value!, player.DisplayName, position);
        }

        private static IViewLease Take(OperationResult<IViewLease> result) =>
            result.Value ?? throw new InvalidOperationException("Expected a name-tag lease. " + result.ErrorCode + " " + result.ErrorMessage);

        private static void Reject<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
