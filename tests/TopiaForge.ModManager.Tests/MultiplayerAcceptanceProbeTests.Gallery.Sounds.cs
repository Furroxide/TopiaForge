using System;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_UiContractVersion")]
        private static extern void SetSoundPeerVersion(FakePlayerState state, int version);

        internal static void SoundVisualFixtures()
        {
            var package = new AcceptanceGalleryPackage();
            Check(package.SoundDescriptor.Sounds.Select(cue => cue.Category).OrderBy(category => category).SequenceEqual(
                    new[] { UiSoundCategory.Feedback, UiSoundCategory.Notification, UiSoundCategory.Alert }),
                "The packaged F7 preview admits one exact cue for each category.");
            SoundPreviewNeedsBothOptIns(package);
            PairedSoundRotation(package);
            SoundPairRetirement(package);
            Console.WriteLine("Gallery sound fixtures passed nine paired steps, both routes for all categories, exact admission and retirement.");
        }

        private static void SoundPreviewNeedsBothOptIns(AcceptanceGalleryPackage package)
        {
            using var unarmed = new SoundPair(package, armPreview: false);
            Check(unarmed.Author.Input.ActiveActionCount == 0 && unarmed.Author.Ui.Surfaces.Count == 0,
                "Selecting sounds alone does not register or open F7.");

            using var status = new SoundPair(package, additionalMode: GalleryRemotePreview.StatusOnlyOptInFile);
            status.AddGuest();
            status.Press();
            Check(status.Author.Ui.Surfaces.Single().Id == GalleryRemotePreview.Request(GalleryRemotePreview.StatusStart, 0d).Id &&
                status.Author.Ui.PlayedSounds.Count == 0 && status.Guest.Ui.PlayedSounds.Count == 0,
                "An existing status-only marker keeps its precedence and uses its original fixture.");

            using var soundAndEffects = new SoundPair(package, additionalMode: GalleryRemoteScreenEffects.OptInFile);
            soundAndEffects.AddGuest();
            soundAndEffects.Press();
            Check(soundAndEffects.Author.Ui.Surfaces.Count == 1 && soundAndEffects.Guest.Ui.Surfaces.Count == 1 &&
                soundAndEffects.Author.Ui.Surfaces.Single().Id == GalleryRemoteSounds.SurfaceId &&
                soundAndEffects.Guest.Ui.Surfaces.Single().Id == GalleryRemoteSounds.SurfaceId,
                "The sound marker keeps the exact paired sound route when the screen-effects marker also exists.");
        }

        private static void PairedSoundRotation(AcceptanceGalleryPackage package)
        {
            using var pair = new SoundPair(package);
            pair.Press();
            Check(pair.Author.Ui.Surfaces.Count == 0, "A solo listen host has no sound fixture.");
            pair.AddGuest(admitHandle: false);
            pair.Press();
            Check(pair.Author.Ui.Surfaces.Count == 0 && pair.Bystander.Ui.PlayedSounds.Count == 0,
                "A connected roster row without its exact player handle cannot use a different target.");
            pair.AdmitGuestHandle();
            pair.Guest.Ui.PlayerSettings = new FakeUiPlayerSettings(feedback: 0f, soundCaptions: true);
            Check(pair.Guest.Ui.ApplyAccessibility(new UiAccessibilityPreferences(uiScale: 2f, highContrast: true)).Succeeded,
                "The guest independently uses high contrast at double scale.");
            pair.Press();
            var local = pair.Author.Ui.Surfaces.Single();
            var guest = pair.Guest.Ui.Surfaces.Single();
            Check(local.Request is { Id: GalleryRemoteSounds.SurfaceId, Kind: UiSurfaceKind.Window } &&
                guest.Request.Id == local.Id && local.Request.Theme?.Id == GalleryRemoteSounds.PackId &&
                guest.Request.Theme?.Id == GalleryRemoteSounds.PackId &&
                pair.Author.Ui.PlayedSounds.Count == 0 && pair.Guest.Ui.PlayedSounds.Count == 0,
                "The normal two retained boards start silently on their first motion revision.");
            CheckBoard(local, "Silent baseline on both viewers", key: "ready");
            CheckBoard(guest, "Silent baseline on both viewers", key: "ready");

            var categories = new[] { "feedback", "notification", "alert" };
            var cues = new[] { "switch.click", "wave.start", "alert.chime" };
            var labels = new[] { "soft click", "horn", "warning chime" };
            for (var index = 0; index < categories.Length; index++)
            {
                pair.Press();
                Check(ReferenceEquals(local, pair.Author.Ui.Surfaces.Single()) &&
                    ReferenceEquals(guest, pair.Guest.Ui.Surfaces.Single()),
                    "Direct cues use the same retained boards without replaying the baseline.");
                var localPurpose = "Host " + categories[index] + " cue · " + labels[index];
                CheckBoard(local, localPurpose, key: "ready");
                CheckBoard(guest, localPurpose, key: "ready");
                Check(pair.Author.Ui.PlayedSounds.Count == index + 1 && pair.Guest.Ui.PlayedSounds.Count == index &&
                    pair.Author.Ui.PlayedSounds.Last() is { Source: "play", Audible: true } hostCue &&
                    hostCue.Category == categories[index] && hostCue.SoundId == cues[index],
                    "Each host-only cue uses Context.Ui.Sounds.Play and leaves the guest silent.");

                pair.Press();
                var guestPurpose = "Guest " + categories[index] + " cue · " + labels[index];
                CheckBoard(local, guestPurpose, key: "ready");
                CheckBoard(guest, guestPurpose, key: "ready");
                Check(pair.Author.Ui.PlayedSounds.Count == index + 1 && pair.Guest.Ui.PlayedSounds.Count == index + 1 &&
                    pair.Guest.Ui.PlayedSounds.Last() is { } targetCue && targetCue.Source == "player:" + pair.TargetId.Value &&
                    targetCue.SoundId == cues[index] && targetCue.Category == categories[index] && targetCue.Audible == (index != 0),
                    "Each guest-only cue uses the exact player UI, leaves the host silent, and respects the guest's mute setting.");
            }

            pair.Press();
            CheckBoard(local, "Relay online · feedback cue on both viewers", key: "online");
            CheckBoard(guest, "Relay online · feedback cue on both viewers", key: "online");
            var switchRoute = "switcher:" + GalleryRemoteSounds.SwitcherId;
            Check(pair.Author.Ui.PlayedSounds.Count == 4 && pair.Guest.Ui.PlayedSounds.Count == 4 &&
                pair.Author.Ui.PlayedSounds.Last().Source == switchRoute && pair.Guest.Ui.PlayedSounds.Last().Source == switchRoute,
                "One committed change on both retained switchers plays the attached cue on each viewer.");

            pair.Press();
            CheckBoard(local, "Wave starting · notification cue on both viewers", key: "online");
            CheckBoard(guest, "Wave starting · notification cue on both viewers", key: "online");
            var stingerRoute = "stinger:" + GalleryRemoteSounds.StingerStyleId;
            foreach (var viewer in new[] { pair.Author.Ui, pair.Guest.Ui })
            {
                Check(viewer.ActiveStinger is { Request.Style.Id: GalleryRemoteSounds.StingerStyleId, Broadcast: false } &&
                    viewer.PlayedSounds.Count == 5 && viewer.PlayedSounds.Last() is { SoundId: "wave.start", Source: var source } &&
                    source == stingerRoute, "The named style supplies the expected non-broadcast stinger cue.");
            }
            Check(pair.Bystander.Ui.Surfaces.Count == 0 && pair.Bystander.Ui.PlayedSounds.Count == 0 &&
                pair.Bystander.Ui.Stingers.Count == 0, "The unaddressed viewer gets no preview surface, cue, or announcement.");
            pair.Press();
            Check(!local.IsVisible && !guest.IsVisible && pair.Author.Ui.PlayedSounds.Count == 5 && pair.Guest.Ui.PlayedSounds.Count == 5,
                "The next explicit cycle retires both boards and starts a new silent baseline.");
            CheckBoard(pair.Author.Ui.Surfaces.Single(), "Silent baseline on both viewers", key: "ready");
        }

        private static void SoundPairRetirement(AcceptanceGalleryPackage package)
        {
            using var pair = new SoundPair(package);
            pair.AddGuest();
            pair.Press();
            pair.Guest.Ui.Surfaces.Single().Hide();
            pair.Press();
            pair.CheckRetired("A hidden guest board cannot advance to an audible host step.");
            Check(pair.Author.Ui.PlayedSounds.Count == 0 && pair.Guest.Ui.PlayedSounds.Count == 0,
                "The closed board emitted no cue.");

            foreach (var host in new[] { true, false })
            {
                pair.Press();
                pair.ReplaceLifetime(host);
                pair.Press();
                pair.CheckRetired("A changed host or guest admission cannot keep the earlier ready pair.");
                Check(pair.Author.Ui.PlayedSounds.Count == 0 && pair.Guest.Ui.PlayedSounds.Count == 0,
                    "An exact-pair failure emitted no cue.");
                pair.RestoreSnapshot();
            }

            pair.Press();
            pair.Press();
            SetSoundPeerVersion(pair.Guest, UiWireCodec.IdentityContractVersion);
            pair.Press();
            pair.CheckRetired("A v4 targeted sound refusal retires both active boards.");
            Check(pair.Author.Ui.PlayedSounds.Count == 1 && pair.Guest.Ui.PlayedSounds.Count == 0,
                "A refused addressed cue produces no guest sound and does not fall back to the host.");
            SetSoundPeerVersion(pair.Guest, UiWireCodec.PolishContractVersion);

            pair.Press();
            pair.Directory.ReplaceGeneration();
            pair.Press();
            pair.CheckRetired("A replacement player handle cannot inherit the active sound cycle.");
            pair.Press();
            pair.Rig.StartNewSession("session:f7-sounds-replacement");
            pair.Rig.Advance(8);
            pair.CheckRetired("Session replacement retires the two existing sound boards.");
            pair.Press();
            pair.Rig.AddRemoteClient("extra-connected-viewer");
            pair.Rig.Advance(8);
            pair.CheckRetired("A second connected guest closes the exact-pair fixture.");
            pair.Rig.Dispose();
            pair.Press();
            pair.CheckRetired("A closed session cannot open or advance the fixture.");
        }

        private static void CheckBoard(FakeUiSurface surface, string expectedPurpose, string key)
        {
            var viewport = new UiCaptureViewport(1920, 1080);
            var tree = surface.Capture(viewport);
            var purpose = tree.Nodes.Single(node => node.Id == GalleryRemoteSounds.PurposeId);
            Check(purpose.IsRendered && purpose.Text == expectedPurpose &&
                ((UiColumn)surface.Content!).Children[1] is UiAnimatedSwitcher { Key: var currentKey } &&
                currentKey == key && tree.CheckAccessibility().Count == 0,
                "Each cue has the intended accessible visible purpose and unchanged switcher key until its own step.");
        }

        private sealed class SoundPair : IDisposable
        {
            private readonly AcceptanceGalleryPackage package;
            private readonly ModLifecycleRunner runner;
            private MultiplayerTestNode? guest;
            private MultiplayerSessionSnapshot? snapshot;
            internal MultiplayerTestRig Rig { get; } = MultiplayerTestRig.CreateListenServer();
            internal FakePlayerDirectory Directory { get; } = new FakePlayerDirectory();
            internal FakeModContext Author { get; } = new FakeModContext();
            internal FakePlayerState Bystander { get; }
            internal FakePlayerState Guest => Directory.State(TargetId);
            internal ParticipantId TargetId => guest!.ParticipantId!.Value;

            internal SoundPair(AcceptanceGalleryPackage package, bool armPreview = true, string? additionalMode = null)
            {
                this.package = package;
                var source = Rig.Server.Session;
                Author.Extensions.Register(GalleryPreviewSessionProxy.Wrap(source, Directory, () => snapshot ?? source.Snapshot));
                package.Install(Author.Ui);
                package.Install(Directory.State(Directory.Local!.Id).Ui);
                Bystander = Directory.State(Directory.Add(new ParticipantId("unaddressed-fixture-viewer"), "Other viewer").Id);
                package.Install(Bystander.Ui);
                Check(Author.Ui.Themes.UseTheme(FoundationPages.TransportTheme).Succeeded, "Retirement has a prior fixture theme to restore.");
                Arm(GalleryRemoteSounds.OptInFile);
                if (armPreview) Arm(GalleryRemotePreview.OptInFile);
                if (additionalMode != null) Arm(additionalMode);
                runner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(Author);
                runner.Load();
            }

            private void Arm(string marker) =>
                Check(Author.Files.WriteDataTextAsync(marker, string.Empty).GetAwaiter().GetResult().Succeeded, "Arm the explicit F7 marker.");

            internal void AddGuest(bool admitHandle = true)
            {
                guest = Rig.AddRemoteClient("f7-sound-guest");
                Rig.Advance(8);
                if (admitHandle) AdmitGuestHandle();
            }

            internal void AdmitGuestHandle()
            {
                Directory.Add(TargetId, "Cue viewer");
                package.Install(Guest.Ui);
                // Fake targeted stingers resolve via the receiver's scope. Use the same authored selection on it.
                Check(Guest.Ui.Themes.UseTheme(GalleryRemoteSounds.Theme).Succeeded, "Prepare the paired fixture's admitted sound style.");
            }

            internal void Press()
            {
                Author.Ui.AdvanceMotion(60);
                if (guest != null && Directory.TryGet(TargetId, out _)) Guest.Ui.AdvanceMotion(60);
                PressGallery(Author);
            }

            internal void ReplaceLifetime(bool host)
            {
                var current = Rig.Server.Session.Snapshot;
                snapshot = new MultiplayerSessionSnapshot(current.Id, current.State, current.ProcessKind, current.ExecutionSides,
                    current.LocalParticipantId, current.Participants.Select(row => row.IsLocal == host
                        ? new MultiplayerParticipant(row.Id, row.DisplayName, row.IsLocal, row.IsConnected, row.IsHost, row.Quality,
                            row.PingMilliseconds, row.PlayerKey, Guid.NewGuid()) : row).ToArray(),
                    current.Tick, current.Seed, current.HostParticipantId, current.EndReason);
            }

            internal void RestoreSnapshot() => snapshot = null;

            internal void CheckRetired(string detail) =>
                Check(Author.Ui.Surfaces.Count == 0 && Guest.Ui.Surfaces.Count == 0 &&
                    Author.Ui.Themes.SelectedTheme?.Id == FoundationPages.TransportTheme.Id, detail);

            public void Dispose()
            {
                runner.Unload();
                Author.AssertNoLeaks();
                runner.Dispose();
                Author.Dispose();
                Directory.Dispose();
                Rig.Dispose();
            }
        }
    }
}
