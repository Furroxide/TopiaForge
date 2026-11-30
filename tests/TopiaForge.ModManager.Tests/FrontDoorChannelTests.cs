using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The save-copy (launcher to game) and relaunch-request (game to launcher) channels. The shared cases also run in
    /// <c>packages/launcher_domain/test/front_door_channels_test.dart</c>, so both sides read and write the same text.
    /// </summary>
    internal static class FrontDoorChannelTests
    {
        public static void Run(string root)
        {
            var cases = ReadCases(root);
            SharedCases(cases);
            CopyTimesAreWholeUtcSeconds();
            StagingTakesASaveCopyOnce();
            TheGameSweepsOnlyItsOwnStaleClaims();
            StagingWritesARelaunchRequest();
            Console.WriteLine("FrontDoorChannelTests passed (" + cases.Count + " shared cases).");
        }

        private static void SharedCases(IReadOnlyList<JsonElement> cases)
        {
            Assert(cases.Count > 0, "an empty fixture asserts nothing");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var testCase in cases)
            {
                var id = testCase.GetProperty("id").GetString()!;
                Assert(ids.Add(id), "shared case ids must be unique: " + id);
                var document = testCase.GetProperty("document").GetString()!;
                var valid = testCase.GetProperty("valid").GetBoolean();
                var channel = testCase.GetProperty("channel").GetString();
                Func<string> roundTrip = channel switch
                {
                    "save-copy" => () => LaunchTransportJson.WriteSaveCopy(LaunchTransportJson.ReadSaveCopy(document)),
                    "relaunch-request" => () => LaunchTransportJson.WriteRelaunchRequest(LaunchTransportJson.ReadRelaunchRequest(document)),
                    _ => throw new InvalidOperationException(id + ": unknown channel " + channel),
                };
                if (!valid)
                {
                    try
                    {
                        roundTrip();
                    }
                    catch (InvalidDataException)
                    {
                        continue;
                    }

                    throw new InvalidOperationException(id + " must be refused");
                }

                Assert(roundTrip() == document, id + " must read and write back the same text");
                var expect = testCase.GetProperty("expect");
                if (channel == "save-copy")
                {
                    var record = LaunchTransportJson.ReadSaveCopy(document);
                    Assert(record.RequestId == expect.GetProperty("requestId").GetString(), id + ": request id");
                    Assert(SaveCopyRecord.WireName(record.Status) == expect.GetProperty("status").GetString(), id + ": status");
                    var expectedTime = expect.TryGetProperty("copiedAtUtc", out var time) ? time.GetString() : null;
                    var actualTime = record.CopiedAtUtc == null ? null : SaveCopyRecord.FormatUtcSecond(record.CopiedAtUtc.Value);
                    Assert(actualTime == expectedTime, id + ": copy time " + actualTime);
                    Assert(record.CopyExists == (record.CopiedAtUtc != null), id + ": only a copy has a time");
                }
                else
                {
                    var request = LaunchTransportJson.ReadRelaunchRequest(document);
                    Assert(request.RequestId == expect.GetProperty("requestId").GetString(), id + ": request id");
                    Assert(request.RelaunchId == expect.GetProperty("relaunchId").GetString(), id + ": relaunch id");
                    Assert(RelaunchRequest.WireName(request.Mode) == expect.GetProperty("mode").GetString(), id + ": mode");
                }
            }
        }

        private static void CopyTimesAreWholeUtcSeconds()
        {
            var record = new SaveCopyRecord("request-1", SaveCopyStatus.Copied,
                new DateTime(2026, 11, 30, 18, 2, 11, 987, DateTimeKind.Utc));
            Assert(LaunchTransportJson.WriteSaveCopy(record).Contains("\"copiedAtUtc\":\"2026-11-30T18:02:11Z\""),
                "a copy time is written to the whole second");
            Refuses(() => new SaveCopyRecord("request-1", SaveCopyStatus.Copied, null), "a copy needs its time");
            Refuses(() => new SaveCopyRecord("request-1", SaveCopyStatus.Off, DateTime.UtcNow), "no copy has no time");
        }

        private static void StagingTakesASaveCopyOnce()
        {
            WithStaging(store =>
            {
                var record = new SaveCopyRecord("request-1", SaveCopyStatus.Unchanged, new DateTime(2026, 11, 29, 7, 0, 0, DateTimeKind.Utc));
                File.WriteAllText(store.SaveCopyPath("request-1"), LaunchTransportJson.WriteSaveCopy(record));
                var taken = store.TakeSaveCopy("request-1");
                Assert(taken != null && taken.Status == SaveCopyStatus.Unchanged, "the game takes its save-copy record");
                Assert(!File.Exists(store.SaveCopyPath("request-1")), "a taken record is removed");
                Assert(store.TakeSaveCopy("request-1") == null, "a record is taken once");

                File.WriteAllText(store.SaveCopyPath("request-1"),
                    LaunchTransportJson.WriteSaveCopy(new SaveCopyRecord("request-2", SaveCopyStatus.Off, null)));
                Assert(store.TakeSaveCopy("request-1") == null, "a record for another process is not believed");
                Assert(!File.Exists(store.SaveCopyPath("request-1")), "a foreign record is removed");

                File.WriteAllText(store.SaveCopyPath("request-1"), "{\"status\":7}");
                Assert(store.TakeSaveCopy("request-1") == null, "a malformed record is not believed");
                Assert(!File.Exists(store.SaveCopyPath("request-1")), "a malformed record is removed");
                Assert(Directory.GetFiles(Path.GetDirectoryName(store.SaveCopyPath("request-1"))!).Length == 0,
                    "no claim is left behind");
            });
        }

        private static void TheGameSweepsOnlyItsOwnStaleClaims()
        {
            WithStaging(store =>
            {
                var folder = Path.GetDirectoryName(store.SaveCopyPath("request-1"))!;
                var key = LaunchStorageKeys.Request("request-1");
                var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
                var stale = now.AddHours(-2).ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
                var saveCopyClaim = Path.Combine(folder, "save-copy-" + key + ".json.taking-" + stale + "-" + new string('c', 32));
                var relaunchClaim = Path.Combine(folder, "relaunch-request-" + key + ".json.taking-" + stale + "-" + new string('d', 32));
                File.WriteAllText(saveCopyClaim, "{}");
                File.WriteAllText(relaunchClaim, "{}");
                Assert(store.SweepStaleClaims(now) == 1, "the game sweeps one stale claim of its own");
                Assert(!File.Exists(saveCopyClaim), "a stale save-copy claim is the game's to sweep");
                Assert(File.Exists(relaunchClaim), "a relaunch claim is the launcher's, so the game leaves it");
            });
        }

        private static void StagingWritesARelaunchRequest()
        {
            WithStaging(store =>
            {
                var request = new RelaunchRequest("request-1", "relaunch-1");
                store.WriteRelaunchRequest(request);
                Assert(File.ReadAllText(store.RelaunchRequestPath("request-1")) == LaunchTransportJson.WriteRelaunchRequest(request),
                    "the game writes the exact relaunch request at its channel name");
                Assert(Path.GetFileName(store.RelaunchRequestPath("request-1"))
                        == "relaunch-request-" + LaunchStorageKeys.Request("request-1") + ".json",
                    "the relaunch channel uses the shared storage key");
            });
        }

        private static void WithStaging(Action<LaunchStagingStore> test)
        {
            var owned = Directory.CreateTempSubdirectory("TopiaForgeFrontDoorStaging-");
            try
            {
                var paths = new ManagerPaths(owned.CreateSubdirectory("game").CreateSubdirectory("BepInEx").FullName);
                paths.EnsureCreated();
                test(new LaunchStagingStore(paths));
            }
            finally
            {
                try { owned.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private static IReadOnlyList<JsonElement> ReadCases(string root)
        {
            var path = Path.Combine(root, "tests", "fixtures", "launch-channels", "cases.json");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.GetProperty("cases").EnumerateArray().Select(item => item.Clone()).ToList();
        }

        private static void Refuses(Action action, string message)
        {
            try
            {
                action();
            }
            catch (InvalidDataException)
            {
                return;
            }

            throw new InvalidOperationException(message);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
