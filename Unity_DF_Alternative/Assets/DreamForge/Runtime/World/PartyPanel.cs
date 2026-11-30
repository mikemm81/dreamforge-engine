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
        public string SavePath { get; private set; }
        public string LoadError { get; private set; }
        public TextFile Text => text;
        public int Selected => selected;
        public bool SheetVisible { get => sheetVisible; set => sheetVisible = value; }
        public Texture2D Portrait(int slot) => slot >= 0 && slot < portraits.Length ? portraits[slot] : null;

        void Awake() => loader = GetComponent<LevelLoader>();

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

                savePath ??= FindSave(game, over);
                if (savePath == null) { LoadError = $"no SAVE.DAT found (save folder '{saveFolder}')"; Debug.LogWarning($"[PARTY] {LoadError}"); return false; }
                save = SaveGame.Open(savePath);
                SavePath = savePath;
                for (int i = 0; i < portraits.Length; i++)
                {
                    if (portraits[i] != null) Destroy(portraits[i]);
                    portraits[i] = save.Party[i].IsEmpty ? null : MakePortrait(save.Party[i]);
                }
                if (selected < 0 || selected >= SaveGame.PartySize || save.Party[selected].IsEmpty)
                    selected = Array.FindIndex(save.Party, c => !c.IsEmpty);
                Debug.Log($"[PARTY] {Path.GetFileName(Path.GetDirectoryName(savePath))}/SAVE.DAT '{save.Title}': " +
                          string.Join(", ", save.Party.Where(c => !c.IsEmpty).Select(Summary)));
                return true;
            }
            catch (Exception ex)
            {
                LoadError = $"{ex.GetType().Name}: {ex.Message}";
                Debug.LogWarning($"[PARTY] {LoadError}");
                return false;
            }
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

        Texture2D MakePicture(int entry, string what)
        {
            if (res1 == null || palette == null || entry < 0 || entry >= res1.Entries.Count) return null;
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
            for (int i = 0; i < digits.Length; i++)
                if (digits[i].wasPressedThisFrame && !save.Party[i].IsEmpty) { selected = i; sheetVisible = true; }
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
            if (sheetVisible && selected >= 0) DrawSheet(save.Party[selected]);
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
            float iw = Mathf.Floor(Mathf.Min((colW - 5 * 4) / 6, (h - (ry - y) - 2 * sh - 8) / 4)), ih = iw * 2;
            string hover = null;
            for (int s = 0; s < Character.BackpackSlots; s++)
            {
                var cell = new Rect(rx + (s % 6) * (iw + 4), ry + (s / 6) * (ih + 4), iw, ih);
                Box(cell, new Color(0.18f, 0.15f, 0.1f, 0.9f));
                if (c.Items[s] < 0) continue;
                var icon = ItemIcon(c.Items[s]);
                if (icon != null) GUI.DrawTexture(cell, icon);
                if (cell.Contains(Event.current.mousePosition)) hover = ItemName(c.Items[s]);
            }
            ry += 2 * (ih + 4);
            int carried = c.Items.Take(Character.BackpackSlots).Count(i => i >= 0);
            Draw(new Rect(rx, ry, colW, sh), hover ?? (carried == 0 ? "(empty)" : $"{carried} item(s) - point at one for its name"), hover != null ? pale : Color.gray, small);
            var hint = new GUIStyle(small) { alignment = TextAnchor.UpperRight };
            Draw(new Rect(x, y + 8, w - 12, sh), "1-4 character   C close", Color.gray, hint);
        }

        void OnDestroy()
        {
            foreach (var t in portraits) if (t != null) Destroy(t);
            foreach (var t in icons.Values) if (t != null) Destroy(t);
        }
    }
}
