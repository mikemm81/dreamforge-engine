// SPDX-License-Identifier: GPL-3.0-only
// 2D pictures, RES type 1 (docs/formats/images.md, "Sprites (type 1)"): after "EH", type and header length, an
// 8-byte header (s16 count, s16 height, u8 width / 8, u8 transparent colour (0xFF = none), u8 compression,
// u8 flag), then one compressed stream of count x height x width bytes, left to right and top to bottom.
// Type 2 ("Fonts (type 2)" in the same doc): the same 8-byte header at the END of a longer type header; the
// bytes before it are a table (in M's fonts, 128 character widths). Cross-check: tools/res_fonts.py.
using System;
using System.IO;

namespace DreamForge.Formats
{
    public sealed class SpriteSheet
    {
        public const int Type = 1, TableType = 2, HeaderSize = 8;
        public const int NoTransparency = 0xFF;

        /// <summary>Type 2 only: the type header's bytes before the 8-byte sprite header (empty for type 1).</summary>
        public byte[] Table { get; private set; } = Array.Empty<byte>();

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

        /// <summary>Decodes a whole type-1 or type-2 entry (as returned by <see cref="ResFile.ReadEntry"/>).</summary>
        public static SpriteSheet Decode(byte[] entry)
        {
            if (entry.Length < 13 || entry[0] != (byte)'E' || entry[1] != (byte)'H' || (entry[2] != Type && entry[2] != TableType))
                throw new InvalidDataException("not a type 1 or 2 (sprite) entry");
            int headerLength = (short)(entry[3] | entry[4] << 8);
            if (headerLength < HeaderSize || 5 + headerLength > entry.Length)
                throw new InvalidDataException($"sprite header length {headerLength}");
            // type 1: the header comes first; type 2: it is the last 8 bytes of the type header
            int h = entry[2] == Type ? 5 : 5 + headerLength - HeaderSize;
            var table = new byte[h - 5];
            Buffer.BlockCopy(entry, 5, table, 0, table.Length);
            int count = (short)(entry[h] | entry[h + 1] << 8);
            int height = (short)(entry[h + 2] | entry[h + 3] << 8);
            int width = entry[h + 4] * 8;
            int transparent = entry[h + 5];
            int compression = entry[h + 6];
            if (count <= 0 || height <= 0 || width <= 0)
                throw new InvalidDataException($"sprite sheet {count} x {width} x {height}");
            var stream = new byte[entry.Length - 5 - headerLength];
            Buffer.BlockCopy(entry, 5 + headerLength, stream, 0, stream.Length);
            var r = ResCompression.Decode(stream, compression, count * width * height, out byte[] pixels);
            if (!r.Ok) throw new InvalidDataException($"sprite data: {r.Message}");
            return new SpriteSheet(count, width, height, transparent, compression, pixels) { Table = table };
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
