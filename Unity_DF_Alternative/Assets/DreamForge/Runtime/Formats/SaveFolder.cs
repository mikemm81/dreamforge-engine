// SPDX-License-Identifier: GPL-3.0-only
// Menzoberranzan save folders (SAVEnn\: SAVE.DAT and one LEVnnn.DAT per visited level), read AND written in the
// game's own format, from docs/formats/saves.md ("The save folder and the level files", "Items on a level's floor",
// "Items carried") and docs/formats/levels.md.
//
// The files are kept as their bytes. Known fields are read from and written into those bytes in place, so every
// byte that isn't understood yet is carried through unchanged: reading a save and writing it back without changes
// gives the same bytes (tools/save_roundtrip or SaveFolderTests checks this).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DreamForge.Formats
{
    /// <summary>SAVE.DAT as bytes, with its known fields readable and writable in place.</summary>
    public sealed class SaveDat
    {
        public const int TitleSize = SaveGame.TitleSize;
        /// <summary>State block offsets (the block starts after the 50-byte name).</summary>
        public const int PlotFlagBytes = 32, LevelAt = 0x38, YAt = 0x3C, XAt = 0x40, AngleAt = 0x44, CursorItemAt = 0x2F37;

        public byte[] Bytes { get; }
        public SaveDat(byte[] bytes)
        {
            if (bytes.Length < SaveGame.PartyOffset + SaveGame.PartySize * Character.RecordSize)
                throw new InvalidDataException($"SAVE.DAT: {bytes.Length} bytes is too short");
            Bytes = bytes;
        }

        static int State(int o) => TitleSize + o;

        public string Title
        {
            get { int n = 0; while (n < TitleSize && Bytes[n] != 0) n++; return Encoding.GetEncoding(28591).GetString(Bytes, 0, n); }
            set
            {
                var t = Encoding.GetEncoding(28591).GetBytes(value ?? "");
                Array.Clear(Bytes, 0, TitleSize);
                Array.Copy(t, Bytes, Math.Min(t.Length, TitleSize - 1));
            }
        }

        public int Level { get => I32(State(LevelAt)); set => SetI32(State(LevelAt), value); }
        /// <summary>Grid units, stored as 16.16.</summary>
        public double X { get => I32(State(XAt)) / 65536.0; set => SetI32(State(XAt), Fixed(value)); }
        public double Y { get => I32(State(YAt)) / 65536.0; set => SetI32(State(YAt), Fixed(value)); }
        public int Angle { get => I32(State(AngleAt)); set => SetI32(State(AngleAt), value); }

        /// <summary>The item on the cursor: an OBJECTS.DAT type, -1 = none (observed, docs/formats/saves.md).</summary>
        public int CursorItem { get => S16(State(CursorItemAt)); set => SetS16(State(CursorItemAt), value); }

        /// <summary>
        /// Plot flag <paramref name="flag"/> (0-255), the first 32 bytes of the state block: flag n is bit
        /// (n % 8) of byte n / 8, lowest bit first. Checked in the game with the innkeeper's test on flag 21
        /// (docs/formats/saves.md, "Plot flags").
        /// </summary>
        public bool Flag(int flag) => flag >= 0 && flag < PlotFlagBytes * 8 && (Bytes[State(flag >> 3)] & (1 << (flag & 7))) != 0;
        public void SetFlag(int flag, bool on)
        {
            if (flag < 0 || flag >= PlotFlagBytes * 8) return;
            int o = State(flag >> 3);
            Bytes[o] = (byte)(on ? Bytes[o] | (1 << (flag & 7)) : Bytes[o] & ~(1 << (flag & 7)));
        }
        public IEnumerable<int> Flags() => Enumerable.Range(0, PlotFlagBytes * 8).Where(Flag);

        /// <summary>Party member <paramref name="member"/>'s item slot <paramref name="slot"/> (Character.SlotNames order).</summary>
        public int PartyItem(int member, int slot) => S16(ItemAt(member, slot));
        public void SetPartyItem(int member, int slot, int type) => SetS16(ItemAt(member, slot), type);
        static int ItemAt(int member, int slot)
        {
            if (member < 0 || member >= SaveGame.PartySize || slot < 0 || slot >= Character.ItemSlots) throw new ArgumentOutOfRangeException();
            return SaveGame.PartyOffset + member * Character.RecordSize + 0x40 + 2 * slot;
        }

        public SaveGame Parse() => SaveGame.Parse(Bytes);

        public static int Fixed(double v) => (int)Math.Round(v * 65536.0);
        int I32(int o) => BitConverter.ToInt32(Bytes, o);
        void SetI32(int o, int v) { Bytes[o] = (byte)v; Bytes[o + 1] = (byte)(v >> 8); Bytes[o + 2] = (byte)(v >> 16); Bytes[o + 3] = (byte)(v >> 24); }
        int S16(int o) => (short)(Bytes[o] | Bytes[o + 1] << 8);
        void SetS16(int o, int v) { Bytes[o] = (byte)v; Bytes[o + 1] = (byte)(v >> 8); }
    }

    /// <summary>An item lying on a level's floor, as a save's LEVnnn.DAT holds it.</summary>
    public struct SavedFloorItem
    {
        public int Type;
        /// <summary>16.16 fixed point, grid units.</summary>
        public int X, Y;
        public double GridX => X / 65536.0;
        public double GridY => Y / 65536.0;
        public override string ToString() => $"type {Type} at ({GridX:0.####}, {GridY:0.####})";
    }

    /// <summary>A save's LEVnnn.DAT as bytes: a whole level record (docs/formats/levels.md) with run-time state.</summary>
    public sealed class LevelSave
    {
        public const int PrefixSize = 0x1D, HeaderSize = 0x824, Sections = 7;
        /// <summary>Section order of the prefix's offsets.</summary>
        public const int HeaderSection = 0, RecordsSection = 1, NpcSection = 2, ObjectSection = 3, ItemSection = 4, TriggerSection = 5, AutomapSection = 6;
        /// <summary>Header offsets of the counts (s16): NPCs, items, objects; and of the width (s16).</summary>
        public const int NpcCountAt = 0x80A, ItemCountAt = 0x80C, ObjectCountAt = 0x80E, WidthAt = 1;
        public const int ItemPositionSize = 16, ItemRecordSize = 36;

        // Observed values for a new item's fields (docs/formats/saves.md): two run-time addresses, and a word that
        // was 0x0114 in every item seen. The game probably sets the addresses again when it loads (not checked).
        public const uint RecordAddressBase = 0x00201B58, TypeAddressBase = 0x0005FD05;
        public const int TypeRecordSize = 0x41;
        const int UnknownWordAt = 18, UnknownWord = 0x0114;

        public int Number { get; }
        public byte[] Bytes { get; private set; }

        public LevelSave(int number, byte[] bytes)
        {
            if (bytes.Length < PrefixSize + HeaderSize) throw new InvalidDataException($"LEV{number:000}.DAT: {bytes.Length} bytes is too short");
            Number = number;
            Bytes = bytes;
            for (int i = 1; i < Sections; i++)
                if (Offset(i) < Offset(i - 1) || Offset(i) > bytes.Length) throw new InvalidDataException($"LEV{number:000}.DAT: section offsets out of order");
            int n = ItemCount, size = SectionSize(ItemSection);
            if (size != n * (ItemPositionSize + ItemRecordSize))
                throw new InvalidDataException($"LEV{number:000}.DAT: item section is {size} bytes for {n} items");
        }

        public int Offset(int section) => BitConverter.ToInt32(Bytes, 1 + 4 * section);
        int SectionEnd(int section) => section + 1 < Sections ? Offset(section + 1) : Bytes.Length;
        int SectionSize(int section) => SectionEnd(section) - Offset(section);
        int Header(int o) => PrefixSize + o;

        public int Width => BitConverter.ToInt16(Bytes, Header(WidthAt));
        public int ItemCount => BitConverter.ToInt16(Bytes, Header(ItemCountAt));

        /// <summary>The items on the floor, in the stored order.</summary>
        public List<SavedFloorItem> FloorItems()
        {
            int n = ItemCount, s = Offset(ItemSection), recs = s + n * ItemPositionSize;
            var list = new List<SavedFloorItem>(n);
            for (int i = 0; i < n; i++)
                list.Add(new SavedFloorItem
                {
                    X = BitConverter.ToInt32(Bytes, s + i * ItemPositionSize),
                    Y = BitConverter.ToInt32(Bytes, s + i * ItemPositionSize + 4),
                    Type = BitConverter.ToInt16(Bytes, recs + i * ItemRecordSize + 4),
                });
            return list;
        }

        /// <summary>
        /// Writes <paramref name="items"/> as the floor list, the way the game does: the item count in the header,
        /// the two item tables, and the offsets of the sections after them. An item that is the same as the one at
        /// the same place in the old list (type and position) keeps its old bytes; a new one gets the observed
        /// values (see the constants). Nothing else in the file changes.
        /// </summary>
        public void SetFloorItems(IReadOnlyList<SavedFloorItem> items)
        {
            var old = FloorItems();
            int oldN = old.Count, s = Offset(ItemSection), oldRecs = s + oldN * ItemPositionSize;
            int n = items.Count, w = Width;
            var pos = new byte[n * ItemPositionSize];
            var rec = new byte[n * ItemRecordSize];
            for (int i = 0; i < n; i++)
            {
                var it = items[i];
                int src = -1;
                if (i < oldN && old[i].Type == it.Type && old[i].X == it.X && old[i].Y == it.Y) src = i;
                else for (int k = 0; k < oldN; k++) if (old[k].Type == it.Type && old[k].X == it.X && old[k].Y == it.Y) { src = k; break; }
                if (src >= 0)
                {
                    Array.Copy(Bytes, s + src * ItemPositionSize, pos, i * ItemPositionSize, ItemPositionSize);
                    Array.Copy(Bytes, oldRecs + src * ItemRecordSize, rec, i * ItemRecordSize, ItemRecordSize);
                }
                else
                {
                    Put32(pos, i * ItemPositionSize, it.X);
                    Put32(pos, i * ItemPositionSize + 4, it.Y);
                    Put32(pos, i * ItemPositionSize + 12, (int)(TypeAddressBase + TypeRecordSize * (uint)it.Type));
                    int cell = (it.Y >> 16) * w + (it.X >> 16);
                    Put16(rec, i * ItemRecordSize + 2, cell);
                    Put16(rec, i * ItemRecordSize + 4, it.Type);
                    Put16(rec, i * ItemRecordSize + UnknownWordAt, UnknownWord);
                }
                // the first address steps by one record (0x24) per item: kept in step with the new order
                Put32(pos, i * ItemPositionSize + 8, (int)(RecordAddressBase + (uint)(ItemRecordSize * i)));
            }
            int oldSize = oldN * (ItemPositionSize + ItemRecordSize), delta = pos.Length + rec.Length - oldSize;
            var b = new byte[Bytes.Length + delta];
            Array.Copy(Bytes, 0, b, 0, s);
            Array.Copy(pos, 0, b, s, pos.Length);
            Array.Copy(rec, 0, b, s + pos.Length, rec.Length);
            Array.Copy(Bytes, s + oldSize, b, s + pos.Length + rec.Length, Bytes.Length - s - oldSize);
            for (int i = ItemSection + 1; i < Sections; i++) Put32(b, 1 + 4 * i, Offset(i) + delta);
            Put16(b, Header(ItemCountAt), n);
            Bytes = b;
        }

        static void Put32(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        static void Put16(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
    }

    /// <summary>A save folder: SAVE.DAT and the level files next to it.</summary>
    public sealed class SaveFolder
    {
        public SaveDat Save { get; }
        public SortedDictionary<int, LevelSave> Levels { get; } = new SortedDictionary<int, LevelSave>();
        /// <summary>Other files found in the folder, kept as they are.</summary>
        public SortedDictionary<string, byte[]> Others { get; } = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        public SaveFolder(SaveDat save) { Save = save; }

        public static bool IsLevelFile(string name, out int number)
        {
            number = -1;
            return name.Length == 10 && name.StartsWith("LEV", StringComparison.OrdinalIgnoreCase) &&
                   name.EndsWith(".DAT", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(3, 3), out number);
        }

        public static string LevelFileName(int number) => $"LEV{number:000}.DAT";

        /// <summary>Reads a save folder (the folder holding SAVE.DAT).</summary>
        public static SaveFolder Read(string folder)
        {
            string savePath = Directory.GetFiles(folder).FirstOrDefault(f => string.Equals(Path.GetFileName(f), "SAVE.DAT", StringComparison.OrdinalIgnoreCase));
            if (savePath == null) throw new FileNotFoundException($"no SAVE.DAT in {folder}");
            var s = new SaveFolder(new SaveDat(File.ReadAllBytes(savePath)));
            foreach (var f in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(f);
                if (string.Equals(name, "SAVE.DAT", StringComparison.OrdinalIgnoreCase)) continue;
                if (IsLevelFile(name, out int n)) s.Levels[n] = new LevelSave(n, File.ReadAllBytes(f));
                else s.Others[name] = File.ReadAllBytes(f);
            }
            return s;
        }

        /// <summary>
        /// Writes the folder: SAVE.DAT, every level file and the other files, in the game's names (upper case).
        /// Level files in <paramref name="folder"/> that this save doesn't have are deleted, so the folder holds
        /// exactly this save.
        /// </summary>
        public void Write(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (var f in Directory.GetFiles(folder))
                if (IsLevelFile(Path.GetFileName(f), out int n) && !Levels.ContainsKey(n)) File.Delete(f);
            File.WriteAllBytes(Path.Combine(folder, "SAVE.DAT"), Save.Bytes);
            foreach (var kv in Levels) File.WriteAllBytes(Path.Combine(folder, LevelFileName(kv.Key)), kv.Value.Bytes);
            foreach (var kv in Others) File.WriteAllBytes(Path.Combine(folder, kv.Key), kv.Value);
        }
    }
}
