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
    ///   1. the extracted game data: "&lt;game&gt;.extracted = &lt;folder&gt;" in data-path.txt, for example
    ///        menzo.extracted = \\wsl.localhost\Ubuntu\home\&lt;you&gt;\ai\output\dreamforge\extracted
    ///      holding items.json and dialogue.json (made from your own copy of the game; outside the repository,
    ///      never committed);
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

        /// <summary>The extracted-data folder from data-path.txt, or null if there is no such line.</summary>
        public static string Folder(string game)
        {
            var map = DataPaths.Load(out _);
            return map != null && map.TryGetValue(game + ".extracted", out string dir) && dir.Length > 0 ? dir : null;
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
