using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace TopiaForge
{
    [ScriptedImporter(1, "uidecor")]
    public sealed class UiDecorationFixtureImporter : ScriptedImporter
    {
        internal const string AtlasPath = "Assets/Decoration/Atlas.png";
        private const int MaxSpriteDefinitionBytes = 4 * 1024;

        public override void OnImportAsset(AssetImportContext context)
        {
            context.DependsOnArtifact(AtlasPath);
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            if (atlas == null)
                throw new InvalidDataException("The decoration atlas could not be imported.");

            var spec = JsonUtility.FromJson<UiDecorationSprite>(UiSmokeAssemblyFileIo.ReadStableUtf8(
                context.assetPath, MaxSpriteDefinitionBytes, "Decoration sprite definition"));
            var sprite = Sprite.Create(atlas, spec.Rect, new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, spec.slice.Vector, false);
            if (sprite == null)
                throw new InvalidDataException($"Could not import the decoration sprite {spec.assetName}.");
            sprite.name = spec.assetName;
            context.AddObjectToAsset(spec.assetName, sprite);
            context.SetMainObject(sprite);
        }
    }

    [Serializable]
    internal sealed class UiDecorationSprite
    {
        public string assetName = "";
        public int x;
        public int y;
        public int width;
        public int height;
        public UiDecorationSlice slice;

        internal Rect Rect => new Rect(x, y, width, height);
    }

    [Serializable]
    internal sealed class UiDecorationSlice
    {
        public int left;
        public int top;
        public int right;
        public int bottom;

        internal Vector4 Vector => new Vector4(left, bottom, right, top);
    }
}
