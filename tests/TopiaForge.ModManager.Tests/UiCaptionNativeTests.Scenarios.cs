namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiCaptionNativeTests
    {
        private const string Scenarios = """
            using System;
            using System.Collections.Generic;
            using System.IO;
            using System.Linq;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal static partial class CaptionNativeProbe
                {
                    internal static void Run(string root)
                    {
                        Settings();
                        BandAndDocks(root);
                        SourceVisibility();
                        CombinedBubbleAndOverlappingTurns();
                        TightAnchorKeepsFittingCues();
                        QueueAndRemoteReset();
                        AuthenticatedIdentity();
                        PlaybackAndListening();
                        PrivateVoiceReservation();
                        GallerySamples();
                        ReflowAtLargeSize();
                        NoAllocation();
                        Console.WriteLine("Native caption source checks passed for paint, projection, queue, private preferences and playback.");
                    }

                    private static void Settings()
                    {
                        var directory = Path.Combine(Path.GetTempPath(), "topiaforge-caption-settings-" + Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(directory);
                        var path = Path.Combine(directory, UiCaptionPlayerSettings.FileName);
                        try
                        {
                            var store = new UiCaptionPlayerSettings(directory);
                            var defaults = store.Current;
                            Check(defaults.Captions && defaults.Bubbles && !defaults.Large && defaults.SpeakerNames,
                                "The four local caption controls start with the shipped defaults.");
                            store.Update(captions: false, large: true, speakerNames: false);
                            var read = new UiCaptionPlayerSettings(directory).Current;
                            Check(!read.Captions && read.Bubbles && read.Large && !read.SpeakerNames &&
                                new UiCaptionPlayerSettings().Current.Captions,
                                "Only the player settings store persists caption options; separate viewers keep their own defaults.");
                            File.WriteAllText(path, "{\"schemaVersion\":2,\"unrecognized\":true}");
                            var warnings = new List<string>();
                            var later = new UiCaptionPlayerSettings(directory, warnings.Add);
                            later.Update(bubbles: false);
                            Check(!later.Current.Bubbles && File.ReadAllText(path).Contains("unrecognized") && warnings.Count == 1,
                                "A newer preferences document survives a local session change.");
                        }
                        finally
                        {
                            File.Delete(path);
                            File.Delete(path + ".bak");
                            Directory.Delete(directory);
                        }
                    }

                    private static void QueueAndRemoteReset()
                    {
                        using var sample = new Fixture();
                        var raw = new OwnerUiService(sample.Life, null);
                        raw.AttachCaptions(sample.Hub, "example.caption-pack");
                        var direct = raw.Captions;
                        var targeted = (IUiLocalCaptionOrigin)raw;
                        var receiver = (IRemoteUiCaptionReceiver)raw;
                        sample.Settings.Update(captions: false);
                        for (var index = 0; index < 8; index++)
                        {
                            var request = new UiCaptionRequest("Authored cue " + index);
                            Check((index % 2 == 0 ? direct.Show(request) : targeted.ShowTargetedLocalCaption(request)).Succeeded,
                                "Both local origins share the same package budget while captions are off.");
                        }
                        Check(direct.Show(new UiCaptionRequest("Ninth cue")).ErrorCode == ModErrorCode.RateLimited,
                            "Local caption admission enforces one shared burst of eight per package and viewer.");
                        sample.Step(.25);
                        Check(targeted.ShowTargetedLocalCaption(new UiCaptionRequest("Refilled cue")).Succeeded,
                            "The caption allowance refills four per elapsed second.");

                        for (var index = 0; index < 9; index++)
                            Check(receiver.ShowRemoteCaption("remote-" + index, new UiCaptionRequest("Private delivered line " + index),
                                UiThemePackParser.Default).Succeeded, "Accept an authenticated remote caption.");
                        Check(sample.Warnings.Count == 1 && !sample.Warnings[0].Contains("Private delivered line") &&
                            !sample.Warnings[0].Contains("remote-"), "Overflow emits one bounded diagnostic without caption text or package ids.");

                        receiver.ResetRemoteCaptions();
                        sample.Settings.Update(captions: true);
                        sample.Step(0);
                        var remaining = sample.Band();
                        Check(remaining.Length > 0 && remaining.All(card => !First(card).text.Contains("Private delivered line")),
                            "Reset retires all authenticated remote package entries while keeping local origins.");
                        Check(receiver.ShowRemoteCaption("remote-0", new UiCaptionRequest("Remote reopened"), null).Succeeded,
                            "The same package can open a new receiver scope after channel reset.");
                    }

                    private static void AuthenticatedIdentity()
                    {
                        using var sample = new Fixture();
                        var raw = new OwnerUiService(sample.Life, null);
                        raw.AttachCaptions(sample.Hub, "recipient");
                        var receive = (IRemoteUiCaptionReceiver)raw;
                        var request = new UiCaptionRequest("Arrived", new UiSpeaker("Relay", new UiIdentityRef("sky")));
                        Check(receive.ShowRemoteCaption("sender", request, null).Succeeded, "Admit a caption whose exact palette is unavailable.");
                        sample.Step(.25);
                        Check(At<TMP_Text>(sample.Band().Single(), "Caption identity number").text == "?",
                            "An unavailable authenticated palette uses the retained neutral identity cue.");
                        receive.ResetRemoteCaptions();
                        sample.Step(0);
                        Check(sample.Band().Length == 0, "Reset removes already visible captions from that channel.");
                        Check(receive.ShowRemoteCaption("sender", request, UiThemePackParser.Default).Succeeded,
                            "Admit a caption with the authenticated built-in descriptor.");
                        sample.Step(.25);
                        Check(At<TMP_Text>(sample.Band().Single(), "Caption identity number").text == "2",
                            "The exact built-in descriptor supplies its own speaker number.");
                    }

                    private static void PlaybackAndListening()
                    {
                        using var sample = new Fixture();
                        var stable = new object();
                        var old = sample.Scope.BeginRobotCaption(new UiCaptionRequest("Old speech"), stable)!;
                        var current = sample.Scope.BeginRobotCaption(new UiCaptionRequest("Replacement speech"), stable)!;
                        old.Dispose();
                        sample.Step(10d);
                        Check(sample.Band().Length == 1 && First(sample.Band()[0]).text == "Replacement speech",
                            "Replacing robot speech retires only its old occurrence and a stale playback lease cannot end its replacement.");
                        current.Dispose();
                        sample.Step(0);
                        Check(sample.Band().Length == 0, "After reading time, finishing playback ends the held caption.");

                        var brief = sample.Scope.BeginRobotCaption(new UiCaptionRequest("Reading time"), stable)!;
                        sample.Step(.25d);
                        brief.Dispose();
                        sample.Step(.25d);
                        Check(sample.Band().Length == 1 && First(sample.Band()[0]).text == "Reading time",
                            "Ending playback early preserves the caption's full reading time.");
                        sample.Step(3d);

                        using (var speech = sample.Scope.BeginRobotCaption(new UiCaptionRequest("Playing"), stable)!)
                        using (var thinking = sample.Scope.BeginThinkingCaption(new UiCaptionRequest("thinking"), stable)!)
                        {
                            sample.Step(.25d);
                            Check(sample.Band().Length == 2 && sample.Band().Any(row => First(row).text == "Playing") &&
                                sample.Band().Any(row => First(row).text.EndsWith("Thinking", StringComparison.Ordinal)),
                                "Starting a turn while the same robot is speaking preserves both cues.");
                            using var replacement = sample.Scope.BeginRobotCaption(new UiCaptionRequest("New line"), stable)!;
                            sample.Step(.25d);
                            Check(sample.Band().Length == 2 && sample.Band().Any(row => First(row).text == "New line") &&
                                sample.Band().Any(row => First(row).text.EndsWith("Thinking", StringComparison.Ordinal)),
                                "Replacing speech preserves the separate pending turn cue.");
                            thinking.Dispose();
                        }
                        sample.Step(4d);
                        Check(sample.Band().Length == 0, "Finishing both occurrences retires both cues.");

                        var raw = new OwnerUiService(sample.Life, null);
                        raw.AttachCaptions(sample.Hub, "local-microphone");
                        var input = (TopiaForge.Mods.Internal.IInternalLocalCaptionInput)raw;
                        var first = input.BeginListeningCaption()!;
                        var second = input.BeginListeningCaption()!;
                        first.Complete("Discarded old recording");
                        sample.Step(.25d);
                        var listening = sample.Band().Single();
                        Check(First(listening).text == "Listening" && At<TMP_Text>(listening, "Caption speaker").text == "You:" &&
                            At<Image>(listening, "Caption cue").sprite?.Glyph == UiGlyph.Microphone,
                            "The current local recording keeps its named microphone cue when a prior capture completes.");
                        second.Complete("Private line with <b>literal</b> text");
                        sample.Step(.1d);
                        var heard = sample.Band().Single();
                        Check(First(heard).text.StartsWith("Private line") && !First(heard).richText &&
                            At<TMP_Text>(heard.Child("Caption tag one"), "Tag text").text == "heard" && sample.Warnings.Count == 0,
                            "The transcript replaces listening locally, is literal, and is marked heard without diagnostics.");

                        var missing = input.BeginListeningCaption()!;
                        missing.Complete("  ");
                        sample.Step(.1d);
                        var missed = sample.Band().Single();
                        Check(First(missed).text == "[Didn't catch that]" && !missed.Child("Caption speaker").activeSelf,
                            "An empty recording becomes a bracketed sound caption without a speaker.");
                        sample.Step(1.88d);
                        Check(sample.Band().Length == 1, "The missed-recording message remains readable until two seconds.");
                        sample.Step(.03d);
                        Check(sample.Band().Length == 0, "The missed-recording message retires at the two-second boundary.");
                    }

                    private static void GallerySamples()
                    {
                        using var sample = new Fixture();
                        var raw = new OwnerUiService(sample.Life, null);
                        raw.AttachCaptions(sample.Hub, "gallery");
                        var preview = (IUiGalleryCaptionPreview)raw;
                        Check(preview.BeginThinkingSample(null) == null && preview.BeginListeningSample() == null,
                            "The local Gallery examples require the loader's opt-in capture permission.");

                        raw.CanRecordLocalGallery = true;
                        using (var thinking = preview.BeginThinkingSample(null)!)
                        {
                            sample.Step(.25d);
                            Check(First(sample.Band().Single()).text.EndsWith("Thinking", StringComparison.Ordinal),
                                "The authorized preview starts an actual thinking cue.");
                        }
                        sample.Step(0d);
                        Check(sample.Band().Length == 0, "Closing the preview removes its exact thinking cue.");
                        using var listening = preview.BeginListeningSample()!;
                        sample.Step(.25d);
                        Check(At<Image>(sample.Band().Single(), "Caption cue").sprite?.Glyph == UiGlyph.Microphone,
                            "The Gallery listening sample uses the same microphone cue as local input.");
                        listening.Finish(heard: true);
                        sample.Step(.25d);
                        Check(First(sample.Band().Single()).text == UiGalleryCaptionSamples.Transcript,
                            "The Gallery preview passes only its fixed authored phrase to the listening renderer.");
                    }

                    private static void ReflowAtLargeSize()
                    {
                        using var sample = new Fixture();
                        var line = new UiCaptionRequest("Supply link is open for all teams");
                        using var holding = sample.Scope.BeginRobotCaption(line, new object());
                        sample.Step(.25d);
                        Check(First(sample.Band().Single()).text == line.Text, "Standard fits this full caption on one line.");
                        sample.Settings.Update(large: true);
                        sample.Step(0d);
                        var shown = sample.Band().Single();
                        var first = First(shown);
                        var second = At<TMP_Text>(shown, "Caption second line");
                        Check(first.text != line.Text && second.gameObject.activeSelf && first.fontSize == 30f &&
                            first.GetPreferredValues(first.text, float.PositiveInfinity, float.PositiveInfinity).x <= first.rectTransform.sizeDelta.x &&
                            second.GetPreferredValues(second.text, float.PositiveInfinity, float.PositiveInfinity).x <= second.rectTransform.sizeDelta.x,
                            "A live change to Large repaginates the held caption without clipping either line.");
                    }

                    private static void NoAllocation()
                    {
                        using var sample = new Fixture();
                        var actor = sample.Actor(new Vec3(0, 0, 12));
                        using var lease = sample.Scope.BeginRobotCaption(new UiCaptionRequest("Held caption", new UiSpeaker("Relay")).WithSource(actor), new object());
                        sample.Step(.25);
                        sample.Step(.25);
                        var measures = TMP_Text.Measures;
                        var bytes = AllocationProbe.Measure("settled native captions", () => sample.Hub.Render(), 10_000, 512);
                        Check(bytes == 0 && TMP_Text.Measures == measures && sample.Band().Length == 1 && sample.Bubbles().Length == 1,
                            "Settled native captions do not allocate or remeasure the page.");
                        Console.WriteLine("Settled native caption frames allocated " + bytes + " bytes over 10000 frames.");
                    }

                    private static TMP_Text First(GameObject card) => At<TMP_Text>(card, "Caption first line");
                    private static T At<T>(GameObject card, string child) where T : Component => card.Child(child).GetComponent<T>()!;
                    private static bool Almost(double left, double right, double tolerance = .003d) => Math.Abs(left - right) <= tolerance;

                    private static void Check(bool good, string description)
                    {
                        if (!good) throw new InvalidOperationException(description);
                    }

                    private sealed class Fixture : IDisposable
                    {
                        internal readonly UiCaptionPlayerSettings Settings = new();
                        internal readonly UnityUiHudPlacement Hud = new();
                        internal readonly Life Life = new();
                        internal readonly UiThemeScope Theme = new();
                        internal readonly UnityEntityRegistry Entities = new();
                        internal readonly List<string> Warnings = new();
                        internal readonly UnityCaptionHub Hub;
                        internal readonly UnityCaptionScope Scope;

                        internal Fixture()
                        {
                            Time.realtimeSinceStartupAsDouble = 100;
                            Screen.width = 1920;
                            Screen.height = 1080;
                            Screen.safeArea = new Rect(0, 0, Screen.width, Screen.height);
                            Camera.main = new GameObject("Primary camera").AddComponent<Camera>();
                            Physics.Fixtures = Array.Empty<Collider>();
                            Hub = new UnityCaptionHub(Settings, Hud, new UnityWorldMarkerScene(Entities), Warnings.Add);
                            Scope = new UnityCaptionScope(Hub, "example.first", Life, () => Theme);
                        }

                        internal UiHost Renderer => UiHost.LastRenderer!;
                        internal void Step(double duration)
                        {
                            Time.realtimeSinceStartupAsDouble += duration;
                            Hub.Render();
                        }

                        internal GameObject[] Band() => Renderer.Layers["caption-band"].Rect.Children
                            .Where(go => go.activeSelf && (go.Name is "Caption" or "Private voice caption")).ToArray();
                        internal GameObject[] Bubbles() => Rows("speech-bubbles", "Speech bubble");

                        private GameObject[] Rows(string layer, string label) =>
                            Renderer.Layers[layer].Rect.Children.Where(go => go.Name == label && go.activeSelf).ToArray();

                        internal ActorEntity Actor(Vec3 position)
                        {
                            var actor = new ActorEntity(position);
                            Entities.Link(actor, new GameObject("Caption source"));
                            return actor;
                        }

                        public void Dispose()
                        {
                            Scope.Dispose();
                            Life.Dispose();
                            Hub.Dispose();
                            Hud.Dispose();
                            Camera.main = null;
                        }
                    }

                    private sealed class ActorEntity : IEntity
                    {
                        internal ActorEntity(Vec3 position) { Position = position; }
                        public string Id => "synthetic-source-handle";
                        public string Name => "Synthetic actor";
                        public bool IsAlive { get; set; } = true;
                        public Vec3 Position { get; set; }
                    }

                    private sealed class Life : IModLifetime
                    {
                        private readonly List<IDisposable> owned = new();
                        public bool IsStopping { get; private set; }
                        public System.Threading.CancellationToken StoppingToken => default;
                        public IDisposable Track(IDisposable resource) { owned.Add(resource); return resource; }
                        public IDisposable Defer(Action cleanup) => throw new NotSupportedException();
                        public void Dispose()
                        {
                            IsStopping = true;
                            for (var index = owned.Count - 1; index >= 0; index--) owned[index].Dispose();
                            owned.Clear();
                        }
                    }
                }
            }
            """;
    }
}
