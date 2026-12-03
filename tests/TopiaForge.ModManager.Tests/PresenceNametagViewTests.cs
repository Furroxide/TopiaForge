using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TopiaForge.ModManager.Tests.SessionAssert;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>Runs the production pool and feed with kit dispatch doubles; native rendering is qualified in-game.</summary>
    internal static partial class PresenceNametagViewTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            NametagWidgetRoles(root);
            var sources = new[]
            {
                File.ReadAllText(Path.Combine(root, "src/TopiaForge.ModManager/Overlay/NametagOverlay.cs")),
                File.ReadAllText(Path.Combine(root, "src/TopiaForge.ModManager/Overlay/UnityNametagSight.cs")),
                File.ReadAllText(Path.Combine(root, "src/TopiaForge.ModManager/Overlay/NametagSightVisibility.cs")),
                File.ReadAllText(Path.Combine(root, "src/TopiaForge.ModManager/Overlay/NametagSightSchedule.cs")),
                File.ReadAllText(Path.Combine(root, "src/TopiaForge.ModManager/Multiplayer/Sessions/ScoreboardNametagFeed.cs")),
                File.ReadAllText(Path.Combine(root, "tests/Shared/AllocationProbe.cs")),
                Contracts.Replace("CORE_GAMEPLAY_LOOP", ReadClass(root,
                    "src/TopiaForge.ModManager/CoreGameplayServices.cs", "CoreGameplayLoop"))
                    .Replace("NAMETAG_PAINT", NametagPaintSource(root)),
                "using UnityEngine; namespace TopiaForge.Mods.UnityUi { " + ReadClass(root,
                    "src/TopiaForge.Mods.UnityUi/Widgets/TopiaForgeNametagLayer.cs", "TopiaForgeNametagDriver") + " }",
                Probe,
                SightProbe,
                CadenceProbe,
            };
            var trusted = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
            var compilation = CSharpCompilation.Create("PresenceNametagProbe" + Guid.NewGuid().ToString("N"),
                sources.Select(source => CSharpSyntaxTree.ParseText(source)), trusted.Select(path => MetadataReference.CreateFromFile(path)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
            using var bytes = new MemoryStream();
            var result = compilation.Emit(bytes);
            That(result.Success, "production nametag overlay compiles: " + string.Join("; ", result.Diagnostics.Where(item => item.Severity == DiagnosticSeverity.Error)));
            var assembly = Assembly.Load(bytes.ToArray());
            var probe = assembly.GetType("NametagProbe")!;
            try
            {
                probe.GetMethod("Run")!.Invoke(null, null);
                probe.GetMethod("RunSight")!.Invoke(null, null);
                probe.GetMethod("RunCadence")!.Invoke(null, null);
                WorldViewTests.WithNametagHides((current, hide, reason) =>
                    probe.GetMethod("HiddenAvatarInLiveOverlay")!.Invoke(null, new object[] { current, hide, reason }));
            }
            catch (TargetInvocationException exception) { throw exception.InnerException!; }
            Console.WriteLine("PresenceNametagViewTests passed: lazy bounded pool, moving anchors, hide/reuse, loss/rebuild, failed-build recovery and idempotent disposal.");
        }

        private static void NametagWidgetRoles(string root)
        {
            const string widgets = "src/TopiaForge.Mods.UnityUi/Widgets/";
            var slot = ReadClass(root, widgets + "TopiaForgeNametag.cs", "TopiaForgeNametagSlot");
            var badge = ReadClass(root, widgets + "TopiaForgeBadge.cs", "TopiaForgeBadge");
            var constructor = CSharpSyntaxTree.ParseText(slot).GetRoot().DescendantNodes()
                .OfType<ConstructorDeclarationSyntax>().Single().NormalizeWhitespace().ToFullString();
            That(constructor.Contains("head.Label(string.Empty, TopiaForgeTextStyle.Label)", StringComparison.Ordinal) &&
                constructor.Contains("badge.UseLabelRole()", StringComparison.Ordinal), "name and badge ask for the Label role");
            That(badge.Contains("TopiaForgeTypography.Apply(label, theme, TopiaForgeTextStyle.Label, Host.EffectiveUiScale)", StringComparison.Ordinal),
                "the badge applies the viewer's current Label typography and scale");
            That(!slot.Contains("root.localScale", StringComparison.Ordinal), "placement never shrinks a pooled tag's text");
        }

        private static string ReadClass(string root, string path, string name) =>
            CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, path))).GetRoot()
                .DescendantNodes().OfType<ClassDeclarationSyntax>().Single(item => item.Identifier.Text == name).ToFullString();

        private static string NametagPaintSource(string root)
        {
            var source = ReadClass(root, "src/TopiaForge.Mods.UnityUi/Widgets/TopiaForgeNametagLayer.cs", "TopiaForgeNametagLayer");
            var declaration = CSharpSyntaxTree.ParseText(source).GetRoot()
                .DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
            return string.Join("\n", declaration.Members.OfType<MethodDeclarationSyntax>()
                .Where(method => method.Identifier.ValueText is "Tick" or "PrepareSightForPaint" or "CanPresent" or "TryReadAnchor" or "HideAll")
                .Select(method => method.Identifier.ValueText == "Tick"
                    ? method.WithIdentifier(SyntaxFactory.Identifier("PaintFrame")).ToFullString()
                    : method.ToFullString()));
        }

        private const string Probe = """
            using System;
            using System.Linq;
            using TopiaForge.ModManager;
            using TopiaForge.Mods.UnityUi;
            public static partial class NametagProbe
            {
                public static void Run()
                {
                    var show = false; var source = new Source(); IPresenceNametagSource current = source;
                    var failVisibility = false;
                    using var overlay = new NametagOverlay(() => current,
                        () => failVisibility ? throw new InvalidOperationException("visibility unavailable") : show);
                    overlay.Tick(); Check(UiHost.Created == 0, "hidden gameplay does not create a pool");
                    show = true; current = null; overlay.Tick(); Check(UiHost.Created == 0, "missing source does not create a pool");
                    current = source; overlay.Tick();
                    var first = UiHost.Last; var layer = first.Layer; var tags = layer.Tags.Items;
                    Check(first.Persistent && tags.Count == 32 && tags.Count(tag => tag.Anchor.TryGetPosition(out _)) == 8, "32 pooled slots, eight active");
                    Check(tags.All(tag => tag.Offset == 0), "presence already supplies head clearance");
                    source.X = 8; source.Name = "Replacement"; overlay.Tick();
                    Check(tags[0].Anchor.TryGetPosition(out var moved) && moved.X == 8 && tags[0].Name == "Replacement", "positions and names follow source changes");
                    FrameOrder(overlay, source, layer.Tags);
                    RosterChanges(overlay, source, layer.Tags, value => current = value);
                    FailedUpdates(overlay, source, layer.Tags, value => current = value, value => failVisibility = value);
                    show = false; overlay.Tick(); Check(!layer.Shown && tags.All(tag => !tag.Anchor.TryGetPosition(out _)), "gameplay departure hides all tags");
                    show = true; current = null; overlay.Tick(); Check(!layer.Shown, "source loss hides layer");
                    current = source; overlay.Tick(); Check(UiHost.Created == 1 && layer.Shown, "return reuses pool");
                    source.Count = 50; overlay.Tick(); Check(tags.Count(tag => tag.Anchor.TryGetPosition(out _)) == 32, "large roster stays bounded");
                    source.Count = 8; overlay.Tick(); Check(tags.Count(tag => tag.Anchor.TryGetPosition(out _)) == 8, "departures deactivate spare slots");
                    var allocated = TopiaForge.TestSupport.AllocationProbe.Measure("nametag overlay dispatch", overlay.Tick, 10000, 200);
                    Check(allocated == 0, "production overlay dispatch allocates exactly zero");
                    Console.WriteLine("PresenceNametag overlay dispatch: " + allocated + " bytes; 200 warmups; 10,000 frames; 8 players.");
                    var renderAllocated = TopiaForge.TestSupport.AllocationProbe.Measure("nametag live anchors", () => layer.Tags.Tick(), 10000, 200);
                    Check(renderAllocated == 0, "live render-time anchor reads allocate exactly zero");
                    Console.WriteLine("PresenceNametag live anchors: " + renderAllocated + " bytes; 200 warmups; 10,000 frames; 8 players.");
                    first.Lose(); Check(first.Disposals == 1, "layer loss disposes the old host once");
                    TopiaForgeNametagLayer.FailAt = 3;
                    try { overlay.Tick(); throw new Exception("partial build should fail"); }
                    catch (InvalidOperationException) { }
                    Check(UiHost.Last.Disposals == 1, "partial pool failure disposes its host");
                    TopiaForgeNametagLayer.FailAt = -1; overlay.Tick();
                    var rebuilt = UiHost.Last;
                    Check(UiHost.Created == 3 && rebuilt.Layer.Tags.Items.Count == 32 && rebuilt.Layer.Shown, "retry rebuilds a complete pool");
                    first.Lose(); Check(rebuilt.Disposals == 0, "old loss notification cannot dispose a replacement");
                    overlay.Dispose(); overlay.Dispose(); overlay.Tick();
                    Check(rebuilt.Disposals == 1 && UiHost.Created == 3, "dispose is idempotent and prevents resurrection");
                }
                public static void HiddenAvatarInLiveOverlay(Func<bool> avatarHasTag, Action holdAvatar, string reason)
                {
                    var source = new Source { Count = 1, AvatarHasTag = avatarHasTag };
                    using var overlay = new NametagOverlay(() => source, () => true);
                    overlay.Tick();
                    var layer = UiHost.Last.Layer;
                    layer.Tags.Tick();
                    Check(layer.Shown && layer.Tags.Items[0].Visible, "PP-3 starts with a live presence label");
                    var calls = UnityEngine.Physics.Calls;
                    holdAvatar();
                    layer.Tags.TickAt(UnityEngine.Time.frameCount, UnityEngine.Time.unscaledTimeAsDouble);
                    Check(layer.Shown && !layer.Tags.Items[0].Visible && UnityEngine.Physics.Calls == calls,
                        "PP-3 hides a decorated live tag before the next Update and without waiting for a cast: " + reason);
                    Console.WriteLine("Live decorated tag hid without a new cast for the public " + reason + ".");
                }
                private static void FrameOrder(NametagOverlay overlay, Source source, TopiaForgeNametagLayer layer)
                {
                    var core = new CoreGameplayServices();
                    var driver = new TopiaForgeNametagDriver { Layer = layer };
                    // Reverse registration prevents an unspecified same-order tie from accidentally passing.
                    var callbacks = new UnityEngine.MonoBehaviour[] { driver, core.Loop() }
                        .OrderBy(item => ((UnityEngine.DefaultExecutionOrder)Attribute.GetCustomAttribute(
                            item.GetType(), typeof(UnityEngine.DefaultExecutionOrder)))?.Order ?? 0).ToArray();
                    foreach (var pose in new[] { (9f, 2f), (100f, 2f), (100f, 1f) })
                    {
                        overlay.Tick(); // Update still sees the previous rendered head.
                        core.Interpolate = () => { source.X = pose.Item1; source.Y = pose.Item2; };
                        foreach (var callback in callbacks) callback.RunLateUpdate();
                        Check(layer.Items[0].Visible && layer.Items[0].Projected.X == pose.Item1
                            && layer.Items[0].Projected.Y == pose.Item2,
                            "same-frame movement, teleport and crouch project the interpolated head");
                    }
                    overlay.Tick(); source.Count = 0; driver.RunLateUpdate();
                    Check(!layer.Items[0].Visible, "render-time departure hides the anchor without another Update");
                    source.Count = 8;
                    Console.WriteLine("Nametag frame order: 3 current-pose projections; 1 render-time departure; production LateUpdate callbacks.");
                }
                private static void RosterChanges(NametagOverlay overlay, Source source, TopiaForgeNametagLayer layer, Action<Source> select)
                {
                    foreach (var change in new[]
                    {
                        (9, "Inserted", 20f, "insertion"),
                        (7, "Retained", 30f, "removal"),
                        (7, "Retained", 40f, "same-count replacement with the same name"),
                        (7, "Renamed", 50f, "rename"),
                    })
                    {
                        overlay.Tick();
                        var previous = layer.Items[0].Name;
                        source.Count = change.Item1; source.Name = change.Item2; source.X = change.Item3; source.Version++;
                        layer.Tick();
                        Check(!layer.Items[0].Visible, "roster " + change.Item4 + " between Update and LateUpdate hides stale names");
                        Check(layer.Items[0].Name == previous, "a rejected anchor does not mutate captured text");
                        overlay.Tick(); layer.Tick();
                        Check(layer.Items[0].Visible && layer.Items[0].Name == change.Item2 && layer.Items[0].Projected.X == change.Item3,
                            "the next Update binds current text and position after " + change.Item4);
                    }
                    overlay.Tick();
                    var replacement = new Source { Count = source.Count, Name = source.Name, Version = source.Version, X = 90 };
                    select(replacement); layer.Tick();
                    Check(!layer.Items[0].Visible, "a different source with equal version and text cannot reuse the captured anchor");
                    overlay.Tick(); layer.Tick();
                    Check(layer.Items[0].Visible && layer.Items[0].Projected.X == 90, "the next Update binds the replacement source");
                    select(source); overlay.Tick();
                    source.ChangeVersionOnRead = true; layer.Tick();
                    Check(!layer.Items[0].Visible, "a roster change during anchor lookup refuses the returned position");
                    overlay.Tick(); layer.Tick();
                    Check(layer.Items[0].Visible, "a later stable frame recovers after lookup-time change");
                    Console.WriteLine("Nametag frame binding: four roster changes, equal-version source replacement and lookup-time change pass.");
                }
                private static void FailedUpdates(NametagOverlay overlay, Source source, TopiaForgeNametagLayer layer,
                    Action<Source> select, Action<bool> failVisibility)
                {
                    foreach (var replaceSource in new[] { false, true })
                    {
                        select(source); source.Name = "Before failure"; source.Version++; overlay.Tick();
                        var next = replaceSource ? new Source { Count = source.Count, Version = source.Version } : source;
                        next.Name = "After failure"; next.X = 120; next.Version++;
                        select(next); failVisibility(true);
                        var threw = false;
                        try { overlay.Tick(); } catch (InvalidOperationException) { threw = true; }
                        finally { failVisibility(false); }
                        Check(threw, "the visibility failure reaches the surrounding frame guard");
                        layer.Tick();
                        Check(!layer.Items[0].Visible, "failed Update hides labels after visibility failure");
                        overlay.Tick(); layer.Tick();
                        Check(layer.Items[0].Visible && layer.Items[0].Name == "After failure" && layer.Items[0].Projected.X == 120,
                            "a successful Update recovers source and text after visibility failure");
                    }
                    select(source); source.Name = "Before dispatch failure"; source.Version++; overlay.Tick();
                    source.Name = "After dispatch failure"; source.Version++;
                    TopiaForgeNametag.FailName = true;
                    var dispatchThrew = false;
                    try { overlay.Tick(); } catch (InvalidOperationException) { dispatchThrew = true; }
                    finally { TopiaForgeNametag.FailName = false; }
                    Check(dispatchThrew, "the name dispatch failure reaches the surrounding frame guard");
                    layer.Tick();
                    Check(!layer.Items[0].Visible, "failed Update hides labels after name dispatch failure");
                    overlay.Tick(); layer.Tick();
                    Check(layer.Items[0].Visible && layer.Items[0].Name == "After dispatch failure", "successful name dispatch commits a fresh binding");
                    Console.WriteLine("Nametag failed Update: two visibility failures and name dispatch failure hide until recovery.");
                }
                private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
                private sealed class Source : IPresenceNametagSource
                {
                    public int Count = 8; public float X; public float Y = 2; public string Name = "Sam";
                    public int NametagCount => Count;
                    public int Version; public bool ChangeVersionOnRead;
                    public Func<bool> AvatarHasTag;
                    public int NametagVersion => Version;
                    public bool TryGetNametag(int slot, out PresenceNametag tag)
                    {
                        if (AvatarHasTag != null && !AvatarHasTag()) { tag = default; return false; }
                        if (ChangeVersionOnRead) { ChangeVersionOnRead = false; Version++; }
                        tag = new PresenceNametag(Name, new TopiaForge.ModManager.Core.Multiplayer.NetVector3(X, Y, slot)); return true;
                    }
                }
            }
            """;
    }
}
