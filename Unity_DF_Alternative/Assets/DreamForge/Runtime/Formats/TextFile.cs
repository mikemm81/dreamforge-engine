// SPDX-License-Identifier: GPL-3.0-only
// The text file T (docs/formats/text.md): u32 count, count x u32 offsets, then for each entry u16 length and
// length bytes, each XORed with 0xDC.
using System;
using System.IO;
using System.Text;

namespace DreamForge.Formats
{
    public sealed class TextFile
    {
        const byte Key = 0xDC;
        readonly string[] entries;

        public int Count => entries.Length;

        TextFile(string[] e) { entries = e; }

        /// <summary>Entry <paramref name="i"/>, or null if there is none.</summary>
        public string this[int i] => i >= 0 && i < entries.Length ? entries[i] : null;

        public static TextFile Open(string path) => Parse(File.ReadAllBytes(path));

        public static TextFile Parse(byte[] b)
        {
            if (b.Length < 4) throw new InvalidDataException("T: too short");
            int n = BitConverter.ToInt32(b, 0);
            if (n < 0 || 4 + 4L * n > b.Length) throw new InvalidDataException($"T: {n} offsets don't fit");
            var latin1 = Encoding.GetEncoding(28591);
            var e = new string[n];
            for (int i = 0; i < n; i++)
            {
                long o = BitConverter.ToUInt32(b, 4 + 4 * i);
                if (o + 2 > b.Length) { e[i] = null; continue; }
                int len = b[o] | b[o + 1] << 8;
                if (o + 2 + len > b.Length) { e[i] = null; continue; }
                var s = new byte[len];
                for (int k = 0; k < len; k++) s[k] = (byte)(b[o + 2 + k] ^ Key);
                e[i] = latin1.GetString(s);
            }
            return new TextFile(e);
        }
    }
}
