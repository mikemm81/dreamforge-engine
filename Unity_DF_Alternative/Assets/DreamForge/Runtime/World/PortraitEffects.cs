// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using DreamForge.Data;
using DreamForge.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.World
{
    /// <summary>
    /// Animated effects drawn over a party member's portrait.
    ///
    /// INFERRED from data (docs/formats/saves.md, "Portraits"): RES0 entries 54-57 and 77-81 are sets of 48 x 80
    /// pictures, the portrait size, with a transparent colour: shrinking rings in blue, pink and green, coloured
    /// sparkles, golden swirls and floating bubbles. They look like spell effects shown on a portrait.
    /// NOT FROM DATA: which effect belongs to which spell or state, the frame rate and whether an effect loops.
    /// Nothing starts them yet; that waits on the spell and status milestone. O cycles through them on the
    /// character the sheet shows (or the first party member), for testing.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class PortraitEffects : MonoBehaviour
    {
        /// <summary>The RES0 entries that hold 48 x 80 effect sets in M.</summary>
        public static readonly int[] Sets = { 54, 55, 56, 57, 77, 78, 79, 80, 81 };
        public const int Palette = 0;

        [Tooltip("Frames per second. NOT FROM DATA.")]
        [SerializeField, Range(1f, 30f)] float framesPerSecond = 10f;

        struct Playing { public int Entry; public float Start; public bool Loop; }

        LevelLoader loader;
        PartyPanel party;
        ResFile res0;
        Palette palette;
        readonly Dictionary<int, Texture2D[]> sets = new Dictionary<int, Texture2D[]>();
        readonly Playing?[] playing = new Playing?[SaveGame.PartySize];
        int testIndex = -1;

        public string LoadError { get; private set; }

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            party = GetComponent<PartyPanel>();
        }

        /// <summary>Starts effect set <paramref name="entry"/> (RES0) on party slot <paramref name="slot"/>.</summary>
        public bool Play(int slot, int entry, bool loop = true)
        {
            if (slot < 0 || slot >= playing.Length || Frames(entry) == null) return false;
            playing[slot] = new Playing { Entry = entry, Start = Time.time, Loop = loop };
            return true;
        }

        public void Stop(int slot) { if (slot >= 0 && slot < playing.Length) playing[slot] = null; }

        /// <summary>The effect set playing on <paramref name="slot"/>, or -1.</summary>
        public int PlayingOn(int slot) => slot >= 0 && slot < playing.Length && playing[slot] != null ? playing[slot].Value.Entry : -1;

        /// <summary>The frame of <paramref name="slot"/>'s effect to show now, or null (none, or a one-shot that ended).</summary>
        public Texture2D CurrentFrame(int slot)
        {
            if (slot < 0 || slot >= playing.Length || playing[slot] == null) return null;
            var p = playing[slot].Value;
            var frames = Frames(p.Entry);
            if (frames == null || frames.Length == 0) return null;
            int f = Mathf.FloorToInt((Time.time - p.Start) * framesPerSecond);
            if (!p.Loop && f >= frames.Length) { playing[slot] = null; return null; }
            return frames[f % frames.Length];
        }

        /// <summary>Draws <paramref name="slot"/>'s effect over a portrait drawn in <paramref name="r"/>.</summary>
        public void Draw(Rect r, int slot)
        {
            var t = CurrentFrame(slot);
            if (t != null) GUI.DrawTexture(r, t);
        }

        readonly System.Collections.Generic.Dictionary<int, Vector2Int> sizes = new System.Collections.Generic.Dictionary<int, Vector2Int>();

        /// <summary>The original size of RES0 entry <paramref name="entry"/>'s pictures (an HD override may be larger).</summary>
        public Vector2Int OriginalSize(int entry) => Frames(entry) != null && sizes.TryGetValue(entry, out var s) ? s : Vector2Int.zero;

        /// <summary>The frames of RES0 entry <paramref name="entry"/> as textures, decoded once. A frame with an HD
        /// override file (HD folder\RES0\&lt;entry&gt;_&lt;frame&gt;.png) uses it instead (docs/hd-textures.md).</summary>
        public Texture2D[] Frames(int entry)
        {
            if (sets.TryGetValue(entry, out var cached)) return cached;
            Texture2D[] frames = null;
            try
            {
                if (res0 == null)
                {
                    string resPath = DataPaths.Resolve(loader.Game, "RES0", loader.DataFolderOverride, out string e1);
                    string colorsPath = DataPaths.Resolve(loader.Game, "COLORS", loader.DataFolderOverride, out string e2);
                    if (resPath == null || colorsPath == null) throw new InvalidOperationException(e1 ?? e2);
                    res0 = ResFile.Open(resPath);
                    palette = ColorsFile.Open(colorsPath).Get(Palette);
                }
                var sheet = SpriteSheet.Decode(res0.ReadEntry(res0.Entries[entry]));
                frames = new Texture2D[sheet.Count];
                int w = sheet.Width, h = sheet.Height, row = w * 4;
                sizes[entry] = new Vector2Int(w, h);
                var hd = loader.HdArt;
                for (int i = 0; i < sheet.Count; i++)
                {
                    var over = hd.Texture("RES0", entry, i, sheet.Count);
                    if (over != null) { frames[i] = over; continue; }
                    byte[] rgba = sheet.ToRgba(i, palette), flipped = new byte[rgba.Length];
                    for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * row, flipped, (h - 1 - y) * row, row);
                    var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
                    {
                        name = $"RES0 entry {entry} frame {i}", filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                    };
                    t.SetPixelData(flipped, 0);
                    t.Apply(false, false);
                    frames[i] = t;
                }
            }
            catch (Exception ex)
            {
                LoadError = $"RES0 entry {entry}: {ex.Message}";
                Debug.LogWarning($"[EFFECTS] {LoadError}");
            }
            sets[entry] = frames;
            return frames;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || party == null || party.Save == null || !kb.oKey.wasPressedThisFrame) return;
            int slot = party.SheetVisible && party.Selected >= 0 ? party.Selected : Array.FindIndex(party.Save.Party, c => !c.IsEmpty);
            if (slot < 0) return;
            testIndex = testIndex + 1 >= Sets.Length ? -1 : testIndex + 1;
            if (testIndex < 0) { Stop(slot); Debug.Log($"[EFFECTS] test: off on party slot {slot}"); }
            else { Play(slot, Sets[testIndex]); Debug.Log($"[EFFECTS] test: RES0 entry {Sets[testIndex]} on party slot {slot}"); }
        }

        void OnDestroy()
        {
            foreach (var f in sets.Values)
                if (f != null) foreach (var t in f) if (t != null && !HdArt.IsOverride(t)) Destroy(t);
        }
    }
}
