namespace TopiaForge.ModManager.Tests
{
    internal static partial class RobotKitListeningCaptionTests
    {
        private const string Scenarios = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using System.Threading;
            using System.Threading.Tasks;
            using TopiaForge.Mods;
            using TopiaForge.Mods.Internal;
            using UnityEngine;

            namespace TopiaForge.RobotKit
            {
                internal static class ListeningCaptionProbe
                {
                    internal static void Run()
                    {
                        Admission();
                        WorkerSuccess();
                        MissingAndFailed();
                        WorkerCancellation();
                        DeferRemovalUntilPublished();
                        SceneAndUnload();
                        OptionalPresentation();
                        SettledRecording();
                        Console.WriteLine("RobotKit listening integration passed its source-linked synthetic admission, worker and lifecycle checks.");
                    }

                    private static void Admission()
                    {
                        using var sample = new Fixture();
                        Microphone.devices = Array.Empty<string>();
                        Check(sample.Service.BeginVoiceCapture().ErrorCode == ModErrorCode.Unavailable && sample.View.Begins == 0,
                            "An unavailable microphone never starts a listening caption.");
                        Microphone.devices = new[] { "Synthetic capture device" };
                        sample.Context.Microphone.Denied = true;
                        Check(sample.Service.BeginVoiceCapture().ErrorCode == ModErrorCode.Conflict && sample.View.Begins == 0,
                            "A refused microphone claim never starts a listening caption.");
                        sample.Context.Microphone.Denied = false;
                        Microphone.CanStart = false;
                        Check(sample.Service.BeginVoiceCapture().ErrorCode == ModErrorCode.External && sample.View.Begins == 0,
                            "A microphone start failure never starts a listening caption.");
                        Microphone.CanStart = true;
                        using var capture = sample.Start();
                        Check(capture.IsRecording && sample.View.Begins == 1 && sample.View.Last!.Open &&
                            sample.View.Last.BeginThread == sample.MainThread && Microphone.SampleRate == 16000 && Microphone.ClipLength == 35,
                            "RobotKit begins one listening cue on the game thread for an admitted recording.");
                        Check(sample.Service.BeginVoiceCapture().ErrorCode == ModErrorCode.Conflict && sample.View.Begins == 1,
                            "An active capture refuses a second recording and retains its exact cue.");
                        capture.Dispose();
                        sample.Tick();
                        Check(sample.View.Last is { Open: false, Completed: 0, Disposed: 1 },
                            "Disposing a recording releases its caption without publishing a missed result.");
                    }

                    private static void WorkerSuccess()
                    {
                        using var sample = new Fixture();
                        using var owner = new Lifetime();
                        var facade = (IPlayerDialogueInputService)((IOwnerBoundExtensionFactory)sample.Service).CreateOwnerFacade(
                            typeof(IPlayerDialogueInputService), "test.consumer", owner);
                        using var capture = facade.BeginVoiceCapture().Value!;
                        var pending = sample.Stop(capture);
                        Check(!pending.IsCompleted && sample.View.Last is { Open: true, Completed: 0 } &&
                            RoboApiClient.SttRequests == 1 && RoboApiClient.PayloadBytes > 0 && RoboApiClient.Timeout == 5f,
                            "Pending transcription leaves the current listening cue and the existing recording request intact.");
                        Task.Run(() => RoboApiClient.Pending!.SetResult("  synthetic transcript evidence  ")).GetAwaiter().GetResult();
                        Check(sample.View.Last is { Open: true, Completed: 0 },
                            "A transcription worker never paints or consumes the viewer caption.");
                        sample.Tick();
                        var result = pending.GetAwaiter().GetResult();
                        Check(result.Succeeded && result.Value!.Text == "synthetic transcript evidence" &&
                            sample.View.Last is { Completed: 1, Disposed: 0, Open: false } shown &&
                            shown.Text == result.Value.Text && shown.LastThread == sample.MainThread,
                            "The exact successful StopAsync result reaches one local cue on the manager thread.");
                        sample.Tick();
                        Check(sample.View.Last!.Completed == 1 && !sample.Logger.Messages.Any(line =>
                            line.Contains("synthetic transcript evidence") || line.Contains(Microphone.Device!)),
                            "Repeated updates neither complete the cue twice nor log the private payload.");
                    }

                    private static void MissingAndFailed()
                    {
                        using var sample = new Fixture();
                        using (var capture = sample.Start())
                        {
                            var pending = sample.Stop(capture);
                            Task.Run(() => RoboApiClient.Pending!.SetResult("  ")).GetAwaiter().GetResult();
                            sample.Tick();
                            var result = pending.GetAwaiter().GetResult();
                            Check(result.ErrorCode == ModErrorCode.External &&
                                sample.View.Last is { Completed: 1, Text: null, Disposed: 0 },
                                "An empty transcript preserves the speech failure and consumes its cue as missed.");
                        }

                        using (var capture = sample.Start())
                        {
                            var pending = sample.Stop(capture);
                            Task.Run(() => RoboApiClient.Pending!.SetException(new InvalidOperationException("synthetic worker error")))
                                .GetAwaiter().GetResult();
                            sample.Tick();
                            Check(pending.GetAwaiter().GetResult().ErrorCode == ModErrorCode.External &&
                                sample.View.Last is { Completed: 1, Text: null, Disposed: 0 },
                                "A transcription fault completes only its own caption as missed.");
                            _ = RoboApiClient.Pending!.Task.Exception;
                        }

                        using (var capture = sample.Start())
                        {
                            var result = capture.StopAsync().GetAwaiter().GetResult();
                            sample.Tick();
                            Check(result.ErrorCode == ModErrorCode.InvalidArgument &&
                                sample.View.Last is { Completed: 1, Text: null, Disposed: 0 },
                                "The synchronous too-short recording follows the same manager-thread missed path.");
                        }
                    }

