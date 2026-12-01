// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DreamForge.Data;
using DreamForge.Formats;
using UnityEngine;

namespace DreamForge.World
{
    /// <summary>
    /// "Export ALL remaining art for HD": every picture of the 2D-art files (RES0, RES1, RES2, RES7, RES8; RES3
    /// and RES4 have their own export) written as PNG with transparency to "HD folder\originals\&lt;RES&gt;\",
    /// named like the override files (<see cref="HdArt.FileName"/>), with "manifest.txt" per RES saying what each
    /// picture is and whether the engine draws it. Fonts (RES0 0-10) are exported glyph by glyph and flagged.
    /// All pictures use palette 0, the one the engine draws them with; RES2 95 (the play screen) is exported as
    /// shown, with the observed colour shift. The output is game art: it must never be committed.
    /// </summary>
    public static class HdArtExport
    {
        public static readonly string[] Files = { "RES0", "RES1", "RES2", "RES7", "RES8" };

        public static string Run(LevelLoader loader)
        {
            string hd = loader.HdFolder;
            if (hd == null) { Debug.LogWarning("[HD] no HD folder"); return null; }
            string colorsPath = DataPaths.Resolve(loader.Game, "COLORS", loader.DataFolderOverride, out string ce);
            if (colorsPath == null) { Debug.LogWarning($"[HD] {ce}"); return null; }
            var palette = ColorsFile.Open(colorsPath).Get(0);
            var summary = new StringBuilder();
            foreach (string res in Files)
            {
                string path = DataPaths.Resolve(loader.Game, res, loader.DataFolderOverride, out _);
                if (path == null) continue;
                var r = ExportFile(res, ResFile.Open(path), palette, Path.Combine(hd, "originals", res), loader.ItemTypes);
                summary.Append($"{res}: {r}\n");
            }
            string s = summary.ToString().TrimEnd();
            Debug.Log($"[HD] exported 2D art to {Path.Combine(hd, "originals")}\n{s}");
            return s;
        }

        static string ExportFile(string res, ResFile file, Palette palette, string outDir, ItemTypes items)
        {
            Directory.CreateDirectory(outDir);
            var manifest = new StringBuilder();
            manifest.AppendLine($"{res}: every picture, as PNG with transparency (palette 0). Override one by putting a file of the same name in <HD folder>\\{res}\\.");
            manifest.AppendLine("Names: <entry>.png for an entry of one picture, <entry>_<frame>.png for each picture of an entry of several.");
            manifest.AppendLine("Columns: file, size, transparency, drawn by the engine, what it is.");
            manifest.AppendLine();
            int entries = 0, pictures = 0, fonts = 0, blank = 0, failed = 0; long bytes = 0;
            for (int e = 0; e < file.Entries.Count; e++)
            {
                byte[] data;
                try { data = file.ReadEntry(file.Entries[e]); } catch (Exception) { continue; }
                if (data.Length < 3 || data[0] != 'E' || data[1] != 'H' || (data[2] != SpriteSheet.Type && data[2] != SpriteSheet.TableType)) continue;
                SpriteSheet sheet;
                try { sheet = SpriteSheet.Decode(data); }
                catch (Exception) { failed++; manifest.AppendLine($"{e}\t-\t-\t-\theader only, no pixels"); continue; }
                entries++;
                bool font = HdArt.IsFont(res, e);
                foreach (var (frame, pic0) in HdArt.Pictures(sheet))
                {
                    var pic = pic0;
                    if (HdArt.AllTransparent(pic)) { blank++; continue; }
                    string name = HdArt.FileName(e, frame, sheet.Count);
                    byte[] rgba = HdArt.PictureRgba(pic, palette);
                    if (res == "RES2" && e == GameFrame.ScreenEntry) rgba = PlayScreenAsShown(pic, palette);
                    byte[] png = HdArt.Png(rgba, pic.Width, pic.Height);
                    File.WriteAllBytes(Path.Combine(outDir, name + ".png"), png);
                    bytes += png.Length;
                    pictures++;
                    if (font) fonts++;
                    bool transparent = pic.Transparent != SpriteSheet.NoTransparency;
                    manifest.AppendLine($"{name}.png\t{pic.Width}x{pic.Height}\t{(transparent ? "transparent" : "opaque")}\t{(Drawn(res, e) ? "drawn" : "-")}\t{What(res, e, frame, items)}");
                }
            }
            manifest.Insert(0, $"{entries} entries, {pictures} pictures ({fonts} font glyphs), {blank} blank pictures skipped, {failed} header-only entries.\n");
            File.WriteAllText(Path.Combine(outDir, "manifest.txt"), manifest.ToString());
            return $"{entries} entries, {pictures} pictures ({fonts} of them font glyphs, flagged), {blank} blank skipped, {failed} header-only; {bytes / 1024} KB";
        }

