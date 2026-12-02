namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerNativeTests
    {
        private const string UnityBoundary = """
            using System;
            using System.Collections.Generic;
            using TopiaForge.Mods;

            namespace UnityEngine
            {
                internal readonly record struct Vector2(float x, float y) { internal static Vector2 zero => default; }
                internal readonly record struct Vector3(float x, float y, float z)
                {
                    internal float magnitude => MathF.Sqrt(x * x + y * y + z * z);
                    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
                    public static Vector3 operator /(Vector3 value, float divisor) => new(value.x / divisor, value.y / divisor, value.z / divisor);
                }
                internal readonly record struct Rect(float xMin, float yMin, float width, float height)
                {
                    internal float yMax => yMin + height;
                }
                internal readonly record struct Quaternion(float Degrees)
                {
                    internal static Quaternion Euler(float x, float y, float z) => new(z);
                }
                internal readonly record struct Color(float r, float g, float b, float a)
                {
                    public static implicit operator Color(Color32 byteColor) =>
                        new(byteColor.r / 255f, byteColor.g / 255f, byteColor.b / 255f, byteColor.a / 255f);
                }
                internal readonly record struct Color32(byte r, byte g, byte b, byte a);
                internal sealed record Sprite(UiGlyph Glyph);

                internal sealed class GameObject
                {
                    private readonly List<Component> components = new();
                    internal GameObject(string name)
                    {
                        Name = name;
                        transform = new RectTransform { gameObject = this };
                    }
                    internal string Name { get; }
                    internal RectTransform transform { get; }
                    internal bool activeSelf { get; private set; } = true;
                    internal bool activeInHierarchy => activeSelf && (transform.Parent?.gameObject.activeInHierarchy ?? true);
                    internal void SetActive(bool shown) => activeSelf = shown;
                    internal T AddComponent<T>() where T : Component =>
                        Attach((T)Activator.CreateInstance(typeof(T), nonPublic: true)!);
                    internal T Attach<T>(T component) where T : Component
                    { component.gameObject = this; components.Add(component); return component; }
                    internal T? GetComponent<T>() where T : Component
                    {
                        foreach (var component in components) if (component is T found) return found;
                        return null;
                    }
                    internal T? GetComponentInParent<T>() where T : Component
                    {
                        for (var current = this; current != null; current = current.transform.Parent?.gameObject)
                            if (current.GetComponent<T>() is { } found) return found;
                        return null;
                    }
                    internal GameObject Child(string name)
                    {
                        foreach (var child in transform.Children) if (child.Name == name) return child;
                        throw new InvalidOperationException("Missing marker paint '" + name + "'.");
                    }
                }

                internal class Component
                {
                    internal GameObject gameObject = null!;
                    internal RectTransform transform => gameObject.transform;
                    internal T? GetComponentInParent<T>() where T : Component => gameObject.GetComponentInParent<T>();
                }

                internal class Transform : Component
                {
                    internal Transform? Parent { get; private set; }
                    internal readonly List<GameObject> Children = new();
                    internal Vector3 position;
                    internal Vector3 right = new(1, 0, 0);
                    internal Vector3 up = new(0, 1, 0);
                    internal void SetParent(Transform? parent)
                    { Parent?.Children.Remove(gameObject); Parent = parent; parent?.Children.Add(gameObject); }
                    internal bool IsChildOf(Transform root)
                    {
                        for (Transform? current = this; current != null; current = current.Parent)
                            if (ReferenceEquals(current, root)) return true;
                        return false;
                    }
                    internal int GetSiblingIndex() => Parent?.Children.IndexOf(gameObject) ?? 0;
                    internal void SetSiblingIndex(int index)
                    {
                        var siblings = Parent!.Children;
                        siblings.Remove(gameObject);
                        siblings.Insert(index, gameObject);
                    }
                }
                internal sealed class RectTransform : Transform
                {
                    internal Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta;
                    internal Quaternion localRotation;
                }
                internal class MonoBehaviour : Component { }
                internal sealed class DefaultExecutionOrder : Attribute
                {
                    internal DefaultExecutionOrder(int order) { }
                }
                internal static class Time { internal static float unscaledDeltaTime = 0f; }
                internal static class Screen
                {
                    internal const int width = 1920, height = 1080;
                    internal static Rect safeArea = new(0, 0, width, height);
                }
                internal sealed class Canvas : Component
                {
                    internal float scaleFactor = 1;
                    internal Rect pixelRect = new(0, 0, Screen.width, Screen.height);
                }
                internal sealed class CanvasGroup : Component
                {
                    internal float alpha = 1;
                    internal bool interactable = true;
                    internal bool blocksRaycasts = true;
                }
                internal sealed class Camera : Component
                {
                    internal static Camera? main;
                    internal static Camera[] Available = Array.Empty<Camera>();
                    internal static int allCamerasCount => Available.Length;
                    internal static int GetAllCameras(Camera[] destination) { Available.CopyTo(destination, 0); return Available.Length; }
                    internal bool isActiveAndEnabled = true;
                    internal object? targetTexture;
                    internal int targetDisplay;
                    internal Rect pixelRect = new(0, 0, Screen.width, Screen.height);
                    internal float nearClipPlane = .1f;
                    internal Vector3 WorldToScreenPoint(Vector3 world)
                    {
                        var delta = world - transform.position;
                        var focal = pixelRect.height * .5f / MathF.Tan(MathF.PI / 6);
                        return new(pixelRect.xMin + pixelRect.width * .5f + delta.x * focal / delta.z,
                            pixelRect.yMin + pixelRect.height * .5f + delta.y * focal / delta.z, delta.z);
                    }
                }
                internal enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }
                internal sealed class Collider : Component { internal bool trigger; }
                internal readonly record struct RaycastHit(Collider? collider);
                internal static class Physics
                {
                    internal const int DefaultRaycastLayers = 1;
                    internal static Collider[] Fixtures = Array.Empty<Collider>();
                    internal static QueryTriggerInteraction ObservedTriggers;
                    internal static int Queries;
                    internal static int RaycastNonAlloc(Vector3 start, Vector3 direction, RaycastHit[] result,
                        float distance, int layers, QueryTriggerInteraction triggers)
                    {
                        Queries++;
                        ObservedTriggers = triggers;
                        var wrote = 0;
                        foreach (var fixture in Fixtures)
                        {
                            if (fixture.trigger && triggers == QueryTriggerInteraction.Ignore) continue;
                            result[wrote++] = new RaycastHit(fixture);
                            if (wrote == result.Length) break;
                        }
                        return wrote;
                    }
                }
            }

            namespace UnityEngine.SceneManagement
            {
                internal readonly struct Scene
                {
                    internal bool IsValid() => true;
                    internal bool isLoaded => SceneManager.Loaded;
                }
                internal static class SceneManager
                {
                    internal static bool Loaded = true;
                    internal static Scene GetActiveScene() => default;
                }
            }

            namespace UnityEngine.UI
            {
                internal class Graphic : Component
                {
                    internal bool raycastTarget = true;
                    internal bool enabled = true;
                    internal Color color;
                    internal RectTransform rectTransform => transform;
                }
                internal class Image : Graphic
                {
                    internal bool preserveAspect;
                    internal Sprite? sprite;
                }
            }
            namespace TMPro
            {
                internal enum TextAlignmentOptions { Left, Center }
                internal enum TextWrappingModes { NoWrap }
                internal enum FontStyles { Normal, Bold }
                internal readonly record struct FaceInfo(float pointSize, float ascentLine, float descentLine, float scale);
                internal sealed class TMP_FontAsset
                {
                    internal FaceInfo faceInfo = new(18, 14, -4, 1);
                }
                internal sealed class TMP_Text : UnityEngine.UI.Graphic
                {
                    internal static int Measures;
                    internal string text = string.Empty;
                    internal TMP_FontAsset? font;
                    internal float fontSize, characterSpacing;
                    internal FontStyles fontStyle;
                    internal TextWrappingModes textWrappingMode;
                    internal TextAlignmentOptions alignment;
                    internal bool richText = true, parseCtrlCharacters = true;
                    internal UnityEngine.Vector2 GetPreferredValues(string label, float width, float height)
                    {
                        Measures++;
                        return new(label.Length * fontSize * .5f, fontSize);
                    }
                }
            }

            namespace TopiaForge.ModManager
            {
                internal sealed class PlayerController : UnityEngine.MonoBehaviour { }
                internal sealed class PresenceAvatarIdentity : UnityEngine.MonoBehaviour { }
                internal static class UnityPhysicsBackend
                {
                    internal static Vec3 FromUnity(UnityEngine.Vector3 value) => new(value.x, value.y, value.z);
                }
            }
            """;
    }
}
