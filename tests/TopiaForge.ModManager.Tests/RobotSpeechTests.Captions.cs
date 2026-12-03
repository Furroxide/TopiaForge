using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.RobotKit;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class RobotSpeechTests
    {
        internal static void LocalSpeechCaptions()
        {
            using var rig = new RobotSpeechRig();
            using var dispatcher = new HostDispatcher();
            var probe = new CaptionProbe();
            rig.Owner.Seam.Ui = probe;
            rig.World.Host.World.Speech.CaptionDispatcher = dispatcher;
            rig.Move(rig.Host, 2f);
            rig.Move(rig.Guests[0], 5f);
            var speaker = new UiSpeaker("Guide", new UiIdentityRef("sky"));
            Check(rig.Robot.SetCaptionSpeaker(speaker).Succeeded, "the owning host can set its caption speaker");
            var otherOwner = new AuthorityMod(rig.World.Host, ModExecutionContext.GamemodeServer);
            using var otherLifetime = otherOwner.Lifetime;
            Check(otherOwner.Seam.SetCaptionSpeaker(rig.Canonical, RobotReplicationWire.Kind, null).ErrorCode == ModErrorCode.NotAuthoritative,
                "another scope cannot change caption metadata on the same robot");

            var captionTags = new[] { "Route\tpicked", "Ready" };
            var invalid = rig.Robot.SayAsync("Bad tags", new[] { "A", "B", "C" });
            Check(invalid.Result.ErrorCode == ModErrorCode.InvalidArgument && probe.Speech.Count == 0,
                "bad tags are refused before playback or caption admission");
            rig.Log.Clear();
            _ = rig.Robot.SayAsync("Door open.", captionTags);
            captionTags[0] = "Changed";
            Check(probe.Speech.Count == 1 && rig.Canonical.SpeechPlays == 1,
                "a locally accepted line starts exactly one occurrence alongside playback");
            var (request, occurrence) = probe.Speech[0];
            Check(Equals(request.Speaker, speaker) && request.Tags.SequenceEqual(new[] { "Route picked", "Ready" }) &&
                ReferenceEquals(request.Source, rig.Canonical) && occurrence.Releases == 0, "the occurrence owns its literal tag snapshot and exact source");
            rig.World.Frames(4);
            Check(occurrence.Releases == 0 && !Encoding.UTF8.GetString(rig.LastLine).Contains("Route picked", StringComparison.Ordinal),
                "local playback holds the occurrence and preserves the legacy private speech frame");
            rig.Canonical.SpeechCompletions[0].TrySetResult(OperationResult<bool>.Success(true));
            rig.World.Frames(5);
            Check(occurrence.Releases == 1, "local completion releases its reading hold while a remote listener still plays");

            rig.Later();
            Check(rig.Robot.SetCaptionSpeaker(null).Succeeded, "the owning host can restore the ordinary Robot label");
            _ = rig.Robot.SayAsync("Ordinary line.", default);
            Check(probe.Speech.Count == 2 && probe.Speech[1].Request.Speaker?.Name == "Robot" && probe.Speech[1].Request.Tags.Count == 0,
                "the existing default-literal SayAsync overload uses the ordinary caption and no tags");

            var captionAgent = (IInternalCaptionSpeechAgent)rig.Robot;
            var pending = Task.Run(captionAgent.BeginThinkingCaption).GetAwaiter().GetResult();
            Check(pending != null && probe.Thinking.Count == 0, "a worker schedules thinking without touching viewer UI");
            dispatcher.Drain();
            Check(probe.Thinking.Count == 1 && ReferenceEquals(probe.Thinking[0].Request.Source, rig.Canonical),
                "the main thread renders the exact current in-range robot thinking occurrence");
            Task.Run(pending!.Dispose).GetAwaiter().GetResult();
            Check(probe.Thinking[0].Occurrence.Releases == 0, "worker cleanup stays off the UI thread");
            dispatcher.Drain();
            Check(probe.Thinking[0].Occurrence.Releases == 1, "the dispatched exact thinking occurrence retires once");
            Task.Run(() => captionAgent.BeginThinkingCaption()?.Dispose()).GetAwaiter().GetResult();
            dispatcher.Drain();
            Check(probe.Thinking.Count == 1, "a turn that finishes before scheduled admission never flashes thinking");

            rig.Later();
            rig.Move(rig.Host, 40f);
            _ = rig.Robot.SayAsync("Guest earshot.");
            Check(probe.Speech.Count == 2 && probe.Speech[1].Occurrence.Releases == 1,
                "out-of-earshot speech creates no caption in the local viewer");
            Console.WriteLine("RobotKit local captions passed ownership, immutable tags, reading holds, earshot and dispatched thinking.");
        }

        private sealed class CaptionProbe : IUiService, IUiCaptionSink
        {
            internal readonly List<(UiCaptionRequest Request, CaptionLease Occurrence)> Speech = new();
            internal readonly List<(UiCaptionRequest Request, CaptionLease Occurrence)> Thinking = new();
            public UiAccessibilityPreferences Accessibility => UiAccessibilityPreferences.Default;
            public OperationResult<UiAccessibilityPreferences> ApplyAccessibility(UiAccessibilityPreferences preferences) =>
                OperationResult<UiAccessibilityPreferences>.Success(preferences);
            public OperationResult<IUiSurface> CreateSurface(UiSurfaceRequest request) => throw new InvalidOperationException();
            public OperationResult<IUiModal> ShowModal(UiModalRequest request, Action<bool> completed) => throw new InvalidOperationException();
            public OperationResult<bool> ShowToast(string message, UiTone tone = UiTone.Neutral) => throw new InvalidOperationException();
            public OperationResult<bool> ReceiveCaption(UiCaptionRequest request, UiThemeDescriptor? identityPalette) => throw new InvalidOperationException();
            public IInternalListeningCaption? BeginListeningCaption() => throw new InvalidOperationException();

            public IDisposable BeginRobotCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette) =>
                Begin(request, replacementKey, Speech);
            public IDisposable BeginThinkingCaption(UiCaptionRequest request, object replacementKey, UiThemeDescriptor? identityPalette) =>
                Begin(request, replacementKey, Thinking);

            private static CaptionLease Begin(UiCaptionRequest request, object key,
                List<(UiCaptionRequest Request, CaptionLease Occurrence)> destination)
            {
                Check(UnityMainThreadGuard.IsCurrent && ReferenceEquals(request.Source, key), "each occurrence uses its exact body on the main thread");
                var lease = new CaptionLease();
                destination.Add((request, lease));
                return lease;
            }
        }

        private sealed class CaptionLease : IDisposable
        {
            internal int Releases;
            public void Dispose()
            {
                Check(UnityMainThreadGuard.IsCurrent, "caption holds end on the main thread");
                Releases++;
            }
        }
    }
}
