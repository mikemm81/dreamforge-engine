// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using DreamForge.Formats;
using UnityEngine;

namespace DreamForge.World
{
    /// <summary>
    /// Decodes RES4 textures on demand into in-memory Texture2Ds (point filtered, sRGB, no mipmaps) and
    /// one material per texture. Nothing is saved: everything is HideFlags.DontSave and destroyed with the cache.
    /// Keys: RES4 entry index, <see cref="White"/> (untextured), or <see cref="LevelTextures.Placeholder"/>.
    /// </summary>
    public sealed class LevelTextureCache : IDisposable
    {
        public const int White = -1;

        readonly ResFile res;
        readonly Palette palette;
        readonly Material baseMaterial;
        readonly Dictionary<int, Texture2D> textures = new Dictionary<int, Texture2D>();
        readonly Dictionary<int, Material> materials = new Dictionary<int, Material>();
        readonly HashSet<int> stubs = new HashSet<int>();
        readonly bool spriteCanvas;

        /// <param name="res4">RES4; may be null when only White is needed (debug colours).</param>
        /// <param name="spriteCanvas">
        /// True for sprites (RES3): a column shape keeps its own canvas (NPCs are 104 texels wide) instead of
        /// being cut to the 64 x 192 of a masked wall.
        /// </param>
        public LevelTextureCache(ResFile res4, Palette palette, Material baseMaterial, bool spriteCanvas = false)
        {
            this.spriteCanvas = spriteCanvas;
            res = res4;
            this.palette = palette;
            this.baseMaterial = baseMaterial;
        }

        /// <summary>
        /// HD override folder for these entries (docs/hd-textures.md), e.g. "...\menzo_hd\RES4", or null. When a
        /// file "&lt;entry&gt;.png" is there, it is used instead of the decoded original, with bilinear filtering and
        /// mipmaps. Its size is free; the same UVs map it onto the same face. Entries without a file stay original.
        /// </summary>
        public string OverrideFolder { get; set; }

        /// <summary>Entries loaded from the override folder so far.</summary>
        public System.Collections.Generic.HashSet<int> Overridden { get; } = new System.Collections.Generic.HashSet<int>();

        /// <summary>Path of the override file for <paramref name="key"/> (whether or not it exists), or null.</summary>
        public string OverridePath(int key) =>
            string.IsNullOrEmpty(OverrideFolder) || key < 0 ? null : System.IO.Path.Combine(OverrideFolder, key + ".png");

        Texture2D LoadOverride(int key)
        {
            string path = OverridePath(key);
            if (path == null || !System.IO.File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = $"{(spriteCanvas ? "RES3" : "RES4")} entry {key} (HD override)", filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave,
            };
            if (!t.LoadImage(System.IO.File.ReadAllBytes(path), markNonReadable: false))
            {
                Warnings.Add($"HD override {path} could not be read; using the original");
                UnityEngine.Object.Destroy(t);
                return null;
            }
            t.wrapMode = TextureWrapMode.Clamp;
            Overridden.Add(key);
            return t;
        }

        /// <summary>The original texture of <paramref name="key"/> as PNG (the override is ignored), for exporting.</summary>
        public byte[] OriginalPng(int key) => ImageConversion.EncodeToPNG(Original(key));

        /// <summary>Problems met while decoding (e.g. a shape whose canvas is not 64 x 192).</summary>
        public System.Collections.Generic.List<string> Warnings { get; } = new System.Collections.Generic.List<string>();

        /// <summary>True when the key is a column shape drawn as a masked (cut-out) wall.</summary>
        public bool IsMasked(int key) =>
            key >= 0 && res != null && key < res.Entries.Count &&
            res.Entries[key].Kind == ResEntryKind.Eh && res.Entries[key].Type == 6;

