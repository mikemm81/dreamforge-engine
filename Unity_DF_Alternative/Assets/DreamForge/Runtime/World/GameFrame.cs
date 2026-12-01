// SPDX-License-Identifier: GPL-3.0-only
using System;
using DreamForge.Data;
using DreamForge.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.World
{
    /// <summary>
    /// The game's own play screen around the 3D view (H toggles it). It holds the party portraits in its four
    /// portrait boxes and the 3D view in its viewport.
    ///
    /// INFERRED from data, not in docs (docs/formats/images.md, "The play screen"):
    /// - RES2 entry 95 (palette 0) is the play screen: 320 x 400 pixels, with a black 256 x 256 viewport at
    ///   (32, 4) and four black 48 x 80 boxes, the size of a portrait. Measured from the picture's own black areas.
    /// - The screen is shown on a 4:3 display, so a pixel is 5/3 as wide as it is tall, the wall texel shape.
    /// - Party slots 0-3 fill the boxes left to right (likely, not checked in the game).
    /// NOT FROM DATA: the names and hit points written over the bottom of each portrait; where the game shows
    /// them is not known (a fork). The buttons and arrow pad are pictures only; they don't respond yet.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class GameFrame : MonoBehaviour
    {
        [SerializeField] bool show = true;
        [Tooltip("Write each character's name and hit points over the bottom of the portrait (not from the game).")]
        [SerializeField] bool labels = true;
        [Tooltip("Colours 104-127 of the frame are shifted by this many palette entries. OBSERVED in the original " +
                 "(DOSBox, quick-start game): 48, which gives the purple frame; 0 gives the blue of palette 0.")]
        [SerializeField, Range(0, 128)] int frameColourShift = ObservedColourShift;

        /// <summary>
        /// OBSERVED in the original: its frame is purple. The frame's colours 104-127 show as palette 0's
        /// colours 152-175 (checked pixel by pixel against a DOSBox screenshot: mean error 80 -> 23 per pixel).
        /// Why (an interface colour option, the party, the area) is not known.
        /// </summary>
        public const int ObservedColourShift = 48, ShiftedFirst = 104, ShiftedLast = 127;

        public const int ScreenEntry = 95, Width = 320, Height = 400, PortraitPalette = 0;
        public const float DisplayAspect = 4f / 3f;
        public static readonly RectInt Viewport = new RectInt(32, 4, 256, 256);
        public static readonly RectInt[] PortraitBoxes =
        {
            new RectInt(4, 312, 48, 80), new RectInt(57, 301, 48, 80),
            new RectInt(215, 300, 48, 80), new RectInt(268, 312, 48, 80),
        };

        LevelLoader loader;
        PartyPanel party;
        PortraitEffects effects;
        Texture2D frame;
        GUIStyle small, shadow;

        public bool Showing => show && frame != null && loader.Player != null && loader.Player.Eye.enabled;
        public bool Show { get => show; set => show = value; }
        public Texture2D Texture => frame;
        public string LoadError { get; private set; }

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            party = GetComponent<PartyPanel>();
        }

        void Start() => Load();

        public bool Load()
        {
            try
            {
                string resPath = DataPaths.Resolve(loader.Game, "RES2", loader.DataFolderOverride, out string e1);
                string colorsPath = DataPaths.Resolve(loader.Game, "COLORS", loader.DataFolderOverride, out string e2);
                if (resPath == null || colorsPath == null) { LoadError = e1 ?? e2; Debug.LogWarning($"[FRAME] {LoadError}"); return false; }
                if (LoadHd()) { LoadError = null; return true; }
                var res = ResFile.Open(resPath);
                var sheet = SpriteSheet.Decode(res.ReadEntry(res.Entries[ScreenEntry]));
                if (frameColourShift != 0)
                    for (int i = 0; i < sheet.Pixels.Length; i++)
                        if (sheet.Pixels[i] >= ShiftedFirst && sheet.Pixels[i] <= ShiftedLast) sheet.Pixels[i] = (byte)Mathf.Min(255, sheet.Pixels[i] + frameColourShift);
                byte[] rgba = sheet.ToRgbaImage(ColorsFile.Open(colorsPath).Get(PortraitPalette), out int w, out int h);
                if (w != Width || h != Height) throw new InvalidOperationException($"RES2 entry {ScreenEntry} is {w}x{h}, expected {Width}x{Height}");
                // The viewport is see-through, so the 3D view shows in it.
                for (int y = Viewport.yMin; y < Viewport.yMax; y++)
                    for (int x = Viewport.xMin; x < Viewport.xMax; x++) rgba[(y * w + x) * 4 + 3] = 0;
                var flipped = new byte[rgba.Length];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * w * 4, flipped, (h - 1 - y) * w * 4, w * 4);
                frame = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = $"RES2 entry {ScreenEntry} (play screen)", filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
                frame.SetPixelData(flipped, 0);
                frame.Apply(false, false);
                LoadError = null;
                return true;
            }
            catch (Exception ex)
            {
                LoadError = $"{ex.GetType().Name}: {ex.Message}";
                Debug.LogWarning($"[FRAME] {LoadError}");
                return false;
            }
        }

        /// <summary>
        /// The HD override of the play screen (HD folder\RES2\95.png, docs/hd-textures.md), if there is one: drawn
        /// over the same 320 x 400 area. It is used as it is (export it with the colour shift, as the export does);
        /// the viewport's share of it is made see-through so the 3D view shows.
        /// </summary>
        bool LoadHd()
        {
            var img = loader.HdArt.Get("RES2", ScreenEntry, -1, 1);
            if (img == null) return false;
            int w = img.Width, h = img.Height;
            var px = new Color32[w * h];   // bottom row first, for the texture
            for (int y = 0; y < h; y++) Array.Copy(img.Pixels, y * w, px, (h - 1 - y) * w, w);
            int x0 = Mathf.RoundToInt(Viewport.xMin * (float)w / Width), x1 = Mathf.RoundToInt(Viewport.xMax * (float)w / Width);
            int y0 = Mathf.RoundToInt(Viewport.yMin * (float)h / Height), y1 = Mathf.RoundToInt(Viewport.yMax * (float)h / Height);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) px[(h - 1 - y) * w + x].a = 0;
            frame = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = $"RES2 entry {ScreenEntry} (play screen, HD)", filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            frame.SetPixels32(px);
            frame.Apply(false, false);
            Debug.Log($"[FRAME] play screen from the HD folder ({w} x {h})");
            return true;
        }

        /// <summary>Where the 320 x 400 screen sits on the display: the largest 4:3 box, centred (GUI coordinates).</summary>
        public static Rect ScreenRect()
        {
            float w = Screen.width, h = Screen.height;
            if (w / h > DisplayAspect) w = h * DisplayAspect; else h = w / DisplayAspect;
            return new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
        }

        /// <summary>A rectangle in screen pixels (320 x 400, top left origin) in GUI coordinates.</summary>
        public static Rect ToGui(RectInt r)
        {
            var s = ScreenRect();
            float kx = s.width / Width, ky = s.height / Height;
            return new Rect(s.x + r.x * kx, s.y + r.y * ky, r.width * kx, r.height * ky);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) show = !show;
        }

        void LateUpdate()
        {
            if (loader.Player == null) return;
            var eye = loader.Player.Eye;
            if (show && frame != null)
            {
                var g = ToGui(Viewport);   // camera rects are normalised, origin bottom left
                eye.rect = new Rect(g.x / Screen.width, 1f - (g.y + g.height) / Screen.height, g.width / Screen.width, g.height / Screen.height);
            }
            else eye.rect = new Rect(0, 0, 1, 1);
        }

        void OnGUI()
        {
            if (!Showing) return;
            GUI.depth = 10;   // under the character sheet and the other panels
            var s = ScreenRect();
            var old = GUI.color;
            GUI.color = Color.black;   // letterbox
            if (s.x > 0) { GUI.DrawTexture(new Rect(0, 0, s.x, Screen.height), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(s.xMax, 0, Screen.width - s.xMax, Screen.height), Texture2D.whiteTexture); }
            if (s.y > 0) { GUI.DrawTexture(new Rect(0, 0, Screen.width, s.y), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(0, s.yMax, Screen.width, Screen.height - s.yMax), Texture2D.whiteTexture); }
            GUI.color = old;
            GUI.DrawTexture(s, frame);
            if (party == null || party.Save == null) return;
            if (small == null)
            {
                small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, wordWrap = false, clipping = TextClipping.Overflow };
                shadow = new GUIStyle(small);
                shadow.normal.textColor = Color.black;
            }
            small.fontSize = shadow.fontSize = Mathf.Max(9, Mathf.RoundToInt(s.height / 400f * 9f));
            for (int i = 0; i < PortraitBoxes.Length && i < party.Save.Party.Length; i++)
            {
                var c = party.Save.Party[i];
                if (c.IsEmpty) continue;
                var r = ToGui(PortraitBoxes[i]);
                var tex = party.Portrait(i);
                if (tex != null) GUI.DrawTexture(r, tex);
                if (effects == null) effects = GetComponent<PortraitEffects>();
                effects?.Draw(r, i);
                if (!labels) continue;
                string text = $"{c.Name}\n{c.HitPoints}/{c.MaxHitPoints}";
                GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height - 2), text, shadow);
                small.normal.textColor = c.HitPoints * 2 < c.MaxHitPoints ? new Color(1f, 0.5f, 0.4f) : Color.white;
                GUI.Label(new Rect(r.x, r.y, r.width, r.height - 2), text, small);
            }
        }

        void OnDestroy()
        {
            if (frame != null) Destroy(frame);
        }
    }
}
