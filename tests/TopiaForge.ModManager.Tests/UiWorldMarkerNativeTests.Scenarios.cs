namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerNativeTests
    {
        private const string Scenarios = """
            using System;
            using System.Linq;
            using System.Text;
            using System.Threading;
            using TMPro;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;
            using UnityEngine.SceneManagement;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal static class MarkerNativeProbe
                {
                    private static readonly UiIdentityRef Sky = new("sky");

                    internal static void Run()
                    {
                        FixedPaint();
                        EdgesAndDock();
                        OcclusionAndAvatar();
                        ScopedLayers();
                        RemoteReplacement();
                        Settled();
                        Console.WriteLine("Native world marker source proof passed for camera, paint, physics, ownership and remote replacement.");
                    }

                    private static void FixedPaint()
                    {
                        using var scene = new Fixture();
                        var marker = Add(scene.Scope, UiWorldMarkerRequest.At(new Vec3(0, 0, 225), "<b>Relay</b>", UiGlyph.Signal).WithIdentity(Sky));
                        scene.Hub.Render(.02f);
                        var renderer = UiHost.LastRenderer!;
                        var order = TopiaForgeLayerBands.ForRuntime();
                        var band = renderer.LastBand;
                        Check(!renderer.LastInteractive && band == TopiaForgeLayerPriority.WorldMarkers &&
                            TopiaForgeLayerPriority.Rank(band) < TopiaForgeLayerPriority.Rank(TopiaForgeLayerBand.Hud),
                            "The shared world marker canvas occupies an internal band below HUD.");
                        Check(order.TryAllocateBand(band, out var worldOrder) && worldOrder < TopiaForgeLayerBands.DefaultHudBase,
                            "The native marker canvas allocates an order below every HUD slot.");
                        var alpha = Native<CanvasGroup>(marker);
                        Check(!alpha.interactable && !alpha.blocksRaycasts && !Native<Image>(marker, "Marker glyph").raycastTarget,
                            "The marker and its canvas are click-through.");
                        Check(alpha.alpha > 0 && alpha.alpha < .5f, "Ordinary marker entrance multiplies distance opacity.");
                        scene.Host.EffectiveAccessibility = new TopiaForgeEffectiveAccessibility(true, 2, true, 1);
                        scene.Hub.Render(0);
                        var glyph = Native<Image>(marker, "Marker glyph");
                        var name = Native<TMP_Text>(marker, "Marker label", "Marker name");
                        var range = Native<TMP_Text>(marker, "Marker label", "Marker distance");
                        var ring = Native<TopiaForgeRoundedImage>(marker, "Marker identity ring");
                        var badge = Native<TMP_Text>(marker, "Marker number badge", "Marker identity number");
                        Check(Approx(alpha.alpha, .5) && glyph.rectTransform.sizeDelta == new Vector2(56, 56) &&
                            name.fontSize == 36 && name.text == "<b>Relay</b>" && !name.richText && !name.parseCtrlCharacters &&
                            range.text == "225 m", "Reduced motion snaps to distance opacity and the scale-two marker keeps readable literal text.");
                        Check(ring.Border == 6 && ring.color == (Color)new Color32(86, 180, 233, 255) && badge.text == "2",
                            "High contrast retains the authored identity ink and paints a three-unit ring and separate number.");
                        marker.SetPosition(new Vec3(0, 0, 1));
                        scene.Hub.Render(1);
                        Check(!marker.View!.Go.activeSelf, "The native world marker hides at the near cutoff.");
                    }

                    private static void EdgesAndDock()
                    {
                        using var scene = new Fixture();
                        scene.Host.EffectiveAccessibility = new TopiaForgeEffectiveAccessibility(false, 1, true, 1);
                        Screen.safeArea = new Rect(80, 40, 1760, 1000);
                        scene.Hud.Reserve(new UiLayoutRect(1690, 455, 230, 170));
                        var marker = Add(scene.Scope, UiWorldMarkerRequest.At(new Vec3(100, 0, 20), "Edge"));
                        scene.Hub.Render(1);
                        var glyph = Native<Image>(marker, "Marker glyph");
                        Check(marker.View!.Go.activeSelf && glyph.sprite?.Glyph == UiGlyph.Next &&
                            glyph.rectTransform.localRotation.Degrees == 0 && glyph.rectTransform.anchoredPosition.x <= 1826 &&
                            MathF.Abs(glyph.rectTransform.anchoredPosition.y + 540) > 70 && Physics.Queries == 0 &&
                            Native<TMP_Text>(marker, "Marker label", "Marker distance").gameObject.activeInHierarchy,
                            "The native edge cue avoids the HUD dock, retains range and stays within physical safe pixels.");
                        marker.SetPosition(new Vec3(30, 10, -20));
                        scene.Hub.Render(1);
                        Check(marker.View.Go.activeSelf && Approx(glyph.rectTransform.localRotation.Degrees, -341.565, .01) &&
                            glyph.rectTransform.anchoredPosition.x > 960, "Native rear arrows are never mirrored by perspective.");
                        Screen.safeArea = new Rect(0, 0, Screen.width, Screen.height);
                        scene.Camera.targetTexture = new object();
                        scene.Hub.Render(1);
                        Check(!marker.View.Go.activeSelf, "An off-display camera cannot place markers on the viewer's canvas.");
                    }

                    private static void OcclusionAndAvatar()
                    {
                        using var scene = new Fixture();
                        var moving = new Entity(new Vec3(0, 0, 24));
                        var root = new GameObject("Tracked object");
                        var own = ChildCollider(root, false);
                        var trigger = new GameObject("Trigger").Attach(new Collider { trigger = true });
                        var wall = new GameObject("Wall").AddComponent<Collider>();
                        scene.Registry.Link(moving, root);
                        var request = UiWorldMarkerRequest.For(moving, "Object");
                        var marker = Add(scene.Scope, request);
                        Physics.Fixtures = new[] { trigger, own };
                        scene.Hub.Render(1);
                        Check(marker.View!.Go.activeSelf && Physics.ObservedTriggers == QueryTriggerInteraction.Ignore,
                            "Native marker line of sight excludes triggers and target colliders.");
                        Physics.Fixtures = Enumerable.Repeat(own, 32).ToArray();
                        scene.Hub.Render(1);
                        Check(!marker.View.Go.activeSelf, "A full occlusion buffer conservatively hides the native target.");
                        Physics.Fixtures = new[] { wall };
                        scene.Hub.Render(1);
                        Check(!marker.View.Go.activeSelf, "A solid collider hides an ordinary world marker.");
                        Check(marker.Update(request.WithThroughWalls(true)).Succeeded, "Through-wall object revision is admitted.");
                        scene.Hub.Render(1);
                        Check(marker.View.Go.activeSelf, "The admitted object revision can show through walls.");

                        var avatar = new Entity(new Vec3(0, 0, 36));
                        var avatarRoot = new GameObject("Linked avatar");
                        avatarRoot.AddComponent<PresenceAvatarIdentity>();
                        scene.Registry.Link(avatar, avatarRoot);
                        var peer = scene.Presence.Add(avatar, new Vec3(4, 2, 36));
                        Check(scene.Scope.Add(UiWorldMarkerRequest.For(avatar, "Avatar").WithThroughWalls(true)).ErrorCode == ModErrorCode.InvalidArgument,
                            "A marker for a native player avatar cannot be admitted through walls.");
                        root.transform.SetParent(avatarRoot.transform);
                        scene.Hub.Render(1);
                        Check(!marker.View.Go.activeSelf, "A body linked to an avatar cannot keep its prior object through-wall privilege.");
                        Physics.Fixtures = Array.Empty<Collider>();
                        scene.Hub.Render(1);
                        Check(marker.View.Go.activeSelf && Native<Image>(marker, "Marker glyph").rectTransform.anchoredPosition.x > 1000,
                            "A linked body uses the viewer's actual avatar head anchor.");
                        scene.Presence.Hold(avatar);
                        scene.Hub.Render(1);
                        Check(!marker.View.Go.activeSelf, "A world-view hold hides the corresponding avatar marker.");
                        scene.Presence.Unhold(avatar);
                        peer.Presentation = new MultiplayerPresence.MarkerPresentation(false);
                        scene.Hub.Render(1);
                        Check(!marker.View.Go.activeSelf, "Provider-hidden avatars keep their markers hidden.");
                    }

                    private static void ScopedLayers()
                    {
                        using var scene = new Fixture();
                        using var other = new UnityWorldMarkerScope(scene.Hub, new UiHost(), new Lifetime(), () => null, scene.Packages);
                        var firstRequest = UiWorldMarkerRequest.At(new Vec3(0, 0, 20), "Near");
                        var first = Add(scene.Scope, firstRequest);
                        var farther = Add(other, UiWorldMarkerRequest.At(new Vec3(0, 0, 40), "Far").WithIdentity(Sky));
                        scene.Hub.Render(1);
                        Check(!farther.View!.Go.Child("Marker label").activeSelf && farther.View.Go.Child("Marker number badge").activeInHierarchy &&
                            farther.View.Rect.GetSiblingIndex() == 0 && first.View!.Rect.GetSiblingIndex() == 1,
                            "Native overlap demotes the far label across owners but keeps the identity number and near draw priority.");
                        for (var index = 1; index < 32; index++) Add(scene.Scope, firstRequest);
                        var targeted = scene.Scope.AddTargetedLocal(firstRequest).Value!;
                        Check(scene.Scope.Add(firstRequest).ErrorCode == ModErrorCode.RateLimited && targeted.IsAlive && farther.IsAlive,
                            "The 32 local markers do not fill the addressed-local pool or another scope.");
                        Check(first.Update(firstRequest.WithPosition(new Vec3(0, 0, 30))).ErrorCode == ModErrorCode.InvalidArgument &&
                            ReferenceEquals(first.Request, firstRequest), "Public native Update cannot replace a fixed target.");
                        var original = first.View;
                        UiHost.LastRenderer!.LoseLayer();
                        scene.Hub.Render(1);
                        Check(first.IsAlive && first.View != original && first.View!.Go.activeSelf, "A lost canvas rebuilds its retained leases.");
                        scene.Life.IsStopping = true;
                        scene.Hub.Render(1);
                        Check(!first.IsAlive && !targeted.IsAlive && farther.IsAlive, "Only the stopped owner's markers end.");
                        SceneManager.Loaded = false;
                        scene.Hub.Render(1);
                        Check(!farther.IsAlive && farther.View == null, "Unloading the own scene releases its native view.");
                    }

                    private static void RemoteReplacement()
                    {
                        using var scene = new Fixture();
                        var draft = UiWorldMarkerRequest.At(new Vec3(0, 0, 20), "Remote marker").WithIdentity(Sky)
                            .WithImage(new UiImageRef("marker-art", "mask"));
                        var fallback = new UiMarkerPresentation(null, null, true, new byte[32]);
                        var received = scene.Scope.AddRemote(draft, fallback, false).Value!;
                        var lease = (UnityWorldMarkerLease)received;
                        scene.Hub.Render(1);
                        Check(received.IsAlive && Native<Image>(lease, "Marker glyph").sprite?.Glyph == UiGlyph.Flag,
                            "An admitted remote marker with absent local art uses its glyph fallback.");
                        var descriptor = Pack();
                        var catalogue = new AdmittedUiCatalogue();
                        catalogue.Entries.Add(descriptor.Id, descriptor);
                        var exact = new UiMarkerPresentation(descriptor, catalogue, true, descriptor.Digest);

                        var objectTarget = new Entity(new Vec3(0, 0, 28));
                        var following = UiWorldMarkerRequest.For(objectTarget, "Receiver entity").WithIdentity(Sky).WithImage(draft.Image);
                        Check(received.Update(following, exact, false).Succeeded && ReferenceEquals(lease.Request.Entity, objectTarget),
                            "An authenticated native receipt may revise to another valid entity and its current classification.");
                        scene.Hub.Render(1);
                        Check(Native<Image>(lease, "Marker glyph").sprite?.Glyph == UiGlyph.Flag && scene.Packages.Acquisitions.Open == 2,
                            "Marker art and theme keep independent demands while verified native assets load.");
                        var mask = new Sprite(UiGlyph.Vote);
                        scene.Packages.Acquisitions.Assets.Add(descriptor, new UiThemeRegistration { Sprite = mask });
                        scene.Hub.Render(1);
                        Check(ReferenceEquals(Native<Image>(lease, "Marker glyph").sprite, mask) &&
                            Native<TMP_Text>(lease, "Marker label", "Marker distance").text == "28 M",
                            "The received marker paints its admitted mask and viewer Label case when ready.");
                        var wrongMask = following.WithImage(new UiImageRef("marker-art", "painted"));
                        Check(received.Update(wrongMask, exact, false).ErrorCode == ModErrorCode.InvalidArgument &&
                            ReferenceEquals(lease.Request, following) && scene.Packages.Acquisitions.Open == 2,
                            "A non-mask revision leaves the current native lease and its acquired paint intact.");
                        var avatar = new Entity(new Vec3(100, 0, 10));
                        var player = UiWorldMarkerRequest.For(avatar, "Offscreen player");
                        Check(received.Update(player.WithThroughWalls(true), fallback, true).ErrorCode == ModErrorCode.InvalidArgument &&
                            lease.Request.Entity == objectTarget && received.Update(player, fallback, true).Succeeded,
                            "The remote receiver rejects through walls then accepts a valid avatar revision transactionally.");
                        scene.Hub.Render(1);
                        Check(!lease.View!.Go.activeSelf && scene.Packages.Acquisitions.Open == 0,
                            "A verified offscreen player hides and replaced remote paint releases its demands.");
                        Check(received.Update(UiWorldMarkerRequest.At(new Vec3(0, 0, 15), "Detached"), fallback, false).Succeeded,
                            "An authenticated replacement can detach to a live fixed point.");
                        scene.Hub.Render(1);
                        Check(lease.View.Go.activeSelf, "Detached remote fixed positions use the ordinary viewer projection.");
                    }

                    private static UiThemeDescriptor Pack()
                    {
                        var authored = "{\"schema\":1,\"id\":\"marker-art\",\"typography\":{\"label\":{\"case\":\"upper\"}},\"images\":[" +
                            "{\"id\":\"mask\",\"bundlePath\":\"ui/fixtures.bundle\",\"assetName\":\"Mask\",\"licensePath\":\"licenses/art.txt\"}," +
                            "{\"id\":\"painted\",\"bundlePath\":\"ui/fixtures.bundle\",\"assetName\":\"Paint\",\"licensePath\":\"licenses/art.txt\"}]}";
                        return UiThemePackParser.Parse(Encoding.UTF8.GetBytes(authored), fileHash: _ => new byte[32],
                            imageMetadata: image => new UiThemeImageMetadata(24, 24, image.Id == "mask")).Value!;
                    }

                    private static void Settled()
                    {
                        using var scene = new Fixture();
                        var request = UiWorldMarkerRequest.At(new Vec3(0, 0, 24), "Settled").WithIdentity(Sky);
                        var marker = Add(scene.Scope, request);
                        Add(scene.Scope, UiWorldMarkerRequest.At(new Vec3(90, 0, 25), "Edge"));
                        scene.Hub.Render(1);
                        var measurements = TMP_Text.Measures;
                        var bytes = AllocationProbe.Measure("settled native marker render", () =>
                        {
                            scene.Hub.Render(.016f);
                            _ = marker.Update(request);
                            marker.SetPosition(request.Position);
                        }, 10_000, 512);
                        Check(bytes == 0 && TMP_Text.Measures == measurements && marker.IsAlive,
                            "Settled native marker placement neither allocates nor remeasures its text.");
                        Console.WriteLine("Settled native world marker rendering allocated " + bytes + " bytes over 10000 frames.");
                    }

                    private static UnityWorldMarkerLease Add(UnityWorldMarkerScope scope, UiWorldMarkerRequest request)
                    {
                        var result = scope.Add(request);
                        Check(result.Succeeded, "Marker admission failed: " + result.ErrorMessage);
                        return (UnityWorldMarkerLease)result.Value!;
                    }

                    private static T Native<T>(UnityWorldMarkerLease lease, params string[] path) where T : Component
                    {
                        var child = lease.View!.Go;
                        foreach (var segment in path) child = child.Child(segment);
                        return child.GetComponent<T>()!;
                    }

                    private static Collider ChildCollider(GameObject root, bool trigger)
                    {
                        var child = new GameObject("Collider");
                        child.transform.SetParent(root.transform);
                        return child.Attach(new Collider { trigger = trigger });
                    }

                    private static bool Approx(double value, double expected, double delta = .001) => Math.Abs(value - expected) < delta;
                    private static void Check(bool pass, string details)
                    {
                        if (!pass) throw new InvalidOperationException(details);
                    }

                    private sealed class Fixture : IDisposable
                    {
                        internal readonly UnityEntityRegistry Registry = new();
                        internal readonly UiGameplayGate Gameplay = new();
                        internal readonly UnityUiHudPlacement Hud = new();
                        internal readonly MultiplayerPresence Presence = new();
                        internal readonly Lifetime Life = new();
                        internal readonly UiHost Host = new();
                        internal readonly UnityUiThemePackages Packages = new();
                        internal readonly UiThemeScope Theme = new();
                        internal readonly Camera Camera;
                        internal readonly UnityWorldMarkerHub Hub;
                        internal readonly UnityWorldMarkerScope Scope;

                        internal Fixture()
                        {
                            SceneManager.Loaded = true;
                            Screen.safeArea = new Rect(0, 0, Screen.width, Screen.height);
                            Physics.Fixtures = Array.Empty<Collider>();
                            Physics.Queries = 0;
                            Camera = new GameObject("Viewer camera").AddComponent<Camera>();
                            UnityEngine.Camera.main = Camera;
                            UnityEngine.Camera.Available = Array.Empty<Camera>();
                            Hub = new UnityWorldMarkerHub(Gameplay, Hud, Registry);
                            Hub.World.ReadAvatar = Presence.TryReadWorldMarkerAvatar;
                            Scope = new UnityWorldMarkerScope(Hub, Host, Life, () => Theme, Packages);
                        }
                        public void Dispose()
                        {
                            Scope.Dispose();
                            Hub.Dispose();
                            Host.Dispose();
                        }
                    }

                    private sealed class Lifetime : IModLifetime
                    {
                        public bool IsStopping { get; set; }
                        public CancellationToken StoppingToken => CancellationToken.None;
                        public IDisposable Track(IDisposable resource) => resource;
                        public IDisposable Defer(Action cleanup) => throw new NotSupportedException();
                        public void Dispose() => IsStopping = true;
                    }

                    private sealed class Entity : IEntity
                    {
                        internal Entity(Vec3 position) { Position = position; }
                        public string Id => "fixture";
                        public string Name => "Entity fixture";
                        public bool IsAlive => true;
                        public Vec3 Position { get; }
                    }
                }
            }
            """;
    }
}
