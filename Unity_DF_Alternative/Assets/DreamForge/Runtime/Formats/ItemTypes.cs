// SPDX-License-Identifier: GPL-3.0-only
// Item types (OBJECTS.DAT), docs/formats/types.md: u32 count, then 0x41-byte records. Name (char[40]) at 0x00,
// shape base (u16) at 0x28, views (u8) at 0x2A, inventory icon (u16) at 0x2D, kind (u8) at 0x2F.
using System;
using System.IO;
using System.Text;

namespace DreamForge.Formats
{
    public sealed class ItemType
    {
        public int Index;
        public string Name;
        public int ShapeBase, Views, Icon, Kind;
        /// <summary>+0x34, s8: armour class change when worn (INFERRED, see docs/formats/types.md).</summary>
        public int ArmourClass;
        /// <summary>+0x37: magic plus (documented).</summary>
        public int MagicPlus;
        /// <summary>+0x30, u8: weight in half-pounds. OBSERVED: the original's message bar shows half this value
        /// (long sword 8 -> "WEIGHT:4", mace 20 -> 10, mage scroll 1 -> 0.5).</summary>
        public int Weight;
        /// <summary>+0x35, u8: hands needed (documented as likely); 2 = two-handed (quarterstaff, two-handed sword,
        /// halberd, composite bow, javelin of lightning).</summary>
        public int Hands;
        /// <summary>+0x38, u8: number of damage dice; non-zero on weapons.</summary>
        public int DamageDice;
    }

    public sealed class ItemTypes
    {
        public const int RecordSize = 0x41;

        /// <summary>
        /// INFERRED from data, not in docs: kind 12 is a key. All 18 items of kind 12 in M are named "... KEY",
        /// and every lock's key item (record byte 0x06) is one of them.
        /// </summary>
        public const int KeyKind = 12;

        readonly ItemType[] types;
        public int Count => types.Length;

        ItemTypes(ItemType[] t) { types = t; }

        public ItemType this[int i] => i >= 0 && i < types.Length ? types[i] : null;

        public string Name(int i) => this[i]?.Name ?? $"item {i}";

        public static ItemTypes Open(string path) => Parse(File.ReadAllBytes(path));

        public static ItemTypes Parse(byte[] b)
        {
            if (b.Length < 4) throw new InvalidDataException("OBJECTS.DAT: too short");
            int n = BitConverter.ToInt32(b, 0);
            if (n < 0 || 4 + (long)n * RecordSize > b.Length)
                throw new InvalidDataException($"OBJECTS.DAT: {n} records don't fit in {b.Length} bytes");
            var t = new ItemType[n];
            for (int i = 0; i < n; i++)
            {
                int o = 4 + i * RecordSize;
                int len = 0;
                while (len < 40 && b[o + len] != 0) len++;
                t[i] = new ItemType
                {
                    Index = i,
                    Name = Encoding.GetEncoding(28591).GetString(b, o, len),   // Latin-1
                    ShapeBase = b[o + 0x28] | b[o + 0x29] << 8,
                    Views = b[o + 0x2A],
                    Icon = b[o + 0x2D] | b[o + 0x2E] << 8,
                    Kind = b[o + 0x2F],
                    ArmourClass = (sbyte)b[o + 0x34],
                    MagicPlus = b[o + 0x37],
                    Weight = b[o + 0x30],
                    Hands = b[o + 0x35],
                    DamageDice = b[o + 0x38],
                };
            }
            return new ItemTypes(t);
        }
    }
}
