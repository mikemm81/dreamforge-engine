// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using DreamForge.Formats;
using UnityEngine;

namespace DreamForge.World
{
    /// <summary>
    /// HD overrides for the 2D art (RES0, RES1, RES2 and the rest; docs/hd-textures.md): the character screen,
    /// play screen, portraits, item icons and worn pictures, mannequins, cursors and portrait effects. A file
    /// "HD folder\&lt;RES&gt;\&lt;name&gt;.png" replaces one picture, where the name is <see cref="FileName"/>:
    /// "&lt;entry&gt;" for an entry holding one picture, "&lt;entry&gt;_&lt;frame&gt;" for each picture of an entry
    /// holding several (cursors, clock, effects, font glyphs). Partial sets work: everything without a file
    /// stays original. Fonts (RES0 0-10) are never overridden unless <see cref="OverrideFonts"/> is on, because
    /// an upscaler that invents detail makes small pixel text worse.
    /// </summary>
    public sealed class HdArt
    {
        /// <summary>RES0 entries 0-10 are the fonts (type 2).</summary>
        public const int FirstFont = 0, LastFont = 10;

        /// <summary>An override picture: its texture and its pixels (top row first) for compositing.</summary>
        public sealed class Image
        {
            public int Width, Height;
            public Color32[] Pixels;   // top row first
            public Texture2D Texture;
        }

        readonly string folder;
        readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();
        readonly Dictionary<string, bool> folderHasFiles = new Dictionary<string, bool>();

        /// <summary>Use HD glyphs for the fonts too (off by default).</summary>
        public bool OverrideFonts { get; set; }
        /// <summary>The HD folder, or null when overrides are off.</summary>
        public string Folder => folder;
        /// <summary>"RES2/7_0" style keys of the overrides loaded so far.</summary>
        public SortedSet<string> Used { get; } = new SortedSet<string>(StringComparer.Ordinal);

        public HdArt(string hdFolder) { folder = hdFolder; }

        /// <summary>Whether a texture is a shared HD override (owned by <see cref="HdArt"/>: callers must not destroy it).</summary>
        public static bool IsOverride(Texture t) => t != null && t.name.EndsWith("(HD override)", StringComparison.Ordinal);

        public static bool IsFont(string res, int entry) => res == "RES0" && entry >= FirstFont && entry <= LastFont;

        /// <summary>"&lt;entry&gt;" or "&lt;entry&gt;_&lt;frame&gt;" (frame &lt; 0, or an entry of one picture: no suffix).</summary>
        public static string FileName(int entry, int frame, int frames) => frame < 0 || frames <= 1 ? entry.ToString() : $"{entry}_{frame}";

        /// <summary>Whether any override file exists for <paramref name="res"/> (fonts don't count unless allowed).</summary>
        public bool HasAny(string res)
        {
            if (folder == null) return false;
            if (folderHasFiles.TryGetValue(res, out bool has)) return has;
            has = false;
            string dir = Path.Combine(folder, res);
            if (Directory.Exists(dir))
                foreach (var f in Directory.EnumerateFiles(dir, "*.png"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    int us = n.IndexOf('_');
                    if (!int.TryParse(us < 0 ? n : n.Substring(0, us), out int e)) continue;
                    if (IsFont(res, e) && !OverrideFonts) continue;
                    has = true; break;
                }
            folderHasFiles[res] = has;
            return has;
        }

        /// <summary>The override for one picture, or null (none, a font while fonts are off, or unreadable).</summary>
        public Image Get(string res, int entry, int frame, int frames)
        {
            if (folder == null || entry < 0 || (IsFont(res, entry) && !OverrideFonts)) return null;
            string key = res + "/" + FileName(entry, frame, frames);
            if (cache.TryGetValue(key, out var img)) return img;
            img = null;
            string path = Path.Combine(folder, res, FileName(entry, frame, frames) + ".png");
            if (File.Exists(path))
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = $"{res} {FileName(entry, frame, frames)} (HD override)", filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
                if (t.LoadImage(File.ReadAllBytes(path), markNonReadable: false))
                {
                    t.wrapMode = TextureWrapMode.Clamp;
                    var bottomUp = t.GetPixels32();
                    var px = new Color32[bottomUp.Length];
                    for (int y = 0; y < t.height; y++) Array.Copy(bottomUp, y * t.width, px, (t.height - 1 - y) * t.width, t.width);
                    img = new Image { Width = t.width, Height = t.height, Pixels = px, Texture = t };
                    Used.Add(key);
                    Debug.Log($"[HD] {res} {FileName(entry, frame, frames)} from {path} ({t.width} x {t.height})");
                }
                else
                {
                    Debug.LogWarning($"[HD] {path} could not be read; using the original");
                    UnityEngine.Object.Destroy(t);
                }
            }
            cache[key] = img;
            return img;
        }

        /// <summary>The override texture for one picture, or null.</summary>
        public Texture2D Texture(string res, int entry, int frame, int frames) => Get(res, entry, frame, frames)?.Texture;

        // ---- export ----

        /// <summary>RGBA (top row first) of one picture of a sheet; transparent colour -> alpha 0.</summary>
        public static byte[] PictureRgba(Picture p, Palette palette)
        {
            var o = new byte[p.Width * p.Height * 4];
            for (int i = 0; i < p.Width * p.Height; i++)
            {
                byte k = p.Pixels[p.Start + i];
                if (p.Transparent != SpriteSheet.NoTransparency && k == p.Transparent) continue;
                o[i * 4] = palette.Rgb[k * 3]; o[i * 4 + 1] = palette.Rgb[k * 3 + 1]; o[i * 4 + 2] = palette.Rgb[k * 3 + 2]; o[i * 4 + 3] = 255;
            }
            return o;
        }

        /// <summary>A PNG of RGBA pixels given top row first.</summary>
        public static byte[] Png(byte[] rgbaTopDown, int w, int h)
        {
            var flipped = new byte[rgbaTopDown.Length];
            for (int y = 0; y < h; y++) Buffer.BlockCopy(rgbaTopDown, y * w * 4, flipped, (h - 1 - y) * w * 4, w * 4);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixelData(flipped, 0);
            t.Apply(false, false);
            byte[] png = t.EncodeToPNG();
            UnityEngine.Object.Destroy(t);
            return png;
        }

        /// <summary>The pictures of a decoded sheet as (frame, picture): one whole picture (frame -1) for a large
        /// picture stored a row per sprite or a sheet of one; otherwise each sprite.</summary>
        public static IEnumerable<(int frame, Picture pic)> Pictures(SpriteSheet s)
        {
            if (s == null) yield break;
            if ((s.Height == 1 && s.Count > 1) || s.Count == 1) { yield return (-1, Picture.Of(s, 0)); yield break; }
            for (int i = 0; i < s.Count; i++) yield return (i, Picture.Of(s, i));
        }

        public static bool AllTransparent(Picture p)
        {
            if (p.IsEmpty) return true;
            if (p.Transparent == SpriteSheet.NoTransparency) return false;
            for (int i = 0; i < p.Width * p.Height; i++) if (p.Pixels[p.Start + i] != p.Transparent) return false;
            return true;
        }
    }
}