                    private static void WorkerCancellation()
                    {
                        using var sample = new Fixture();
                        using var capture = sample.Start();
                        using var source = new CancellationTokenSource();
                        var pending = sample.Stop(capture, source.Token);
                        var worker = RoboApiClient.Pending!;
                        Task.Run(source.Cancel).GetAwaiter().GetResult();
                        Check(pending.GetAwaiter().GetResult().ErrorCode == ModErrorCode.Cancelled &&
                            sample.View.Last is { Open: true, Completed: 0, Disposed: 0 },
                            "Worker cancellation publishes the voice result without running a caption callback.");
                        Task.Run(() => worker.SetResult("late synthetic text")).GetAwaiter().GetResult();
                        sample.Tick();
                        Check(sample.View.Last is { Open: false, Completed: 1, Text: null, Disposed: 0 } closed &&
                            closed.LastThread == sample.MainThread && Microphone.EndCalls == 1,
                            "An explicitly cancelled StopAsync shows a missed cue on the manager thread and ignores late text.");

                        using var abandoned = sample.Start();
                        abandoned.Dispose();
                        sample.Tick();
                        Check(sample.View.Last is { Open: false, Completed: 0, Disposed: 1 },
                            "Abandoning the capture without stopping retires the listening cue quietly.");
                    }

