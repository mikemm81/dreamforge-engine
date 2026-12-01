// SPDX-License-Identifier: GPL-3.0-only
// Fonts, RES type 2 (docs/formats/images.md, "Fonts (type 2)"): a type-2 sprite sheet of 128 glyphs, one per
// character code 0-127, whose table holds each character's width (how far the pen moves after it).
// Cross-check: tools/res_fonts.py.
using System.IO;

namespace DreamForge.Formats
{
    public sealed class GameFont
    {
        public const int Characters = 128;

        public SpriteSheet Sheet { get; }
        /// <summary>Pen advance of each character code 0-127.</summary>
        public byte[] Widths { get; }
        public int Height => Sheet.Height;
        /// <summary>Where the font came from (for HD overrides of its glyphs; null if not set).</summary>
        public string Res { get; set; }
        public int Entry { get; set; } = -1;

        GameFont(SpriteSheet s) { Sheet = s; Widths = s.Table; }

        public static GameFont Decode(byte[] entry)
        {
            var s = SpriteSheet.Decode(entry);
            if (s.Table.Length < Characters || s.Count < Characters)
                throw new InvalidDataException($"not a font: table of {s.Table.Length} bytes, {s.Count} glyphs");
            return new GameFont(s);
        }

        public int Advance(char c) => c < Characters ? Widths[c] : 0;

        /// <summary>Width of <paramref name="text"/>: the sum of its characters' advances.</summary>
        public int Measure(string text)
        {
            int w = 0;
            foreach (char c in text) w += Advance(c);
            return w;
        }
    }
}
