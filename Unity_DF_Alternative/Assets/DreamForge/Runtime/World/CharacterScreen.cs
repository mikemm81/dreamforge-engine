// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using DreamForge.Data;
using DreamForge.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.World
{
    /// <summary>
    /// The game's own character screen: one 80 x 400 column per party slot, each showing a paperdoll with the
    /// backpack, or the character's statistics; the switch box at the top right of a column flips between them.
    /// Clicking a portrait on the play screen (or C) opens it; a right click closes it. V switches to the engine's
    /// own sheet (with the shared inventory) and back.
    ///
    /// Everything is composed in palette indices from the game's pictures (palette 0) and fonts, so the result can
    /// be compared pixel by pixel with screenshots of the original (docs/formats/images.md, "The character screen").
    ///
    /// OBSERVED in the original (DOSBox, quick-start save, black-box): every position below; that party slot n is
    /// column n and an empty slot shows the web picture; that worn pictures are drawn at the mannequin's top left,
    /// the left hand's picture mirrored; the draw order mannequin, armour, shield; the spell book picture; the
    /// fonts, centring and alignment of every text; that a right click closes the screen (Esc and portraits don't).
    /// INFERRED from data, not observed: worn picture = RES1 entry (icon + 360); which mannequin each race and sex
    /// uses; the second picture of an armour pair, and the 19-row (helm) and 18-row (weapons) drop, for the short
    /// mannequins; that the hit point bar shrinks from the top; which ability column is current and which maximum.
    /// NOT KNOWN (shown as found, flagged): which clock picture goes with what weight (frame 0 is drawn, as seen
    /// for both quick-start characters); where the neck, quiver and wrist pictures sit and in what order (drawn at
    /// the mannequin's top left like the rest; inferred). Rings have no figure picture (RES1 427-432 are stubs).
    /// Equipping follows <see cref="EquipRules"/> (what was observed, what is from the manual and what is inferred).
    /// NOT FROM THE GAME: the item name shown under the mouse.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    [DefaultExecutionOrder(-40)]
    public sealed class CharacterScreen : MonoBehaviour
    {
        [Tooltip("Draw the game's own character screen; off = the engine's sheet (V toggles it while open).")]
        [SerializeField] bool useGameArt = true;
        [Tooltip("Refuse equips the character's classes may not use (the manual's and AD&D's rules). Off = like the original, which was seen to let a cleric hold a long sword.")]
        [SerializeField] bool enforceClassRules = true;
        [Tooltip("With HD override files for this screen's art (docs/hd-textures.md), the screen is composed at this many " +
                 "times 320 x 400; pictures without a file are drawn as blocks of their original pixels.")]
        [SerializeField, Range(1, 8)] int hdScale = 4;

        public const int Width = 320, Height = 400, ColumnWidth = 80, Palette0 = 0;

        // ---- pictures (RES2 unless noted) ----
        public const int StatsColumnEntry = 0, EmptyColumnEntry = 2, DollSwitchEntry = 5, ShieldEntry = 6, ClockEntry = 7;
        public const int BackpackEntry = 10, SpellBookEntry = 11;
        public const int TextFontEntry = 0, NumberFontEntry = 1;   // RES0
        /// <summary>RES1 entry of the picture of an item worn on the figure = its icon + this. INFERRED from data:
        /// the 17 helm icons 163-179 line up with the 17 helm pictures 523-539, and the four pieces seen in the
        /// original (elven chain mail 200 -> 560, padded armour 190 -> 550, long sword 40 -> 400, mace 37 -> 397,
        /// shield 31 -> 391, helms 172 -> 532 and 168 -> 528) all match pixel for pixel.</summary>
        public const int WornPictureOffset = 360;
        /// <summary>Item 52, the mage spell book (icon 0): drawn in the backpack with RES2 11 over its cell (observed).</summary>
        public const int SpellBookItem = 52;

        // ---- layout, column-local (OBSERVED) ----
        public const int TopRows = 114, NameY = 2, PortraitX = 3, PortraitY = 16, PortraitH = 80;
        public const int HpBarX = 51, HpBarW = 4, HpBarColour = 67;
        public const int ShieldX = 56, ShieldY = 16, AcTextX = 61, AcTextY = 22, ClockX = 68, ClockY = 16;
        public static readonly RectInt Switch = new RectInt(56, 67, 24, 29);
        public const int DollY = 114, GridY = 296, CellW = 18, CellH = 34, IconX = 5, IconY = 1, GridColumns = 4;
        /// <summary>A mirrored (left hand) picture is drawn so that its pixel x lands on 78 - x (one shield seen).</summary>
        public const int MirrorRight = 79;
        /// <summary>The blue hand runes on every mannequin (doll-local): the character's right hand on the left.</summary>
        public static readonly RectInt RightHandRune = new RectInt(4, 133, 15, 34), LeftHandRune = new RectInt(61, 133, 15, 34);
        /// <summary>Around the tall mannequins' fists (doll-local; the short ones' are <see cref="ShortFistDrop"/> lower).
        /// Measured in RES2 15; a drop there goes to that hand (seen for the left hand).</summary>
        public static readonly RectInt RightFist = new RectInt(6, 56, 22, 24), LeftFist = new RectInt(50, 56, 22, 24);
        public const int ClassY = 123, LevelY = 136, AlignmentY = 149, RaceY = 162;
        public const int AbilityY = 184, AbilityStep = 12, AbilityLabelX = 12, AbilityCurrentRight = 44, AbilityMaxRight = 67;
        public const int AcY = 260, HpY = 274, TotalXpY = 294, TotalXpRowsY = 320, NextXpY = 347, NextXpRowsY = 373;
        public const int XpRowStep = 11, XpClassRight = 34, XpValueRight = 67;

        // races (T 15-23): human, half-elf, halfling, gnome, dwarf, elf, centaur, kenku, drow
        public const int RaceHalfling = 2, RaceGnome = 3, RaceDwarf = 4, RaceCentaur = 6, RaceKenku = 7, RaceDrow = 8;
        /// <summary>Rows the short mannequins' heads and fists sit lower than the tall ones' (measured in RES2 15 and 17).</summary>
        public const int ShortHeadDrop = 19, ShortFistDrop = 18;

        LevelLoader loader;
        PartyPanel party;
        ResFile res0, res1, res2;
        Palette palette;
        GameFont textFont, numberFont;
        readonly Dictionary<(int, int), SpriteSheet> sheets = new Dictionary<(int, int), SpriteSheet>();
        readonly IndexedCanvas canvas = new IndexedCanvas(Width, Height);
        Texture2D texture;
        bool dirty = true;
        readonly bool[] statsView = new bool[SaveGame.PartySize];

        public string LoadError { get; private set; }
        public bool Ready => palette != null && textFont != null && numberFont != null && res1 != null && res2 != null;
        public bool Showing => useGameArt && Ready && party != null && party.Save != null && party.SheetVisible;
        public bool UseGameArt { get => useGameArt; set { useGameArt = value; dirty = true; } }
        public IndexedCanvas Canvas => canvas;

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            party = GetComponent<PartyPanel>();
            EquipRules.EnforceClassRules = enforceClassRules;
        }

        void OnValidate() => EquipRules.EnforceClassRules = enforceClassRules;

        public bool EnforceClassRules { get => enforceClassRules; set { enforceClassRules = value; EquipRules.EnforceClassRules = value; } }

        void Start() => Load();

        public bool Load()
        {
            try
            {
                string Res(string n) => DataPaths.Resolve(loader.Game, n, loader.DataFolderOverride, out _);
                string p0 = Res("RES0"), p1 = Res("RES1"), p2 = Res("RES2"), pc = Res("COLORS");
                if (p0 == null || p1 == null || p2 == null || pc == null) throw new InvalidOperationException("RES0, RES1, RES2 or COLORS not found");
                res0 = ResFile.Open(p0); res1 = ResFile.Open(p1); res2 = ResFile.Open(p2);
                palette = ColorsFile.Open(pc).Get(Palette0);
                textFont = GameFont.Decode(res0.ReadEntry(res0.Entries[TextFontEntry]));
                numberFont = GameFont.Decode(res0.ReadEntry(res0.Entries[NumberFontEntry]));
                textFont.Res = numberFont.Res = "RES0";
                textFont.Entry = TextFontEntry; numberFont.Entry = NumberFontEntry;
                LoadError = null;
                dirty = true;
                return true;
            }
            catch (Exception ex)
            {
                LoadError = $"{ex.GetType().Name}: {ex.Message}";
                Debug.LogWarning($"[CHARSCREEN] {LoadError}");
                return false;
            }
        }

        SpriteSheet Sheet(ResFile res, int which, int entry)
        {
            if (res == null || entry < 0 || entry >= res.Entries.Count) return null;
            if (sheets.TryGetValue((which, entry), out var s)) return s;
            try { s = SpriteSheet.Decode(res.ReadEntry(res.Entries[entry])); }
            catch (Exception) { s = null; }   // header-only stubs (RES1 427-432 ...): nothing to draw
            sheets[(which, entry)] = s;
            return s;
        }

        Picture Res2(int entry, int index = 0) => Picture.Of(Sheet(res2, 2, entry), index, "RES2", entry);
        Picture Res1(int entry, int index = 0) => Picture.Of(Sheet(res1, 1, entry), index, "RES1", entry);

        // ---- what to draw for a character ----

        public static bool IsShort(Character c) => c.Race == RaceHalfling || c.Race == RaceGnome || c.Race == RaceDwarf;

        /// <summary>
        /// RES2 mannequin for a race and sex. INFERRED from the pictures: 12 a man with a black panther (drow:
        /// Drizzt and Guenhwyvar), 13 a centaur (taller, with its own backpack grid), 14 a bird-headed figure
        /// (kenku), 15 and 16 a tall man and woman, 17 and 18 (19 is the same picture) a short man and woman.
        /// Seen: the elf woman and the human man of the quick start wear 15 or 16 (their armour hides the
        /// difference).
        /// </summary>
        public static int MannequinEntry(Character c)
        {
            switch (c.Race)
            {
                case RaceDrow: return 12;
                case RaceCentaur: return 13;
                case RaceKenku: return 14;
            }
            bool woman = c.Sex == 1;
            if (IsShort(c)) return woman ? 18 : 17;
            return woman ? 16 : 15;
        }

        public struct WornPiece { public int Slot, Entry, X, Y; public bool Mirror; public Picture Picture; }

        /// <summary>The pictures drawn on a character's figure, in drawing order, doll-local positions.</summary>
        public List<WornPiece> WornPieces(Character c)
        {
            var list = new List<WornPiece>();
            var items = loader.ItemTypes;
            if (items == null) return list;
            bool shortDoll = IsShort(c);
            void Add(int slot, int dy, bool pairs, bool mirror)
            {
                var t = items[c.Items[slot]];
                if (t == null) return;
                int entry = t.Icon + WornPictureOffset + (pairs && shortDoll ? 1 : 0);
                var p = Res1(entry);
                if (p.IsEmpty) return;
                list.Add(new WornPiece { Slot = slot, Entry = entry, Picture = p, Mirror = mirror, Y = dy, X = mirror ? MirrorRight - p.Width : 0 });
            }
            // Draw order: armour over the mannequin and the shield over the armour are seen; the helm and the
            // right hand don't overlap anything else in the shots, so their place in the order is not known.
            // The quiver, wrists and neck pictures and their short-figure drops are inferred (never seen worn).
            Add(EquipRules.Shoulder, shortDoll ? ShortFistDrop : 0, false, false);   // quiver
            Add(EquipRules.Body, 0, true, false);                                    // armour, cloak or robe (pairs: tall, short)
            Add(EquipRules.Wrists, shortDoll ? ShortFistDrop : 0, false, false);     // bracers, gauntlets
            Add(EquipRules.Neck, shortDoll ? ShortHeadDrop : 0, false, false);       // necklace
            Add(EquipRules.Head, shortDoll ? ShortHeadDrop : 0, false, false);       // helm
            Add(EquipRules.RightHand, shortDoll ? ShortFistDrop : 0, false, false);  // right hand
            Add(EquipRules.LeftHand, shortDoll ? ShortFistDrop : 0, false, true);    // left hand, mirrored
            return list;
        }

        /// <summary>Total weight carried, in the item data's unit (likely half-pounds).</summary>
        public int CarriedWeight(Character c)
        {
            var items = loader.ItemTypes; int w = 0;
            if (items != null) foreach (int i in c.Items) w += items[i]?.Weight ?? 0;
            return w;
        }

        // ---- composing ----

        public void MarkDirty() => dirty = true;

        /// <summary>Draws the whole screen into <see cref="Canvas"/>.</summary>
        public void Compose()
        {
            canvas.Fill(0);
            var save = party?.Save;
            for (int col = 0; col < SaveGame.PartySize; col++)
            {
                int x0 = col * ColumnWidth;
                var c = save?.Party[col];
                if (c == null || c.IsEmpty) { canvas.Draw(Res2(EmptyColumnEntry), x0, 0); continue; }
                bool stats = statsView[col];
                canvas.Draw(Res2(StatsColumnEntry), x0, 0, rows: stats ? int.MaxValue : TopRows);
                DrawTop(c, x0);
                if (stats) DrawStats(c, x0);
                else DrawDoll(c, x0);
            }
        }

        void Centred(GameFont f, string s, int x0, int y, int extra = 0) =>
            canvas.Text(f, s, x0 + (ColumnWidth - f.Measure(s) + extra) / 2, y);

        void RightAligned(GameFont f, string s, int right, int y) => canvas.Text(f, s, right - f.Measure(s), y);

        void DrawTop(Character c, int x0)
        {
            Centred(textFont, c.Name, x0, NameY);
            var port = Res1(CharacterText.PortraitResEntry(c));
            canvas.Draw(port, x0 + PortraitX, PortraitY);
            int bar = c.MaxHitPoints > 0 ? Mathf.Clamp(Mathf.RoundToInt(PortraitH * (float)c.HitPoints / c.MaxHitPoints), 0, PortraitH) : 0;
            canvas.Rect(x0 + HpBarX, PortraitY + PortraitH - bar, HpBarW, bar, HpBarColour);
            canvas.Draw(Res2(ShieldEntry), x0 + ShieldX, ShieldY);
            canvas.Text(numberFont, ArmourClass.Compute(c, loader.ItemTypes).Total.ToString(), x0 + AcTextX, AcTextY);
            canvas.Draw(Res2(ClockEntry, ClockFrame(c)), x0 + ClockX, ClockY);
        }

        /// <summary>Which of the five clock pictures to show. NOT KNOWN how weight picks it: frame 0 is what both
        /// quick-start characters show (carrying 34 and 69 weight units).</summary>
        public int ClockFrame(Character c) => 0;

        void DrawDoll(Character c, int x0)
        {
            canvas.Draw(Res2(DollSwitchEntry), x0 + Switch.x, Switch.y);
            int doll = MannequinEntry(c);
            var dollPic = Res2(doll);
            canvas.Draw(dollPic, x0, DollY);
            foreach (var w in WornPieces(c)) canvas.Draw(w.Picture, x0 + w.X, DollY + w.Y, w.Mirror);
            if (DollY + dollPic.Height <= GridY) canvas.Draw(Res2(BackpackEntry), x0, GridY);   // the centaur's picture has its own
            var items = loader.ItemTypes;
            for (int s = 0; s < Character.BackpackSlots; s++)
            {
                int item = c.Items[s];
                if (item < 0 || (held.HasValue && held.Value.Character == colOf(c) && held.Value.Slot == s)) continue;
                var cell = CellRect(s);
                if (item == SpellBookItem) { canvas.Draw(Res2(SpellBookEntry), x0 + cell.x, cell.y); continue; }
                var t = items?[item];
                if (t != null) canvas.Draw(Res1(t.Icon), x0 + cell.x + IconX, cell.y + IconY);
            }
        }

        int colOf(Character c) => Array.IndexOf(party.Save.Party, c);

        /// <summary>Backpack slot <paramref name="s"/>'s cell, column-local: 4 across, 3 down, 18 x 34 apart.</summary>
        public static RectInt CellRect(int s) => new RectInt((s % GridColumns) * CellW, GridY + (s / GridColumns) * CellH, CellW, CellH);

        string T(int i, string fallback) => party.Text?[i] ?? fallback;

        void DrawStats(Character c, int x0)
        {
            var text = party.Text;
            var classes = Enumerable.Range(0, Character.Classes).Where(i => c.ClassIds[i] >= 0).ToList();
            string ClassName(int i) => CharacterText.Name(text, CharacterText.Class, CharacterText.ClassCount, c.ClassIds[i]);
            Centred(textFont, string.Join("/", classes.Select(ClassName)), x0, ClassY);
            Centred(textFont, $"{T(63, "LEVEL")}  {string.Join("/", classes.Select(i => c.Levels[i]))}", x0, LevelY);
            Centred(textFont, CharacterText.Name(text, CharacterText.Alignment, CharacterText.AlignmentCount, c.Alignment), x0, AlignmentY);
            Centred(textFont, $"{CharacterText.Name(text, CharacterText.Race, CharacterText.RaceCount, c.Race)} {CharacterText.Name(text, CharacterText.Sex, CharacterText.SexCount, c.Sex)}", x0, RaceY);
            for (int i = 0; i < Character.Abilities; i++)
            {
                int y = AbilityY + i * AbilityStep;
                canvas.Text(textFont, T(CharacterText.AbilityLabels + i, "?"), x0 + AbilityLabelX, y);
                RightAligned(textFont, Ability(c, i, true), x0 + AbilityCurrentRight, y);
                RightAligned(textFont, Ability(c, i, false), x0 + AbilityMaxRight, y);
            }
            Centred(textFont, $"{T(57, "A.C.")} {ArmourClass.Compute(c, loader.ItemTypes).Total}", x0, AcY);
            // OBSERVED: this line sits one pixel right of plain centring on both characters (odd widths 33 and 35).
            Centred(textFont, $"{T(60, "H.P.")} {c.HitPoints}/{c.MaxHitPoints}", x0, HpY, extra: 1);
            Centred(textFont, T(61, "TOTAL XP"), x0, TotalXpY);
            XpRows(c, classes, x0, TotalXpRowsY, i => c.Experience[i].ToString());
            Centred(textFont, T(62, "XP TO NEXT LEVEL"), x0, NextXpY);
            XpRows(c, classes, x0, NextXpRowsY, i =>
            {
                long n = Experience.ToNext(c.ClassIds[i], c.Levels[i], c.Experience[i]);
                return n < 0 ? "?" : n.ToString();
            });
        }

        /// <summary>One row per class, 11 apart, centred on <paramref name="centreY"/> (seen for one and two classes).</summary>
        void XpRows(Character c, List<int> classes, int x0, int centreY, Func<int, string> value)
        {
            int y = centreY - ((classes.Count - 1) * XpRowStep + 1) / 2;
            foreach (int i in classes)
            {
                RightAligned(textFont, CharacterText.Name(party.Text, CharacterText.Class, CharacterText.ClassCount, c.ClassIds[i]), x0 + XpClassRight, y);
                RightAligned(textFont, value(i), x0 + XpValueRight, y);
                y += XpRowStep;
            }
        }

        /// <summary>
        /// "09", "18" or "18/39" (OBSERVED: two digits; exceptional strength after a slash). Left column = current,
        /// right = maximum (INFERRED: the two are equal in every shot). 18/100 is written 18/00 (published AD&amp;D).
        /// </summary>
        public static string Ability(Character c, int i, bool current)
        {
            int v = current ? c.Ability[i] : c.BaseAbility[i];
            int e = current ? c.ExceptionalStrength : c.BaseExceptionalStrength;
            if (i == 0 && v == 18 && e > 0) return $"18/{e % 100:00}";
            return v.ToString("00");
        }

        // ---- showing and input ----

        void Update()
        {
            if (!(party != null && party.SheetVisible)) { held = null; return; }
            var kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame) { useGameArt = !useGameArt; held = null; }
        }

        public static Vector2Int? ScreenPixel(Vector2 gui)
        {
            var r = GameFrame.ScreenRect();
            if (!r.Contains(gui)) return null;
            return new Vector2Int(Mathf.FloorToInt((gui.x - r.x) * Width / r.width), Mathf.FloorToInt((gui.y - r.y) * Height / r.height));
        }

        /// <summary>Flips party slot <paramref name="col"/> between paperdoll and statistics.</summary>
        public void Toggle(int col) { if (col >= 0 && col < statsView.Length) { statsView[col] = !statsView[col]; dirty = true; } }
        public bool StatsView(int col) => col >= 0 && col < statsView.Length && statsView[col];

        ItemPlace? held;
        string message;

        /// <summary>What is under screen pixel <paramref name="p"/>: a slot of a character (0-20), or -1.</summary>
        public int SlotAt(Vector2Int p, out int col)
        {
            col = p.x / ColumnWidth;
            var c = party.Save.Party[col];
            if (c.IsEmpty || statsView[col]) return -1;
            int lx = p.x - col * ColumnWidth, ly = p.y;
            if (ly >= GridY)
            {
                int s = (ly - GridY) / CellH * GridColumns + lx / CellW;
                return lx < GridColumns * CellW && s < Character.BackpackSlots ? s : -1;
            }
            if (ly < DollY) return -1;
            int dy = ly - DollY;
            foreach (var w in Enumerable.Reverse(WornPieces(c)))
            {
                int px = w.Mirror ? w.Picture.Width - 1 - (lx - w.X) : lx - w.X;
                if (w.Picture.Opaque(px, dy - w.Y)) return w.Slot;
            }
            var d = new Vector2Int(lx, dy);
            if (RightHandRune.Contains(d)) return EquipRules.Ring1;   // the manual: rings go on the hand pictures
            if (LeftHandRune.Contains(d)) return EquipRules.Ring2;    // (which ring slot is which side: inferred)
            int fist = IsShort(c) ? ShortFistDrop : 0;
            if (RightFist.Contains(new Vector2Int(lx, dy - fist))) return EquipRules.RightHand;
            if (LeftFist.Contains(new Vector2Int(lx, dy - fist))) return EquipRules.LeftHand;
            return Figure;   // the figure, but no drawn piece
        }

        /// <summary><see cref="SlotAt"/>: on the figure but not on a worn picture or a hand.</summary>
        public const int Figure = -2;

        /// <summary>
        /// Clicks on the paperdoll: an item is picked up, then put where the next click is. A backpack cell takes
        /// it there. On the figure, an item that is worn goes to its own slot wherever it is dropped, and anything
        /// else goes to the hand it was dropped on, or the right hand (both observed in the original); a ring goes
        /// to the ring picture it was dropped on, or the first free ring slot (inferred). The move happens only
        /// if <see cref="EquipRules.Refusal"/> allows it, and an item in the way, which goes back where the held
        /// one came from, must be allowed there too; otherwise nothing moves and the reason is shown.
        /// </summary>
        public void Click(Vector2Int p)
        {
            var save = party.Save;
            int slot = SlotAt(p, out int col);
            if (Switch.Contains(new Vector2Int(p.x - col * ColumnWidth, p.y)) && !save.Party[col].IsEmpty) { Toggle(col); return; }
            if (slot == -1 || (slot == Figure && held == null)) return;
            var c = save.Party[col];
            if (held == null)
            {
                if (c.Items[slot] >= 0) { held = new ItemPlace(col, slot); message = null; dirty = true; }
                return;
            }
            var from = held.Value;
            held = null; dirty = true;
            message = Drop(from, col, slot).Error;
        }

        public struct DropResult { public bool Moved; public int Slot; public string Error; }

        /// <summary>Puts the item at <paramref name="from"/> where a click on <paramref name="slot"/> (a slot or
        /// <see cref="Figure"/>) of party member <paramref name="col"/> sends it, if the rules allow.</summary>
        public DropResult Drop(ItemPlace from, int col, int slot)
        {
            var save = party.Save;
            var owner = save.Party[from.Character];
            var c = save.Party[col];
            var items = loader.ItemTypes;
            int item = owner.Items[from.Slot];
            var t = items?[item];
            int target = slot >= 0 && slot < Character.BackpackSlots ? slot : Target(t, slot, c);
            if (from.Character == col && from.Slot == target) return new DropResult { Slot = target };
            string why = EquipRules.Refusal(c, t, target);
            int there = c.Items[target];
            if (why == null && there >= 0)
            {
                string back = EquipRules.Refusal(owner, items?[there], from.Slot);
                if (back != null) why = $"{items?.Name(there)} can't take its place: {back}";
            }
            if (why != null)
            {
                Debug.Log($"[CHARSCREEN] refused: {t?.Name} to {Character.SlotNames[target]} of {c.Name}: {why}");
                return new DropResult { Slot = target, Error = why };
            }
            owner.Items[from.Slot] = there;   // a swap when the place was taken
            c.Items[target] = item;
            PartyItems.RaiseChanged();
            Debug.Log($"[CHARSCREEN] {t?.Name} from {Character.SlotNames[from.Slot]} of {owner.Name} to {Character.SlotNames[target]} of {c.Name}" +
                      (there >= 0 ? $" ({items?.Name(there)} back to {Character.SlotNames[from.Slot]})" : ""));
            return new DropResult { Moved = true, Slot = target };
        }

        /// <summary>Which slot a drop on the figure (<paramref name="clicked"/>: a worn slot, a hand, a ring
        /// picture or <see cref="Figure"/>) sends the item to.</summary>
        public static int Target(ItemType t, int clicked, Character c)
        {
            int worn = EquipRules.WornSlot(t);
            if (worn == EquipRules.Ring1)
            {
                if (EquipRules.IsRing(clicked)) return clicked;
                return c.Items[EquipRules.Ring1] < 0 ? EquipRules.Ring1 : c.Items[EquipRules.Ring2] < 0 ? EquipRules.Ring2 : EquipRules.Ring1;
            }
            if (worn >= 0) return worn;                                  // observed: a cloak dropped on the head goes on the body
            if (EquipRules.IsHand(clicked)) return clicked;              // observed: a shield dropped on the empty left fist
            if (clicked == EquipRules.Ring2) return EquipRules.LeftHand; // inferred: the hand next to that ring picture
            return EquipRules.RightHand;                                 // observed: a scroll or shield dropped on the head
        }

        string Hover(Vector2Int p)
        {
            int slot = SlotAt(p, out int col);
            int lx = p.x - col * ColumnWidth;
            var c = party.Save.Party[col];
            if (c.IsEmpty) return null;
            if (p.y >= ClockY && p.y < ClockY + 24 && lx >= ClockX && lx < ClockX + 16)
                return $"carrying {CarriedWeight(c)} weight units (likely half-pounds); how the clock reads them is not known";
            if (p.y >= ShieldY && p.y < ShieldY + 24 && lx >= ShieldX && lx < ShieldX + 16)
                return $"A.C. {ArmourClass.Compute(c, loader.ItemTypes)}";
            if (slot < 0) return null;
            int item = c.Items[slot];
            if (item < 0) return null;
            string name = loader.ItemTypes?.Name(item);
            if (slot == ArmourClass.UnavailableHand(c, loader.ItemTypes)) name += " (unavailable: a two-handed item is in the other hand)";
            return name;
        }

        GUIStyle tip, tipShadow;

        void OnGUI()
        {
            if (!Showing) return;
            GUI.depth = -10;   // over the play screen and the party panel, under the cursor
            if (dirty || texture == null)
            {
                Compose();
                UpdateTexture();
                dirty = false;
            }
            var r = GameFrame.ScreenRect();
            var old = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.DrawTexture(r, texture);

            var ev = Event.current;
            var p = ScreenPixel(ev.mousePosition);
            if (ev.type == EventType.MouseDown && ev.button == 1) { party.SheetVisible = false; held = null; ev.Use(); return; }
            if (ev.type == EventType.MouseDown && ev.button == 0 && p.HasValue) { Click(p.Value); ev.Use(); }

            float kx = r.width / Width, ky = r.height / Height;
            if (held != null)
            {
                // the picked item rides under the pointer, like an icon 16 x 32 screen pixels
                int item = party.Save.Party[held.Value.Character].Items[held.Value.Slot];
                var icon = party.ItemIcon(item);
                if (icon != null) GUI.DrawTexture(new Rect(ev.mousePosition.x - 8 * kx, ev.mousePosition.y - 16 * ky, 16 * kx, 32 * ky), icon);
            }
            string s = p.HasValue ? Hover(p.Value) : null;
            s = s ?? message;
            if (s == null) return;
            if (tip == null) { tip = new GUIStyle(GUI.skin.label) { wordWrap = false, alignment = TextAnchor.LowerCenter }; tipShadow = new GUIStyle(tip); }
            tip.fontSize = tipShadow.fontSize = Mathf.Max(11, Mathf.RoundToInt(r.height / 50));
            tip.normal.textColor = new Color(1f, 0.9f, 0.6f); tipShadow.normal.textColor = Color.black;
            var tr = new Rect(r.x, r.yMax - tip.fontSize * 2 - 4, r.width, tip.fontSize * 2);
            GUI.Label(new Rect(tr.x + 1, tr.y + 1, tr.width, tr.height), s, tipShadow);
            GUI.Label(tr, s, tip);
        }

        HdComposer hdComposer;

        /// <summary>Whether any of this screen's art has an HD override file (RES0 cursors/effects aside, fonts only when allowed).</summary>
        public bool UsesHd => loader.HdArt.HasAny("RES1") || loader.HdArt.HasAny("RES2") || loader.HdArt.HasAny("RES0");

        /// <summary>The composed screen into <see cref="texture"/>: the indexed original, or with HD overrides
        /// composed again at <see cref="hdScale"/> times the size.</summary>
        void UpdateTexture()
        {
            bool hd = UsesHd;
            int s = hd ? hdScale : 1;
            if (texture != null && texture.width != Width * s) { Destroy(texture); texture = null; }
            if (texture == null)
                texture = new Texture2D(Width * s, Height * s, TextureFormat.RGBA32, false)
                { name = "character screen", filterMode = hd ? FilterMode.Bilinear : FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            if (!hd) { texture.SetPixelData(canvas.ToRgba(palette, true), 0); texture.Apply(false, false); return; }
            if (hdComposer == null || hdComposer.Scale != s) hdComposer = new HdComposer(Width, Height, s);
            hdComposer.Compose(canvas, palette, loader.HdArt);
            texture.SetPixels32(hdComposer.BottomUp());
            texture.Apply(false, false);
        }

        /// <summary>Writes the screen as composed with HD overrides (at the HD scale) as a PNG; returns how many
        /// pictures came from override files.</summary>
        public int SaveHdPng(string path)
        {
            Compose();
            var c = new HdComposer(Width, Height, hdScale);
            c.Compose(canvas, palette, loader.HdArt);
            var t = new Texture2D(Width * hdScale, Height * hdScale, TextureFormat.RGBA32, false);
            t.SetPixels32(c.BottomUp());
            t.Apply(false, false);
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
            Destroy(t);
            dirty = true;
            return c.OverridesDrawn;
        }

        /// <summary>Writes the composed screen as a PNG (320 x 400) for comparing with screenshots of the original.</summary>
        public string SavePng(string path)
        {
            Compose();
            var t = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            t.SetPixelData(canvas.ToRgba(palette, true), 0);
            t.Apply(false, false);
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
            Destroy(t);
            dirty = true;
            return path;
        }

        void OnDestroy() { if (texture != null) Destroy(texture); }
    }
}
