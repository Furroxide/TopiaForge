namespace TopiaForge.ModManager.Tests
{
    internal static partial class PresenceNametagViewTests
    {
        private const string CadenceProbe = """
            using System;
            using System.Linq;
            using TopiaForge.ModManager;
            using TopiaForge.ModManager.Core.Multiplayer;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;

            public static partial class NametagProbe
            {
                public static void RunCadence()
                {
                    Physics.UpperHeight = 2.4f;
                    try
                    {
                        CompletedSampleFloor();
                        CompleteSamplesRotate(30);
                        CompleteSamplesRotate(60);
                        TheLastCastCannotStartAHalfSample();
                        ReappearingPlayersNeedFreshSight();
                        FadesUseCompletedSamples();
                        SchedulerAllocations();
                    }
                    finally
                    {
                        Physics.Cast = null;
                        Physics.Upper = Physics.Lower = Array.Empty<Collider>();
                    }
                }

                private static void CompletedSampleFloor()
                {
                    var subject = new CadenceSource(1);
                    using var overlay = new NametagOverlay(() => subject, () => true);
                    overlay.Tick();
                    var layer = UiHost.Last.Layer.Tags;
                    Physics.Upper = Physics.Lower = Array.Empty<Collider>();
                    var before = Physics.Calls;
                    layer.TickAt(100_000, 10d);
                    layer.TickAt(100_001, 10.099999d);
                    Check(Physics.Calls == before + 1,
                        "A completed sample must wait at least 100 ms before retesting its tag.");
                    layer.TickAt(100_002, 10.1d);
                    Check(Physics.Calls == before + 2, "A due unobstructed tag can complete at exactly the 100 ms boundary.");
                }

                private static void CompleteSamplesRotate(int fps)
                {
                    var subject = new CadenceSource(15);
                    using var overlay = new NametagOverlay(() => subject, () => true);
                    overlay.Tick();
                    var layer = UiHost.Last.Layer.Tags;
                    var previous = Enumerable.Repeat(double.NegativeInfinity, 15).ToArray();
                    var counts = new int[15];
                    var pending = -1;
                    var now = 0d;
                    var greatestGap = 0d;
                    Physics.Upper = Physics.Lower = new[] { new Collider() };
                    Physics.Cast = end =>
                    {
                        var target = (int)MathF.Round(end.z) - 1;
                        if (Near(end.y, 2.4f))
                        {
                            Check(pending < 0, "A completed head/chest sample cannot interleave with another tag.");
                            pending = target;
                            return;
                        }
                        Check(pending == target && Near(end.y, 1.8f), "Every blocked head gets the same tag's chest cast.");
                        pending = -1;
                        if (counts[target] > 0)
                        {
                            var gap = now - previous[target];
                            Check(gap >= .099999d, "A completed sample must wait at least 100 ms before retesting its tag.");
                            greatestGap = Math.Max(greatestGap, gap);
                        }
                        previous[target] = now;
                        counts[target]++;
                    };
                    for (var frame = 0; frame < fps * 3; frame++)
                    {
                        now = 20d + frame / (double)fps;
                        var frameNumber = fps * 10000 + frame;
                        var before = Physics.Calls;
                        layer.TickAt(frameNumber, now);
                        layer.TickAt(frameNumber, now);
                        Check(Physics.Calls - before <= 8 && pending < 0, "The full viewer frame allows eight casts and never leaves a half sample.");
                        if (frame == 3)
                            Check(counts.All(count => count != 0), "Rotation reaches all 15 other players before revisiting leading due slots.");
                    }
                    Check(counts.All(count => count >= 20) && greatestGap < .135d && layer.Items.All(tag => !tag.Visible),
                        "All players continue receiving timely complete samples, and blocked avatars stay hidden.");
                    Physics.Cast = null;
                    Console.WriteLine($"15 other players at {fps} fps, cap 8 casts/frame, longest interval {greatestGap * 1000:F3} ms.");
                }

                private static void TheLastCastCannotStartAHalfSample()
                {
                    var subject = new CadenceSource(8);
                    using var overlay = new NametagOverlay(() => subject, () => true);
                    overlay.Tick();
                    var layer = UiHost.Last.Layer.Tags;
                    var empty = Array.Empty<Collider>();
                    var blocked = new[] { new Collider() };
                    Physics.Lower = blocked;
                    Physics.Cast = end => Physics.Upper = end.z > 7.5f ? blocked : empty;
                    var before = Physics.Calls;
                    layer.TickAt(700_000, 30d);
                    Check(Physics.Calls - before == 7 && !layer.Items[7].Visible,
                        "A head-only clear returns its reserved chest cast, but the last cast cannot start a two-point sample.");
                    before = Physics.Calls;
                    layer.TickAt(700_001, 30.017d);
                    Check(Physics.Calls - before == 2 && !layer.Items[7].Visible,
                        "A pending tag gets its complete sample on a later frame.");
                    Physics.Cast = null;
                }

                private static void ReappearingPlayersNeedFreshSight()
                {
                    var subject = new CadenceSource(2);
                    using var overlay = new NametagOverlay(() => subject, () => true);
                    overlay.Tick();
                    var layer = UiHost.Last.Layer.Tags;
                    Physics.Upper = Physics.Lower = Array.Empty<Collider>();
                    layer.TickAt(800_000, 40d);
                    Check(layer.Items[0].Visible && layer.Items[1].Visible, "Both players have established sight.");
                    var calls = Physics.Calls;
                    subject.Hidden[0] = true;
                    layer.TickAt(800_001, 40.01d);
                    Check(!layer.Items[0].Visible && layer.Items[1].Visible && Physics.Calls == calls,
                        "Target loss hides a live tag immediately even when no cast is due.");
                    subject.Hidden[0] = false;
                    subject.Swap();
                    overlay.Tick();
                    layer.TickAt(800_002, 40.05d);
                    Check(layer.Items[0].Visible && !layer.Items[1].Visible && Physics.Calls == calls,
                        "A reappearing avatar cannot borrow the old slot's sight or evade its own cooldown.");
                    layer.TickAt(800_003, 40.1d);
                    Check(layer.Items[1].Visible && Physics.Calls - calls == 2,
                        "The original avatar becomes eligible on its next completed clear sample.");
                    layer.CameraMissing = true;
                    layer.TickAt(800_004, 40.11d);
                    layer.CameraMissing = false;
                    layer.TickAt(800_005, 40.12d);
                    Check(!layer.Items[0].Visible && !layer.Items[1].Visible,
                        "Camera loss also revokes the prior sight verdict.");
                }

                private static void FadesUseCompletedSamples()
                {
                    var subject = new CadenceSource(1);
                    using var overlay = new NametagOverlay(() => subject, () => true);
                    overlay.Tick();
                    var host = UiHost.Last;
                    host.EffectiveReducedMotion = false;
                    var layer = host.Layer.Tags;
                    Physics.Upper = Physics.Lower = Array.Empty<Collider>();
                    layer.TickAt(900_000, 50d);
                    Check(!layer.Items[0].Visible, "The first clear sample starts the fade from zero.");
                    layer.TickAt(900_001, 50.045d);
                    Check(Near(layer.Items[0].Alpha, .4f), "Native paint combines sight opacity with its existing distance fade.");
                    Physics.Upper = Physics.Lower = new[] { new Collider() };
                    layer.TickAt(900_002, 50.1d);
                    Check(Near(layer.Items[0].Alpha, .8f), "One complete blocked sample keeps the tag visible.");
                    layer.TickAt(900_003, 50.15d);
                    Check(Near(layer.Items[0].Alpha, .8f), "An unsampled frame cannot count as a second blocked sample.");
                    layer.TickAt(900_004, 50.2d);
                    layer.TickAt(900_005, 50.245d);
                    Check(Near(layer.Items[0].Alpha, .4f), "After two complete blocked samples the tag begins its fast exit.");
                    host.EffectiveReducedMotion = true;
                    layer.TickAt(900_006, 50.25d);
                    Check(!layer.Items[0].Visible, "Reduced motion settles an active sight fade immediately.");
                }

                private static void SchedulerAllocations()
                {
                    var subject = new CadenceSource(15);
                    using var overlay = new NametagOverlay(() => subject, () => true);
                    overlay.Tick();
                    var layer = UiHost.Last.Layer.Tags;
                    Physics.Upper = Physics.Lower = Array.Empty<Collider>();
                    var index = 0;
                    var bytes = TopiaForge.TestSupport.AllocationProbe.Measure("live pooled name-tag scheduling and paint", () =>
                    {
                        overlay.Tick();
                        layer.TickAt(1_000_000 + index, 60d + index++ / 60d);
                    }, 10_000, 200);
                    Check(bytes == 0 && layer.Items.Take(15).All(tag => tag.Visible),
                        "Settled overlay, sight scheduler and paint allocate zero bytes with a live 16-player room.");
                    Console.WriteLine($"Native name-tag scheduling and paint allocated {bytes} B over 10,000 settled frames.");
                }

                private sealed class CadenceSource : IPresenceNametagSource
                {
                    private readonly NativeEntity[] entities;
                    private readonly int[] order;
                    internal readonly bool[] Hidden;
                    internal CadenceSource(int count)
                    {
                        Hidden = new bool[count];
                        order = Enumerable.Range(0, count).ToArray();
                        entities = order.Select(_ => new NativeEntity(new GameObject())).ToArray();
                    }
                    public int NametagCount => order.Length;
                    public int NametagVersion { get; private set; }
                    internal void Swap() { (order[0], order[1]) = (order[1], order[0]); NametagVersion++; }
                    public bool TryGetNametag(int slot, out PresenceNametag tag)
                    {
                        var index = order[slot];
                        tag = Hidden[index] ? default : new PresenceNametag("Gallery player", new NetVector3(0f, 2.4f, index + 1), entities[index]);
                        return !Hidden[index];
                    }
                }
            }
            """;
    }
}
