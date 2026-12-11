// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using DreamForge.Data;
using DreamForge.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.World
{
    /// <summary>
    /// The party from a save: portraits, names and hit points along the bottom, and a character sheet (C toggles
    /// it, 1-4 pick the character). Read-only: nothing here changes a character.
    ///
    /// Data: SAVE.DAT (docs/formats/saves.md), names and labels from T, portraits from RES1 (palette 0),
    /// item names from OBJECTS.DAT. NOT FROM DATA: the layout; the game's own panel art isn't drawn yet.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class PartyPanel : MonoBehaviour
    {
        [Tooltip("Save folder inside the game folder, e.g. SAVE01. Empty = the first SAVEnn folder with a SAVE.DAT.")]
        [SerializeField] string saveFolder = "";
        [SerializeField] bool sheetVisible;
        [SerializeField] bool panelVisible = true;

        /// <summary>COLORS palette for portraits in M (docs/formats/images.md).</summary>
        const int PortraitPalette = 0;

        LevelLoader loader;
        SaveGame save;
        TextFile text;
        ResFile res1;
        Palette palette;
        readonly Texture2D[] portraits = new Texture2D[SaveGame.PartySize];
        int selected = -1;
        GUIStyle label, small, shadow;
        Texture2D white;

        public SaveGame Save => save;
        /// <summary>Raised when a save has been read (the saved progress takes it as its base then).</summary>
        public event Action<SaveGame> Loaded;
        /// <summary>A SAVE.DAT to read instead of the game folder's SAVEnn (the remake's own save, set by the
        /// Interactor when one exists). Used only if the file exists.</summary>
        public string PreferredSave { get; set; }
        public string SavePath { get; private set; }
        public string LoadError { get; private set; }
        public TextFile Text => text;
        public int Selected => selected;
        public bool SheetVisible { get => sheetVisible; set => sheetVisible = value; }
        public Texture2D Portrait(int slot) => slot >= 0 && slot < portraits.Length ? portraits[slot] : null;

        readonly System.Collections.Generic.Dictionary<int, Texture2D> faces = new System.Collections.Generic.Dictionary<int, Texture2D>();

        /// <summary>
        /// The picture of face <paramref name="n"/> (a dialogue's "portrait N"): RES1 entry 720 + N, the same
        /// pool the party portraits come from (the men's block). ASSUMED: that "portrait N" indexes this pool.
        /// Null if RES1 isn't loaded or the entry doesn't decode. Cached; the panel owns the texture.
        /// </summary>
        public Texture2D Face(int n)
        {
            if (!faces.TryGetValue(n, out var t))
                faces[n] = t = n < 0 ? null : MakePicture(CharacterText.PortraitEntry + n, $"dialogue face {n}");
            return t;
        }

        CharacterScreen screen;

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            // The game's own character screen draws instead of the sheet below when its art loads (V switches).
            screen = GetComponent<CharacterScreen>();
            if (screen == null) screen = gameObject.AddComponent<CharacterScreen>();
        }

        /// <summary>Whether the game's character screen is drawn instead of the engine's sheet.</summary>
        bool GameScreen => screen != null && screen.Showing;

        /// <summary>LevelLoader calls <see cref="Load"/> in its Awake, before the first level, so the save can
        /// choose where to start. Loads here only if that didn't happen.</summary>
        void Start() { if (save == null && LoadError == null) Load(); }

        /// <summary>Loads the save (and T, RES1, COLORS). Returns false and sets <see cref="LoadError"/> if it can't.</summary>
        public bool Load(string savePath = null)
        {
            LoadError = null;
            if (loader == null) loader = GetComponent<LevelLoader>();
            try
            {
                string game = loader.Game, over = loader.DataFolderOverride;
                string tPath = DataPaths.Resolve(game, "T", over, out string e1);
                string resPath = DataPaths.Resolve(game, "RES1", over, out string e2);
                string colorsPath = DataPaths.Resolve(game, "COLORS", over, out string e3);
                text = tPath != null ? TextFile.Open(tPath) : null;
                res1 = resPath != null ? ResFile.Open(resPath) : null;
                palette = colorsPath != null ? ColorsFile.Open(colorsPath).Get(PortraitPalette) : null;
                if (text == null || res1 == null || palette == null)
                    Debug.LogWarning($"[PARTY] no names or portraits: {e1 ?? e2 ?? e3}");

                if (savePath == null && PreferredSave != null && File.Exists(PreferredSave)) savePath = PreferredSave;
                savePath ??= FindSave(game, over);
                if (savePath == null) { LoadError = $"no SAVE.DAT found (save folder '{saveFolder}')"; Debug.LogWarning($"[PARTY] {LoadError}"); return false; }
                save = SaveGame.Open(savePath);
                SavePath = savePath;
                for (int i = 0; i < portraits.Length; i++)
                {
                    if (portraits[i] != null && !HdArt.IsOverride(portraits[i])) Destroy(portraits[i]);
                    portraits[i] = save.Party[i].IsEmpty ? null : MakePortrait(save.Party[i]);
                }
                if (selected < 0 || selected >= SaveGame.PartySize || save.Party[selected].IsEmpty)
                    selected = Array.FindIndex(save.Party, c => !c.IsEmpty);
                Debug.Log($"[PARTY] {Path.GetFileName(Path.GetDirectoryName(savePath))}/SAVE.DAT '{save.Title}': " +
                          string.Join(", ", save.Party.Where(c => !c.IsEmpty).Select(Summary)));
                Loaded?.Invoke(save);
                return true;
            }
            catch (Exception ex)
            {
                LoadError = $"{ex.GetType().Name}: {ex.Message}";
                Debug.LogWarning($"[PARTY] {LoadError}");
                return false;
            }
        }

        /// <summary>Every SAVE.DAT in the game folder's SAVEnn subfolders, in folder order.</summary>
        public System.Collections.Generic.List<string> ListSaves()
        {
            var list = new System.Collections.Generic.List<string>();
            string init = DataPaths.Resolve(loader.Game, "INIT", loader.DataFolderOverride, out _);
            if (init == null) return list;
            foreach (var f in Directory.GetDirectories(Path.GetDirectoryName(init), "SAVE*").OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                var p = DataPaths.FindFile(new[] { f }, "SAVE.DAT");
                if (p != null) list.Add(p);
            }
            return list;
        }

        /// <summary>The title stored in a save (its first 50 bytes), or null if it can't be read.</summary>
        public static string SaveTitle(string path)
        {
            try
            {
                var b = new byte[SaveGame.TitleSize];
                using (var f = File.OpenRead(path)) if (f.Read(b, 0, b.Length) < b.Length) return null;
                int n = Array.IndexOf(b, (byte)0);
                return System.Text.Encoding.GetEncoding(28591).GetString(b, 0, n < 0 ? b.Length : n).Trim();
            }
            catch (IOException) { return null; }
        }

        string FindSave(string game, string over)
        {
            // Any top-level game file gives the game folder; saves are in its SAVEnn subfolders.
            string init = DataPaths.Resolve(game, "INIT", over, out _);
            if (init == null) return null;
            string dir = Path.GetDirectoryName(init);
            var folders = string.IsNullOrWhiteSpace(saveFolder)
                ? Directory.GetDirectories(dir, "SAVE*").OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                : new[] { Path.Combine(dir, saveFolder.Trim()) }.AsEnumerable();
            foreach (var f in folders)
            {
                var p = DataPaths.FindFile(new[] { f }, "SAVE.DAT");
                if (p != null) return p;
            }
            return null;
        }

        Texture2D MakePortrait(Character c) => MakePicture(CharacterText.PortraitResEntry(c), $"portrait {c.Portrait} of {c.Name}");

        readonly System.Collections.Generic.Dictionary<int, Texture2D> icons = new System.Collections.Generic.Dictionary<int, Texture2D>();

        /// <summary>
        /// The inventory picture of an item type: RES1 entry = OBJECTS.DAT icon (+0x2D). INFERRED from data, not in
        /// docs: 13 of 14 items checked show what their names say (swords, armour, helms, bow, potion, figurine);
        /// the mage spell book has icon 0, a sack.
        /// </summary>
        public Texture2D ItemIcon(int itemType)
        {
            var t = loader.ItemTypes?[itemType];
            if (t == null) return null;
            if (!icons.TryGetValue(t.Icon, out var tex))
                icons[t.Icon] = tex = MakePicture(t.Icon, $"icon {t.Icon} of {t.Name}");
            return tex;
        }

        /// <summary>RES1 entry <paramref name="entry"/> as a texture: the HD override (HD folder\RES1\&lt;entry&gt;.png)
        /// when there is one, otherwise the decoded original. Callers draw it into a rectangle of the original's size.</summary>
        Texture2D MakePicture(int entry, string what)
        {
            if (res1 == null || palette == null || entry < 0 || entry >= res1.Entries.Count) return null;
            var hd = loader.HdArt.Texture("RES1", entry, -1, 1);
            if (hd != null) return hd;
            try
            {
                var sheet = SpriteSheet.Decode(res1.ReadEntry(res1.Entries[entry]));
                byte[] rgba = sheet.ToRgba(0, palette);
                int w = sheet.Width, h = sheet.Height, row = w * 4;
                var flipped = new byte[rgba.Length];   // Unity textures start at the bottom row
                for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * row, flipped, (h - 1 - y) * row, row);
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = $"RES1 entry {entry} ({what})", filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
                t.SetPixelData(flipped, 0);
                t.Apply(false, false);
                return t;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PARTY] {what} (RES1 entry {entry}): {ex.Message}");
                return null;
            }
        }

        // ---- names ----

        public string RaceName(Character c) => Title(CharacterText.Name(text, CharacterText.Race, CharacterText.RaceCount, c.Race));
        public string SexName(Character c) => Title(CharacterText.Name(text, CharacterText.Sex, CharacterText.SexCount, c.Sex));
        public string AlignmentName(Character c) => Title(CharacterText.Name(text, CharacterText.Alignment, CharacterText.AlignmentCount, c.Alignment));

        /// <summary>"Fighter 5 / Mage 4": each class the character has, with its level.</summary>
        public string ClassLine(Character c) => string.Join(" / ", Enumerable.Range(0, Character.Classes)
            .Where(i => c.ClassIds[i] >= 0)
            .Select(i => $"{Title(CharacterText.Name(text, CharacterText.Class, CharacterText.ClassCount, c.ClassIds[i]))} {c.Levels[i]}"));

        public string AbilityLabel(int i) => text?[CharacterText.AbilityLabels + i] ?? new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }[i];

        /// <summary>18/39 for exceptional strength, otherwise the score.</summary>
        public static string AbilityValue(Character c, int i, bool current) =>
            i == 0 && (current ? c.Ability[0] : c.BaseAbility[0]) == 18 && (current ? c.ExceptionalStrength : c.BaseExceptionalStrength) > 0
                ? $"18/{(current ? c.ExceptionalStrength : c.BaseExceptionalStrength):00}"
                : (current ? c.Ability[i] : c.BaseAbility[i]).ToString();

        string ItemName(int type) => type < 0 ? null : Title(loader.ItemTypes != null ? loader.ItemTypes.Name(type) : $"item {type}");

        static string Title(string s) => string.IsNullOrEmpty(s) ? s : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());

        string Summary(Character c) => $"{c.Name} ({RaceName(c)} {ClassLine(c)}, HP {c.HitPoints}/{c.MaxHitPoints})";

        // ---- input and drawing ----

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || save == null) return;
            if (kb.cKey.wasPressedThisFrame) sheetVisible = !sheetVisible;
            if (kb.pKey.wasPressedThisFrame) panelVisible = !panelVisible;
            var digits = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key };
            // while a conversation is open, the number keys pick its choices instead
            for (int i = 0; i < digits.Length && !Interaction.DialogueBox.AnyOpen; i++)
                if (digits[i].wasPressedThisFrame && !save.Party[i].IsEmpty) { selected = i; sheetVisible = true; }
            FreeMouseWhileSheetOpen();
        }

        bool freedMouse;

        /// <summary>The sheet takes the mouse (to move items); walking and looking stop until it closes.</summary>
        void FreeMouseWhileSheetOpen()
        {
            var p = loader.Player;
            if (p == null) return;
            bool open = sheetVisible && selected >= 0;
            if (open && !freedMouse)
            {
                freedMouse = true;
                p.InputEnabled = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (!open && freedMouse)
            {
                freedMouse = false;
                p.InputEnabled = true;
                held = null;
            }
        }

        // ---- moving items (click an item, then where it goes) ----

        ItemPlace? held;
        string moveMessage;

        /// <summary>The item picked to move, if any.</summary>
        public ItemPlace? Held => held;
        public string MoveMessage => moveMessage;

        /// <summary>A click on backpack slot <paramref name="slot"/> of party member <paramref name="character"/>:
        /// picks its item (a second click on it lets go), or puts the picked item there if the slot is empty.</summary>
        public void ClickBackpack(int character, int slot)
        {
            var c = save.Party[character];
            if (c.Items[slot] >= 0)
            {
                bool same = held != null && !held.Value.IsShared && held.Value.Character == character && held.Value.Slot == slot;
                held = same ? (ItemPlace?)null : new ItemPlace(character, slot);
                moveMessage = held != null ? $"moving {ItemName(c.Items[slot])} - pick a slot or Put" : null;
                return;
            }
            if (held != null) MoveHeld(new ItemPlace(character, slot));
        }

        /// <summary>A click on shared inventory entry <paramref name="index"/> picks it; index -1 (the Put box)
        /// puts the picked backpack item into the shared inventory.</summary>
        public void ClickShared(int index)
        {
            var shared = loader.Inventory;
            if (index >= 0 && index < shared.Items.Count)
            {
                held = ItemPlace.InShared(index);
                moveMessage = $"moving {ItemName(shared.Items[index])} - pick a backpack slot";
                return;
            }
            if (held != null && !held.Value.IsShared) MoveHeld(ItemPlace.InShared(-1));
        }

        void MoveHeld(ItemPlace to)
        {
            var from = held.Value;
            int item = from.IsShared ? loader.Inventory.Items[from.Slot] : save.Party[from.Character].Items[from.Slot];
            if (PartyItems.Move(save, loader.Inventory, from, to, out string error))
            {
                moveMessage = $"moved {ItemName(item)} to " + (to.IsShared ? "the shared inventory" : Title(save.Party[to.Character].Name));
                Debug.Log($"[PARTY] {moveMessage} ({from} -> {to})");
            }
            else moveMessage = error;
            held = null;
        }

        void OnGUI()
        {
            if (save == null) return;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 48), wordWrap = false };
                small = new GUIStyle(label) { fontSize = Mathf.Max(10, Screen.height / 60) };
                shadow = new GUIStyle(label);
                white = Texture2D.whiteTexture;
            }
            GUI.depth = 0;   // over the game frame
            var frame = GetComponent<GameFrame>();
            bool framed = frame != null && frame.Showing;   // the frame shows the portraits itself
            if (panelVisible && !framed && !(sheetVisible && selected >= 0)) DrawPanel();   // the sheet covers the panel
            if (sheetVisible && selected >= 0 && !GameScreen) DrawSheet(save.Party[selected]);
        }

        void Draw(Rect r, string s, Color c, GUIStyle st)
        {
            shadow.font = st.font; shadow.fontSize = st.fontSize; shadow.alignment = st.alignment;
            shadow.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), s, shadow);
            st.normal.textColor = c;
            GUI.Label(r, s, st);
        }

        void Box(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = old;
        }

        /// <summary>Opens <paramref name="slot"/>'s character sheet (false for an empty slot).</summary>
        public bool OpenSheet(int slot)
        {
            if (save == null || slot < 0 || slot >= SaveGame.PartySize || save.Party[slot].IsEmpty) return false;
            selected = slot;
            sheetVisible = true;
            return true;
        }

        /// <summary>Whether the plain party panel is on screen (it is hidden under the game frame and the sheet).</summary>
        public bool PanelShowing
        {
            get
            {
                var frame = GetComponent<GameFrame>();
                return save != null && panelVisible && !(frame != null && frame.Showing) && !(sheetVisible && selected >= 0);
            }
        }

        /// <summary>The whole slot of party member <paramref name="i"/> in the plain panel, in GUI coordinates.</summary>
        public Rect PanelSlotRect(int i)
        {
            float ph = Mathf.Round(Screen.height * 0.16f), pw = Mathf.Round(ph * 48f / 80f);
            float slotW = pw + 8 + Mathf.Max(110f, Screen.width * 0.09f), y = Screen.height - ph - 34;
            return new Rect(10 + i * (slotW + 8) - 3, y - 3, slotW + 6, ph + 30);
        }

        void DrawPanel()
        {
            float ph = Mathf.Round(Screen.height * 0.16f), pw = Mathf.Round(ph * 48f / 80f);
            float slotW = pw + 8 + Mathf.Max(110f, Screen.width * 0.09f), x0 = 10, y = Screen.height - ph - 34;
            for (int i = 0; i < SaveGame.PartySize; i++)
            {
                var c = save.Party[i];
                float x = x0 + i * (slotW + 8);
                Box(new Rect(x - 3, y - 3, slotW + 6, ph + 30), i == selected && sheetVisible ? new Color(0.55f, 0.45f, 0.2f, 0.85f) : new Color(0, 0, 0, 0.55f));
                if (c.IsEmpty) { Draw(new Rect(x, y, slotW, 24), $"{i + 1}  (empty)", Color.gray, small); continue; }
                if (portraits[i] != null) GUI.DrawTexture(new Rect(x, y, pw, ph), portraits[i]);
                GetComponent<PortraitEffects>()?.Draw(new Rect(x, y, pw, ph), i);
                float tx = x + pw + 8, tw = slotW - pw - 8;
                Draw(new Rect(tx, y, tw, label.fontSize + 6), $"{i + 1} {Title(c.Name)}", new Color(1, 0.88f, 0.6f), label);
                Draw(new Rect(tx, y + label.fontSize + 6, tw, small.fontSize + 6), ClassLine(c), new Color(0.85f, 0.85f, 0.8f), small);
                // hit point bar
                float frac = c.MaxHitPoints > 0 ? Mathf.Clamp01((float)c.HitPoints / c.MaxHitPoints) : 0;
                var bar = new Rect(x, y + ph + 6, slotW, 16);
                Box(bar, new Color(0.2f, 0.05f, 0.05f, 0.9f));
                Box(new Rect(bar.x, bar.y, bar.width * frac, bar.height), Color.Lerp(new Color(0.8f, 0.15f, 0.1f), new Color(0.2f, 0.75f, 0.25f), frac));
                Draw(new Rect(bar.x + 4, bar.y - 3, bar.width, 22), $"{HpLabel} {c.HitPoints}/{c.MaxHitPoints}", Color.white, small);
            }
            Draw(new Rect(x0, Screen.height - 20, Screen.width, 20), "1-4 character   C sheet   P party", Color.gray, small);
        }

        string HpLabel => text?[60] ?? "H.P.";

        void DrawSheet(Character c)
        {
            float w = Mathf.Min(Screen.width - 20, 680), h = Mathf.Min(Screen.height - 20, 600);
            float x = (Screen.width - w) / 2, y = (Screen.height - h) / 2, lh = label.fontSize + 6, sh = small.fontSize + 5;
            Box(new Rect(x, y, w, h), new Color(0.06f, 0.05f, 0.04f, 0.92f));
            float ph = Mathf.Min(160f, h * 0.36f), pw = ph * 48f / 80f;
            if (portraits[selected] != null) GUI.DrawTexture(new Rect(x + 12, y + 12, pw, ph), portraits[selected]);
            GetComponent<PortraitEffects>()?.Draw(new Rect(x + 12, y + 12, pw, ph), selected);
            float tx = x + 12 + pw + 14, tw = w - (tx - x) - 12, ty = y + 12;
            var gold = new Color(1, 0.88f, 0.6f); var pale = new Color(0.88f, 0.88f, 0.82f);
            void Row(string s, Color col, GUIStyle st, float step) { Draw(new Rect(tx, ty, tw, step), s, col, st); ty += step; }
            Row(Title(c.Name), gold, label, lh);
            Row($"{SexName(c)} {RaceName(c)}, {AlignmentName(c)}", pale, small, sh);
            Row(ClassLine(c), pale, small, sh);
            Row($"{HpLabel} {c.HitPoints}/{c.MaxHitPoints}    THAC0 {c.Thac0}", pale, small, sh);
            Row($"{text?[57] ?? "A.C."} {ArmourClass.Compute(c, loader.ItemTypes)}", pale, small, sh);
            string xp = string.Join(" / ", Enumerable.Range(0, Character.Classes).Where(i => c.ClassIds[i] >= 0).Select(i => c.Experience[i].ToString("N0")));
            Row($"{text?[61] ?? "TOTAL XP"} {xp}", pale, small, sh);
            ty += 6;
            // abilities in two columns of three: STR DEX CON, then INT WIS CHA
            float colA = Mathf.Min(tw / 2, 170);
            for (int i = 0; i < Character.Abilities; i++)
            {
                string cur = AbilityValue(c, i, true), b = AbilityValue(c, i, false);
                Draw(new Rect(tx + (i / 3) * colA, ty + (i % 3) * sh, colA, sh),
                     $"{AbilityLabel(i)}  {cur}" + (cur != b ? $" (base {b})" : ""), pale, small);
            }
            ty += 3 * sh;

            // equipment, then the backpack, below the portrait
            float ey = Mathf.Max(ty, y + 12 + ph) + 10, colW = (w - 36) / 2;
            float lx = x + 12, rx = x + 24 + colW, ly = ey, ry = ey;
            Draw(new Rect(lx, ly, colW, lh), "Equipped", gold, label); ly += lh;
            Draw(new Rect(rx, ry, colW, lh), "Backpack", gold, label); ry += lh;
            for (int s = Character.BackpackSlots; s < Character.ItemSlots; s++)
            {
                string n = ItemName(c.Items[s]);
                Draw(new Rect(lx, ly, colW, sh), $"{Character.SlotNames[s]}: {n ?? "-"}", n != null ? pale : Color.gray, small); ly += sh;
            }
            // backpack: 12 slots, 6 x 2, each icon 16 x 32 pictures; the name of the one under the mouse below
            // then one row of the shared inventory, the same size, and a Put box
            float iw = Mathf.Floor(Mathf.Min((colW - 5 * 4) / 6, (h - (ry - y) - 3 * sh - 16) / 6)), ih = iw * 2;
            string hover = null;
            var ev = Event.current;
            bool click = ev.type == EventType.MouseDown && ev.button == 0;
            var heldColour = new Color(0.75f, 0.6f, 0.2f, 0.95f);
            for (int s = 0; s < Character.BackpackSlots; s++)
            {
                var cell = new Rect(rx + (s % 6) * (iw + 4), ry + (s / 6) * (ih + 4), iw, ih);
                bool isHeld = held != null && !held.Value.IsShared && held.Value.Character == selected && held.Value.Slot == s;
                Box(cell, isHeld ? heldColour : new Color(0.18f, 0.15f, 0.1f, 0.9f));
                bool inside = cell.Contains(ev.mousePosition);
                if (c.Items[s] >= 0)
                {
                    var icon = ItemIcon(c.Items[s]);
                    if (icon != null) GUI.DrawTexture(cell, icon);
                    if (inside) hover = ItemName(c.Items[s]);
                }
                if (click && inside) { ClickBackpack(selected, s); ev.Use(); }
            }
            ry += 2 * (ih + 4);
            var shared = loader.Inventory;
            const int fit = 5;
            int count = shared?.Items.Count ?? 0, shown = Mathf.Min(fit, count);
            Draw(new Rect(rx, ry, colW, sh), $"Shared inventory ({count})" + (count > fit ? $", first {fit} shown" : ""), gold, small);
            ry += sh;
            for (int k = 0; k <= fit; k++)
            {
                var cell = new Rect(rx + k * (iw + 4), ry, iw, ih);
                bool inside = cell.Contains(ev.mousePosition);
                if (k == fit)
                {
                    Box(cell, new Color(0.3f, 0.24f, 0.12f, 0.9f));
                    Draw(new Rect(cell.x, cell.y + ih / 2 - sh / 2, iw + 20, sh), "Put", pale, small);
                    if (inside) hover = "put the picked backpack item in the shared inventory";
                    if (click && inside) { ClickShared(-1); ev.Use(); }
                    continue;
                }
                bool isHeld = held != null && held.Value.IsShared && held.Value.Slot == k;
                Box(cell, isHeld ? heldColour : new Color(0.12f, 0.12f, 0.14f, 0.9f));
                if (k >= shown) continue;
                var icon = ItemIcon(shared.Items[k]);
                if (icon != null) GUI.DrawTexture(cell, icon);
                if (inside) hover = ItemName(shared.Items[k]);
                if (click && inside) { ClickShared(k); ev.Use(); }
            }
            ry += ih + 4;
            int carried = c.Items.Take(Character.BackpackSlots).Count(i => i >= 0);
            Draw(new Rect(rx, ry, colW + 12, sh), hover ?? moveMessage ?? (carried == 0 ? "(empty)" : "click an item, then an empty slot; 1-4 switch"),
                 hover != null ? pale : moveMessage != null ? gold : Color.gray, small);
            var hint = new GUIStyle(small) { alignment = TextAnchor.UpperRight };
            Draw(new Rect(x, y + 8, w - 12, sh), "1-4 character   V game screen   C close", Color.gray, hint);
        }

        void OnDestroy()
        {
            foreach (var t in portraits) if (t != null && !HdArt.IsOverride(t)) Destroy(t);
            foreach (var t in icons.Values) if (t != null && !HdArt.IsOverride(t)) Destroy(t);
            foreach (var t in faces.Values) if (t != null && !HdArt.IsOverride(t)) Destroy(t);
        }
    }
}
