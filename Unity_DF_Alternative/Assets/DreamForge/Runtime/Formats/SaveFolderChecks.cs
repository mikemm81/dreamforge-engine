// SPDX-License-Identifier: GPL-3.0-only
// Checks for SaveFolder against real saves (none are in the repository: pass the folders in).
//   RoundTrip      read a save folder, write it to a scratch folder, compare every file byte for byte;
//                  and write each level's floor list back unchanged, which must also give the same bytes.
//   ReplayStep     for two saves of the same level taken a step apart (an item dropped or picked up), put the
//                  second one's floor list into the first one's level file and compare the parts that items
//                  touch (prefix, header, item section, and everything after it).
//   FreshLevel     build a level file from LEVELS.DAT (LevelSave.FromLevel) and compare it, section by section,
//                  with a file the game wrote for the same level; lists where they differ.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DreamForge.Formats
{
    public static class SaveFolderChecks
    {
        /// <summary>Returns a report; <paramref name="ok"/> is false if any file differs.</summary>
        public static string RoundTrip(string folder, string scratch, out bool ok)
        {
            ok = true;
            var r = new StringBuilder();
            var s = SaveFolder.Read(folder);
            string outDir = Path.Combine(scratch, "roundtrip-" + Path.GetFileName(folder.TrimEnd('/', '\\')));
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            s.Write(outDir);
            var names = Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var name in names)
            {
                string copy = Path.Combine(outDir, name.ToUpperInvariant());
                bool same = File.Exists(copy) && File.ReadAllBytes(Path.Combine(folder, name)).SequenceEqual(File.ReadAllBytes(copy));
                ok &= same;
                r.Append($"  {name}: written back {(same ? "identical" : "DIFFERENT")}\n");
            }
            foreach (var kv in s.Levels)
            {
                var before = (byte[])kv.Value.Bytes.Clone();
                var items = kv.Value.FloorItems();
                kv.Value.SetFloorItems(items);
                bool same = before.SequenceEqual(kv.Value.Bytes);
                ok &= same;
                r.Append($"  {SaveFolder.LevelFileName(kv.Key)}: {items.Count} floor items; floor list rewritten unchanged {(same ? "identical" : "DIFFERENT")}\n");
            }
            var save = s.Save;
            r.Append($"  SAVE.DAT '{save.Title}': level {save.Level} at ({save.X:0.###}, {save.Y:0.###}) angle {save.Angle}, cursor item {save.CursorItem}, " +
                     $"plot flag bits set: {string.Join(" ", save.Flags())}\n");
            Directory.Delete(outDir, true);
            return r.ToString();
        }

        /// <summary>Puts <paramref name="after"/>'s floor list for <paramref name="level"/> into <paramref name="before"/>'s and compares.</summary>
        public static string ReplayStep(string before, string after, int level, out bool ok)
        {
            var a = SaveFolder.Read(before).Levels[level];
            var b = SaveFolder.Read(after).Levels[level];
            var items = b.FloorItems();
            a.SetFloorItems(items);
            var r = new StringBuilder($"  {Path.GetFileName(before)} -> {Path.GetFileName(after)}, level {level}: {items.Count} floor items; ");
            ok = a.Bytes.Length == b.Bytes.Length;
            if (!ok) { r.Append($"length {a.Bytes.Length} vs {b.Bytes.Length}: DIFFERENT\n"); return r.ToString(); }
            // compared: the prefix and header, and from the item section on. The NPC and object sections (and the
            // cells and records) hold run-time state that changes on its own between two saves, so they are skipped.
            var ranges = new List<(string name, int from, int to)>
            {
                ("prefix and header", 0, LevelSave.PrefixSize + LevelSave.HeaderSize),
                ("items and after", a.Offset(LevelSave.ItemSection), a.Bytes.Length),
            };
            foreach (var (name, from, to) in ranges)
            {
                int diff = 0, first = -1;
                for (int i = from; i < to; i++) if (a.Bytes[i] != b.Bytes[i]) { diff++; if (first < 0) first = i; }
                ok &= diff == 0;
                r.Append($"{name} {(diff == 0 ? "identical" : $"{diff} bytes DIFFERENT (first at 0x{first:X})")}; ");
            }
            r.Append('\n');
            return r.ToString();
        }

        static readonly string[] SectionNames = { "header and cells", "cell records", "NPCs", "objects", "items", "triggers", "automap" };

        /// <summary>
        /// Compares LevelSave.FromLevel for <paramref name="number"/> with <paramref name="gameFile"/>. <paramref name="ok"/>
        /// is true when the section sizes match; the report lists the bytes that differ in each section.
        /// </summary>
        public static string FreshLevel(string levelsDat, string npcsDat, string init, int number, string gameFile, out bool ok)
        {
            var r = new StringBuilder();
            var fresh = LevelSave.FromLevel(number, LevelsFile.Open(levelsDat).ReadRaw(number), NpcTypes.Open(npcsDat), GameInit.Open(init).ObjectTypes);
            var game = new LevelSave(number, File.ReadAllBytes(gameFile));
            ok = fresh.Bytes.Length == game.Bytes.Length;
            r.Append($"level {number}: built {fresh.Bytes.Length} bytes, game {game.Bytes.Length}\n");
            for (int s = 0; s < LevelSave.Sections; s++)
            {
                int a = fresh.Offset(s), b = game.Offset(s);
                int ae = s + 1 < LevelSave.Sections ? fresh.Offset(s + 1) : fresh.Bytes.Length;
                int be = s + 1 < LevelSave.Sections ? game.Offset(s + 1) : game.Bytes.Length;
                if (ae - a != be - b) { ok = false; r.Append($"  {SectionNames[s]}: {ae - a} bytes, game {be - b}\n"); continue; }
                var diff = new List<int>();
                for (int k = 0; k < ae - a; k++) if (fresh.Bytes[a + k] != game.Bytes[b + k]) diff.Add(k);
                r.Append($"  {SectionNames[s]}: {ae - a} bytes, {diff.Count} differ");
                if (diff.Count > 0) r.Append(" at " + string.Join(" ", diff.Take(16).Select(k => $"0x{k:X}")) + (diff.Count > 16 ? " ..." : ""));
                r.Append('\n');
            }
            return r.ToString();
        }
    }
}
