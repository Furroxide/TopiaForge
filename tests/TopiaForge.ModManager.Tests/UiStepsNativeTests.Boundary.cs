namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiStepsNativeTests
    {
        private const string Boundary = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine;
            using UnityEngine.UI;

            namespace UnityEngine
            {
                internal readonly record struct Color32(byte R, byte G, byte B, byte A);
                internal readonly record struct Color(byte R, byte G, byte B, byte A)
                {
                    public static implicit operator Color(Color32 color) => new(color.R, color.G, color.B, color.A);
                    internal UiThemeColor Kit => new(R, G, B);
                }
                internal record struct Vector2(float x, float y);
                internal record struct Vector3(float x, float y, float z = 0f);
                internal record struct Rect(float xMin);
                internal static class Time { internal static double unscaledTimeAsDouble; }

                internal sealed class RectTransform
                {
                    internal UiLayoutRect Bounds;
                    internal Rect rect => new(0f);
                }

                internal sealed class GameObject
                {
                    private readonly List<Component> components = new();
                    internal GameObject(string name) => Name = name;
                    internal string Name { get; }
                    internal RectTransform Rect { get; } = new();
                    internal List<GameObject> Children { get; } = new();
                    internal GameObject Child(string name)
                    {
                        var child = new GameObject(name);
                        Children.Add(child);
                        return child;
                    }

                    internal T AddComponent<T>() where T : Component
                    {
                        var component = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
                        component.Owner = this;
                        components.Add(component);
                        if (component is MonoBehaviour behaviour) behaviour.Connect();
                        return component;
                    }

                    internal GameObject Part(string name) => Children.Single(child => child.Name == name);
                    internal T Observe<T>() where T : Component => components.OfType<T>().Single();
                }

                internal class Component
                {
                    internal GameObject Owner = null!;
                    internal RectTransform rectTransform => Owner.Rect;
                }

                internal class MonoBehaviour : Component
                {
                    private Action? update;
                    private Action? destroy;
                    internal void Connect()
                    {
                        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                        update = GetType().GetMethod("Update", flags)?.CreateDelegate<Action>(this);
                        destroy = GetType().GetMethod("OnDestroy", flags)?.CreateDelegate<Action>(this);
                    }
                    internal void Pump() => update?.Invoke();
                    internal void Destroy() => destroy?.Invoke();
                }
            }

            namespace UnityEngine.UI
            {
                internal class Graphic : Component
                {
                    private bool shown = true;
                    internal int VisibilityWrites { get; private set; }
                    internal bool enabled { get => shown; set { shown = value; VisibilityWrites++; } }
                    internal bool raycastTarget;
                    internal Color color;
                }
                internal class Image : Graphic { internal UiGlyph? sprite; }
            }

            namespace TMPro
            {
                internal enum TextWrappingModes { Normal, NoWrap }
                internal enum TextAlignmentOptions { TopLeft, Center }
                internal sealed class TMP_FontAsset { }
                internal struct TMP_CharacterInfo
                {
                    internal bool isVisible;
                    internal int vertexIndex, materialReferenceIndex;
                    internal Vector3 bottomLeft, bottomRight, topLeft, topRight;
                    internal float origin, xAdvance;
                }
                internal struct TMP_MeshInfo { internal Vector3[] vertices; }
                internal sealed class TMP_TextInfo
                {
                    internal int characterCount;
                    internal readonly TMP_CharacterInfo[] characterInfo = new TMP_CharacterInfo[UiCountdownFormatting.MaximumLength];
                    internal readonly TMP_MeshInfo[] meshInfo = { new TMP_MeshInfo { vertices = new Vector3[4 * UiCountdownFormatting.MaximumLength] } };
                }
                internal sealed class TMP_Text : Graphic
                {
                    private readonly char[] buffer = new char[UiCountdownFormatting.MaximumLength];
                    private int length;
                    internal string text = string.Empty;
                    internal bool richText, parseCtrlCharacters;
                    internal TextWrappingModes textWrappingMode;
                    internal TextAlignmentOptions alignment;
                    internal TMP_FontAsset? font;
                    internal float fontSize = 18f, characterSpacing;
                    internal TopiaForgeTextStyle Role;
                    internal Action<TMP_TextInfo>? OnPreRenderText;
                    internal TMP_TextInfo Mesh { get; } = new();
                    internal int DigitWrites { get; private set; }
                    internal string Digits => new string(buffer, 0, length);

                    internal Vector2 GetPreferredValues(string value, float width = float.PositiveInfinity, float height = 0)
                    {
                        if (value.Length == 0) return default;
                        var advance = 0f;
                        var widest = 0f;
                        foreach (var character in value)
                        {
                            var cell = Advance(character);
                            advance += cell;
                            widest = Math.Max(widest, cell);
                        }
                        if (textWrappingMode == TextWrappingModes.NoWrap || advance <= width || width < widest)
                            return new Vector2(advance, fontSize);
                        return new Vector2(width, MathF.Ceiling(advance / width) * fontSize);
                    }

                    internal void SetCharArray(char[] data, int start, int count)
                    {
                        data.AsSpan(start, count).CopyTo(buffer);
                        length = count;
                        DigitWrites++;
                    }

                    private float Advance(char value) => (value is '1' or ':' ? 0.3f : 0.55f) * fontSize;
                    internal void ForceMeshUpdate(bool ignoreActiveState = false) => Render();
                    internal void Render()
                    {
                        Mesh.characterCount = length;
                        var cursor = 0f;
                        for (var index = 0; index < length; index++)
                        {
                            var width = Advance(buffer[index]);
                            var vertex = index * 4;
                            var character = new TMP_CharacterInfo { isVisible = true, vertexIndex = vertex,
                                origin = cursor, xAdvance = cursor + width,
                                bottomLeft = new Vector3(cursor, 0), topLeft = new Vector3(cursor, fontSize),
                                topRight = new Vector3(cursor + width, fontSize), bottomRight = new Vector3(cursor + width, 0) };
                            Mesh.characterInfo[index] = character;
                            var vertices = Mesh.meshInfo[0].vertices;
                            vertices[vertex] = character.bottomLeft;
                            vertices[vertex + 1] = character.topLeft;
                            vertices[vertex + 2] = character.topRight;
                            vertices[vertex + 3] = character.bottomRight;
                            cursor += width;
                        }
                        OnPreRenderText?.Invoke(Mesh);
                    }
                }
            }

            namespace TopiaForge.Mods.UnityUi
            {
                internal enum TopiaForgeTextStyle { Label, Caption, Mono }

                internal sealed class TopiaForgeResolvedTheme(UiThemeDescriptor descriptor, bool high)
                {
                    internal UiThemeDescriptor Descriptor { get; } = descriptor;
                    internal bool HighContrast { get; } = high;
                    internal Color Shadow => new(0, 0, 0, 128);
                }

                internal sealed class UiHost(float scale)
                {
                    internal float EffectiveUiScale { get; } = scale;
                    internal float EffectiveMotion { get; set; } = 1f;
                }

                internal sealed class TopiaForgeContainer(UiHost host, GameObject root)
                {
                    internal UiHost Host { get; } = host;
                    internal GameObject Go { get; } = root;
                    internal RectTransform Rect => Go.Rect;
                    internal TopiaForgeContainer CreateChild(string name) => new(Host, Go.Child(name));
                    internal GameObject CreateChildGameObject(string name) => Go.Child(name);
                }

                internal static class TopiaForgeAnchors
                {
                    internal static void Place(RectTransform rect, float x, float y, float width, float height) =>
                        rect.Bounds = new UiLayoutRect(x, y, width, height);
                }

                internal sealed class TopiaForgeRoundedImage : Image
                {
                    internal float Radius { get; private set; }
                    internal float Stroke { get; private set; }
                    internal void SetShape(float? radius, float stroke = 0f)
                    {
                        Radius = radius ?? 0f;
                        Stroke = stroke;
                    }
                }
                internal static class TopiaForgeSprites { internal static UiGlyph Glyph(UiGlyph glyph) => glyph; }
                internal static class TopiaForgeTmp { internal static TMP_Text Create(GameObject go) => go.AddComponent<TMP_Text>(); }
                internal static class TopiaForgeTokens
                {
                    internal const float ScrollGutter = 12f;

                    internal static int SizeOf(TopiaForgeTextStyle style) => style switch
                    {
                        TopiaForgeTextStyle.Mono => 18,
                        TopiaForgeTextStyle.Caption => 18,
                        _ => 18,
                    };
                }
                internal static class TopiaForgeFonts
                {
                    private static readonly TMP_FontAsset Font = new();
                    internal static TMP_FontAsset For(TopiaForgeTextStyle style) => Font;
                }

                internal static class TopiaForgeTypography
                {
                    internal static void ApplyControlText(TMP_Text text, TopiaForgeResolvedTheme theme,
                        TopiaForgeTextStyle style, float scale)
                    {
                        var role = style switch
                        {
                            TopiaForgeTextStyle.Label => UiTextStyle.Label,
                            TopiaForgeTextStyle.Caption => UiTextStyle.Caption,
                            _ => UiTextStyle.Mono,
                        };
                        text.Role = style;
                        text.font = TopiaForgeFonts.For(style);
                        text.fontSize = theme.Descriptor.GetText(role).ReferenceSize * (float)UiStepsLayout.GeometryScale(scale);
                    }
                }
            }
            """;
    }
}
