// SPDX-License-Identifier: GPL-3.0-only
// Checks for SaveFolder against real saves (none are in the repository: pass the folders in).
//   RoundTrip      read a save folder, write it to a scratch folder, compare every file byte for byte;
//                  and write each level's floor list back unchanged, which must also give the same bytes.
//   ReplayStep     for two saves of the same level taken a step apart (an item dropped or picked up), put the
//                  second one's floor list into the first one's level file and compare the parts that items
//                  touch (prefix, header, item section, and everything after it).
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
    }
}
