namespace TopiaForge.ModManager.Tests
{
    internal static partial class PresenceNametagViewTests
    {
        private const string Contracts = """
            using System;
            using System.Collections.Generic;
            using UnityEngine;
            using TopiaForge.Mods;
            using TopiaForge.ModManager.Core.Multiplayer;
            namespace UnityEngine
            {
                public class GameObject { public Transform transform = new Transform(); }
                public class MonoBehaviour
                {
                    public bool enabled;
                    public void RunLateUpdate() => GetType().GetMethod("LateUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(this, null);
                }
                public static class Time
                {
                    public static int frameCount;
                    public static double unscaledTimeAsDouble;
                }
                public readonly record struct Vector2(float x, float y);
                public sealed class Camera { public float nearClipPlane; }
                public static class RectTransformUtility
                {
                    public static bool ScreenPointToLocalPointInRectangle(object rect, Vector2 point, object camera, out Vector2 local)
                    {
                        local = point;
                        return true;
                    }
                }
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class DefaultExecutionOrder : Attribute
                {
                    public int Order;
                    public DefaultExecutionOrder(int order) { Order = order; }
                }
            }
            namespace TopiaForge.Mods.Internal
            {
                internal enum InternalSessionRole { Solo, ListenHost, Client }
                internal interface IInternalMultiplayerControl { bool IsLiveAvailable { get; } InternalSessionRole Role { get; } }
            }
            namespace TopiaForge.ModManager.Core.Multiplayer
            {
                internal readonly struct NetVector3
                {
                    public readonly float X, Y, Z;
                    public NetVector3(float x, float y, float z) { X = x; Y = y; Z = z; }
                }
            }
            namespace TopiaForge.ModManager
            {
                internal sealed class CoreGameplayServices
                {
                    public Action Interpolate;
                    private void BeginFixedUpdate() { }
                    private void BeginLateUpdate() => Interpolate();
                    // The extracted production loop is nested here, as it is at runtime.
                    CORE_GAMEPLAY_LOOP
                    internal UnityEngine.MonoBehaviour Loop() => new CoreGameplayLoop { Owner = this };
                }
                internal readonly struct PresenceNametag
                {
                    public PresenceNametag(string name, NetVector3 anchor, IEntity avatar = null)
                    { DisplayName = name; Anchor = anchor; Avatar = avatar; }
                    public string DisplayName { get; }
                    public NetVector3 Anchor { get; }
                    internal NetVector3 Head => Anchor;
                    internal IEntity Avatar { get; }
                    public TagPresentation Presentation => default;
                }
                internal readonly struct TagPresentation
                {
                    public NametagDecoration Decoration => null;
                    public object Identity => null;
                }
                internal interface IPresenceNametagSource
                {
                    int NametagCount { get; }
                    int NametagVersion { get; }
                    IEntity ViewerAvatar => null;
                    bool TryGetNametag(int slot, out PresenceNametag tag);
                }
            }
            namespace TopiaForge.ModManager.Sessions
            {
                // Privacy and sanitization run against real HostText in PresenceNametagTests.
                internal static class HostText { internal static string ForDisplay(string value, int maximum) => value; }
            }
            namespace TopiaForge.Mods.UnityUi
            {
                public sealed class TopiaForgeUiOptions { public string OwnerId; }
                public static class TopiaForgeUi { public static UiHost Create(TopiaForgeUiOptions options) => new UiHost(); }
                public sealed class UiHost : IDisposable
                {
                    public static int Created; public static UiHost Last;
                    public int Disposals; public bool Persistent;
                    public bool EffectiveReducedMotion = true;
                    public float EffectiveMotion = 1f;
                    public TopiaForgeHudLayer Layer;
                    public event Action<UnityEngine.GameObject> LayerLost;
                    public UiHost() { Created++; Last = this; Layer = new TopiaForgeHudLayer(this); }
                    public TopiaForgeHudLayer HudLayer(string id, bool persistent) { Persistent = persistent; return Layer; }
                    public void Lose() => LayerLost?.Invoke(new UnityEngine.GameObject());
                    public void Dispose() { Disposals++; LayerLost?.Invoke(new UnityEngine.GameObject()); }
                }
                public sealed class TopiaForgeHudLayer
                {
                    private readonly UiHost host;
                    public TopiaForgeHudLayer(UiHost host) => this.host = host;
                    public bool Shown; public TopiaForgeNametagLayer Tags;
                    public TopiaForgeNametagLayer Nametags(int capacity) => Tags = new TopiaForgeNametagLayer(host, capacity);
                    public void SetShown(bool value) => Shown = value;
                }
                public interface ITopiaForgeNametagAnchor
                {
                    bool TryGetPosition(out Vec3 position);
                }
                public interface ITopiaForgeNametagPresentation
                {
                    TopiaForgeNametagFalloff Falloff { get; }
                    bool CanShow(Vec3 camera, Vec3 anchor);
                }
                internal interface ITopiaForgeNametagSightOpacity { float SightOpacity { get; } }
                public sealed class TopiaForgeNametagFalloff { public static readonly TopiaForgeNametagFalloff Default = new(); }
                internal static class TopiaForgeTokens { internal const float DurationFast = .09f; }
                internal static class TopiaForgeLog { internal static void Warn(string value) { } }
                internal readonly struct TopiaForgeCameraFrame
                {
                    internal float CameraX => 0;
                    internal float CameraY => 0;
                    internal float CameraZ => 0;
                    internal int Viewport => 0;
                    internal Vec3 Project(float x, float y, float z) => new Vec3(x, y, z);
                    internal float DistanceTo(float x, float y, float z) => 1;
                }
                internal static class TopiaForgeNametagMath
                {
                    internal static (bool Visible, float ScreenX, float ScreenY, float Alpha) Place(Vec3 point, float distance,
                        int viewport, TopiaForgeNametagFalloff falloff, float margin, float minimumDepth)
                         => (true, point.X, point.Y, .8f);
                }
                public sealed class TopiaForgeNametagLayer
                {
                    public static int FailAt = -1;
                    public readonly List<TopiaForgeNametag> Items = new List<TopiaForgeNametag>();
                    private readonly int capacity;
                    private readonly List<TopiaForgeNametagSlot> slots = new();
                    private readonly TopiaForgeNametagFalloff falloff = TopiaForgeNametagFalloff.Default;
                    private readonly TopiaForgeNametagDriver driver = new();
                    private readonly Camera view = new();
                    private readonly UiHost Host;
                    private readonly float screenMargin;
                    private readonly object Rect = new();
                    private int activeCount => slots.Count;
                    private bool anchorFailureWarned;
                    private readonly ThemeStub Theme = new();
                    private sealed class ThemeStub { internal MotionStub Descriptor; }
                    private sealed class MotionStub { internal (float FastMs, int ignored) Motion; }
                    internal Action<Vec3?, int, double, float> PrepareSight { get; set; }
                    internal bool CameraMissing;
                    private Camera ResolveCamera() => CameraMissing ? null : view;
                    private static TopiaForgeCameraFrame FrameOf(Camera _) => default;
                    public TopiaForgeNametagLayer(UiHost host, int capacity) { Host = host; this.capacity = capacity; }
                    public void Tick() => TickAt(Time.frameCount + 1, Time.unscaledTimeAsDouble + .2d);
                    internal void TickAt(int frame, double now)
                    {
                        Time.frameCount = frame;
                        Time.unscaledTimeAsDouble = now;
                        PaintFrame();
                    }
                    public TopiaForgeNametag Track(ITopiaForgeNametagAnchor anchor, string name, float verticalOffset)
                    {
                        if (Items.Count == FailAt) throw new InvalidOperationException("pool build failed");
                        if (Items.Count == capacity) throw new Exception("pool exceeded capacity");
                        var tag = new TopiaForgeNametag { Anchor = anchor, Name = name, Offset = verticalOffset };
                        Items.Add(tag); slots.Add(new TopiaForgeNametagSlot(tag)); return tag;
                    }
                    NAMETAG_PAINT
                }
                internal sealed class TopiaForgeNametagSlot
                {
                    private readonly TopiaForgeNametag tag;
                    internal TopiaForgeNametagSlot(TopiaForgeNametag tag) => this.tag = tag;
                    internal bool Active => true;
                    internal float VerticalOffset => tag.Offset;
                    internal ITopiaForgeNametagAnchor Anchor => tag.Anchor;
                    internal void Hide() { tag.Visible = false; tag.Alpha = 0f; }
                    internal void Show(Vector2 local, float alpha)
                    {
                        tag.Visible = true; tag.Alpha = alpha; tag.Projected = new Vec3(local.x, local.y, 0f);
                    }
                }
                public sealed class TopiaForgeNametag
                {
                    public ITopiaForgeNametagAnchor Anchor; public string Name; public float Offset;
                    public bool Visible; public Vec3 Projected; public float Alpha;
                    public static bool FailName;
                    public void SetKitDecoration(string badge, UiTone tone, bool hasIdentity, object identity, UiGlyph? marker) { }
                    public void SetName(string value)
                    {
                        if (FailName) throw new InvalidOperationException("name dispatch unavailable");
                        Name = value;
                    }
                }
            }
            """;
    }
}