        public Material Material(int key)
        {
            if (materials.TryGetValue(key, out var m)) return m;
            m = new Material(baseMaterial) { name = $"Level texture {key}", hideFlags = HideFlags.DontSave };
            m.mainTexture = key == White ? Texture2D.whiteTexture : Texture(key);
            if (IsMasked(key))
            {
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_AlphaClip", 1f);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            materials[key] = m;
            return m;
        }

        /// <summary>
        /// The texture drawn for <paramref name="key"/>: the HD override when there is one, otherwise the decoded
        /// original. The original is always decoded too: sizes, stubs and drawn widths come from it, so an HD
        /// file of any size changes only the detail, never a sprite's size or collision.
        /// </summary>
        public Texture2D Texture(int key)
        {
            if (textures.TryGetValue(key, out var t)) return t;
            t = Decode(key);
            var hd = LoadOverride(key);
            if (hd != null) { originals[key] = t; textures[key] = hd; return hd; }
            textures[key] = t;
            return t;
        }

        readonly Dictionary<int, Texture2D> originals = new Dictionary<int, Texture2D>();

        /// <summary>The decoded original of <paramref name="key"/> (also when an override is drawn).</summary>
        public Texture2D Original(int key)
        {
            var t = Texture(key);
            return originals.TryGetValue(key, out var o) ? o : t;
        }

        Texture2D Decode(int key)
        {
            Texture2D t;
            if (key == LevelTextures.Placeholder || res == null || palette == null)
                t = Make(2, 2, new byte[] { 255, 0, 255, 255, 40, 0, 40, 255, 40, 0, 40, 255, 255, 0, 255, 255 }, "placeholder");
            else if (IsMasked(key) && spriteCanvas)
            {
                byte[] rgba = SpriteRgba(key, out int w, out int h);
                t = Make(w, h, rgba, $"RES3 entry {key} (sprite)");
            }
            else if (IsMasked(key))
                t = Make(WallTexture.WallWidth, WallTexture.WallHeight, MaskedWallRgba(key), $"RES4 entry {key} (masked)");
            else
            {
                var img = WallTexture.Decode(res, res.Entries[key]).Image;
                t = Make(img.Width, img.Height, img.ToRgba(palette), $"RES4 entry {key}");
            }
            return t;
        }

        /// <summary>True when the key is a column shape with drawn pixels (not an empty stub). Decodes it.</summary>
        public bool IsDrawn(int key)
        {
            if (!IsMasked(key)) return false;
            Texture(key);
            return !stubs.Contains(key);
        }

        /// <summary>Texture size in texels (decodes the entry).</summary>
        public Vector2Int Size(int key)
        {
            var t = Original(key);
            return new Vector2Int(t.width, t.height);
        }

        /// <summary>Width in texels from the first to the last column with a drawn pixel (0 for a stub).</summary>
        public int DrawnWidth(int key)
        {
            if (drawnWidths.TryGetValue(key, out int w)) return w;
            w = 0;
            if (IsDrawn(key))
            {
                var t = Original(key);
                var px = t.GetPixels32();
                int min = int.MaxValue, max = -1;
                for (int y = 0; y < t.height; y++)
                    for (int x = 0; x < t.width; x++)
                        if (px[y * t.width + x].a != 0) { if (x < min) min = x; if (x > max) max = x; }
                w = max >= min ? max - min + 1 : 0;
            }
            drawnWidths[key] = w;
            return w;
        }

        readonly System.Collections.Generic.Dictionary<int, int> drawnWidths = new System.Collections.Generic.Dictionary<int, int>();

        /// <summary>A column shape on its own canvas (at least 192 rows), top row first.</summary>
        byte[] SpriteRgba(int key, out int w, out int h)
        {
            var e = res.Entries[key];
            var r = ResCompression.Decode(res.ReadPayload(e), e.Compression, (int)e.DecodedSize, out byte[] data);
            if (!r.Ok) throw new System.IO.InvalidDataException($"entry {key}: {r.Message}");
            if (ColumnShape.IsStub(data)) { stubs.Add(key); w = h = 1; return new byte[4]; }
            var s = ColumnShape.Decode(data);
            w = s.Width;
            h = s.Height;
            return s.ToRgba(palette);
        }

        /// <summary>
        /// A column shape as a 64 x 192 wall image with alpha: the shape's canvas from its top-left corner,
        /// which shares the walls' 192-row space. Pixels outside the canvas are transparent.
        /// </summary>
        byte[] MaskedWallRgba(int key)
        {
            var e = res.Entries[key];
            var r = ResCompression.Decode(res.ReadPayload(e), e.Compression, (int)e.DecodedSize, out byte[] data);
            if (!r.Ok) throw new System.IO.InvalidDataException($"entry {key}: {r.Message}");
            const int w = WallTexture.WallWidth, h = WallTexture.WallHeight;
            var o = new byte[w * h * 4];
            if (ColumnShape.IsStub(data)) { Warnings.Add($"masked wall {key} is an empty stub"); return o; }
            var s = ColumnShape.Decode(data);
            if (s.Width != w || s.Height != h)
                Warnings.Add($"masked wall {key}: canvas {s.Width}x{s.Height}, drawn as {w}x{h} from the top-left");
            byte[] src = s.ToRgba(palette);
            for (int y = 0; y < Math.Min(h, s.Height); y++)
                Buffer.BlockCopy(src, y * s.Width * 4, o, y * w * 4, Math.Min(w, s.Width) * 4);
            return o;
        }

        /// <summary>Our images are top row first; Unity textures start at the bottom row.</summary>
        static Texture2D Make(int w, int h, byte[] rgbaTopDown, string name)
        {
            var bottomUp = new byte[rgbaTopDown.Length];
            int row = w * 4;
            for (int y = 0; y < h; y++)
                Buffer.BlockCopy(rgbaTopDown, y * row, bottomUp, (h - 1 - y) * row, row);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                hideFlags = HideFlags.DontSave,
            };
            t.SetPixelData(bottomUp, 0);
            t.Apply(false, makeNoLongerReadable: false);
            return t;
        }

        public void Dispose()
        {
            foreach (var m in materials.Values) UnityEngine.Object.Destroy(m);
            foreach (var t in textures.Values) UnityEngine.Object.Destroy(t);
            foreach (var t in originals.Values) UnityEngine.Object.Destroy(t);
            materials.Clear();
            textures.Clear();
            originals.Clear();
        }
    }
}
