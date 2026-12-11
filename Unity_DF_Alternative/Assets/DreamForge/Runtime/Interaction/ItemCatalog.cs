// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Text;
using DreamForge.Formats;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>One entry of items.json: {"id", "name", "category", ...any other fields}.</summary>
    public sealed class ItemRecord
    {
        public string Id;
        public string Name;
        public string Category;
        /// <summary>Every other field of the entry ("weight", "damage", "text", ...), in file order, as text.</summary>
        public readonly List<KeyValuePair<string, string>> Stats = new List<KeyValuePair<string, string>>();
        /// <summary>True when the entry came from the sample file, not the extracted game data.</summary>
        public bool IsSample;

        /// <summary>A stat by name, or null.</summary>
        public string Stat(string key)
        {
            foreach (var kv in Stats) if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }

        /// <summary>The examine text: the "text" field, or "description", or null.</summary>
        public string Text => Stat("text") ?? Stat("description") ?? Written;

        /// <summary>Description from item_descriptions.jsonl, matched by item name. Null if none.</summary>
        public string Written;
    }

    /// <summary>
    /// SECTION: item handling (data).
    ///
    /// Loads items.json (see <see cref="ExtractedData"/> for where it is found) and answers "what is item N?"
    /// for examining, the inventory list and the pickup messages.
    ///
    /// An entry's "id" is the item's OBJECTS.DAT record number (the extractor's README says so, and ids 0-39
    /// match the names in OBJECTS.DAT), the same number the engine uses for an item type (level spawns, saves,
    /// the inventory). An item with no entry still works: its name comes from OBJECTS.DAT.
    ///
    /// To extend: a new field in items.json needs no code; it shows up in <see cref="ItemRecord.Stats"/> and on
    /// the examine card. To use one in game logic, read it with ItemRecord.Stat("field").
    /// </summary>
    public sealed class ItemCatalog
    {
        readonly Dictionary<string, ItemRecord> byId = new Dictionary<string, ItemRecord>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Where the entries came from (a file path, or the sample).</summary>
        public string Source { get; private set; }
        public int Count => byId.Count;
        public IEnumerable<ItemRecord> All => byId.Values;

        /// <summary>Reads items.json for <paramref name="game"/>. Problems are logged; the catalog may be empty.</summary>
        public static ItemCatalog Load(string game)
        {
            var c = new ItemCatalog();
            string text = ExtractedData.Read(game, "items.json", out string source);
            c.Source = source ?? "none";
            if (text == null) { Debug.LogWarning("[ITEMS] no items.json and no sample: items show their OBJECTS.DAT names only"); return c; }
            try { c.Add(MiniJson.Parse(text), source != null && source.StartsWith("SAMPLE")); }
            catch (FormatException e) { Debug.LogError($"[ITEMS] {source}: {e.Message}"); }
            Debug.Log($"[ITEMS] {c.Count} items from {c.Source}");
            c.LoadDescriptions(game);
            return c;
        }

        /// <summary>File of written item descriptions, one JSON object per line, in the extracted-data folder.</summary>
        public const string DescriptionsFile = "item_descriptions.jsonl";

        /// <summary>
        /// Reads item_descriptions.jsonl (lines of {"id", "source_name" or "item", "description", ...}) and attaches each
        /// description to the item with that id, else (a line with no id, or an item with no line) to items of that name.
        /// Optional: with no file, or for items not in it, nothing changes.
        /// </summary>
        void LoadDescriptions(string game)
        {
            string text = ExtractedData.ReadOptional(game, DescriptionsFile);
            if (text == null) return;
            var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var byItemId = new Dictionary<string, string>();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                try
                {
                    var o = MiniJson.Obj(MiniJson.Parse(line));
                    string name = MiniJson.Str(o, "source_name") ?? MiniJson.Str(o, "item");
                    string d = MiniJson.Str(o, "description");
                    if (!string.IsNullOrEmpty(name) && !string.IsNullOrWhiteSpace(d)) byName[name.Trim()] = d.Trim();
                    string id = MiniJson.Str(o, "id");
                    if (!string.IsNullOrEmpty(id) && !string.IsNullOrWhiteSpace(d)) byItemId[id.Trim()] = d.Trim();
                }
                catch (FormatException e) { Debug.LogWarning($"[ITEMS] {DescriptionsFile}: skipped a bad line: {e.Message}"); }
            }
            int used = 0;
            foreach (var r in byId.Values)
                if (byItemId.TryGetValue(r.Id, out string d) || (r.Name != null && byName.TryGetValue(r.Name.Trim(), out d))) { r.Written = d; used++; }
            Debug.Log($"[ITEMS] {used} items got a written description ({byItemId.Count} ids, {byName.Count} names in {DescriptionsFile})");
        }

        /// <summary>Adds the entries of a parsed items.json (a list of objects). Entries without an "id" are skipped.</summary>
        public void Add(object json, bool sample)
        {
            if (!(json is List<object> list)) { Debug.LogError("[ITEMS] items.json should be a list [ ... ] of items"); return; }
            foreach (var e in list)
            {
                var o = MiniJson.Obj(e);
                string id = MiniJson.Str(o, "id");
                if (id == null) continue;
                var r = new ItemRecord { Id = id, Name = MiniJson.Str(o, "name"), Category = MiniJson.Str(o, "category"), IsSample = sample };
                foreach (var kv in o)
                    if (kv.Key != "id" && kv.Key != "name" && kv.Key != "category" && kv.Value != null)
                        r.Stats.Add(new KeyValuePair<string, string>(kv.Key, Format(kv.Value)));
                byId[id] = r;
            }
        }

        /// <summary>
        /// Fields that describe how the engine finds the item's pictures or where a value came from, not the item
        /// itself: kept in <see cref="ItemRecord.Stats"/> but not shown on the examine card.
        /// </summary>
        public static readonly HashSet<string> HiddenStats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "category_source", "kind", "inventory_icon", "shape_base", "views", "container", "sample",
        };

        /// <summary>A stat as text; dice objects {"dice", "sides", "bonus"} as "1d8+1".</summary>
        static string Format(object v)
        {
            var o = MiniJson.Obj(v);
            if (o != null && o.ContainsKey("dice") && o.ContainsKey("sides"))
            {
                string bonus = MiniJson.Str(o, "bonus");
                bool hasBonus = bonus != null && bonus != "0";
                return $"{MiniJson.Str(o, "dice")}d{MiniJson.Str(o, "sides")}{(hasBonus && !bonus.StartsWith("-") ? "+" : "")}{(hasBonus ? bonus : "")}";
            }
            return MiniJson.Text(v);
        }

        /// <summary>The entry for item type <paramref name="type"/>, or null.</summary>
        public ItemRecord Get(int type) => byId.TryGetValue(type.ToString(), out var r) ? r : null;

        /// <summary>The item's name: from items.json, otherwise OBJECTS.DAT, otherwise "item N".</summary>
        public string Name(int type, ItemTypes objects)
        {
            var r = Get(type);
            if (!string.IsNullOrEmpty(r?.Name)) return r.Name == r.Name.ToUpperInvariant() ? r.Name.ToLowerInvariant() : r.Name;   // "SCIMITAR" -> "scimitar", as elsewhere
            string n = objects?.Name(type);
            return string.IsNullOrEmpty(n) ? $"item {type}" : n.ToLowerInvariant();
        }

        /// <summary>The examine text for an item: name, category, the other stats and the item's text.</summary>
        public string Describe(int type, ItemTypes objects)
        {
            var r = Get(type);
            var b = new StringBuilder();
            if (r == null)
            {
                b.AppendLine($"(no entry for item {type} in items.json; the name is from OBJECTS.DAT)");
                return b.ToString().TrimEnd();
            }
            if (!string.IsNullOrEmpty(r.Category)) b.AppendLine($"Category: {r.Category}");
            foreach (var kv in r.Stats)
                if (!kv.Key.Equals("text", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals("description", StringComparison.OrdinalIgnoreCase) &&
                    !HiddenStats.Contains(kv.Key))
                    b.AppendLine($"{kv.Key.Replace('_', ' ')}: {kv.Value}");
            if (r.Text != null) { b.AppendLine(); b.AppendLine(r.Text); }
            if (r.IsSample) { b.AppendLine(); b.AppendLine("[sample entry: the real items.json replaces it]"); }
            return b.ToString().TrimEnd();
        }
    }
}
