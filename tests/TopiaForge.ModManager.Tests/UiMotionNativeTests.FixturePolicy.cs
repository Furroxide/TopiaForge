using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        private static void RunFixturePolicy(string root)
        {
            const string recorder = "src/TopiaForge.ModManager/UiGalleryRecorder/";
            const string pages = "mods/TopiaForge.UiGallery/Pages/";
            var sources = new[]
            {
                recorder + "UiGalleryCaptureFixture.cs",
                recorder + "UiGalleryCaptureFixture.Actions.cs",
                recorder + "UiGalleryCaptureFixture.Decorations.cs",
                recorder + "UiGalleryCaptureFixture.Lobby.cs",
                recorder + "UiGalleryCaptureFixture.Ballot.cs",
                "src/TopiaForge.Ui.Ballot/BallotViewLayout.cs",
                "samples/ui/ExampleLobby/ExampleLobbyLayout.cs",
                pages + "LobbyGalleryFixture.cs",
                recorder + "UiGalleryCaptureFixture.Motion.cs",
                recorder + "UiGalleryCaptureFixture.NameTags.cs",
                recorder + "UiGalleryCaptureFixture.Participants.cs",
                recorder + "UiGalleryCaptureFixture.Presentation.cs",
                recorder + "UiGalleryCaptureFixture.Status.cs",
                recorder + "UiGalleryCaptureFixture.StepsLog.cs",
                recorder + "UiGallerySurvivalTheme.cs",
                recorder + "UiGalleryMotionHistory.cs",
                pages + "FoundationPages.cs",
                pages + "FoundationLayoutPages.cs",
                pages + "FoundationGraphPages.cs",
                pages + "FoundationArtPages.cs",
                pages + "FoundationIntegrationPages.cs",
                pages + "ActionGalleryPages.cs",
                pages + "ControlGalleryPages.cs",
                pages + "DecorationGalleryPages.cs",
                pages + "IdentityGalleryPages.cs",
                pages + "IdentityGalleryPalette.cs",
                pages + "MotionGalleryPages.cs",
                pages + "NametagGalleryPages.cs",
                pages + "PresentationPages.cs",
                pages + "StatusGalleryPages.cs",
                pages + "StepsLogGalleryPages.cs",
                "tests/TopiaForge.MultiplayerAcceptanceMod/ParticipantPairGallery.cs",
            }.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, path)), path: path))
                .Append(CSharpSyntaxTree.ParseText(FixturePolicy.Replace("/* receiver */", UiPresentationTheme.ReceiverOwner)));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(UiNode).Assembly.Location).Append(typeof(TopiaForge.Mods.Internal.UiParticipantReadout).Assembly.Location)
                .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", sources, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var image = new MemoryStream();
            var resource = new ResourceDescription("TopiaForge.UiGallery.survival.json",
                () => File.OpenRead(Path.Combine(root, "mods/TopiaForge.UiGallery/ui/themes/survival.json")), isPublic: false);
            var result = compilation.Emit(image, manifestResources: new[] { resource });
            if (!result.Success)
                throw new InvalidOperationException("The exact motion fixture policy did not compile. " +
                    string.Join("\n", result.Diagnostics.Where(item => item.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var test = Assembly.Load(image.ToArray()).GetType("TopiaForge.ModManager.UiGalleryCaptureFixture")!.GetMethod("Prove")!;
            var survival = UiGallerySurvivalTheme.Descriptor;
            try { test.Invoke(null, new object[] { survival }); }
            catch (TargetInvocationException failure) { throw failure.InnerException!; }
        }

        private const string FixturePolicy = """
            using System;
            using System.Linq;
            using TopiaForge.Mods;
            using TopiaForge.UiGallery.Pages;

            namespace TopiaForge.ModManager
            {
                internal static class UiPresentationTheme
                {
                    internal const string ReceiverOwner = "/* receiver */";
                }

                internal static partial class UiGalleryCaptureFixture
                {
                    private const string Receiver = UiPresentationTheme.ReceiverOwner;
                    public static void Prove(UiThemeDescriptor survival)
                    {
                        UiNode Switch(UiTransition preset, int revision, bool alternate, bool present = true) =>
                            MotionGalleryPages.SwitcherContent(preset, revision, alternate, present,
                                _ => { }, () => { }, () => { }, () => { });
                        UiNode Stagger(MotionLayout layout, int revision) =>
                            MotionGalleryPages.StaggerContent(layout, revision, _ => { }, () => { });
                        UiSurfaceRequest Surface(UiNode content, string body = "", float width = 760f) =>
                            new(MotionGalleryPages.SwitcherSurface, "Switcher presets", body, UiSurfaceKind.Window, width, 430f, content);

                        var request = Surface(Switch(UiTransition.Fade, 0, false));
                        var exact = Match(Owner, false, null, request);
                        Check(exact != null, "The exact authored initial F8 switcher can be armed.");
                        Check(Match(Owner, false, null, Surface(Switch(UiTransition.Fade, 0, false), "Unexpected")) == null &&
                            Match(Owner, false, null, Surface(Switch(UiTransition.Fade, 0, false), width: 761)) == null &&
                            Match(Owner, false, null, Surface(Switch(UiTransition.Fade, 1, false))) == null,
                            "Arming requires the exact window, body and initial content.");
                        Check(Match("other-package", false, null, request) == null &&
                            Match(RemoteFixtureOwner, false, null, request) == null &&
                            Match(Receiver, true, new UiWireEnvelope(RemoteFixtureOwner, new byte[32], 1, null, new byte[32]), request) == null,
                            "The local F8 recipe cannot arm another package or an unrelated remote acceptance route.");

                        var typewriter = MatchRetainedMotion(exact, Switch(UiTransition.Typewriter, 1, true), null, null);
                        Check(typewriter != null &&
                            MatchRetainedMotion(exact, Switch(UiTransition.Typewriter, 1, false, false), null, null) != null,
                            "Only canonical present and absent switcher variants survive retained matching.");
                        var expected = (UiColumn)typewriter.Content!;
                        var other = expected.Children.Take(2).Append(new UiAnimatedSwitcher(MotionGalleryPages.SwitcherId,
                            new UiText("Unapproved literal", id: MotionGalleryPages.TextId), "1", UiTransition.Typewriter));
                        Check(MatchRetainedMotion(exact, new UiColumn(other), null, null) == null &&
                            MatchRetainedMotion(exact, typewriter.Content, null, UiThemePackParser.Default) == null,
                            "A changed literal or declared theme cannot inherit the authorized revision.");
                        var wrongExit = expected.Children.Take(2).Append(new UiAnimatedSwitcher(MotionGalleryPages.SwitcherId,
                            new UiText(MotionGalleryPages.LongCopy, id: MotionGalleryPages.TextId), "1", UiTransition.Typewriter,
                            UiTransition.SlideRight));
                        Check(MatchRetainedMotion(exact, new UiColumn(wrongExit), null, null) == null,
                            "A key and child match still requires the exact authored motion preset.");

                        var staggerRequest = new UiSurfaceRequest(MotionGalleryPages.StaggerSurface, "Staggered layouts",
                            "", UiSurfaceKind.Window, 760f, 430f, Stagger(MotionLayout.Row, 0));
                        var exactStagger = Match(Owner, false, null, staggerRequest);
                        Check(exactStagger != null && Enum.GetValues<MotionLayout>().All(layout =>
                            MatchRetainedMotion(exactStagger, Stagger(layout, 1), null, null) != null),
                            "The recorder verifies all four authored stagger layouts.");

                        var history = new UiGalleryMotionHistory(exact.Content);
                        history.Commit(typewriter.Content);
                        Check(history.Outgoing.TryGetValue(MotionGalleryPages.SwitcherId, out var classic) &&
                            classic is UiText { Text: MotionGalleryPages.ShortCopy },
                            "The outgoing literal comes only from the previous verified authored revision.");
                        history.Commit(Switch(UiTransition.Typewriter, 1, false));
                        Check(history.Outgoing.TryGetValue(MotionGalleryPages.SwitcherId, out var retained) && ReferenceEquals(retained, classic),
                            "An equal-key commit preserves the exact already-verified outgoing child.");
                        history.Commit(null);
                        history.Commit(typewriter.Content);
                        Check(history.Outgoing.Count == 0, "A rejected revision invalidates all outgoing proof.");
                        MotionHudPolicy(survival);
                    }

                    private static void MotionHudPolicy(UiThemeDescriptor survival)
                    {
                        var hud = MotionGalleryPages.HudTransitions(null);
                        var themed = MotionGalleryPages.HudTransitions(FoundationPages.SurvivalTheme);
                        Check(Match(Owner, false, null, hud)?.Id == hud.Id &&
                            Match(Owner, false, null, hud, survival)?.Id == hud.Id &&
                            Match(Owner, false, null, themed, survival)?.Id == hud.Id &&
                            Match(Owner, false, null, themed) == null &&
                            Match(RemoteFixtureOwner, false, null, themed, survival) == null,
                            "F8 can use kit or its admitted explicit or inherited Survival palette. F7 uses kit.");
                        var wrongMotion = hud.WithTransition(UiTransition.Fade, UiTransition.SlideUp);
                        Check(Match(Owner, false, null, wrongMotion) == null &&
                            Match(Owner, false, null, hud.WithTransition(UiTransition.None)) == null &&
                            Match(Owner, false, null, hud.WithHudAnchor(UiHudAnchor.BottomRight)) == null,
                            "Native HUD admission requires the exact authored trailer and dock.");

                        var wireRequest = new UiSurfaceRequest("remote-712", hud.Title, hud.Body, hud.Kind, hud.Width, hud.Height,
                            new UiText(MotionGalleryPages.HudText, id: MotionGalleryPages.HudTextId))
                            .WithHudVisibility(hud.HudVisibility).WithHudAnchor(hud.HudAnchor).WithTransition(hud.Enter, hud.Exit);
                        var origin = new UiWireEnvelope(RemoteFixtureOwner, new byte[32], 1, null, new byte[32]);
                        var other = new UiWireEnvelope("wrong.sender", new byte[32], 1, null, new byte[32]);
                        var palette = new UiWireEnvelope(RemoteFixtureOwner, new byte[32], 1, survival.Id, survival.Digest.Span);
                        var later = new UiWireEnvelope(RemoteFixtureOwner, new byte[32], 2, null, new byte[32]);
                        var admitted = Match(Receiver, true, origin, wireRequest);
                        Check(Match(RemoteFixtureOwner, false, null, hud)?.Id == hud.Id && admitted?.Id == hud.Id &&
                            Match(Receiver, true, origin, hud) == null && Match(Receiver, true, other, wireRequest) == null &&
                            Match(Receiver, true, palette, wireRequest, survival) == null &&
                            Match(Receiver, false, null, wireRequest) == null,
                            "Only the exact authenticated addressed kit HUD can arm the paired recorder.");
                        Check(MatchesRetainedMotionHud(admitted, wireRequest.Content, null, null, origin, origin) &&
                            !MatchesRetainedMotionHud(admitted, wireRequest.Content, null, null, origin, later) &&
                            !MatchesRetainedMotionHud(admitted, wireRequest.Content, null, null, origin, other) &&
                            !MatchesRetainedMotionHud(admitted, new UiText("Edited literal"), null, null, origin, origin) &&
                            !MatchesRetainedMotionHud(admitted, wireRequest.Content, null, survival, origin, origin),
                            "Retained proof cannot move to edited text, another palette, origin or owner generation.");
                    }

                    private static void Check(bool value, string message)
                    {
                        if (!value) throw new InvalidOperationException(message);
                    }
                }
            }
            """;
    }
}
