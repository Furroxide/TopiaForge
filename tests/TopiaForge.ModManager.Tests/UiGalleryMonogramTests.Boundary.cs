namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryMonogramTests
    {
        private const string NativeBoundary = """
            using System;
            using System.Linq;
            using System.Text.Json;
            using UnityEngine;
            using UnityEngine.UI;

            namespace UnityEngine
            {
                public static class Mathf
                {
                    public static float Abs(float value) => MathF.Abs(value);
                    public static float Min(float a, float b) => MathF.Min(a, b);
                    public static float Max(float a, float b) => MathF.Max(a, b);
                }
                public partial record struct Color
                {
                    public static Color operator *(Color first, Color second) => new(first.r * second.r, first.g * second.g, first.b * second.b, first.a * second.a);
                }
                public readonly partial record struct Vector2
                {
                    public static float Distance(Vector2 a, Vector2 b) => MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y));
                }
                public readonly record struct Vector3(float x, float y, float z = 0f)
                {
                    public static Vector3 zero => default;
                    public static Vector3 up => new(0, 1);
                }
                public readonly record struct Vector4(float x, float y, float z, float w) { public static Vector4 zero => default; }
                public readonly partial record struct Rect
                {
                    public float xMin => x; public float xMax => x + width;
                    public float yMin => y; public float yMax => y + height;
                }
                public sealed class Camera { }
                public partial class Behaviour { public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy; }
                public sealed partial class Canvas
                {
                    public Camera? worldCamera;
                    public float scaleFactor
                    {
                        get { var bounds = ((RectTransform)transform).Bounds(); return Screen.width / bounds.Width; }
                    }
                }
                public partial class Transform
                {
                    public Transform? parent => Parent;
                    public bool TryGetComponent<T>(out T component) where T : class { component = gameObject.GetComponent<T>()!; return component != null; }
                    public Transform? Find(string name) => Enumerable.Range(0, childCount).Select(GetChild).FirstOrDefault(child => child.gameObject.name == name);
                    public T? GetComponent<T>() where T : class => gameObject.GetComponent<T>();
                    public T? GetComponentInParent<T>() where T : class => gameObject.GetComponentInParent<T>(true);
                }
                public sealed partial class RectTransform
                {
                    public Vector3 TransformPoint(Vector3 point)
                    {
                        var box = Bounds();
                        var scale = gameObject.GetComponentInParent<Canvas>(true)?.scaleFactor ?? 1f;
                        return new Vector3((box.Left + pivot.x * box.Width + point.x) * scale,
                            Screen.height - (box.Top + (1f - pivot.y) * box.Height - point.y) * scale);
                    }
                    public void GetWorldCorners(Vector3[] corners)
                    {
                        var r = rect;
                        corners[0] = TransformPoint(new Vector3(r.xMin, r.yMin));
                        corners[1] = TransformPoint(new Vector3(r.xMin, r.yMax));
                        corners[2] = TransformPoint(new Vector3(r.xMax, r.yMax));
                        corners[3] = TransformPoint(new Vector3(r.xMax, r.yMin));
                    }
                }
                public static class RectTransformUtility { public static Vector2 WorldToScreenPoint(Camera? camera, Vector3 point) => new(point.x, point.y); }
                public sealed class CanvasRenderer
                {
                    public bool cull;
                    public Color Tint = Color.white;
                    public float InheritedAlpha = 1f;
                    public Color GetColor() => Tint;
                    public float GetInheritedAlpha() => InheritedAlpha;
                }
            }
            namespace UnityEngine.UI
            {
                public partial class Graphic { public CanvasRenderer canvasRenderer { get; } = new(); }
                public sealed partial class ScrollRect { public bool vertical; public RectTransform? viewport, content; }
                public sealed class RectMask2D : Behaviour { public Vector4 padding; }
            }
            namespace TMPro
            {
                public sealed partial class TMP_FontAsset
                {
                    public readonly partial record struct Face
                    {
                        public string familyName => "Headless heading";
                        public string styleName => "Regular";
                    }
                }
                public struct TMP_LineInfo { public float ascender, descender; }
                public struct TMP_CharacterInfo { public bool isVisible; public Vector3 bottomLeft, topRight; }
                public sealed class TMP_TextInfo
                {
                    public int lineCount, characterCount;
                    public TMP_LineInfo[] lineInfo = Array.Empty<TMP_LineInfo>();
                    public TMP_CharacterInfo[] characterInfo = Array.Empty<TMP_CharacterInfo>();
                }
                public partial class TMP_Text
                {
                    public TMP_TextInfo textInfo = new();
                    public bool HideGlyphQuads;
                    partial void UpdateMesh()
                    {
                        var face = font!.faceInfo;
                        var height = fontSize * (face.ascentLine - face.descentLine) * face.scale / face.pointSize;
                        var width = text.Length * fontSize * .5f;
                        textInfo.lineCount = 1;
                        textInfo.characterCount = text.Length;
                        textInfo.lineInfo = new[] { new TMP_LineInfo { ascender = height / 2f, descender = -height / 2f } };
                        textInfo.characterInfo = text.Select(_ => new TMP_CharacterInfo { isVisible = !HideGlyphQuads,
                            bottomLeft = new Vector3(-width/2f, -height/2f), topRight = new Vector3(width/2f, height/2f) }).ToArray();
                    }
                }
            }
            namespace TopiaForge.ModManager.Core
            {
                public static class JsonUtil
                {
                    public static string Last = "";
                    public static string Serialize(string value) => JsonSerializer.Serialize(value);
                    public static void SaveJsonObject(string path, string value) => Last = value;
                }
            }
            namespace TopiaForge.ModManager
            {
                internal static class Application { public static string version => "headless-contract"; }
            }
            """;
    }
}
