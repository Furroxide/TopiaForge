namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        private const string UnityBoundary = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using UnityEngine;

            namespace UnityEngine
            {
                internal record struct Vector2(float x, float y)
                {
                    internal static readonly Vector2 zero = new(0, 0);
                    internal static readonly Vector2 one = new(1, 1);
                }
                internal record struct Vector3(float x, float y, float z);
                internal static class Mathf
                {
                    internal static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);
                    internal static bool Approximately(float first, float second) => Math.Abs(first - second) < .0001f;
                }
                internal static class Time { internal static int frameCount; }

                internal class Component
                {
                    internal GameObject gameObject = null!;
                    internal RectTransform transform => gameObject.Rect;
                    internal T? GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
                }

                internal class Behaviour : Component
                {
                    internal bool enabled = true;
                    internal bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
                }
                internal sealed class Canvas : Behaviour { }

                internal class MonoBehaviour : Behaviour
                {
                    private Action? enable;
                    private Action? disable;
                    private Action? destroy;
                    internal void Wire()
                    {
                        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                        enable = GetType().GetMethod("OnEnable", flags)?.CreateDelegate<Action>(this);
                        disable = GetType().GetMethod("OnDisable", flags)?.CreateDelegate<Action>(this);
                        destroy = GetType().GetMethod("OnDestroy", flags)?.CreateDelegate<Action>(this);
                    }
                    internal void Visibility(bool value) { if (value) enable?.Invoke(); else disable?.Invoke(); }
                    internal void Destroy() => destroy?.Invoke();
                }

                internal class Transform
                {
                    internal Transform(GameObject owner) { gameObject = owner; }
                    internal readonly GameObject gameObject;
                    internal Transform? parent;
                    internal readonly List<Transform> Children = new();
                    internal int childCount => Children.Count;
                    internal string name => gameObject.Name;
                    internal Transform GetChild(int index) => Children[index];
                    internal T? GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
                    internal bool IsChildOf(Transform candidate)
                    {
                        for (Transform? item = this; item != null; item = item.parent)
                            if (ReferenceEquals(item, candidate)) return true;
                        return false;
                    }
                    internal bool TryGetComponent<T>(out T value) where T : Component
                    {
                        value = gameObject.GetComponent<T>()!;
                        return value != null;
                    }
                    internal int GetSiblingIndex() => parent?.Children.IndexOf(this) ?? 0;
                    internal void SetSiblingIndex(int index)
                    {
                        if (parent == null) return;
                        parent.Children.Remove(this);
                        parent.Children.Insert(index, this);
                    }
                    internal void SetAsFirstSibling() => SetSiblingIndex(0);
                    internal void SetParent(Transform value, bool keepWorldPosition)
                    {
                        var shown = gameObject.activeInHierarchy;
                        parent?.Children.Remove(this);
                        parent = value;
                        value.Children.Add(this);
                        if (shown != gameObject.activeInHierarchy) gameObject.NotifyVisibility();
                    }
                }

                internal sealed class RectTransform(GameObject owner) : Transform(owner)
                {
                    internal Vector2 anchoredPosition;
                    internal Vector2 sizeDelta;
                    internal Vector2 anchorMin;
                    internal Vector2 anchorMax;
                    internal Vector2 pivot;
                    internal Vector2 offsetMin;
                    internal Vector2 offsetMax;
                    internal Vector3 localScale = new(1, 1, 1);
                }

                internal sealed class GameObject
                {
                    private readonly List<Component> components = new();
                    internal GameObject(string name) { Name = name; Rect = new(this); }
                    internal string Name { get; }
                    internal string name => Name;
                    internal RectTransform Rect { get; }
                    internal GameObject Part(string name) => Rect.Children.Single(item => item.gameObject.Name == name).gameObject;
                    internal bool activeSelf { get; private set; } = true;
                    internal bool activeInHierarchy => activeSelf && (Rect.parent?.gameObject.activeInHierarchy ?? true);
                    internal bool Destroyed { get; private set; }

                    internal void SetActive(bool value)
                    {
                        var wasActive = activeInHierarchy;
                        activeSelf = value;
                        if (wasActive != activeInHierarchy) NotifyVisibility();
                    }
                    internal void NotifyVisibility()
                    {
                        for (var index = 0; index < components.Count; index++)
                            if (components[index] is MonoBehaviour { enabled: true } component)
                                component.Visibility(activeInHierarchy);
                        for (var index = 0; index < Rect.Children.Count; index++)
                            if (Rect.Children[index].gameObject.activeSelf) Rect.Children[index].gameObject.NotifyVisibility();
                    }
                    internal T AddComponent<T>() where T : Component
                    {
                        var result = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
                        result.gameObject = this;
                        components.Add(result);
                        if (result is MonoBehaviour behaviour)
                        {
                            behaviour.Wire();
                            if (activeInHierarchy) behaviour.Visibility(true);
                        }
                        return result;
                    }
                    internal T? GetComponent<T>() where T : Component
                    {
                        foreach (var item in components) if (item is T match) return match;
                        return null;
                    }
                    internal T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
                    {
                        var found = new List<T>();
                        Visit(this);
                        return found.ToArray();
                        void Visit(GameObject value)
                        {
                            if (!includeInactive && !value.activeInHierarchy) return;
                            foreach (var item in value.components) if (item is T match) found.Add(match);
                            foreach (var child in value.Rect.Children) Visit(child.gameObject);
                        }
                    }
                    internal T? GetComponentInChildren<T>(bool includeInactive) where T : Component =>
                        GetComponentsInChildren<T>(includeInactive).FirstOrDefault();
                    internal void Destroy()
                    {
                        if (Destroyed) return;
                        SetActive(false);
                        Destroyed = true;
                        while (Rect.Children.Count != 0) Rect.Children[^1].gameObject.Destroy();
                        Rect.parent?.Children.Remove(Rect);
                        foreach (var component in components)
                            if (component is MonoBehaviour behaviour) behaviour.Destroy();
                    }
                }
                internal sealed class CanvasGroup : Behaviour
                {
                    internal float alpha = 1f;
                    internal bool interactable = true;
                    internal bool blocksRaycasts = true;
                    internal bool ignoreParentGroups;
                }
            }

            namespace UnityEngine.EventSystems { internal interface IEventSystemHandler { } }

            namespace UnityEngine.UI
            {
                internal sealed class RectMask2D : Behaviour { }
                internal sealed class GraphicRaycaster : Behaviour { }
                internal sealed class Graphic : MonoBehaviour { internal bool raycastTarget = true; }
                internal sealed class Selectable : MonoBehaviour, UnityEngine.EventSystems.IEventSystemHandler { }
            }

            namespace TMPro
            {
                internal sealed class TMP_Text : MonoBehaviour
                {
                    internal string text = "";
                    internal RectTransform rectTransform => transform;
                    internal int maxVisibleCharacters = int.MaxValue;
                    internal Info textInfo = new(Array.Empty<Character>());
                    internal void ForceMeshUpdate(bool ignoreActiveState) { }
                    internal sealed class Info(Character[] value)
                    {
                        internal int characterCount => value.Length;
                        internal Character[] characterInfo => value;
                    }
                    internal record struct Character(int index);
                }
            }
            """;
    }
}
