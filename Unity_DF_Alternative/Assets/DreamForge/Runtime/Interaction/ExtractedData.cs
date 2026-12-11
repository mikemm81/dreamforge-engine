// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using DreamForge.Data;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: shared helper for the data loaders (ItemCatalog, DialogueLibrary).
    ///
    /// Finds the JSON files the data loaders read, in this order:
    ///   1. the extracted game data (items.json and dialogue.json, made from your own copy of the game; game
    ///      text, never committed), in the project's copy Unity_DF_Alternative/ExtractedData/&lt;game&gt;/
    ///      (gitignored), or in the folder named by "&lt;game&gt;.extracted = &lt;folder&gt;" in data-path.txt;
    ///   2. otherwise the SAMPLE file shipped with the engine: Assets/DreamForge/Resources/DreamForge/
    ///      items.sample.json or dialogue.sample.json. These hold a few placeholder entries in the same shape,
    ///      so everything can be tried before the real files exist.
    /// Each file is looked up on its own: a real items.json with no dialogue.json yet uses the sample dialogue.
    ///
    /// To extend: add another file by calling <see cref="Read"/> with its name ("spells.json") and putting a
    /// "spells.sample.json" next to the other samples.
    /// </summary>
    public static class ExtractedData
    {
        /// <summary>Folder of the samples inside a Resources folder (Resources.Load path, no extension).</summary>
        public const string SampleFolder = "DreamForge/";

        /// <summary>
        /// The extracted-data folder: the "&lt;game&gt;.extracted" line of data-path.txt if there is one, otherwise
        /// the project's own copy, Unity_DF_Alternative/ExtractedData/&lt;game&gt;/ (gitignored, outside Assets so
        /// Unity doesn't import it), if that folder exists. Null if neither.
        /// </summary>
        public static string Folder(string game)
        {
            var map = DataPaths.Load(out _);
            if (map != null && map.TryGetValue(game + ".extracted", out string dir) && dir.Length > 0) return dir;
            string local = ProjectCopy(game);
            return Directory.Exists(local) ? local : null;
        }

        /// <summary>Where the project keeps its copy of the extracted files for <paramref name="game"/>.</summary>
        public static string ProjectCopy(string game) =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ExtractedData", game));

        /// <summary>The text of an optional extracted file (no sample fallback), or null if it is missing.</summary>
        public static string ReadOptional(string game, string fileName)
        {
            string dir = Folder(game);
            if (dir == null) return null;
            try { string path = Path.Combine(dir, fileName); return File.Exists(path) ? File.ReadAllText(path) : null; }
            catch (IOException) { return null; }
        }

        /// <summary>
        /// The text of <paramref name="fileName"/> ("items.json"): the extracted file if it exists, otherwise the
        /// sample. <paramref name="source"/> says which was used (shown in the console). Null if neither exists.
        /// </summary>
        public static string Read(string game, string fileName, out string source)
        {
            string dir = Folder(game);
            if (dir != null)
            {
                string path = Path.Combine(dir, fileName);
                try
                {
                    if (File.Exists(path)) { source = path; return File.ReadAllText(path); }
                }
                catch (IOException) { }   // a WSL folder that isn't reachable right now: fall back to the sample
            }
            string sample = SampleFolder + Path.GetFileNameWithoutExtension(fileName) + ".sample";
            var asset = Resources.Load<TextAsset>(sample);
            source = asset != null ? $"SAMPLE {sample}.json (no {fileName} in {dir ?? $"a '{game}.extracted' folder: none set in data-path.txt"})" : null;
            return asset != null ? asset.text : null;
        }
    }
}
