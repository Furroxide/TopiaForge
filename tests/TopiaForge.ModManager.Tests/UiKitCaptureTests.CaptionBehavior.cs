using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "AdvanceCaptions")]
        private static extern void AdvanceCaptionLoop(FakeUiService viewer);

        private static void VerifyCaptionViewerPrivacyAndRate()
        {
            VerifyCaptionTargetedViewer();
            VerifyCaptionBurstAndQueue();
            VerifyMaximumCaptionText();
        }

        private static void VerifyCaptionTargetedViewer()
        {
            using var players = new FakePlayerDirectory();
            var guest = players.Add(new ParticipantId("caption-guest"), "Viewer");
            var other = players.Add(new ParticipantId("caption-other"), "Observer");
            var owner = players.State(players.Local!.Id).Ui;
            var recipient = players.State(guest.Id);
            var observer = players.State(other.Id).Ui;
            var viewport = new UiCaptureViewport(1920, 1080);
            var survival = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), GalleryPath, "ui", "themes", "survival-identities.json"));
            GalleryDecorationAssets.Install(owner);
            Check(owner.AddThemeFixture(survival).Succeeded && owner.Themes.UseTheme(IdentityGalleryPages.SampleTheme).Succeeded,
                "The fake host has the declared speaker palette.");

            var request = new UiCaptionRequest("Private fixture line", new UiSpeaker("Fixture speaker", new UiIdentityRef("pine")));
            SetCaptionPeerVersion(recipient, 3);
            Check(guest.Ui.Captions.Show(request).ErrorCode == ModErrorCode.Unavailable &&
                CaptureCaptionTree(recipient.Ui, viewport).Nodes.Count == 0,
                "A v3 player's caption is refused transactionally.");
            SetCaptionPeerVersion(recipient, 4);
            players.IsAuthoritative = false;
            Check(guest.Ui.Captions.Show(request).ErrorCode == ModErrorCode.NotAuthoritative &&
                CaptureCaptionTree(recipient.Ui, viewport).Nodes.Count == 0,
                "A guest context cannot show captions to someone else's player handle.");

            players.IsAuthoritative = true;
            Check(guest.Ui.Captions.Show(request).Succeeded, "A supported, currently addressed recipient may see the caption.");
            var own = CaptureCaptionTree(recipient.Ui, viewport);
            Check(CaptionPart(own, "CaptionText").Text == request.Text &&
                CaptionPart(own, "CaptionIdentityNumber").Identity == "pine" &&
                CaptureCaptionTree(owner, viewport).Nodes.Count == 0 &&
                CaptureCaptionTree(observer, viewport).Nodes.Count == 0,
                "Only the selected recipient receives the line and uses the sender's effective palette.");
            Check(((IUiService)recipient.Ui).Captions.Show(new UiCaptionRequest("Local viewer example")).Succeeded,
                "The viewer may also have its own local caption.");
            players.ReplaceGeneration();
            Check(CaptureCaptionTree(recipient.Ui, viewport).Nodes.Where(node => node.Kind == "CaptionText")
                    .Select(node => node.Text).SequenceEqual(new[] { "Local viewer example" }),
                "Channel generation changes retire addressed captions and keep the viewer's own local caption.");
            Check(!guest.Ui.Captions.Show(request).Succeeded, "The old recipient handle cannot reopen after generation change.");

            Check(players.Remove(guest.Id) && CaptureCaptionTree(recipient.Ui, viewport).Nodes.Count == 0,
                "Removing the viewer releases its remaining fake presentation state.");
            var replacement = players.Add(guest.Id, "New viewer");
            Check(!guest.Ui.Captions.Show(request).Succeeded &&
                CaptureCaptionTree(players.State(replacement.Id).Ui, viewport).Nodes.Count == 0,
                "A replacement viewer inherits no addressed captions or retired handle.");
        }

        private static void VerifyCaptionBurstAndQueue()
        {
            using var context = new FakeModContext();
            var ui = context.Ui;
            var viewport = new UiCaptureViewport(1920, 1080);
            UiCaptionRequest Hold(string name) => new UiCaptionRequest(name).WithMinimumDuration(15);

            var captions = ((IUiService)ui).Captions;
            Check(captions.Show(Hold("First")).Succeeded && captions.Show(Hold("Second")).Succeeded,
                "The first two captions take the visible slots.");
            Check(captions.Show(new UiCaptionRequest("first sound", kind: UiCaptionKind.Sound)).Succeeded &&
                captions.Show(Hold("Oldest waiting speech")).Succeeded,
                "The queue begins with a sound followed by a spoken line.");
            for (var index = 0; index < 4; index++)
                Check(captions.Show(Hold("Waiting " + index)).Succeeded, "The initial burst admits eight captions.");
            Check(captions.Show(Hold("Over burst")).ErrorCode == ModErrorCode.RateLimited,
                "The ninth immediate contribution is refused.");
            for (var index = 0; index < 3; index++)
            {
                context.AdvanceFrame(TimeSpan.FromSeconds(.25));
                Check(captions.Show(Hold("Later " + index)).Succeeded, "One quarter second earns one token.");
            }

            var settled = AllocationProbe.Measure("settled fake caption presentation",
                () => AdvanceCaptionLoop(ui), frames: 4096, warmups: 64);
            Check(settled == 0, "An unchanged caption band's ordinary fake presentation tick allocates no memory.");
            Check(CaptureCaptionTree(ui, viewport).Nodes.Where(node => node.Kind == "CaptionText").Select(node => node.Text)
                .SequenceEqual(new[] { "First", "Second" }), "Queue pressure leaves the two visible cues untouched.");
            context.AdvanceFrame(TimeSpan.FromSeconds(15));
            Check(CaptureCaptionTree(ui, viewport).Nodes.Where(node => node.Kind == "CaptionText").Select(node => node.Text)
                    .SequenceEqual(new[] { "[first sound]", "Waiting 0" }),
                "A full queue drops its oldest waiting speech first and preserves the queued sound.");
            Console.WriteLine("Fake caption presentation allocated " + settled + " bytes over 4096 settled updates.");
        }

        private static void VerifyMaximumCaptionText()
        {
            using var context = new FakeModContext();
            var ui = context.Ui;
            Check(ui.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, uiScale: 2, reducedMotion: true)).Succeeded,
                "High contrast and scale two are available.");
            var viewport = new UiCaptureViewport(1920, 1080);
            ConfigureCaptionViewer(ui, null, captions: true, bubbles: false, large: true, speakerNames: true);
            var request = new UiCaptionRequest(new string('W', 512),
                new UiSpeaker(new string('W', 32), new UiIdentityRef("sky")))
                .WithTags(new[] { new string('W', 24), new string('M', 24) });
            Check(((IUiService)ui).Captions.Show(request).Succeeded, "Maximum-length large caption prose, speaker and tags are admitted.");
            var displayed = 0;
            for (var page = 0; page < 64; page++)
            {
                var capture = CaptureCaptionTree(ui, viewport);
                if (capture.Nodes.Count == 0) break;
                var lines = capture.Nodes.Where(node => node.Kind == "CaptionText").ToArray();
                Check(capture.CheckAccessibility().Count == 0 && lines.Length is >= 1 and <= 2 &&
                    lines.All(line => line.Text.All(letter => letter == 'W')) &&
                    CaptionPart(capture, "CaptionSpeaker").Text == request.Speaker!.Name + ":" &&
                    capture.Nodes.Where(node => node.Kind == "CaptionTagText").Select(node => node.Text).SequenceEqual(request.Tags),
                    "Every extreme authored page stays readable without clipping, shrinking, or replacing text with ellipsis.");
                displayed += lines.Sum(line => line.Text.Length);
                context.AdvanceFrame(TimeSpan.FromSeconds(CaptionPart(capture, "CaptionBand").RemainingSeconds!.Value + .01));
            }

            Check(displayed == request.Text.Length, "All 512 authored units are presented exactly once.");
        }
    }
}
