using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        private static void BallotNativeFixture()
        {
            using var rig = MultiplayerTestRig.CreateListenServer();
            using var players = new FakePlayerDirectory();
            using var context = new FakeModContext();
            var package = new AcceptanceGalleryPackage();
            var host = players.Local!;
            var guest = players.Add(new ParticipantId("ballot-recipient"), "Guest");
            var hostUi = players.State(host.Id).Ui;
            var guestUi = players.State(guest.Id).Ui;
            Check(context.Extensions.Register(GalleryPreviewSessionProxy.Wrap(rig.Server.Session, players)).Succeeded,
                "Use the actual local authority and the two addressed ballot services.");
            foreach (var ui in new[] { hostUi, guestUi }) package.Install(ui);

            foreach (var theme in new UiThemeDescriptor?[] { null, package.Descriptor })
                foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Overlay })
                {
                    var selected = theme == null ? null : FoundationPages.TransportTheme;
                    foreach (var ui in new[] { hostUi, guestUi })
                        Check(ui.Themes.UseTheme(selected).Succeeded, "Select the exact authored acceptance palette.");
                    var opened = BallotGalleryPage.Open(context, new[] { host, guest }, kind, locked: true);
                    Check(opened.TryGetValue(out var ballot), "Open the actual authored paired ballot.");
                    using (ballot!)
                    {
                        var publisher = UiGalleryCaptureFixture.RemoteFixtureOwner;
                        var receiver = UiPresentationTheme.ReceiverOwner;
                        var envelope = new UiWireEnvelope(publisher, new byte[32], 2, theme?.Id,
                            theme == null ? new byte[32] : theme.Digest.Span);
                        var local = hostUi.Surfaces.Single();
                        var remote = guestUi.Surfaces.Single();
                        var request = Received(remote);
                        var fixture = UiGalleryCaptureFixture.Match(receiver, true, envelope, request, theme);
                        Check(UiGalleryCaptureFixture.Match(publisher, false, null, local.Request, theme) != null &&
                            fixture != null && UiGalleryCaptureFixture.Match(receiver, true, null, request, theme) == null,
                            "The actual authored ballot is recordable only on its admitted local and paired routes.");

                        Check(remote.ActivateButton("ballot.option.2").Succeeded &&
                            UiGalleryCaptureFixture.MatchRetainedBallot(receiver, fixture!, remote.Content, null, theme,
                                theme, envelope, envelope) != null, "The paired recorder follows a retained selection.");
                        var replacement = new UiWireEnvelope(publisher, new byte[32], 3, theme?.Id,
                            theme == null ? new byte[32] : theme.Digest.Span);
                        Check(UiGalleryCaptureFixture.MatchRetainedBallot(receiver, fixture!, remote.Content, null, theme,
                            theme, envelope, replacement) == null, "Retained Ballot capture rejects a changed envelope.");

                        Check(remote.ActivateButton("ballot.confirm").Succeeded, "Confirm the original viewer's choice.");
                        var hud = guestUi.Surfaces.Single();
                        Check(hud.Request.Kind == UiSurfaceKind.Hud &&
                            UiGalleryCaptureFixture.Match(receiver, true, envelope, Received(hud), theme) != null,
                            "The exact locked countdown HUD keeps its identity, selection and anonymous counts recordable.");
                    }
                }

            static UiSurfaceRequest Received(FakeUiSurface view)
            {
                var request = view.Request;
                var received = new UiSurfaceRequest("remote-24", request.Title, request.Body, request.Kind,
                    request.Width, request.Height, view.Content);
                if (request.Kind == UiSurfaceKind.Hud) return received.WithHudVisibility(request.HudVisibility);
                return request.Kind == UiSurfaceKind.Overlay ? received.WithDismissible(request.Dismissible) : received;
            }
        }
    }
}