        /// <summary>The play screen as the engine shows it: colours 104-127 shifted (observed in the original).</summary>
        static byte[] PlayScreenAsShown(Picture p, Palette palette)
        {
            var o = new byte[p.Width * p.Height * 4];
            for (int i = 0; i < p.Width * p.Height; i++)
            {
                int k = p.Pixels[p.Start + i];
                if (k >= GameFrame.ShiftedFirst && k <= GameFrame.ShiftedLast) k = Math.Min(255, k + GameFrame.ObservedColourShift);
                o[i * 4] = palette.Rgb[k * 3]; o[i * 4 + 1] = palette.Rgb[k * 3 + 1]; o[i * 4 + 2] = palette.Rgb[k * 3 + 2]; o[i * 4 + 3] = 255;
            }
            return o;
        }

        static readonly Dictionary<int, string> Res2Names = new Dictionary<int, string>
        {
            { 0, "character screen: statistics column (its top 114 rows also head the paperdoll view)" },
            { 2, "character screen: empty party slot (spider web)" },
            { 5, "character screen: paperdoll/statistics switch box" },
            { 6, "character screen: armour class shield" },
            { 7, "character screen: weight clock" },
            { 10, "character screen: backpack grid" },
            { 11, "character screen: mage spell book in the backpack" },
            { 12, "mannequin: drow man with panther" }, { 13, "mannequin: centaur (with its own backpack grid)" },
            { 14, "mannequin: kenku" }, { 15, "mannequin: tall man" }, { 16, "mannequin: tall woman" },
            { 17, "mannequin: short man" }, { 18, "mannequin: short woman" }, { 19, "mannequin: short woman (copy of 18, not drawn)" },
            { 95, "play screen (exported as shown: colours 104-127 shifted by 48; the black viewport is made see-through when drawn)" },
        };

        static readonly string[] CursorNames =
        {
            "pointer", "talk", "attack", "turn left", "forward", "turn right", "turn around left", "turn around right",
            "strafe left", "back", "strafe right", "hand",
        };

        /// <summary>Whether the engine draws this entry somewhere (as of this version).</summary>
        static bool Drawn(string res, int e)
        {
            switch (res)
            {
                case "RES0": return e == 0 || e == 1 || e == MouseControls.CursorEntry || PortraitEffects.Sets.Contains(e);
                case "RES1": return true;   // icons, worn pictures, portraits: any may be drawn depending on the party
                case "RES2": return Res2Names.ContainsKey(e) && e != 19;
            }
            return false;
        }

        static string What(string res, int e, int frame, ItemTypes items)
        {
            if (res == "RES0")
            {
                if (HdArt.IsFont(res, e))
                {
                    char c = (char)Math.Max(0, frame);
                    string ch = c > 32 && c < 127 ? $" '{c}'" : "";
                    return $"FONT {e}, glyph {frame}{ch} - FLAGGED: not overridden unless HD fonts are switched on; upscalers make small text worse" +
                           (e == 0 ? " (font 0: the character screen's white text)" : e == 1 ? " (font 1: the black AC digits)" : "");
                }
                if (e == MouseControls.CursorEntry) return $"cursor {frame}: {(frame >= 0 && frame < CursorNames.Length ? CursorNames[frame] : "not used")}";
                if (PortraitEffects.Sets.Contains(e)) return $"portrait effect, frame {frame} (drawn over a portrait; which spell or state is not known)";
                return "not drawn by the engine; use not known";
            }
            if (res == "RES1")
            {
                var parts = new List<string>();
                if (items != null)
                {
                    var icon = Enumerable.Range(0, items.Count).Select(i => items[i]).Where(t => t != null && t.Icon == e && t.Name.Length > 0).Select(t => t.Name).Distinct().ToList();
                    if (icon.Count > 0) parts.Add("item icon: " + Few(icon));
                    var worn = Enumerable.Range(0, items.Count).Select(i => items[i]).Where(t => t != null && t.Icon + CharacterScreen.WornPictureOffset == e && t.Name.Length > 0).Select(t => t.Name).Distinct().ToList();
                    if (worn.Count > 0) parts.Add("worn on the figure: " + Few(worn) + " (tall figures)");
                    var shortPic = Enumerable.Range(0, items.Count).Select(i => items[i]).Where(t => t != null && (t.Kind == EquipRules.KindArmour || t.Kind == EquipRules.KindCloak) && t.Icon + CharacterScreen.WornPictureOffset + 1 == e && t.Name.Length > 0).Select(t => t.Name).Distinct().ToList();
                    if (shortPic.Count > 0) parts.Add("worn on the figure: " + Few(shortPic) + " (short figures)");
                }
                if (e >= 720 && e <= 767) parts.Add($"portrait (men's faces 720-767), number {e - 720}");
                else if (e >= 768 && e <= 802) parts.Add($"portrait (women's faces 768-802), number {e - 768}");
                return parts.Count > 0 ? string.Join("; ", parts) : "use not known (not an item icon, worn picture or party portrait)";
            }
            if (res == "RES2") return Res2Names.TryGetValue(e, out var n) ? n + (frame >= 0 ? $", frame {frame}" : "") : "not drawn by the engine; use not known";
            return "not drawn by the engine; use not known";
        }

        static string Few(List<string> names) => names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more";
    }
}
