// SPDX-License-Identifier: GPL-3.0-only
// 2D pictures, RES type 1 (docs/formats/images.md, "Sprites (type 1)"): after "EH", type and header length, an
// 8-byte header (s16 count, s16 height, u8 width / 8, u8 transparent colour (0xFF = none), u8 compression,
// u8 flag), then one compressed stream of count x height x width bytes, left to right and top to bottom.
using System;
using System.IO;

namespace DreamForge.Formats
{
    public sealed class SpriteSheet
    {
        public const int Type = 1;
        public const int NoTransparency = 0xFF;

        public int Count { get; }
        public int Width { get; }
        public int Height { get; }
        public int Transparent { get; }
        public int Compression { get; }
        /// <summary>All sprites' pixels, sprite after sprite, each top row first.</summary>
        public byte[] Pixels { get; }

        SpriteSheet(int count, int width, int height, int transparent, int compression, byte[] pixels)
        {
            Count = count;
            Width = width;
            Height = height;
            Transparent = transparent;
            Compression = compression;
            Pixels = pixels;
        }

        /// <summary>Decodes a whole type-1 entry (as returned by <see cref="ResFile.ReadEntry"/>).</summary>
        public static SpriteSheet Decode(byte[] entry)
        {
            if (entry.Length < 13 || entry[0] != (byte)'E' || entry[1] != (byte)'H' || entry[2] != Type)
                throw new InvalidDataException("not a type 1 (sprite) entry");
            int headerLength = (short)(entry[3] | entry[4] << 8);
            if (headerLength < 8 || 5 + headerLength > entry.Length)
                throw new InvalidDataException($"sprite header length {headerLength}");
            int count = (short)(entry[5] | entry[6] << 8);
            int height = (short)(entry[7] | entry[8] << 8);
            int width = entry[9] * 8;
            int transparent = entry[10];
            int compression = entry[11];
            if (count <= 0 || height <= 0 || width <= 0)
                throw new InvalidDataException($"sprite sheet {count} x {width} x {height}");
            var stream = new byte[entry.Length - 5 - headerLength];
            Buffer.BlockCopy(entry, 5 + headerLength, stream, 0, stream.Length);
            var r = ResCompression.Decode(stream, compression, count * width * height, out byte[] pixels);
            if (!r.Ok) throw new InvalidDataException($"sprite data: {r.Message}");
            return new SpriteSheet(count, width, height, transparent, compression, pixels);
        }

        /// <summary>
        /// A large picture stored as <see cref="Count"/> sprites of height 1, one per row (docs/formats/images.md):
        /// all of them as one <see cref="Width"/> x (<see cref="Count"/> x <see cref="Height"/>) RGBA image, top row first.
        /// </summary>
        public byte[] ToRgbaImage(Palette palette, out int width, out int height)
        {
            width = Width;
            height = Count * Height;
            var o = new byte[Pixels.Length * 4];
            for (int i = 0; i < Pixels.Length; i++)
            {
                int k = Pixels[i], c = k * 3;
                o[i * 4] = palette.Rgb[c];
                o[i * 4 + 1] = palette.Rgb[c + 1];
                o[i * 4 + 2] = palette.Rgb[c + 2];
                o[i * 4 + 3] = (byte)(Transparent != NoTransparency && k == Transparent ? 0 : 255);
            }
            return o;
        }

        /// <summary>Sprite <paramref name="index"/> as RGBA, top row first; the transparent colour gets alpha 0.</summary>
        public byte[] ToRgba(int index, Palette palette)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            int n = Width * Height, start = index * n;
            var o = new byte[n * 4];
            for (int i = 0; i < n; i++)
            {
                int k = Pixels[start + i], c = k * 3;
                o[i * 4] = palette.Rgb[c];
                o[i * 4 + 1] = palette.Rgb[c + 1];
                o[i * 4 + 2] = palette.Rgb[c + 2];
                o[i * 4 + 3] = (byte)(Transparent != NoTransparency && k == Transparent ? 0 : 255);
            }
            return o;
        }
    }
}
