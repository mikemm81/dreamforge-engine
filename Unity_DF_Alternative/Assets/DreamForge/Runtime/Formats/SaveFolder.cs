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

    /// <summary>An NPC as a save's LEVnnn.DAT holds it (docs/formats/saves.md, "NPCs"), in spawn order.</summary>
    public struct SavedNpc
    {
        public int Index, Type;
        /// <summary>16.16 fixed point, grid units.</summary>
        public int X, Y;
        /// <summary>Degrees; the spawn's facing f is stored as (360 - 45 f) % 360.</summary>
        public int Angle;
        /// <summary>Word at +36: 0 idle, 2 fighting, 3 dead (seen in the game).</summary>
        public int State;
        /// <summary>Word at +38 (s16): hit points; 0 or less after a kill (seen down to -3).</summary>
        public int HitPoints;
        /// <summary>u32 at +14: the type's flags plus the game's own bits.</summary>
        public uint Flags;
        public double GridX => X / 65536.0;
        public double GridY => Y / 65536.0;
        /// <summary>The spawn facing (0-7) nearest the angle.</summary>
        public int Facing => ((int)Math.Round((360 - Angle) / 45.0) % 8 + 8) % 8;
        /// <summary>Killed: the game sets flag 0x800 and state 3 when an NPC dies (seen in the game).</summary>
        public bool Dead => (Flags & LevelSave.NpcDeadFlag) != 0 || State == LevelSave.NpcDeadState;
        /// <summary>Not in the level: the game sets flag 0x02000000 on load for an NPC with no hit points that
        /// wasn't killed, and from plot state for some (the innkeeper of level 1 after flag 69).</summary>
        public bool Gone => (Flags & LevelSave.NpcGoneFlag) != 0;
        public override string ToString() => $"NPC {Index} type {Type} at ({GridX:0.####}, {GridY:0.####}) angle {Angle} state {State} hp {HitPoints} flags {Flags:x8}";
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

        // A fresh saved level (docs/formats/saves.md, "A level the game hasn't saved"). Observed values:
        public const int SpawnSize = 11, TriggerBytes = 50 * 26;
        public const int NpcRecordSize = 0x2E, ObjectRecordSize = 0x24;
        public const uint NpcRecordAddressBase = 0x002084D0, NpcTypeAddressBase = 0x0005DAF4;
        public const uint ObjectRecordAddressBase = 0x00204588, ObjectTypeAddressBase = 0x000681EC;
        /// <summary>Header s16 that is 0 in LEVELS.DAT and 1 in every saved level seen.</summary>
        public const int SavedMarkAt = 0x81A;
        /// <summary>Automap byte of a cell not seen yet, in a saved level (LEVELS.DAT has 0xFF).</summary>
        public const byte AutomapUnseen = 0x80;
        const int NpcHeight = 0xD4, ObjectHeight = 0xD4, ObjectOnFloorFlagAt = 32, ObjectOnFloorFlag = 0x40;
        const int NpcFlagsAt = 14, NpcTargetsAt = 40, NpcTargetsLength = 6;

        /// <summary>
        /// Builds the file the game would write for level <paramref name="number"/> straight after loading it from
        /// LEVELS.DAT (M only): <paramref name="raw"/> is the level's LEVELS.DAT entry, prefix included. Spawns become
        /// live NPCs, objects and items; nothing is marked as seen. Each fighting NPC gets hit points rolled the way
        /// the game's own fresh files look (see <see cref="RollHitPoints"/>): with 0 the game removes the NPC on load.
        /// Other run-time fields the game fills in later (animation frames, timers, the NPCs' wandering counters)
        /// are left at 0, as the game itself has them in some of its saves. <paramref name="npcTypes"/> gives each
        /// NPC its starting flags and hit dice and <paramref name="objectTypes"/> the stacking heights; both may be
        /// null (flags 0, no hit points, nothing stacks). <paramref name="rng"/> rolls the hit points.
        /// </summary>
        public static LevelSave FromLevel(int number, byte[] raw, NpcTypes npcTypes, IReadOnlyList<ObjectType> objectTypes, Random rng = null)
        {
            rng = rng ?? new Random();
            int h0 = PrefixSize;
            if (raw.Length < h0 + HeaderSize) throw new InvalidDataException($"level {number}: {raw.Length} bytes is too short");
            int w = BitConverter.ToInt16(raw, h0 + WidthAt), h = BitConverter.ToInt16(raw, h0 + 3);
            int nNpc = BitConverter.ToInt16(raw, h0 + NpcCountAt), nItem = BitConverter.ToInt16(raw, h0 + ItemCountAt), nObj = BitConverter.ToInt16(raw, h0 + ObjectCountAt);
            if (w <= 0 || h <= 0 || nNpc < 0 || nItem < 0 || nObj < 0) throw new InvalidDataException($"level {number}: bad size or counts");

            // the parts in sequence (docs/formats/levels.md; the prefix's offsets aren't trusted)
            int cols = h0 + HeaderSize + w * h * 2, p = cols;
            for (int x = 0; x < w; x++) p += 2 + 16 * Need16(raw, p, number);
            int colsEnd = p, npcAt = p, objAt = npcAt + SpawnSize * nNpc, itemAt = objAt + SpawnSize * nObj;
            int trigAt = itemAt + SpawnSize * nItem, autoAt = trigAt + TriggerBytes, notesAt = autoAt + 4 + w * h;
            if (notesAt + 4 > raw.Length) throw new InvalidDataException($"level {number}: ends before the automap notes");
            int notesEnd = notesAt + 4 + BitConverter.ToInt32(raw, notesAt);
            if (notesEnd != raw.Length) throw new InvalidDataException($"level {number}: {raw.Length - notesEnd} bytes after the automap notes");

            var o = new MemoryStream();
            o.Write(new byte[PrefixSize], 0, PrefixSize);
            var offsets = new int[Sections];
            // header and cells, with the saved mark
            offsets[HeaderSection] = (int)o.Length;
            var head = new byte[cols - h0];
            Array.Copy(raw, h0, head, 0, head.Length);
            Put16(head, SavedMarkAt, 1);
            o.Write(head, 0, head.Length);
            // cell records: the columns without their doors, the moving-doors byte (0), then the doors as a second
            // set of w column lists (the game moves every door there when it reads a level from LEVELS.DAT)
            offsets[RecordsSection] = (int)o.Length;
            var first = new MemoryStream();
            var doors = new MemoryStream();
            for (int x = 0, q = cols; x < w; x++)
            {
                int n = BitConverter.ToInt16(raw, q);
                q += 2;
                var keep = new List<int>();
                var door = new List<int>();
                for (int i = 0; i < n; i++, q += CellRecordSize) (raw[q] == DoorKind ? door : keep).Add(q);
                WriteColumn(first, raw, keep);
                WriteColumn(doors, raw, door);
            }
            first.WriteTo(o);
            o.WriteByte(0);
            doors.WriteTo(o);
            // and enables every exit (flag 4): seen on all 8 exits of levels 0, 1 and 18
            var built = o.GetBuffer();
            for (int q = offsets[RecordsSection], s = 0; s < 2; s++, q++)   // q++ steps over the moving-doors byte
                for (int x = 0; x < w; x++)
                {
                    int n = BitConverter.ToInt16(built, q);
                    q += 2;
                    for (int i = 0; i < n; i++, q += CellRecordSize)
                        if (built[q] == ExitKind) built[q + 1] |= EnabledFlag;
                }
            // NPCs: positions, then records
            offsets[NpcSection] = (int)o.Length;
            var spawn = ReadSpawns(raw, npcAt, nNpc);
            var pos = new byte[16 * nNpc];
            var rec = new byte[NpcRecordSize * nNpc];
            for (int i = 0; i < nNpc; i++)
            {
                var s = spawn[i];
                PutPosition(pos, 16 * i, s, NpcRecordAddressBase + (uint)(NpcRecordSize * i), NpcTypeAddressBase + (uint)(NpcTypes.RecordSize * s.Type));
                int r = NpcRecordSize * i;
                PutRecordStart(rec, r, s, w);
                var type = npcTypes?[s.Type];
                Put32(rec, r + NpcFlagsAt, (int)(type?.Flags ?? 0));
                Put16(rec, r + UnknownWordAt, NpcHeight);
                Put16(rec, r + NpcHitPointsAt, RollHitPoints(type, rng));
                for (int k = 0; k < NpcTargetsLength; k++) rec[r + NpcTargetsAt + k] = 0xFF;
            }
            o.Write(pos, 0, pos.Length);
            o.Write(rec, 0, rec.Length);
            // objects: u16 count, positions, records
            offsets[ObjectSection] = (int)o.Length;
            spawn = ReadSpawns(raw, objAt, nObj);
            pos = new byte[2 + 16 * nObj];
            rec = new byte[ObjectRecordSize * nObj];
            Put16(pos, 0, nObj);
            for (int i = 0; i < nObj; i++)
            {
                var s = spawn[i];
                PutPosition(pos, 2 + 16 * i, s, ObjectRecordAddressBase + (uint)(ObjectRecordSize * i), ObjectTypeAddressBase + (uint)(10 * s.Type));
                int r = ObjectRecordSize * i;
                PutRecordStart(rec, r, s, w);
                // standing on objects listed before it at exactly the same spot lowers its height by their stacking heights
                int z = ObjectHeight;
                for (int k = 0; k < i; k++)
                    if (spawn[k].X == s.X && spawn[k].Y == s.Y) z -= Stack(objectTypes, spawn[k].Type);
                Put16(rec, r + UnknownWordAt, z);
                var ot = objectTypes != null && s.Type >= 0 && s.Type < objectTypes.Count ? objectTypes[s.Type] : null;
                if (ot == null || ot.HeightOffset != 0) Put16(rec, r + ObjectOnFloorFlagAt, ObjectOnFloorFlag);
            }
            o.Write(pos, 0, pos.Length);
            o.Write(rec, 0, rec.Length);
            // items: positions, then records (the same values as SetFloorItems gives a new item)
            offsets[ItemSection] = (int)o.Length;
            spawn = ReadSpawns(raw, itemAt, nItem);
            pos = new byte[ItemPositionSize * nItem];
            rec = new byte[ItemRecordSize * nItem];
            for (int i = 0; i < nItem; i++)
            {
                var s = spawn[i];
                PutPosition(pos, ItemPositionSize * i, s, RecordAddressBase + (uint)(ItemRecordSize * i), TypeAddressBase + (uint)(TypeRecordSize * s.Type));
                int r = ItemRecordSize * i;
                Put16(rec, r + 2, (s.Y >> 16) * w + (s.X >> 16));
                Put16(rec, r + 4, s.Type);
                Put16(rec, r + UnknownWordAt, UnknownWord);
            }
            o.Write(pos, 0, pos.Length);
            o.Write(rec, 0, rec.Length);
            // triggers as they are
            offsets[TriggerSection] = (int)o.Length;
            o.Write(raw, trigAt, TriggerBytes);
            // automap: size, every cell unseen, the notes as they are
            offsets[AutomapSection] = (int)o.Length;
            o.Write(raw, autoAt, 4);
            var map = new byte[w * h];
            for (int i = 0; i < map.Length; i++) map[i] = AutomapUnseen;
            o.Write(map, 0, map.Length);
            o.Write(raw, notesAt, notesEnd - notesAt);

            var b = o.ToArray();
            for (int i = 0; i < Sections; i++) Put32(b, 1 + 4 * i, offsets[i]);
            return new LevelSave(number, b);
        }

        static void WriteColumn(MemoryStream o, byte[] raw, List<int> at)
        {
            o.WriteByte((byte)at.Count);
            o.WriteByte((byte)(at.Count >> 8));
            foreach (int q in at) o.Write(raw, q, CellRecordSize);
        }

        // ---- NPC state (docs/formats/saves.md, "NPCs") ----

        public const int NpcAngleAt = 0, NpcCellAt = 2, NpcTypeAt = 4, NpcFrameAt = 6, NpcStateAt = 36, NpcHitPointsAt = 38;
        public const int NpcDeadState = 3;
        public const uint NpcDeadFlag = 0x00000800, NpcGoneFlag = 0x02000000;

        public int NpcCount => BitConverter.ToInt16(Bytes, Header(NpcCountAt));
        int NpcRecord(int i) => Offset(NpcSection) + 16 * NpcCount + NpcRecordSize * i;

        /// <summary>Every NPC of the level, in spawn order (the game keeps dead ones in the list).</summary>
        public List<SavedNpc> Npcs()
        {
            int n = NpcCount, s = Offset(NpcSection);
            if (n < 0 || SectionSize(NpcSection) != n * (16 + NpcRecordSize))
                throw new InvalidDataException($"LEV{Number:000}.DAT: NPC section is {SectionSize(NpcSection)} bytes for {n} NPCs");
            var list = new List<SavedNpc>(n);
            for (int i = 0; i < n; i++)
            {
                int r = NpcRecord(i);
                list.Add(new SavedNpc
                {
                    Index = i,
                    X = BitConverter.ToInt32(Bytes, s + 16 * i),
                    Y = BitConverter.ToInt32(Bytes, s + 16 * i + 4),
                    Angle = BitConverter.ToInt16(Bytes, r + NpcAngleAt),
                    Type = BitConverter.ToInt16(Bytes, r + NpcTypeAt),
                    State = BitConverter.ToInt16(Bytes, r + NpcStateAt),
                    HitPoints = BitConverter.ToInt16(Bytes, r + NpcHitPointsAt),
                    Flags = BitConverter.ToUInt32(Bytes, r + NpcFlagsAt),
                });
            }
            return list;
        }

        /// <summary>
        /// Marks NPC <paramref name="i"/> killed the way the game stores a kill: state 3, frame 0, flag 0x800, and
        /// hit points 0 unless already 0 or less. Its position, angle and cell stay as they were.
        /// </summary>
        public void SetNpcDead(int i)
        {
            if (i < 0 || i >= NpcCount) throw new ArgumentOutOfRangeException(nameof(i));
            int r = NpcRecord(i);
            Put16(Bytes, r + NpcStateAt, NpcDeadState);
            Put16(Bytes, r + NpcFrameAt, 0);
            Put32(Bytes, r + NpcFlagsAt, (int)(BitConverter.ToUInt32(Bytes, r + NpcFlagsAt) | NpcDeadFlag));
            if (BitConverter.ToInt16(Bytes, r + NpcHitPointsAt) > 0) Put16(Bytes, r + NpcHitPointsAt, 0);
        }

        /// <summary>
        /// Hit points for a new NPC. GUESSED from the game's own fresh files (levels 4 and 18: 80 NPCs of five
        /// types): every value is even and lies within 2 x (hit dice)d8, with means close to it, so 2 x (hit dice)d8
        /// is rolled. Types with no hit dice and the 0x80000000 types (the "T/F" talk-or-fight ones and others) had
        /// 0 and get 0.
        /// </summary>
        public static int RollHitPoints(NpcType type, Random rng)
        {
            if (type == null || type.HitDice <= 0 || (type.Flags & 0x80000000u) != 0) return 0;
            int hp = 0;
            for (int d = 0; d < type.HitDice; d++) hp += 1 + rng.Next(8);
            return 2 * hp;
        }

        // ---- mapped cells (docs/formats/saves.md, "The automap") ----

        /// <summary>Bit in a cell's second byte: the cell is on the game's automap screen (seen in the game).</summary>
        public const byte MappedBit = 0x04;

        int Height => BitConverter.ToInt16(Bytes, Header(3));
        int CellByte1(int x, int y) => Header(HeaderSize) + 2 * (y * Width + x) + 1;

        /// <summary>The cells marked as mapped (shown on the automap).</summary>
        public HashSet<(int x, int y)> MappedCells()
        {
            var set = new HashSet<(int, int)>();
            int w = Width, h = Height;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if ((Bytes[CellByte1(x, y)] & MappedBit) != 0) set.Add((x, y));
            return set;
        }

        /// <summary>Marks cells as mapped (never unmarks); cells off the level are ignored. Returns how many were new.</summary>
        public int SetMapped(IEnumerable<(int x, int y)> cells)
        {
            int w = Width, h = Height, added = 0;
            foreach (var (x, y) in cells)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                int o = CellByte1(x, y);
                if ((Bytes[o] & MappedBit) == 0) { Bytes[o] |= MappedBit; added++; }
            }
            return added;
        }

        // ---- doors (docs/formats/saves.md, "Cell records") ----

        public const int CellRecordSize = 16, DoorKind = 1, DoorPositionAt = 6, ExitKind = 8;
        const byte EnabledFlag = 4;
        /// <summary>A door's position byte: 8 closed (as in LEVELS.DAT), 0 fully open (seen in the game).</summary>
        public const int DoorClosed = 8, DoorOpen = 0;

        /// <summary>Every cell record of the file: offset, which set (0 or 1), column. Doors are in set 1.</summary>
        public IEnumerable<(int at, int set, int column)> CellRecords()
        {
            int w = Width, q = Offset(RecordsSection), end = SectionEnd(RecordsSection);
            for (int set = 0; set < 2; set++)
            {
                if (set == 1) q++;   // the moving-doors byte
                for (int x = 0; x < w; x++)
                {
                    if (q + 2 > end) throw new InvalidDataException($"LEV{Number:000}.DAT: cell records run past their section");
                    int n = BitConverter.ToInt16(Bytes, q);
                    q += 2;
                    for (int i = 0; i < n; i++, q += CellRecordSize) yield return (q, set, x);
                }
            }
        }

        /// <summary>Door position (0 open … 8 closed) by cell (x, y), from the door records in either set.</summary>
        public Dictionary<(int x, int y), int> DoorPositions()
        {
            var d = new Dictionary<(int, int), int>();
            foreach (var r in CellRecords())
                if (Bytes[r.at] == DoorKind) d[(Bytes[r.at + 5], Bytes[r.at + 4])] = Bytes[r.at + DoorPositionAt];
            return d;
        }

        /// <summary>Sets the position byte of the door at each given cell; returns how many doors were found.</summary>
        public int SetDoorPositions(IReadOnlyDictionary<(int x, int y), int> positions)
        {
            int found = 0;
            foreach (var r in CellRecords().ToList())
                if (Bytes[r.at] == DoorKind && positions.TryGetValue((Bytes[r.at + 5], Bytes[r.at + 4]), out int p))
                {
                    Bytes[r.at + DoorPositionAt] = (byte)p;
                    found++;
                }
            return found;
        }

        struct Spawn { public int Type, X, Y, Facing; }

        static Spawn[] ReadSpawns(byte[] raw, int at, int n)
        {
            var s = new Spawn[n];
            for (int i = 0; i < n; i++)
            {
                int o = at + SpawnSize * i;
                s[i] = new Spawn
                {
                    Type = BitConverter.ToInt16(raw, o),
                    X = BitConverter.ToInt16(raw, o + 2) << 16 | BitConverter.ToUInt16(raw, o + 4),
                    Y = BitConverter.ToInt16(raw, o + 6) << 16 | BitConverter.ToUInt16(raw, o + 8),
                    Facing = raw[o + 10],
                };
            }
            return s;
        }

        static void PutPosition(byte[] b, int o, Spawn s, uint recordAddress, uint typeAddress)
        {
            Put32(b, o, s.X);
            Put32(b, o + 4, s.Y);
            Put32(b, o + 8, (int)recordAddress);
            Put32(b, o + 12, (int)typeAddress);
        }

        /// <summary>Angle in degrees from the spawn's facing (0-7, eighths counted the other way), cell, type.</summary>
        static void PutRecordStart(byte[] b, int o, Spawn s, int w)
        {
            Put16(b, o, (360 - 45 * (s.Facing & 7)) % 360);
            Put16(b, o + 2, (s.Y >> 16) * w + (s.X >> 16));
            Put16(b, o + 4, s.Type);
        }

        static int Stack(IReadOnlyList<ObjectType> types, int t) => types != null && t >= 0 && t < types.Count ? types[t].StackHeight : 0;

        static int Need16(byte[] raw, int at, int number)
        {
            if (at + 2 > raw.Length) throw new InvalidDataException($"level {number}: cell records run past the end");
            int n = BitConverter.ToInt16(raw, at);
            if (n < 0) throw new InvalidDataException($"level {number}: negative cell record count");
            return n;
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
