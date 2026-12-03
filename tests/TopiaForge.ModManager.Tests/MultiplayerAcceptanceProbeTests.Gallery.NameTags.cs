using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        private static readonly (int Width, int Height)[] NametagViewports = { (1920, 1080), (2560, 1440) };

        internal static void NameTagVisualFixtures(string? output = null)
        {
            var root = Program.FindRepoRoot();
            var sample = File.ReadAllText(Path.Combine(root, "mods/TopiaForge.UiGallery/ui/themes/survival.json"));
            var package = new AcceptanceGalleryPackage();
            var manifest = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var (width, height) in NametagViewports)
                foreach (var scale in new[] { 1f, 2f })
                    foreach (var contrast in new[] { false, true })
                        foreach (var reduced in new[] { false, true })
                        {
                            var settings = new UiAccessibilityPreferences(contrast, scale, reduced);
                            var viewport = new UiCaptureViewport(width, height);
                            var profile = FormattableString.Invariant($"{width}x{height}/{scale}/{contrast}/{reduced}");
                            var pixelScale = (float)Math.Sqrt((width / 1920d) * (height / 1080d)) * scale;
                            LocalNameTagPage(sample, settings, viewport, profile, pixelScale, manifest);
                            PairedNameTagPage(package, settings, viewport, profile, manifest);
                        }

            var serialized = JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n";
            if (output != null) File.WriteAllText(output, serialized);
            else Check(serialized == File.ReadAllText(Path.Combine(root, "tests/fixtures/ui-kit/k4-name-tag-captures.json"))
                    .Replace("\r\n", "\n", StringComparison.Ordinal),
                "The name-tag Gallery capture fingerprints match the headless manifest.");
            Console.WriteLine($"Name-tag Gallery F8 and F7 passed {manifest.Count} fingerprints at both scales, contrasts, motions and resolutions.");
        }

        private static void LocalNameTagPage(string sample, UiAccessibilityPreferences settings, UiCaptureViewport viewport,
            string profile, float pixelScale, SortedDictionary<string, string> manifest)
        {
            using var context = new FakeModContext();
            AddSample(context.Ui, sample);
            Check(context.Ui.ApplyAccessibility(settings).Succeeded, "Apply local viewer settings.");
            foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Hud })
                foreach (var theme in new UiThemeRef?[] { null, FoundationPages.SurvivalTheme })
                {
                    var request = NametagGalleryPages.Local(kind, theme);
                    var descriptor = theme == null ? null : UiGalleryCaptureFixture.NameTagSampleBackdrop;
                    var preview = context.Ui.CreateSurface(request);
                    Check(preview.TryGetValue(out var surface), "Open the authored F8 name-tag page. " + preview.ErrorMessage);
                    using (surface!)
                    {
                        var capture = ((FakeUiSurface)surface!).Capture(viewport);
                        var key = $"F8/{profile}/{kind}/{theme?.Id ?? "kit"}";
                        manifest.Add(key, Fingerprint(capture, path: key, expectedTheme: theme?.Id));
                        var label = capture.Nodes.Single(node => node.Id == "gallery-tag-badge");
                        Check(label is { SemanticLabel: "Survey", IsRendered: true } && label.TextHeightPixels + 0.001f >= 18f * pixelScale,
                            $"F8 Label floor at {key}, text {label.Text}, semantic {label.SemanticLabel}, rendered {label.IsRendered}, " +
                            $"height {label.TextHeightPixels}, floor {18f * pixelScale}.");
                        Check(UiGalleryCaptureFixture.Match(UiGalleryCaptureFixture.Owner, false, null, request, descriptor) != null &&
                            UiGalleryCaptureFixture.Match("example.untrusted", false, null, request, descriptor) == null,
                            "Only the exact Gallery owner can record the F8 guide.");
                    }
                }

        }

        private static void PairedNameTagPage(AcceptanceGalleryPackage package, UiAccessibilityPreferences settings, UiCaptureViewport viewport,
            string profile, SortedDictionary<string, string> manifest)
        {
            using var rig = MultiplayerTestRig.CreateListenServer();
            using var players = new FakePlayerDirectory();
            using var author = new FakeModContext();
            var session = rig.Server.Session;
            var sampleDescriptor = package.SurvivalDescriptor;
            Check(author.Extensions.Register(GalleryPreviewSessionProxy.Wrap(session, players)).Succeeded, "Use the paired session fixture.");
            foreach (var optIn in new[] { GalleryRemotePreview.OptInFile, GalleryRemoteNametags.OptInFile })
                Check(author.Files.WriteDataTextAsync(optIn, "").GetAwaiter().GetResult().Succeeded, "Arm only name-tag F7.");
            using var runner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(author);
            runner.Load();
            PressGallery(author);
            Check(author.Ui.Surfaces.Count == 0, "F7 leaves a solo peer untouched.");

            var peer = rig.AddRemoteClient("name-tag-guest");
            rig.Advance(8);
            var host = players.Add(session.Snapshot.LocalParticipantId!.Value, "Gallery host");
            var guest = players.Add(peer.ParticipantId!.Value, "Gallery guest");
            var hostState = players.State(host.Id);
            var target = players.State(guest.Id).Ui;
            var hostAvatar = new FakeEntity("gallery-host-avatar", "Relay", Vec3.Zero);
            hostState.Entity = hostAvatar;
            players.State(guest.Id).Entity = new FakeEntity("gallery-guest-avatar", "Relay", new Vec3(0, 0, 12));
            Place(host, 0);
            Place(guest, 12);
            Check(hostState.Ui.ApplyAccessibility(settings).Succeeded, "Apply the host name-tag projection settings.");
            foreach (var ui in new[] { author.Ui, target })
            {
                package.Install(ui);
                UiKitCaptureTests.PreloadNameTagSampleBackdrop(ui);
                Check(ui.ApplyAccessibility(settings).Succeeded, "Apply the same capture profile separately on each viewer.");
            }

            for (var index = 0; index < NametagGalleryPages.StepCount * 4; index++)
            {
                PressGallery(author);
                Check(author.Ui.Surfaces.Count == 1 && target.Surfaces.Count == 1,
                    "The actual name-tag F7 route opens one paired surface. " + string.Join(" ", author.Logger.Entries.Select(entry => entry.Message)));
                var step = (NametagGalleryStep)(index % NametagGalleryPages.StepCount);
                var hostSurface = author.Ui.Surfaces.Single();
                var guestSurface = target.Surfaces.Single();
                var away = players.GetNametag(guest.Id, host.Id);
                var here = players.GetNametag(host.Id, guest.Id);
                Check(here.Shown && !here.HiddenByLease && here.TextScale == settings.UiScale,
                    $"The host keeps clear sight at {profile}/{index}. Shown {here.Shown}, lease {here.HiddenByLease}, scale {here.TextScale}.");
                if (step == NametagGalleryStep.Decorated)
                {
                    Check(ShowDecoration(away) && ShowDecoration(here), "F7 sends the badge, numbered identity and flag to both viewers.");
                    foreach (var distance in NametagGalleryPages.SampleDistances)
                    {
                        Place(guest, distance);
                        var measuredHere = players.GetNametag(host.Id, guest.Id);
                        var measuredAway = players.GetNametag(guest.Id, host.Id);
                        Check(ShowDecoration(measuredHere) && ShowDecoration(measuredAway) &&
                            measuredHere.TextScale == settings.UiScale && measuredAway.TextScale == settings.UiScale,
                            "Both name tags keep their viewer scale at each authored distance.");
                    }
                    Place(guest, 40);
                    Check(!players.GetNametag(host.Id, guest.Id).Shown && !players.GetNametag(guest.Id, host.Id).Shown,
                        "The far limit hides both tags.");
                    Place(guest, 12);
                    players.SetLineOfSight(guest.Id, host.Id, false);
                    Check(!players.GetNametag(guest.Id, host.Id).Shown && players.GetNametag(host.Id, guest.Id).Shown,
                        "The guest's blocked sight hides its entire decoration and leaves the other viewer's tag.");
                    players.SetLineOfSight(guest.Id, host.Id, true);
                }
                else if (step == NametagGalleryStep.TagHidden)
                {
                    Check(!away.Shown && away.HiddenByLease && ShowDecoration(here),
                        "The guest-only Hide retires its target tag, including the decoration.");
                }
                else if (step == NametagGalleryStep.AvatarHidden)
                {
                    Check(!away.Shown && !away.HiddenByLease && ShowDecoration(here) &&
                        players.WorldView.GetHiddenEntities(guest.Id).Contains(hostAvatar),
                        "The guest world-view hide suppresses the live avatar tag without a separate tag lease.");
                }
                else Check(away.Shown && !away.HiddenByLease && away.Decoration == null && here.Decoration == null,
                    "Releasing the F7 stage retires both players' fixture leases.");

                var theme = hostSurface.Request.Theme?.Id ?? "kit";
                var prefix = $"F7/{profile}/{hostSurface.Request.Kind}/{theme}/{step}";
                manifest.Add(prefix + "/host", Fingerprint(hostSurface.Capture(viewport), here, prefix + "/host", hostSurface.Request.Theme?.Id));
                manifest.Add(prefix + "/guest", Fingerprint(guestSurface.Capture(viewport), away, prefix + "/guest", hostSurface.Request.Theme?.Id));
                Check(hostSurface.Request.Id.EndsWith("-host", StringComparison.Ordinal) &&
                    guestSurface.Request.Id.EndsWith("-guest", StringComparison.Ordinal),
                    "The publisher and recipient get their own fixed instruction variant.");

                var declared = theme == "kit" ? null : sampleDescriptor;
                var header = guestSurface.Request;
                var received = new UiSurfaceRequest("remote-17", header.Title, header.Body, header.Kind,
                    header.Width, header.Height, header.Content);
                if (header.Kind == UiSurfaceKind.Hud)
                    received = received.WithHudAnchor(header.HudAnchor).WithHudVisibility(header.HudVisibility);
                var identity = UiGalleryCaptureFixture.RemoteFixtureOwner;
                var envelope = new UiWireEnvelope(identity, new byte[32], 1, declared?.Id,
                    declared?.Digest.ToArray() ?? new byte[32]);
                Check(UiGalleryCaptureFixture.Match(identity, false, null, hostSurface.Request, declared) != null &&
                    UiGalleryCaptureFixture.Match(UiPresentationTheme.ReceiverOwner, true, envelope, received, declared) != null,
                    "The recorder recognizes the exact authored host and authenticated guest variants.");
                if (declared != null)
                {
                    var wrongDigest = declared.Digest.ToArray();
                    wrongDigest[0] ^= 1;
                    var mismatched = new UiWireEnvelope(identity, new byte[32], 1, declared.Id, wrongDigest);
                    Check(UiGalleryCaptureFixture.Match(UiPresentationTheme.ReceiverOwner, true, mismatched, received, declared) == null,
                        "The remote recorder rejects a Survival theme id carrying a different digest.");
                }
            }

            for (var index = 0; index <= NametagGalleryPages.StepCount * 2; index++) PressGallery(author);
            Check(author.Ui.Themes.SelectedTheme == FoundationPages.SurvivalTheme, "The active pair can use the Survival palette.");
            rig.StartNewSession("session:name-tag-gallery-replacement");
            rig.Advance(8);
            Check(author.Ui.Surfaces.Count == 0 && target.Surfaces.Count == 0 &&
                players.GetNametag(guest.Id, host.Id).Decoration == null && author.Ui.Themes.SelectedTheme == null,
                "A new provider session retires the paired presentation and both named leases.");
            runner.Unload();
            author.AssertNoLeaks();

            void Place(IPlayer player, float distance)
            {
                var position = new Vec3(0, 0, distance);
                players.State(player.Id).Player.Snapshot = new PlayerSnapshot(position, new Ray(position, new Vec3(0, 0, 1)));
            }

            static bool ShowDecoration(FakeNametagState tag) => tag.Shown && !tag.HiddenByLease &&
                tag.Decoration is { Badge: "Survey", Identity.Id: "sky", Marker: UiGlyph.Flag } && IdentityLabel(tag) == "2";
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IdentityLabel")]
        private static extern string? IdentityLabel(FakeNametagState state);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IdentityPattern")]
        private static extern UiIdentityPattern? IdentityPattern(FakeNametagState state);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IdentityColor")]
        private static extern UiThemeColor? IdentityColor(FakeNametagState state);

        private static void AddSample(FakeUiService ui, string definition)
        {
            UiKitCaptureTests.InstallNameTagSampleBackdrop(ui, definition);
        }

        private static string Fingerprint(UiTreeCapture capture, FakeNametagState? tag = null, string? path = null,
            string? expectedTheme = null)
        {
            var issues = capture.CheckAccessibility();
            Check(issues.Count == 0, $"Name-tag Gallery capture {path} needs attention. " +
                string.Join(" | ", issues.Select(issue => issue.Path + " " + issue.Message)));
            Check(capture.Nodes[0].ThemeId == (expectedTheme ?? UiThemePackParser.Default.Id) && !capture.Nodes[0].UsedFallback,
                "The selected palette paints the name-tag Gallery report " + path + ".");
            var fields = capture.Nodes.Select(node => new
            {
                node.Path,
                node.Id,
                node.Kind,
                node.Text,
                node.SemanticLabel,
                node.ThemeId,
                node.X,
                node.Y,
                node.Width,
                node.Height,
                node.TextHeightPixels,
                node.IsRendered,
                node.InkColor,
                node.FillColor,
                node.UsedFallback,
            });
            return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                nodes = fields,
                participantTag = tag == null ? null : new
                {
                    tag.Shown,
                    tag.HiddenByLease,
                    tag.TextScale,
                    badge = tag.Decoration?.Badge,
                    identity = IdentityLabel(tag),
                    marker = tag.Decoration?.Marker?.ToString(),
                    pattern = IdentityPattern(tag)?.ToString(),
                    color = IdentityColor(tag),
                },
            })));
        }
    }
}
