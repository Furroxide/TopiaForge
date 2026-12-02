using UnityEngine;

// This probe observes the production renderer's writes without loading Unity.
// The strict ModManager build checks the same calls against the pinned references.
namespace TopiaForge.ModManager.Tests
{
    internal static class NativeEffectProbe
    {
        internal static readonly List<GameObject> Objects = new();
        internal static readonly List<Texture2D> Textures = new();
        internal static readonly List<Sprite> Sprites = new();
        internal static int Reads;
        internal static int Writes;
        internal static bool FailNextProfile;
    }
}

namespace UnityEngine
{
    using Probe = TopiaForge.ModManager.Tests.NativeEffectProbe;

    internal class Object
    {
        internal bool Destroyed { get; private set; }
        internal bool Persistent { get; private set; }
        internal HideFlags hideFlags { get; set; }
        internal static void DontDestroyOnLoad(Object target) => target.Persistent = true;
        internal static void Destroy(Object target) { target.Destroyed = true; Probe.Writes++; }
    }

    internal enum HideFlags { DontSave }
    internal enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera }
    internal enum TextureFormat { RGBA32 }
    internal enum FilterMode { Bilinear }
    internal enum TextureWrapMode { Clamp }
    internal enum SpriteMeshType { FullRect }
    internal readonly record struct Vector2(float x, float y)
    {
        internal static Vector2 zero => default;
        internal static Vector2 one => new(1f, 1f);
    }

    internal readonly record struct Rect(float x, float y, float width, float height)
    {
        internal Vector2 min => new(x, y);
        internal Vector2 max => new(x + width, y + height);
    }

    internal readonly record struct Color(float r, float g, float b, float a);
    internal readonly record struct Color32(byte r, byte g, byte b, byte a);
    internal struct LayerMask { internal int value; }

    internal class Component : Object
    {
        internal GameObject gameObject { get; set; } = null!;
        internal T? GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
    }

    internal class Transform : Component
    {
        internal readonly List<Transform> Children = new();
        internal void SetParent(Transform parent, bool worldPositionStays)
        {
            if (worldPositionStays) throw new InvalidOperationException("Canvas rectangles must be parent-local.");
            parent.Children.Add(this);
        }
    }

    internal sealed class RectTransform : Transform
    {
        private Vector2 minimum;
        private Vector2 maximum;
        internal Vector2 anchorMin { get { Probe.Reads++; return minimum; } set { minimum = value; Probe.Writes++; } }
        internal Vector2 anchorMax { get { Probe.Reads++; return maximum; } set { maximum = value; Probe.Writes++; } }
        internal Vector2 offsetMin { get; set; }
        internal Vector2 offsetMax { get; set; }
    }

    internal sealed class GameObject : Object
    {
        private readonly Dictionary<Type, Component> components = new();
        private int currentLayer;
        internal GameObject(string name, params Type[] types)
        {
            this.name = name;
            transform = types.Contains(typeof(RectTransform)) ? new RectTransform() : new Transform();
            transform.gameObject = this;
            Probe.Objects.Add(this);
        }

        internal string name { get; }
        internal Transform transform { get; }
        internal bool activeSelf { get; private set; } = true;
        internal int layer
        {
            get { Probe.Reads++; return currentLayer; }
            set
            {
                if (activeSelf && components.ContainsKey(typeof(Rendering.Volume)))
                    throw new InvalidOperationException("A live volume changed layers without unregistering.");
                currentLayer = value;
                Probe.Writes++;
            }
        }

        internal void SetActive(bool active)
        {
            activeSelf = active;
            Probe.Writes++;
        }

        internal T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            components.Add(typeof(T), component);
            return component;
        }

        internal T? GetComponent<T>() where T : Component
        {
            Probe.Reads++;
            return components.TryGetValue(typeof(T), out var found) ? (T)found : null;
        }
    }

    internal sealed class Canvas : Component
    {
        private int display;
        internal RenderMode renderMode { get; set; }
        internal int sortingOrder { get; set; }
        internal int targetDisplay { get { Probe.Reads++; return display; } set { display = value; Probe.Writes++; } }
    }

    internal sealed class Camera : Component
    {
        internal Rect rect { get; set; }
        internal int targetDisplay { get; set; }
    }

    internal sealed class Texture2D : Object
    {
        internal Texture2D(int width, int height, TextureFormat format, bool mipChain, bool linear)
        {
            Width = width;
            Height = height;
            MipChain = mipChain;
            Linear = linear;
            Probe.Textures.Add(this);
        }

        internal int Width { get; }
        internal int Height { get; }
        internal bool MipChain { get; }
        internal bool Linear { get; }
        internal bool Readable { get; private set; } = true;
        internal Color32[] Pixels { get; private set; } = Array.Empty<Color32>();
        internal FilterMode filterMode { get; set; }
        internal TextureWrapMode wrapMode { get; set; }
        internal void SetPixels32(Color32[] pixels) => Pixels = pixels;
        internal void Apply(bool updateMipmaps, bool makeNoLongerReadable) => Readable = !makeNoLongerReadable;
    }

    internal sealed class Sprite : Object
    {
        internal Texture2D Texture { get; private set; } = null!;
        internal static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit,
            uint extrude, SpriteMeshType meshType)
        {
            var sprite = new Sprite { Texture = texture };
            Probe.Sprites.Add(sprite);
            return sprite;
        }
    }

    internal class ScriptableObject : Object
    {
        internal static T CreateInstance<T>() where T : ScriptableObject, new()
        {
            if (Probe.FailNextProfile)
            {
                Probe.FailNextProfile = false;
                throw new UnityException();
            }
            return new T();
        }
    }

    internal sealed class UnityException : Exception { }
}

namespace UnityEngine.UI
{
    using Probe = TopiaForge.ModManager.Tests.NativeEffectProbe;

    internal sealed class Image : Component
    {
        private Color current;
        private bool drawing = true;
        internal enum Type { Simple }
        internal Color color { get { Probe.Reads++; return current; } set { current = value; Probe.Writes++; } }
        internal bool enabled { get { Probe.Reads++; return drawing; } set { drawing = value; Probe.Writes++; } }
        internal bool raycastTarget { get; set; } = true;
        internal bool maskable { get; set; } = true;
        internal bool preserveAspect { get; set; } = true;
        internal Type type { get; set; }
        internal Sprite? sprite { get; set; }
    }
}

namespace TopiaForge.Mods.UnityUi
{
    internal static class TopiaForgeTheme
    {
        private static bool reduced;
        internal static event Action? Changed;
        internal static bool ReducedMotion
        {
            get => reduced;
            set
            {
                if (reduced == value) return;
                reduced = value;
                Changed?.Invoke();
            }
        }
    }

    internal static class TopiaForgeLayers
    {
        private static readonly TopiaForgeLayerBands Bands = TopiaForgeLayerBands.ForRuntime();
        internal static TopiaForgeLayerBand LastBand { get; private set; }
        internal static bool LastInteractive { get; private set; }
        internal static int Held { get; private set; }
        internal static GameObject CreateKitCanvas(string name, TopiaForgeLayerBand band, bool interactive, bool persistent)
        {
            LastBand = band;
            LastInteractive = interactive;
            var root = new GameObject(name, typeof(RectTransform));
            if (persistent) UnityEngine.Object.DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Bands.TryAllocateBand(band, out var order);
            canvas.sortingOrder = order;
            Held++;
            return root;
        }

        internal static void Release(GameObject root)
        {
            if (!Bands.TryRelease(root.GetComponent<Canvas>()!.sortingOrder))
                throw new InvalidOperationException("The viewer band was not held.");
            Held--;
        }
    }
}
