using System;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Paints only the decoration over a component's existing fill.</summary>
    internal sealed class TopiaForgeDecorationGraphic : MaskableGraphic
    {
        private Sprite? sprite;
        private Texture? atlas;
        private UiThemeDecoration? artwork;
        private Vector4 uv;

        public override Texture mainTexture => atlas ?? base.mainTexture;
        internal UiThemeDecoration? Artwork => artwork;
        internal const int MaximumPaintRegions = 4;

        // The recorder reads the same local strips as the mesh without rebuilding the mesh.
        internal int ReadPaintRegions(Span<Rect> regions)
        {
            var bounds = rectTransform.rect;
            if (artwork == null || atlas == null || bounds.width <= 0f || bounds.height <= 0f) return 0;
            switch (artwork.Mode)
            {
                case UiThemeDecorationMode.Frame when artwork.Image.Slice is { } borders:
                    var middle = bounds.height - borders.Top - borders.Bottom;
                    var count = AddPaintRegion(regions, 0, bounds, new Rect(0f, 0f, bounds.width, borders.Top));
                    count = AddPaintRegion(regions, count, bounds,
                        new Rect(0f, bounds.height - borders.Bottom, bounds.width, borders.Bottom));
                    count = AddPaintRegion(regions, count, bounds, new Rect(0f, borders.Top, borders.Left, middle));
                    return AddPaintRegion(regions, count, bounds,
                        new Rect(bounds.width - borders.Right, borders.Top, borders.Right, middle));
                case UiThemeDecorationMode.Band when artwork.Edge is { } edge:
                    return AddPaintRegion(regions, 0, bounds, BandArea(bounds.width, bounds.height, edge, artwork.Thickness));
                case UiThemeDecorationMode.Background when artwork.Opacity * byte.MaxValue >= 1f:
                    regions[0] = bounds;
                    return 1;
                default:
                    return 0;
            }
        }

        private static int AddPaintRegion(Span<Rect> regions, int index, Rect bounds, Rect area)
        {
            if (area.width > 0f && area.height > 0f)
                regions[index++] = new Rect(bounds.xMin + area.xMin, bounds.yMax - area.yMax, area.width, area.height);
            return index;
        }

        private static Rect BandArea(float width, float height, UiThemeDecorationEdge edge, float thickness)
        {
            if (edge is UiThemeDecorationEdge.Top or UiThemeDecorationEdge.Bottom)
            {
                var depth = Math.Min(thickness, height);
                return new Rect(0f, edge == UiThemeDecorationEdge.Top ? 0f : height - depth, width, depth);
            }

            var breadth = Math.Min(thickness, width);
            return new Rect(edge == UiThemeDecorationEdge.Left ? 0f : width - breadth, 0f, breadth, height);
        }

        internal void SetArtwork(Sprite source, UiThemeDecoration decoration, Color tint)
        {
            if (!ReferenceEquals(sprite, source))
            {
                sprite = source;
                atlas = source.texture;
                uv = DataUtility.GetOuterUV(source);
                SetMaterialDirty();
                SetVerticesDirty();
            }
            if (!ReferenceEquals(artwork, decoration))
            {
                artwork = decoration;
                SetVerticesDirty();
            }

            tint.a = decoration.Mode == UiThemeDecorationMode.Background ? decoration.Opacity : 1f;
            color = tint;
        }

        internal void ClearArtwork()
        {
            if (ReferenceEquals(sprite, null)) return;
            sprite = null;
            atlas = null;
            artwork = null;
            SetMaterialDirty();
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (artwork == null || atlas == null) return;

            var bounds = rectTransform.rect;
            if (bounds.width <= 0f || bounds.height <= 0f) return;
            var ink = (Color32)color;
            if (artwork.Mode == UiThemeDecorationMode.Background)
                ink.a = (byte)Math.Floor(artwork.Opacity * byte.MaxValue);
            var painter = new DecorationMesh(mesh, bounds, uv, atlas.width, atlas.height, ink);
            if (artwork.Mode == UiThemeDecorationMode.Frame && artwork.Image.Slice is { } slice)
            {
                painter.Frame(slice, artwork.Image.PixelWidth!.Value, artwork.Image.PixelHeight!.Value);
                return;
            }

            var width = artwork.Image.PixelWidth!.Value;
            var height = artwork.Image.PixelHeight!.Value;
            if (artwork.Mode == UiThemeDecorationMode.Band && artwork.Edge is { } edge)
                painter.Band(edge, artwork.Thickness, (float)width / height);
            else if (artwork.Mode == UiThemeDecorationMode.Background)
                painter.Background(width, height);
        }

        private readonly struct DecorationMesh
        {
            // Keep one Graphic's mesh well below the vertex/index limit even with a 1 px sprite on a large surface.
            private const int TileAxisLimit = 64;
            private readonly VertexHelper mesh;
            private readonly Rect bounds;
            private readonly Color32 ink;
            private readonly AtlasAxis u;
            private readonly AtlasAxis v;

            internal DecorationMesh(VertexHelper mesh, Rect bounds, Vector4 uv, int atlasWidth, int atlasHeight, Color32 ink)
            {
                this.mesh = mesh;
                this.bounds = bounds;
                this.ink = ink;
                u = new AtlasAxis(uv.x, uv.z, atlasWidth);
                v = new AtlasAxis(uv.y, uv.w, atlasHeight);
            }

            internal void Frame(UiThemeSlice slice, float sourceWidth, float sourceHeight)
            {
                Span<float> x = stackalloc float[] { 0f, slice.Left, bounds.width - slice.Right, bounds.width };
                Span<float> y = stackalloc float[] { 0f, slice.Top, bounds.height - slice.Bottom, bounds.height };
                Span<float> sourceX = stackalloc float[] { 0f, slice.Left / sourceWidth, 1f - slice.Right / sourceWidth, 1f };
                Span<float> sourceY = stackalloc float[] { 0f, slice.Top / sourceHeight, 1f - slice.Bottom / sourceHeight, 1f };
                for (var row = 0; row < 3; row++)
                    for (var column = 0; column < 3; column++)
                    {
                        if (row == 1 && column == 1) continue;
                        Quad(x[column], y[row], x[column + 1], y[row + 1],
                            sourceX[column], sourceY[row], sourceX[column + 1], sourceY[row + 1]);
                    }
            }

            internal void Band(UiThemeDecorationEdge edge, float thickness, float aspect)
            {
                var area = BandArea(bounds.width, bounds.height, edge, thickness);
                var horizontal = edge is UiThemeDecorationEdge.Top or UiThemeDecorationEdge.Bottom;
                Tiles(area.xMin, area.yMin, area.width, area.height,
                    horizontal ? area.height * aspect : area.width, horizontal ? area.height : area.width / aspect);
            }

            internal void Background(float tileWidth, float tileHeight)
            {
                var grow = Math.Max(1f, Math.Max(bounds.width / (TileAxisLimit * tileWidth), bounds.height / (TileAxisLimit * tileHeight)));
                Tiles(0f, 0f, bounds.width, bounds.height, tileWidth * grow, tileHeight * grow);
            }

            private void Tiles(float x, float y, float width, float height, float tileWidth, float tileHeight)
            {
                tileWidth = Math.Max(tileWidth, width / TileAxisLimit);
                tileHeight = Math.Max(tileHeight, height / TileAxisLimit);
                var columns = Math.Min(TileAxisLimit, (int)Math.Ceiling(width / tileWidth));
                var rows = Math.Min(TileAxisLimit, (int)Math.Ceiling(height / tileHeight));
                for (var row = 0; row < rows; row++)
                {
                    var top = row * tileHeight;
                    var bottom = row == rows - 1 ? height : Math.Min(height, top + tileHeight);
                    for (var column = 0; column < columns; column++)
                    {
                        var left = column * tileWidth;
                        var right = column == columns - 1 ? width : Math.Min(width, left + tileWidth);
                        Quad(x + left, y + top, x + right, y + bottom, 0f, 0f,
                            Math.Min(1f, (right - left) / tileWidth), Math.Min(1f, (bottom - top) / tileHeight));
                    }
                }
            }

            private void Quad(float left, float top, float right, float bottom, float s0, float t0, float s1, float t1)
            {
                if (right <= left || bottom <= top) return;
                var start = mesh.currentVertCount;
                var u0 = u.Sample(s0);
                var u1 = u.Sample(s1);
                var v0 = v.Sample(1f - t0);
                var v1 = v.Sample(1f - t1);
                mesh.AddVert(new Vector2(bounds.xMin + left, bounds.yMax - bottom), ink, new Vector2(u0, v1));
                mesh.AddVert(new Vector2(bounds.xMin + left, bounds.yMax - top), ink, new Vector2(u0, v0));
                mesh.AddVert(new Vector2(bounds.xMin + right, bounds.yMax - top), ink, new Vector2(u1, v0));
                mesh.AddVert(new Vector2(bounds.xMin + right, bounds.yMax - bottom), ink, new Vector2(u1, v1));
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start + 2, start + 3, start);
            }
        }

        private readonly struct AtlasAxis
        {
            private readonly float start;
            private readonly float length;
            private readonly float firstTexel;
            private readonly float lastTexel;

            internal AtlasAxis(float start, float end, int textureSize)
            {
                this.start = start;
                length = end - start;
                var halfTexel = Math.Min(0.5f / textureSize, Math.Abs(length) * 0.5f);
                firstTexel = Math.Min(start, end) + halfTexel;
                lastTexel = Math.Max(start, end) - halfTexel;
            }

            // Bilinear sampling at a sprite edge must stay within its own atlas texels.
            internal float Sample(float at) => Mathf.Clamp(start + length * at, firstTexel, lastTexel);
        }
    }
}