                    private static void DeferRemovalUntilPublished()
                    {
                        using var sample = new Fixture();
                        using var capture = sample.Start();
                        using var source = new CancellationTokenSource();
                        var pending = sample.Stop(capture, source.Token);
                        // Reproduce the existing interval between the worker setting complete and publishing its result.
                        capture.GetType().GetField("complete", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(capture, true);
                        sample.Tick();
                        Check(sample.View.Last is { Open: true, Completed: 0 },
                            "A capture remains available to the update pass until its cancellation result is published.");
                        Task.Run(source.Cancel).GetAwaiter().GetResult();
                        Check(pending.GetAwaiter().GetResult().ErrorCode == ModErrorCode.Cancelled, "The original cancellation result completes.");
                        sample.Tick();
                        Check(sample.View.Last is { Open: false, Completed: 1, Text: null, Disposed: 0 },
                            "A settled microphone remains available until the update pass can present the missed result.");
                    }

                    private static void SceneAndUnload()
                    {
                        using var sample = new Fixture();
                        using var capture = sample.Start();
                        var pending = sample.Stop(capture);
                        var old = sample.View.Last!;
                        var worker = RoboApiClient.Pending!;
                        sample.Service.OnSceneChanged();
                        Check(old is { Open: false, Completed: 0, Disposed: 1 } &&
                            pending.GetAwaiter().GetResult().ErrorCode == ModErrorCode.Cancelled && RoboApiClient.Invalidations == 1,
                            "Scene replacement releases its exact listening cue before the next frame.");
                        Task.Run(() => worker.SetResult("stale scene transcript")).GetAwaiter().GetResult();
                        using var next = sample.Start();
                        sample.Tick();
                        Check(sample.View.Last is { Open: true, Completed: 0 } && old.Completed == 0,
                            "A late previous-scene result cannot change the new recording cue.");
                        sample.Service.Dispose();
                        Check(sample.View.Last is { Open: false, Completed: 0, Disposed: 1 } &&
                            sample.View.Last.LastThread == sample.MainThread,
                            "Service unload clears the live caption even when there is no subsequent update.");
                    }

                    private static void OptionalPresentation()
                    {
                        using (var sample = new Fixture(new object()))
                        using (var capture = sample.Start())
                        {
                            var pending = sample.Stop(capture);
                            RoboApiClient.Pending!.SetResult("older host");
                            sample.Tick();
                            Check(pending.GetAwaiter().GetResult().Succeeded && sample.View.Begins == 0,
                                "An older UI host keeps the same normal voice result.");
                        }

                        using (var sample = new Fixture())
                        {
                            sample.View.FailBegin = true;
                            using (var capture = sample.Start())
                            {
                                var pending = sample.Stop(capture);
                                RoboApiClient.Pending!.SetResult("presentation unavailable");
                                sample.Tick();
                                Check(pending.GetAwaiter().GetResult().Succeeded,
                                    "A failed presentation start cannot change an admitted voice capture.");
                            }
                            sample.View.FailBegin = false;
                            sample.View.FailComplete = true;
                            using var next = sample.Start();
                            var nextResult = sample.Stop(next);
                            RoboApiClient.Pending!.SetResult("still successful");
                            sample.Tick();
                            Check(nextResult.GetAwaiter().GetResult().Succeeded && sample.View.Last is { Disposed: 1, Open: false },
                                "A failed caption callback releases its lease while keeping the voice result successful.");
                        }
                    }

                    private static void SettledRecording()
                    {
                        using var sample = new Fixture();
                        using var capture = sample.Start();
                        for (var frame = 0; frame < 512; frame++) sample.Tick();
                        var before = GC.GetAllocatedBytesForCurrentThread();
                        for (var frame = 0; frame < 10000; frame++) sample.Tick();
                        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                        Check(bytes == 0 && sample.View.Begins == 1 && sample.View.Last!.Open &&
                            capture.IsRecording && RoboApiClient.SttRequests == 0,
                            "Settled recording updates allocate nothing and retain one listening occurrence.");
                        Console.WriteLine("Settled recording updates allocated " + bytes + " bytes over 10000 frames.");
                    }

                    private static void Check(bool condition, string description)
                    {
                        if (!condition) throw new InvalidOperationException(description);
                    }

                    private sealed class Fixture : IDisposable
                    {
                        internal readonly CaptureContext Context;
                        internal readonly PlayerDialogueInputService Service;
                        internal readonly Observation View = new();
                        internal readonly RecordingLog Logger = new();
                        internal readonly int MainThread = Thread.CurrentThread.ManagedThreadId;

                        internal Fixture(object? ui = null)
                        {
                            Time.realtimeSinceStartup = 100f;
                            Microphone.devices = new[] { "Synthetic capture device" };
                            Microphone.CanStart = true;
                            Microphone.Recording = false;
                            Microphone.EndCalls = 0;
                            Microphone.Position = 16000;
                            RoboApiClient.TokenAvailable = true;
                            RoboApiClient.SttRequests = 0;
                            RoboApiClient.Invalidations = 0;
                            RoboApiClient.Pending = null;
                            Context = new CaptureContext(ui ?? View);
                            Service = ListeningFactory.Create(Logger, Context);
                        }

                        internal IVoiceCapture Start()
                        {
                            var result = Service.BeginVoiceCapture();
                            Check(result.TryGetValue(out var capture), "Admit the synthetic test recording.");
                            return capture!;
                        }

                        internal Task<OperationResult<VoiceTranscriptResult>> Stop(IVoiceCapture capture, CancellationToken token = default)
                        {
                            Time.realtimeSinceStartup += 1f;
                            return capture.StopAsync(token);
                        }

                        internal void Tick() => Service.Tick(.016f);
                        public void Dispose() => Service.Dispose();
                    }

                    private sealed class Observation : IInternalLocalCaptionInput
                    {
                        internal int Begins;
                        internal bool FailBegin;
                        internal bool FailComplete;
                        internal Cue? Last;

                        public IInternalListeningCaption BeginListeningCaption()
                        {
                            Begins++;
                            if (FailBegin) throw new InvalidOperationException("Synthetic presentation unavailable.");
                            return Last = new Cue(FailComplete);
                        }
                    }

                    private sealed class Cue : IInternalListeningCaption
                    {
                        private readonly bool failComplete;
                        internal Cue(bool failComplete) { this.failComplete = failComplete; }
                        internal readonly int BeginThread = Thread.CurrentThread.ManagedThreadId;
                        internal int LastThread;
                        internal int Completed;
                        internal int Disposed;
                        internal bool Open = true;
                        internal string? Text;

                        public void Complete(string? text)
                        {
                            LastThread = Thread.CurrentThread.ManagedThreadId;
                            if (failComplete) throw new InvalidOperationException("Synthetic presentation fault.");
                            Check(Open, "The exact cue can only be consumed once.");
                            Text = text;
                            Completed++;
                            Open = false;
                        }

                        public void Dispose()
                        {
                            LastThread = Thread.CurrentThread.ManagedThreadId;
                            Disposed++;
                            Open = false;
                        }
                    }

                    private sealed class RecordingLog : IModLogger
                    {
                        internal readonly List<string> Messages = new();
                        public void Debug(string message) => Messages.Add(message);
                        public void Info(string message) => Messages.Add(message);
                        public void Warn(string message) => Messages.Add(message);
                        public void Error(string message) => Messages.Add(message);
                        public void Error(Exception error, string message) => Messages.Add(message);
                    }

                    private sealed class Lifetime : IModLifetime
                    {
                        private readonly List<IDisposable> resources = new();
                        public CancellationToken StoppingToken => default;
                        public bool IsStopping { get; private set; }
                        public IDisposable Track(IDisposable resource) { resources.Add(resource); return resource; }
                        public IDisposable Defer(Action cleanup) => throw new NotSupportedException();
                        public void Dispose()
                        {
                            IsStopping = true;
                            foreach (var resource in resources) resource.Dispose();
                        }
                    }
                }
            }
            """;
    }
}
