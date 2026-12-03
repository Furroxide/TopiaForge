namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerNativeTests
    {
        private const string HostBoundary = """
            using System;
            using System.Collections.Generic;
            using TMPro;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                internal enum TopiaForgeScheme { Hud }
                internal enum TopiaForgeTextStyle { Label }
                internal readonly record struct TopiaForgeEffectiveAccessibility(bool HighContrast, float UiScale, bool ReducedMotion, float MotionIntensity);
                internal sealed class TopiaForgeUiOptions { internal string OwnerId = ""; }

                internal sealed class UiHost : IDisposable
                {
                    internal static UiHost? LastRenderer;
                    internal TopiaForgeEffectiveAccessibility EffectiveAccessibility = new(false, 1f, false, 1f);
                    internal TopiaForgeLayerBand LastBand;
                    internal bool LastInteractive;
                    internal TopiaForgeContainer? LastLayer;
                    internal event Action<GameObject>? LayerLost;
                    internal void LoseLayer()
                    {
                        var lost = LastLayer!.Go;
                        lost.SetActive(false);
                        LayerLost?.Invoke(lost);
                    }
                    internal TopiaForgeContainer KitLayer(string name, TopiaForgeLayerBand band, TopiaForgeScheme scheme,
                        bool interactive, bool persistent)
                    {
                        LastBand = band;
                        LastInteractive = interactive;
                        var root = new GameObject(name);
                        root.AddComponent<Canvas>();
                        return LastLayer = new TopiaForgeContainer(this, scheme, root);
                    }
                    public void Dispose() => LastLayer?.Destroy();
                }

                internal static class TopiaForgeUi
                {
                    internal static UiHost Create(TopiaForgeUiOptions options) => UiHost.LastRenderer = new UiHost();
                }
                internal class TopiaForgeContainer
                {
                    internal TopiaForgeContainer(UiHost host, TopiaForgeScheme scheme, GameObject go)
                    { Host = host; Scheme = scheme; Go = go; }
                    internal UiHost Host { get; }
                    internal TopiaForgeScheme Scheme { get; }
                    internal GameObject Go { get; }
                    internal RectTransform Rect => Go.transform;
                    internal TopiaForgeContainer Stack(string name) => new(Host, Scheme, CreateChildGameObject(name));
                    internal GameObject CreateChildGameObject(string name)
                    {
                        var child = new GameObject(name);
                        child.transform.SetParent(Rect);
                        return child;
                    }
                    internal void Destroy()
                    {
                        Go.SetActive(false);
                        Go.transform.SetParent(null);
                    }
                }
                internal sealed class TopiaForgeRoundedImage : Image
                {
                    internal float? Radius;
                    internal float Border;
                    internal void SetShape(float? radius, float border = 0f) { Radius = radius; Border = border; }
                }
                internal static class TopiaForgeAnchors { internal static void Stretch(RectTransform rect) { } }
                internal static class TopiaForgeTmp
                {
                    internal static TMP_Text Create(GameObject gameObject) => gameObject.AddComponent<TMP_Text>();
                }
                internal static class TopiaForgeTokens { internal const int LabelSize = 18; }
                internal static class TopiaForgeFonts
                {
                    private static readonly TMP_FontAsset Label = new();
                    internal static TMP_FontAsset For(TopiaForgeTextStyle style) => Label;
                    internal static bool UseFauxBold => false;
                    internal static TMP_FontAsset? ForThemeRole(string font, TopiaForgeTextStyle role) => Label;
                }
                internal static class TopiaForgeSprites
                {
                    private static readonly Sprite[] Glyphs = Make();
                    private static Sprite[] Make()
                    {
                        var glyphs = new Sprite[(int)UiGlyph.Play + 1];
                        for (var index = 0; index < glyphs.Length; index++) glyphs[index] = new Sprite((UiGlyph)index);
                        return glyphs;
                    }
                    internal static Sprite Glyph(UiGlyph glyph) => Glyphs[(int)glyph];
                }
                internal static class TopiaForgeNametagLayer { internal const float DefaultVerticalOffset = .35f; }
            }

            namespace TopiaForge.ModManager.Core
            {
                internal sealed class AdmittedUiCatalogue
                {
                    internal readonly Dictionary<string, UiThemeDescriptor> Entries = new(StringComparer.Ordinal);
                    internal bool TryGet(string id, out UiThemeDescriptor descriptor) => Entries.TryGetValue(id, out descriptor!);
                }
            }

            namespace TopiaForge.ModManager
            {
                internal static class UnityMainThreadGuard { internal static void AssertCurrent() { } }
                internal sealed class UiGameplayGate { internal bool IsGameplay = true; }
                internal sealed class UnityEntityRegistry
                {
                    private readonly Dictionary<IEntity, GameObject> objects = new();
                    private readonly Dictionary<GameObject, IEntity> primary = new();
                    internal void Link(IEntity entity, GameObject native)
                    { objects.Add(entity, native); primary[native] = entity; }
                    internal bool TryGetMarkerObject(IEntity entity, IModLifetime caller, out GameObject native) =>
                        objects.TryGetValue(entity, out native!);
                    internal IEntity GetOrCreate(GameObject native) => primary[native];
                }
                internal sealed partial class UnityUiHudPlacement
                {
                    private readonly List<Panel> panels = new();
                    private UiLayoutRect captionReservation = default;
                    private readonly Dock dock = new();
                    private RectTransform? protectedNoticeArea;
                    private readonly Dictionary<RectTransform, UiLayoutRect> bounds = new();
                    internal GameObject Reserve(UiLayoutRect area)
                    {
                        var native = new GameObject("HUD");
                        bounds.Add(native.transform, area);
                        panels.Add(new Panel(panels.Count, native.transform));
                        return native;
                    }
                    internal void FinishNotice(GameObject? notice) => protectedNoticeArea = notice?.transform;
                    private bool TryProject(RectTransform rect, out UiLayoutRect area) => bounds.TryGetValue(rect, out area);
                    private sealed record Panel(int Handle, RectTransform Rect);
                    private sealed class Dock
                    {
                        internal bool TryGetPosition(int handle, out float x, out float y) { x = y = 0; return true; }
                    }
                }
                internal sealed partial class MultiplayerPresence
                {
                    private readonly List<Peer> shown = new();
                    private readonly Replication replication = new();
                    internal Peer Add(IEntity avatar, Vec3 head)
                    {
                        var record = new Peer(new MarkerAvatar(avatar, head));
                        shown.Add(record);
                        return record;
                    }
                    internal void Hold(IEntity entity) => replication.Views.Hidden.Add(entity);
                    internal void Unhold(IEntity entity) => replication.Views.Hidden.Remove(entity);
                    private void RefreshShown() { }
                    internal sealed record Peer(MarkerAvatar Avatar)
                    {
                        internal MarkerPresentation? Presentation;
                    }
                    internal sealed record MarkerPresentation(bool Visible);
                    internal sealed record MarkerAvatar(IEntity Entity, Vec3 HeadPosition)
                    {
                        internal bool IsAlive = true;
                        internal bool IsVisible = true;
                    }
                    private sealed class Replication { internal readonly Views Views = new(); }
                    private sealed class Views
                    {
                        internal readonly HashSet<IEntity> Hidden = new();
                        internal bool HoldsLocally(IEntity entity) => Hidden.Contains(entity);
                    }
                }

                internal sealed class UiThemeRegistration
                {
                    internal Sprite? Sprite;
                    internal TMP_FontAsset? Label;
                    internal T? Image<T>(string id) where T : class => Sprite as T;
                    internal T? Font<T>(UiTextStyle style) where T : class => Label as T;
                }
                internal sealed class UiThemeDemand : IDisposable
                {
                    private UiThemeAcquisitions? owner;
                    private readonly UiThemeDescriptor descriptor;
                    internal UiThemeDemand(UiThemeAcquisitions owner, UiThemeDescriptor descriptor)
                    { this.owner = owner; this.descriptor = descriptor; }
                    internal UiThemeRegistration? Registration => owner?.Registration(descriptor);
                    public void Dispose()
                    {
                        var acquired = owner;
                        owner = null;
                        if (acquired != null) acquired.Open--;
                    }
                }
                internal sealed class UiThemeAcquisitions
                {
                    internal int Open;
                    internal readonly Dictionary<UiThemeDescriptor, UiThemeRegistration> Assets = new();
                    internal UiThemeRegistration? Registration(UiThemeDescriptor descriptor) =>
                        Assets.TryGetValue(descriptor, out var loaded) ? loaded : null;
                    internal static bool HasNativeResources(UiThemeDescriptor descriptor) => descriptor.Images.Count != 0 || descriptor.Fonts.Count != 0;
                    internal UiThemeDemand Demand(UiThemeDescriptor descriptor, Action<OperationResult<bool>> settled, bool retryFailed)
                    { Open++; return new UiThemeDemand(this, descriptor); }
                }
                internal sealed class UnityUiThemePackages
                {
                    internal readonly UiThemeAcquisitions Acquisitions = new();
                    internal UiThemeAcquisitions ForPackage(IModLifetime owner, AdmittedUiCatalogue catalogue) => Acquisitions;
                }
                internal sealed class UiThemeScope
                {
                    internal readonly UiThemeAcquisitions Assets = new();
                    internal readonly Dictionary<string, UiThemeDescriptor> Declarations = new(StringComparer.Ordinal);
                    internal UiThemeDescriptor? Selected;
                    internal bool TryDescribe(UiThemeRef? theme, out UiThemeDescriptor? descriptor)
                    {
                        if (theme != null) return TryDescribe(theme.Id, out descriptor);
                        descriptor = Selected;
                        return true;
                    }
                    internal bool TryDescribe(string id, out UiThemeDescriptor? descriptor) => Declarations.TryGetValue(id, out descriptor);
                    internal UiThemeDemand DemandSurface(UiThemeDescriptor descriptor, Action<OperationResult<bool>> complete, bool retryFailed) =>
                        Assets.Demand(descriptor, complete, retryFailed);
                    internal UiThemeDescriptor? ReadyDescriptor(UiThemeDescriptor? descriptor) => Ready(descriptor, Assets);
                    internal UiThemeRegistration? Registration(UiThemeDescriptor? descriptor) =>
                        descriptor == null ? null : Assets.Registration(descriptor);
                    internal static UiThemeDescriptor? Ready(UiThemeDescriptor? descriptor, UiThemeAcquisitions? assets) =>
                        descriptor != null && (!UiThemeAcquisitions.HasNativeResources(descriptor) || assets?.Registration(descriptor) != null)
                            ? descriptor : null;
                }
            }
            """;
    }
}
