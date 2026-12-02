namespace TopiaForge.ModManager.Tests
{
    internal static partial class RobotKitListeningCaptionTests
    {
        private const string Boundary = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using TopiaForge.Mods;
            using TopiaForge.Mods.Internal;

            namespace UnityEngine
            {
                internal static class Application
                {
                    internal const string persistentDataPath = "synthetic test path";
                }

                internal static class Time
                {
                    internal static float realtimeSinceStartup;
                }

                internal static class Mathf
                {
                    internal static int Min(int first, int second) => Math.Min(first, second);
                    internal static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);
                    internal static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
                    internal static int RoundToInt(float value) => (int)Math.Round(value);
                }

                internal sealed class AudioClip
                {
                    internal int samples = 16000;
                    internal void GetData(float[] buffer, int offset) => Array.Fill(buffer, .25f);
                }

                internal static class Microphone
                {
                    internal static string[] devices = Array.Empty<string>();
                    internal static bool CanStart;
                    internal static bool Recording;
                    internal static int SampleRate;
                    internal static int ClipLength;
                    internal static int EndCalls;
                    internal static int Position;
                    internal static string? Device;

                    internal static AudioClip? Start(string? device, bool loop, int seconds, int rate)
                    {
                        Device = device;
                        SampleRate = rate;
                        ClipLength = seconds;
                        Recording = CanStart;
                        return Recording ? new AudioClip() : null;
                    }

                    internal static int GetPosition(string? device) => Position;
                    internal static bool IsRecording(string? device) => Recording;
                    internal static void End(string? device) { Recording = false; EndCalls++; }
                }
            }

            namespace TopiaForge.RobotKit
            {
                internal sealed class CaptureContext
                {
                    internal CaptureContext(object ui) { Ui = ui; }
                    internal object Ui { get; }
                    internal RobotDialogueMicrophone Microphone { get; } = new();
                }

                internal sealed class RobotDialogueMicrophone
                {
                    internal bool Denied;
                    internal bool Preempted;

                    internal static RobotDialogueMicrophone For(CaptureContext context) => context.Microphone;
                    internal OperationResult<Claim> TryClaim() => Denied
                        ? OperationResult<Claim>.Failure(ModErrorCode.Conflict, "Synthetic microphone already held.")
                        : OperationResult<Claim>.Success(new Claim(this));

                    internal sealed class Claim
                    {
                        private readonly RobotDialogueMicrophone owner;
                        internal Claim(RobotDialogueMicrophone owner) { this.owner = owner; }
                        internal bool IsReleased { get; private set; }
                        internal bool IsAbandoned { get; private set; }
                        internal bool IsPreempted => owner.Preempted && !IsReleased;
                        internal bool MayEndAbandoned => IsAbandoned && !owner.Preempted;
                        internal void Abandon() => IsAbandoned = true;
                        internal void Release() => IsReleased = true;
                    }
                }

                internal sealed class RoboApiClient
                {
                    internal static bool TokenAvailable;
                    internal static TaskCompletionSource<string?>? Pending;
                    internal static int SttRequests;
                    internal static int PayloadBytes;
                    internal static float Timeout;
                    internal static int Invalidations;

                    internal RoboApiClient(string path, string session, IModLogger logger) { }
                    internal bool HasTokenFile => TokenAvailable;
                    internal void InvalidateToken() => Invalidations++;

                    internal Task<string?> SttAsync(byte[] request, float timeout, CancellationToken token)
                    {
                        SttRequests++;
                        PayloadBytes = request.Length;
                        Timeout = timeout;
                        return (Pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
                    }
                }

                internal static class RobotKitLog
                {
                    internal static string ExceptionType(Exception exception) => exception.GetType().Name;
                }
            }
            """;
    }
}
