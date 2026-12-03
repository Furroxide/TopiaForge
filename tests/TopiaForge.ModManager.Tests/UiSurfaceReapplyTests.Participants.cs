using System;
using System.Reflection;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiSurfaceReapplyTests
    {
        private static void ProbeParticipantBindings(Type owner)
        {
            var fixture = UiParticipantRuntimeTests.SurfaceFixture();
            var probe = owner.GetMethod("ProbeParticipantBinding", BindingFlags.Public | BindingFlags.Static)!
                .CreateDelegate<Action<IInternalMultiplayerControl, UiParticipant>>();
            probe(fixture.Control, fixture.Node);
        }

        private const string ParticipantScenarios = """
            using TopiaForge.Mods;
            using TopiaForge.Mods.Internal;
            using TopiaForge.Mods.UnityUi;

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    public static void ProbeParticipantBinding(IInternalMultiplayerControl control, UiParticipant participant)
                    {
                        var source = new UiParticipantReadoutSource();
                        var author = new OwnerUiService(source);
                        var receiver = new OwnerUiService(source);
                        using var authorLifetime = (TopiaForge.Mods.Testing.FakeModLifetime)author.lifetime;
                        using var receiverLifetime = (TopiaForge.Mods.Testing.FakeModLifetime)receiver.lifetime;

                        var localRequest = new UiSurfaceRequest("authored", "Authored", "");
                        var remoteRequest = new UiSurfaceRequest("received", "Received", "", UiSurfaceKind.Hud);
                        using var local = (UnityUiSurface)author.CreateSurface(localRequest).Value!;
                        using var remote = (UnityUiSurface)receiver.CreateSurface(remoteRequest, default(UiRemoteThemeSelection)).Value!;
                        var localContent = local.SetContent(participant);
                        Require(localContent.Succeeded, localContent.ErrorMessage);
                        var authoredPaint = TopiaForgeParticipantView.Latest;
                        var remoteContent = remote.SetContent(participant);
                        Require(remoteContent.Succeeded, remoteContent.ErrorMessage);
                        var receivedPaint = TopiaForgeParticipantView.Latest;
                        Require(local.Read(participant).State == UiParticipantTalkState.Unknown &&
                            remote.Read(participant).State == UiParticipantTalkState.Unknown &&
                            authoredPaint.State == UiParticipantTalkState.Unknown &&
                            receivedPaint.State == UiParticipantTalkState.Unknown &&
                            !ReferenceEquals(authoredPaint, receivedPaint),
                            "Authored and received surfaces construct distinct painted views from the empty viewer source.");

                        source.Observe(control);
                        Require(local.SetContent(participant).Succeeded && remote.SetContent(participant).Succeeded &&
                            authoredPaint is { SemanticName: "Sam", State: UiParticipantTalkState.Idle } &&
                            receivedPaint is { SemanticName: "Sam", State: UiParticipantTalkState.Idle } &&
                            ReferenceEquals(receivedPaint, TopiaForgeParticipantView.Latest),
                            "Both real production composition routes update their retained participant views in place.");

                        source.Observe(null);
                        Require(local.SetContent(participant).Succeeded && remote.SetContent(participant).Succeeded &&
                            authoredPaint.SemanticName == "Unknown player" && receivedPaint.SemanticName == "Unknown player",
                            "Clearing the viewer source removes the roster name from both retained native views.");
                    }
                }
            }
            """;
    }
}
