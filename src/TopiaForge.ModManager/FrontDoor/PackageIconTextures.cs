using System;
using System.Collections.Generic;
using TopiaForge.ModManager.Core;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Textures live with the menu coordinator, across scene rebuilds, and never enter the package API.</summary>
    internal sealed class PackageIconTextures : IDisposable
    {
        private readonly Func<string, (string Root, string? Icon)?> locate;
        private readonly Action<string> warn;
        private readonly Dictionary<string, Texture2D?> textures = new Dictionary<string, Texture2D?>(StringComparer.OrdinalIgnoreCase);
        private bool disposed;

        internal PackageIconTextures(Func<string, (string Root, string? Icon)?> locate, Action<string> warn)
        { this.locate = locate; this.warn = warn; }

        internal Texture2D? Get(string packageId)
        {
            if (disposed || string.IsNullOrEmpty(packageId)) return null;
            if (textures.TryGetValue(packageId, out var cached)) return cached;
            textures[packageId] = null;
            Texture2D? texture = null;
            try
            {
                var source = locate(packageId);
                if (!source.HasValue) return null;
                var read = PackageIconFile.Read(source.Value.Root, source.Value.Icon);
                if (read.Bytes == null)
                {
                    if (read.Problem != null) Warn(packageId, read.Problem);
                    return null;
                }
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.name = "TopiaForge package icon";
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                texture.hideFlags = HideFlags.DontSave;
                if (!ImageConversion.LoadImage(texture, read.Bytes, markNonReadable: true)
                    || texture.width != read.Side || texture.height != read.Side)
                {
                    UnityEngine.Object.Destroy(texture);
                    Warn(packageId, "The icon could not be decoded.");
                    return null;
                }
                textures[packageId] = texture;
                return texture;
            }
            catch (Exception)
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
                Warn(packageId, "The icon could not be decoded.");
                return null;
            }
        }

        private void Warn(string id, string problem)
        {
            try { warn("Package icon for " + id + " not shown: " + problem); }
            catch (Exception) { } // A diagnostic must never take down the menu.
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var texture in textures.Values)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            textures.Clear();
        }
    }
}
