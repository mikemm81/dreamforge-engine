// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DreamForge.World;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: saved progress.
    ///
    /// What conversations change, kept between Play sessions in a small readable JSON file:
    ///   plot_flags   the plot flags that are set
    ///   items_given  items conversations gave the party (added to the inventory list again when Play starts)
    ///   items_taken  items conversations took (removed from the inventory list when Play starts, if carried)
    /// The file is "progress-&lt;game&gt;.json" in Unity's persistent data folder (<see cref="FilePath"/>; on
    /// Windows %USERPROFILE%\AppData\LocalLow\&lt;company&gt;\&lt;product&gt;\), never in the repository. It is
    /// written every time something in it changes, and read when Play starts. F9 in Play (or the Interactor's
    /// context menu "Clear saved progress") clears it.
    ///
    /// NOT FROM DATA: this is the engine's own file, not the game's save format. The game's saves (SAVE01...)
    /// are read for the party, but where they keep plot flags isn't known yet, and nothing writes them.
    /// Only conversation changes are kept: items picked up from the floor aren't, because the level's own
    /// state (which items are gone) isn't saved either, and keeping one without the other would duplicate them.
    ///
    /// To extend: add a field (a list or a value), write it in <see cref="Save"/>, read it in <see cref="Load"/>,
    /// and reset it in <see cref="Clear"/>. Raise <see cref="Version"/> if the meaning of an old field changes;
    /// unknown fields are ignored when reading, so adding one keeps old files readable.
    /// </summary>
    public sealed class ProgressSave
    {
        /// <summary>The file layout's version, written into the file.</summary>
        public const int Version = 1;

        public readonly HashSet<int> Flags = new HashSet<int>();
        public readonly List<int> ItemsGiven = new List<int>();
        public readonly List<int> ItemsTaken = new List<int>();

        public string Game { get; }
        public string FilePath { get; }
        /// <summary>Whether a file was found and read when this was loaded.</summary>
        public bool LoadedFromFile { get; private set; }

        public ProgressSave(string game, string folder = null)
        {
            Game = game;
            FilePath = Path.Combine(folder ?? Application.persistentDataPath, $"progress-{game}.json");
        }

        /// <summary>Reads the file for <paramref name="game"/>; an empty record if there is none or it can't be read.</summary>
        public static ProgressSave Load(string game, string folder = null)
        {
            var p = new ProgressSave(game, folder);
            if (!File.Exists(p.FilePath)) { Debug.Log($"[PROGRESS] no saved progress yet ({p.FilePath})"); return p; }
            try
            {
                var o = MiniJson.Obj(MiniJson.Parse(File.ReadAllText(p.FilePath)));
                foreach (var v in MiniJson.List(o, "plot_flags")) if (TryInt(v, out int f)) p.Flags.Add(f);
                foreach (var v in MiniJson.List(o, "items_given")) if (TryInt(v, out int i)) p.ItemsGiven.Add(i);
                foreach (var v in MiniJson.List(o, "items_taken")) if (TryInt(v, out int i)) p.ItemsTaken.Add(i);
                p.LoadedFromFile = true;
                Debug.Log($"[PROGRESS] loaded {p.Summary} from {p.FilePath}");
            }
            catch (Exception e) when (e is IOException || e is FormatException)
            {
                Debug.LogError($"[PROGRESS] {p.FilePath} could not be read ({e.Message}); starting with nothing saved");
            }
            return p;
        }

        static bool TryInt(object v, out int i) => int.TryParse(MiniJson.Text(v), NumberStyles.Integer, CultureInfo.InvariantCulture, out i);

        public string Summary => $"{Flags.Count} plot flags, {ItemsGiven.Count} items given, {ItemsTaken.Count} taken";

        /// <summary>Writes the file now.</summary>
        public void Save()
        {
            string List(IEnumerable<int> xs) => "[" + string.Join(", ", xs.Select(x => x.ToString(CultureInfo.InvariantCulture))) + "]";
            var b = new StringBuilder();
            b.Append("{\n");
            b.Append($"  \"version\": {Version},\n");
            b.Append($"  \"game\": \"{Game}\",\n");
            b.Append($"  \"saved\": \"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}\",\n");
            b.Append($"  \"plot_flags\": {List(Flags.OrderBy(f => f))},\n");
            b.Append($"  \"items_given\": {List(ItemsGiven)},\n");
            b.Append($"  \"items_taken\": {List(ItemsTaken)}\n");
            b.Append("}\n");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, b.ToString());
            }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not write {FilePath}: {e.Message}"); }
        }

        /// <summary>Forgets everything and deletes the file.</summary>
        public void Clear()
        {
            Flags.Clear();
            ItemsGiven.Clear();
            ItemsTaken.Clear();
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not delete {FilePath}: {e.Message}"); }
            Debug.Log($"[PROGRESS] cleared ({FilePath})");
        }

        // ---- changes (each one saves) ----

        public void SetFlag(int flag, bool on)
        {
            bool changed = on ? Flags.Add(flag) : Flags.Remove(flag);
            if (changed) Save();
        }

        /// <summary>A conversation gave the party <paramref name="item"/>.</summary>
        public void Gave(int item)
        {
            if (!ItemsTaken.Remove(item)) ItemsGiven.Add(item);   // giving back what was taken cancels out
            Save();
        }

        /// <summary>A conversation took <paramref name="item"/> from the party.</summary>
        public void Took(int item)
        {
            if (!ItemsGiven.Remove(item)) ItemsTaken.Add(item);
            Save();
        }

        /// <summary>Puts the saved item changes into <paramref name="inventory"/> (when Play starts).</summary>
        public void ApplyTo(Inventory inventory)
        {
            foreach (int i in ItemsGiven) inventory.Add(i);
            foreach (int i in ItemsTaken)
            {
                var items = inventory.Items;
                for (int k = 0; k < items.Count; k++) if (items[k] == i) { inventory.RemoveAt(k); break; }
            }
        }
    }
}
