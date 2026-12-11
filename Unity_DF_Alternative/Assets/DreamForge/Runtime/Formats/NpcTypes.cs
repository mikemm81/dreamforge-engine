// SPDX-License-Identifier: GPL-3.0-only
// NPC types (NPCS.DAT, M and P), docs/formats/types.md: u32 count, then 0x58-byte records. Name (char[20]) at
// 0x00, shape base (u16) at 0x14, height (u16, likely) at 0x16, collision radius (u16, fraction of a cell) at
// 0x18, views (u8) at 0x1A, walk frames (u8) at 0x1B, hit dice (u8) at 0x30, flags given to new NPCs (u32) at 0x48. Only the fields needed to draw an NPC and to
// write a fresh saved level are read.
using System;
using System.IO;
using System.Text;

namespace DreamForge.Formats
{
    public sealed class NpcType
    {
        public int Index;
        public string Name;
        public int ShapeBase, Height, Radius, Views, WalkFrames;
        /// <summary>u32 at 0x48: the flags a new NPC of this type starts with (a saved NPC keeps them at +14).</summary>
        public uint Flags;
        /// <summary>u8 at 0x30: hit dice (0 for the talking and scripted types).</summary>
        public int HitDice;
    }

    public sealed class NpcTypes
    {
        public const int RecordSize = 0x58;

        readonly NpcType[] types;
        public int Count => types.Length;

        NpcTypes(NpcType[] t) { types = t; }

        public NpcType this[int i] => i >= 0 && i < types.Length ? types[i] : null;

        public static NpcTypes Open(string path) => Parse(File.ReadAllBytes(path));

        public static NpcTypes Parse(byte[] b)
        {
            if (b.Length < 4) throw new InvalidDataException("NPCS.DAT: too short");
            int n = BitConverter.ToInt32(b, 0);
            if (n < 0 || 4 + (long)n * RecordSize > b.Length)
                throw new InvalidDataException($"NPCS.DAT: {n} records of 0x58 bytes don't fit in {b.Length} bytes");
            var t = new NpcType[n];
            for (int i = 0; i < n; i++)
            {
                int o = 4 + i * RecordSize;
                int len = 0;
                while (len < 20 && b[o + len] != 0) len++;
                t[i] = new NpcType
                {
                    Index = i,
                    Name = Encoding.GetEncoding(28591).GetString(b, o, len),   // Latin-1
                    ShapeBase = b[o + 0x14] | b[o + 0x15] << 8,
                    Height = b[o + 0x16] | b[o + 0x17] << 8,
                    Radius = b[o + 0x18] | b[o + 0x19] << 8,
                    Views = b[o + 0x1A],
                    WalkFrames = b[o + 0x1B],
                    Flags = BitConverter.ToUInt32(b, o + 0x48),
                    HitDice = b[o + 0x30],
                };
            }
            return new NpcTypes(t);
        }
    }
}
