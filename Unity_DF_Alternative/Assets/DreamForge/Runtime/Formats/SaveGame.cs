// SPDX-License-Identifier: GPL-3.0-only
// Menzoberranzan SAVE.DAT party and built-in characters, from docs/formats/saves.md ("SAVE.DAT", "Character
// record", "Reading a character (M)"). Cross-check: tools/save_dump.py.
using System;
using System.IO;
using System.Text;

namespace DreamForge.Formats
{
    public sealed class Character
    {
        public const int RecordSize = 0x41C;
        public const int Classes = 3, Abilities = 6, ItemSlots = 21, BackpackSlots = 12;
        public const int StatusEmpty = 0x8000;

        /// <summary>Where the record starts in the save (for checks against the bytes).</summary>
        public int Offset;
        public string Name;
        public int Status, Portrait, Sex, Race, Alignment, BaseArmourClass, HitPoints, MaxHitPoints, Thac0;
        public int[] ClassIds = new int[Classes];
        public int[] Levels = new int[Classes];
        public uint[] Experience = new uint[Classes];
        public int[] BaseAbility = new int[Abilities];
        public int[] Ability = new int[Abilities];
        public int BaseExceptionalStrength, ExceptionalStrength;
        /// <summary>OBJECTS.DAT item types, -1 = empty, in <see cref="SlotNames"/> order.</summary>
        public int[] Items = new int[ItemSlots];

        /// <summary>Status 0x8000: an empty slot (in M and P also a dead character).</summary>
        public bool IsEmpty => (Status & StatusEmpty) != 0;

        /// <summary>Slot names, in record order from 0x40 (backpack 12, rings 2 (likely), hands 2, body (armour,
        /// cloak or robe: observed sharing one slot), head, neck (likely), shoulder (quiver), wrists).</summary>
        public static readonly string[] SlotNames =
        {
            "backpack 1", "backpack 2", "backpack 3", "backpack 4", "backpack 5", "backpack 6",
            "backpack 7", "backpack 8", "backpack 9", "backpack 10", "backpack 11", "backpack 12",
            "ring", "ring", "right hand", "left hand", "body", "head", "neck", "quiver", "wrists",
        };

        public static Character Parse(byte[] b, int o)
        {
            if (o < 0 || o + RecordSize > b.Length) throw new InvalidDataException($"character at 0x{o:X} runs past the file");
            int len = 0;
            while (len < 16 && b[o + len] != 0) len++;
            var c = new Character
            {
                Offset = o,
                Name = Encoding.GetEncoding(28591).GetString(b, o, len),
                Status = U16(b, o + 0x10),
                Portrait = (sbyte)b[o + 0x12],
                Sex = b[o + 0x13],
                Race = b[o + 0x14],
                Alignment = b[o + 0x1A],
                BaseArmourClass = (sbyte)b[o + 0x1B],
                HitPoints = S16(b, o + 0x1C),
                MaxHitPoints = S16(b, o + 0x1E),
                BaseExceptionalStrength = b[o + 0x3E],
                ExceptionalStrength = b[o + 0x3F],
                Thac0 = b[o + 0x18A],
            };
            for (int i = 0; i < Classes; i++)
            {
                c.ClassIds[i] = (sbyte)b[o + 0x15 + i];
                c.Levels[i] = S16(b, o + 0x20 + 2 * i);
                c.Experience[i] = BitConverter.ToUInt32(b, o + 0x26 + 4 * i);
            }
            for (int i = 0; i < Abilities; i++)
            {
                c.BaseAbility[i] = b[o + 0x32 + 2 * i];
                c.Ability[i] = b[o + 0x33 + 2 * i];
            }
            for (int i = 0; i < ItemSlots; i++) c.Items[i] = S16(b, o + 0x40 + 2 * i);
            return c;
        }

        static int U16(byte[] b, int o) => b[o] | b[o + 1] << 8;
        static int S16(byte[] b, int o) => (short)(b[o] | b[o + 1] << 8);
    }

    public sealed class SaveGame
    {
        public const int TitleSize = 50, StateBlock = 0x2F2F, PartySize = 4, BuiltIns = 9, Tail = 0x10;
        /// <summary>Name, state block, ticks and clock, item on the cursor.</summary>
        public const int PartyOffset = TitleSize + StateBlock + 4 + 4 + 4;

        public string Title { get; private set; }
        public Character[] Party { get; } = new Character[PartySize];
        /// <summary>Found from the end of the file: the containers before them have capacities from the program.</summary>
        public Character[] BuiltIn { get; } = new Character[BuiltIns];
        public int Length { get; private set; }

        /// <summary>State block +0x38: s32 level (docs/formats/saves.md).</summary>
        public int Level { get; private set; }
        /// <summary>State block +0x40 and +0x3C: s32 x and y in 16.16 fixed point, grid units (cell + fraction).</summary>
        public double X { get; private set; }
        public double Y { get; private set; }
        /// <summary>State block +0x44: s32 angle. Degrees, 0 = y+1, clockwise (INFERRED, see LevelLoader).</summary>
        public int Angle { get; private set; }
        public const int PositionOffset = TitleSize + 0x38;

        public static SaveGame Open(string path) => Parse(File.ReadAllBytes(path));

        public static SaveGame Parse(byte[] b)
        {
            int builtInStart = b.Length - Tail - BuiltIns * Character.RecordSize;
            if (builtInStart < PartyOffset + PartySize * Character.RecordSize)
                throw new InvalidDataException($"SAVE.DAT: {b.Length} bytes is too short");
            int len = 0;
            while (len < TitleSize && b[len] != 0) len++;
            var s = new SaveGame
            {
                Title = Encoding.GetEncoding(28591).GetString(b, 0, len), Length = b.Length,
                Level = BitConverter.ToInt32(b, PositionOffset),
                Y = BitConverter.ToInt32(b, PositionOffset + 4) / 65536.0,
                X = BitConverter.ToInt32(b, PositionOffset + 8) / 65536.0,
                Angle = BitConverter.ToInt32(b, PositionOffset + 12),
            };
            for (int i = 0; i < PartySize; i++) s.Party[i] = Character.Parse(b, PartyOffset + i * Character.RecordSize);
            for (int i = 0; i < BuiltIns; i++) s.BuiltIn[i] = Character.Parse(b, builtInStart + i * Character.RecordSize);
            return s;
        }
    }

    /// <summary>
    /// Names and pictures for character fields. INFERRED from data (docs/formats/saves.md, "Reading a
    /// character"): the lists in T are in the stored order, and portraits are 48 x 80 pictures in RES1.
    /// </summary>
    public static class CharacterText
    {
        public const int Race = 15, Class = 24, Sex = 30, Alignment = 32, AbilityLabels = 50;
        public const int RaceCount = 9, ClassCount = 6, SexCount = 2, AlignmentCount = 6;

        /// <summary>RES1 entry of the first portrait. Women's portraits start 48 entries later (likely).</summary>
        public const int PortraitEntry = 720, WomenPortraitOffset = 48;

        public static int PortraitResEntry(Character c) =>
            c.Portrait < 0 ? -1 : PortraitEntry + c.Portrait + (c.Sex == 1 ? WomenPortraitOffset : 0);

        public static string Name(TextFile t, int listStart, int count, int value) =>
            value >= 0 && value < count && t?[listStart + value] != null ? t[listStart + value] : $"#{value}";
    }
}
