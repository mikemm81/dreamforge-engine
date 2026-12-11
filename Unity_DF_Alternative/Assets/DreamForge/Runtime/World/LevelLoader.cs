// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DreamForge.Data;
using DreamForge.Formats;
using DreamForge.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace DreamForge.World
{
    /// <summary>
    /// On Play, parses one level from the user's LEVELS.DAT, builds its geometry with collision (textured
    /// from RES4 and COLORS, or in debug colours), and spawns a first-person player. Tab switches to a
    /// top-down view of the whole map. Everything is generated in memory at run time; nothing derived
    /// from game data is saved in the project.
    /// </summary>
    public sealed class LevelLoader : MonoBehaviour
    {
        /// <summary>COLORS palette for 3D art in M (docs/formats/images.md).</summary>
        const int Palette3D = 0;

        [Header("Data")]
        [Tooltip("Game key in data-path.txt. Only menzo has been tested.")]
        [SerializeField] string game = "menzo";
        [Tooltip("Level number in LEVELS.DAT.")]
        [SerializeField, Min(0), FormerlySerializedAs("level")] int levelNumber = 1;
        [Tooltip("Optional local folder that replaces data-path.txt. Leave empty in anything you commit.")]
        [SerializeField] string localFolderOverride = "";

        [Header("Scale (live: changes rebuild the level; - and = step the texel aspect while walking)")]
        [Tooltip("Height of one row of wall texture (192 texels), in metres.")]
        [SerializeField, Min(0.25f)] float rowHeight = 3f;
        [Tooltip("Width / height of one wall texel. The cell (128 wall texels across) follows from it and the row " +
                 "height. 5/3: a 2:1 texel shown on a 320x200 4:3 screen; makes level 1's dartboard round.")]
        [SerializeField, Range(0.5f, 3f)] float texelAspect = DefaultTexelAspect;
        [Tooltip("Off: the cell size follows from row height and texel aspect. On: set it by hand.")]
        [SerializeField] bool manualCellSize;
        [Tooltip("Cell width in metres. Derived (and shown here) unless Manual Cell Size is on.")]
        [SerializeField, Min(0.25f)] float cellSize = 2f;

        /// <summary>
        /// INFERRED from data, confirmed by eye against the game in DOSBox (level 1's dartboard): a wall texel is
        /// shown 5/3 as wide as it is tall. The dartboard disc is 33 x 53 texels (round at 1.606); a texel twice
        /// as wide as tall in 320x200 pixels, on a 4:3 screen (pixel aspect 0.833), is 2 x 0.833 = 5/3.
        /// </summary>
        public const float DefaultTexelAspect = 5f / 3f;
        const float TexelAspectStep = 0.02f;

        /// <summary>Width / height of a wall texel now in use.</summary>
        public float TexelAspect => builtRow > 0 ? builtCell / WallFaceTexels / (builtRow / WallTexture.WallHeight) : texelAspect;

        /// <summary>Wall texels across one cell (two 64-texel halves).</summary>
        const int WallFaceTexels = 2 * WallTexture.WallWidth;

        void DeriveCellSize()
        {
            if (!manualCellSize) cellSize = rowHeight / WallTexture.WallHeight * texelAspect * WallFaceTexels;
        }

        void OnValidate() => DeriveCellSize();

        /// <summary>Sets the texel aspect (and so the cell size) at run time; the level rebuilds on the next frame.</summary>
        public void SetTexelAspect(float k)
        {
            texelAspect = Mathf.Clamp(k, 0.5f, 3f);
            manualCellSize = false;
            DeriveCellSize();
        }

        [Header("HD textures")]
        [Tooltip("Use upscaled wall, floor and ceiling textures from the HD folder's RES4 subfolder when present " +
                 "(docs/hd-textures.md). Takes effect when Play starts.")]
        [SerializeField] bool hdOverrides = true;

        [Tooltip("Also use HD files for the game's fonts (RES0 0-10). Off by default: fonts are small pixel art that " +
                 "upscalers make worse, so text is drawn from the original glyphs.")]
        [SerializeField] bool hdFonts = false;

        string hdFolder;
        HdArt hdArt;

        /// <summary>The HD folder (data-path.txt "game.hd", or the game folder + "_hd"), or null.</summary>
        public string HdFolder => hdFolder ?? DataPaths.HdFolder(game, localFolderOverride);

        /// <summary>HD overrides of the 2D art (RES0, RES1, RES2, ...): screens, portraits, icons, cursors.</summary>
        public HdArt HdArt
        {
            get
            {
                if (hdArt == null) hdArt = new HdArt(hdOverrides ? HdFolder : null) { OverrideFonts = hdFonts };
                return hdArt;
            }
        }

        /// <summary>
        /// Writes EVERY picture of RES0, RES1, RES2, RES7 and RES8 (the 2D art; RES3 and RES4 have their own
        /// export) as PNGs with transparency to "HD folder\originals\&lt;RES&gt;\", named like the override files,
        /// with a manifest per RES saying what each is. Fonts are exported but flagged. Returns a summary.
        /// </summary>
        [ContextMenu("Export ALL remaining art for HD (RES0, RES1, RES2, RES7, RES8)")]
        public string ExportAllUiArt() => HdArtExport.Run(this);
        /// <summary>RES4 entries drawn from HD override files so far this session.</summary>
        public IReadOnlyCollection<int> HdOverridden => textureCache != null ? (IReadOnlyCollection<int>)textureCache.Overridden : Array.Empty<int>();

        /// <summary>
        /// Writes the ORIGINAL RES4 textures the current level uses as PNGs to "HD folder\originals\RES4\&lt;entry&gt;.png",
        /// with a list (level NN textures.txt) saying where each is used. For upscaling: put the results in
        /// "HD folder\RES4\". The folder is outside the repository: never commit it. Returns the list's path.
        /// </summary>
        [ContextMenu("Export this level's textures for HD")]
        public string ExportLevelTextures()
        {
            if (hdFolder == null || parsedLevel == null || levelTextures == null || textureCache == null) { Debug.LogWarning("[HD] nothing to export"); return null; }
            var uses = new SortedDictionary<int, SortedSet<string>>();
            CollectTextureUses(uses, "");
            return WriteOriginals(textureCache, "RES4", uses, $"level {currentLevel:00} textures.txt", $"Level {currentLevel}: RES4 entries it uses", 6);
        }

        /// <summary>RES3 entries drawn from HD override files so far this session.</summary>
        public IReadOnlyCollection<int> HdSpritesOverridden => spriteCache != null ? (IReadOnlyCollection<int>)spriteCache.Overridden : Array.Empty<int>();

        /// <summary>
        /// Writes the ORIGINAL RES3 sprite pictures the current level draws (items, objects, NPCs; every view of
        /// a multi-view sprite) as PNGs with transparency to "HD folder\originals\RES3\&lt;entry&gt;.png", with a list
        /// (level NN sprites.txt) saying which thing and view each is. Upscaled files go in "HD folder\RES3\".
        /// Returns the list's path.
        /// </summary>
        [ContextMenu("Export this level's sprites for HD")]
        public string ExportLevelSprites()
        {
            if (hdFolder == null || spriteCache == null || spritesParent == null) { Debug.LogWarning("[HD] no sprites to export"); return null; }
            var uses = new SortedDictionary<int, SortedSet<string>>();
            CollectSpriteUses(uses, "");
            return WriteOriginals(spriteCache, "RES3", uses, $"level {currentLevel:00} sprites.txt", $"Level {currentLevel}: RES3 sprite entries it draws", 4);
        }

        /// <summary>
        /// Loads every level in turn and writes the ORIGINAL of every RES4 texture (walls, tiles, overlays) and RES3
        /// sprite picture (every drawn view of every item, object and NPC) any level uses, once each, to
        /// "HD folder\originals\RES4" and "...\RES3", with a manifest of where each is used (all textures.txt,
        /// all sprites.txt). Level state is reset and level 1 is loaded afterwards. Returns a summary.
        /// </summary>
        [ContextMenu("Export ALL HD originals (every level)")]
        public string ExportAllHdOriginals()
        {
            if (hdFolder == null || levelsFile == null || textureCache == null) { Debug.LogWarning("[HD] nothing to export"); return null; }
            var tex = new SortedDictionary<int, SortedSet<string>>();
            var spr = new SortedDictionary<int, SortedSet<string>>();
            var placeholder = levelsFile.Placeholders();
            int levels = 0;
            ForgetVisitedLevels();
            for (int i = 0; i < levelsFile.Count; i++)
            {
                if (placeholder[i]) continue;
                if (!LoadLevel(i, null, 0f) || currentLevel != i) { Debug.LogWarning($"[HD] level {i} did not load; skipped"); continue; }
                levels++;
                CollectTextureUses(tex, $"L{i}: ");
                if (spriteCache != null && spritesParent != null) CollectSpriteUses(spr, $"L{i}: ");
            }
            ForgetVisitedLevels();
            LoadLevel(1, null, 0f);
            WriteOriginals(textureCache, "RES4", tex, "all textures.txt", $"All {levels} levels: RES4 entries used", 4);
            if (spriteCache != null) WriteOriginals(spriteCache, "RES3", spr, "all sprites.txt", $"All {levels} levels: RES3 sprite entries drawn", 3);
            string summary = $"{levels} levels: {tex.Keys.Count(k => k >= 0)} RES4 textures, {spr.Count} RES3 sprite pictures -> {System.IO.Path.Combine(hdFolder, "originals")}";
            Debug.Log($"[HD] {summary}");
            return summary;
        }

        static void AddUse(SortedDictionary<int, SortedSet<string>> uses, int entry, string what)
        {
            if (entry < 0) return;
            if (!uses.TryGetValue(entry, out var set)) uses[entry] = set = new SortedSet<string>();
            set.Add(what);
        }

        /// <summary>The RES4 entries the current level draws: wall faces facing open cells, floor, ceiling, overlays.</summary>
        void CollectTextureUses(SortedDictionary<int, SortedSet<string>> uses, string prefix)
        {
            var lv = parsedLevel; int rows = LevelTextures.Rows(lv.Header);
            int[] dx = { 0, 1, 0, -1 }, dy = { 1, 0, -1, 0 };
            for (int y = 0; y < lv.Height; y++)
            for (int x = 0; x < lv.Width; x++)
            {
                var cell = lv.At(x, y);
                if (cell.IsOpen) continue;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + dx[k], ny = y + dy[k];
                    if (nx < 0 || ny < 0 || nx >= lv.Width || ny >= lv.Height || !lv.At(nx, ny).IsOpen) continue;
                    int face = LevelTextures.FaceTowards(dx[k], dy[k]);
                    for (int row = 0; row < rows; row++)
                    for (int half = 0; half < 2; half++)
                    {
                        var r = levelTextures.Resolve(cell.WallType, face, row, half);
                        if (r.Kind == FaceTextureKind.Missing) continue;
                        AddUse(uses, r.Entry, $"{prefix}wall type {cell.WallType} face {face} {(rows > 1 ? (row == 0 ? "upper row " : "lower row ") : "")}{(half == 0 ? "left" : "right")} half (texture {r.Number}{(r.Kind == FaceTextureKind.Shape ? ", masked" : "")})");
                    }
                }
            }
            var h = lv.Header;
            AddUse(uses, levelTextures.TileEntry(h.FloorTile), $"{prefix}floor (tile {h.FloorTile})");
            if (h.CeilingTile >= 0) AddUse(uses, levelTextures.TileEntry(h.CeilingTile), $"{prefix}ceiling (tile {h.CeilingTile})");
            if (overlays != null)
                foreach (var o in overlays) AddUse(uses, o.Entry, $"{prefix}overlay: kind {o.Record.Kind} on wall ({o.Wall.x}, {o.Wall.y}) face {o.Face}");
        }

        /// <summary>The RES3 entries the current level's sprites draw (every view of multi-view sprites).</summary>
        void CollectSpriteUses(SortedDictionary<int, SortedSet<string>> uses, string prefix)
        {
            void Use(Material m, string what)
            {
                var t = m != null ? m.mainTexture : null;
                var match = t != null ? System.Text.RegularExpressions.Regex.Match(t.name, @"entry (\d+)") : null;
                if (match != null && match.Success) AddUse(uses, int.Parse(match.Groups[1].Value), prefix + what);
            }
            foreach (Transform t in spritesParent.transform)
            {
                string thing = System.Text.RegularExpressions.Regex.Replace(t.name, @" carrying .*$", "");
                var views = t.GetComponent<SpriteViews>();
                if (views != null)
                    for (int v = 0; v < views.Views.Count; v++) Use(views.Views[v], $"{thing}, view {v} of {views.Views.Count}");
                else Use(t.GetComponent<Renderer>()?.sharedMaterial, thing);
            }
        }

        /// <summary>Writes each entry's original PNG (alpha kept) and a list; returns the list's path.</summary>
        string WriteOriginals(LevelTextureCache cache, string sub, SortedDictionary<int, SortedSet<string>> uses, string listName, string title, int perLine)
        {
            string outDir = System.IO.Path.Combine(hdFolder, "originals", sub);
            System.IO.Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            sb.AppendLine($"# {title}. Original PNGs (transparency kept) are in this folder;");
            sb.AppendLine($"# upscaled files go in {System.IO.Path.Combine(hdFolder, sub)} with the same name. Never commit any of it.");
            int written = 0;
            foreach (var kv in uses)
            {
                if (kv.Key == LevelTextures.Placeholder) continue;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, kv.Key + ".png"), cache.OriginalPng(kv.Key));
                written++;
                var size = cache.Size(kv.Key);
                var levels = kv.Value.Where(u => u.StartsWith("L") && u.Contains(": ")).Select(u => int.Parse(u.Substring(1, u.IndexOf(':') - 1))).Distinct().OrderBy(x => x).ToList();
                string where = levels.Count > 0 ? $"levels {string.Join(",", levels)}; " : "";
                sb.AppendLine($"{kv.Key}.png ({size.x}x{size.y}{(cache.IsMasked(kv.Key) ? ", with transparency" : "")}): {where}" +
                              $"{string.Join("; ", kv.Value.Take(perLine))}{(kv.Value.Count > perLine ? $" (+{kv.Value.Count - perLine} more)" : "")}");
            }
            string list = System.IO.Path.Combine(outDir, listName);
            System.IO.File.WriteAllText(list, sb.ToString());
            Debug.Log($"[HD] wrote {written} original {sub} pictures to {outDir}");
            return list;
        }

        [Header("Look (live)")]
        [Tooltip("Real wall, floor and ceiling textures; off = the debug colours by wall type.")]
        [SerializeField] bool textured = true;
        [Tooltip("Base material; its shader must be DreamForge/LevelUnlit (texture x vertex colour).")]
        [SerializeField] Material material;
        [SerializeField] bool tintVanishingWalls = true;

        [Header("Camera (live)")]
        [Tooltip("Eye height as a fraction of one row. NOT FROM DATA: 0.5 puts the horizon halfway up a wall, " +
                 "as in a raycaster that draws walls evenly above and below it. Was 0.6.")]
        [SerializeField, Range(0.1f, 0.9f)] float eyeHeight = DefaultEyeHeight;
        [Tooltip("Vertical field of view in degrees, used only when Original Projection is off. NOT FROM DATA.")]
        [SerializeField, Range(30f, 100f)] float verticalFov = 60f;
        [Tooltip("On: the original's projection, the same view angle across and down the 3D view whatever its " +
                 "shape on screen (OBSERVED, see ViewAngle). Off: an ordinary camera with Vertical Fov.")]
        [SerializeField] bool originalProjection = true;
        [Tooltip("View angle across and down the 3D view, in degrees (Original Projection). OBSERVED: about 82.")]
        [SerializeField, Range(40f, 120f)] float viewAngle = ObservedViewAngle;

        /// <summary>
        /// OBSERVED in the original (DOSBox screenshot of the quick-start view compared with ours at the same spot,
        /// in the same pixel layout): at equal width its view is about 0.66 as tall as an ordinary 60-degree camera's
        /// (walls 85 vs 128 pixels), and the painting is 1.11 times as wide. Both fit one angle of about 82 degrees
        /// across and down the 256 x 256 viewport, which the 4:3 display then stretches 5/3 wide. Sprites need no
        /// change of their own.
        /// </summary>
        public const float ObservedViewAngle = 82f;

        /// <summary>Applies the projection to the player's camera (each frame: other code may reset it).</summary>
        void ApplyProjection()
        {
            var cam = player?.Eye;
            if (cam == null) return;
            if (!originalProjection) { cam.ResetProjectionMatrix(); cam.fieldOfView = verticalFov; return; }
            cam.projectionMatrix = Matrix4x4.Perspective(viewAngle, 1f, cam.nearClipPlane, cam.farClipPlane);
        }

        public const float DefaultEyeHeight = 0.6f;   // OBSERVED: the painting in the quick-start view lines up at 0.6 (with the original projection)

        [Header("Player")]
        [Tooltip("When the party's save loads, start in its level, position and facing instead of Level Number.")]
        [SerializeField] bool startAtSavedPosition = true;
        [Tooltip("Objects and NPCs stop the player (checked in the game: the bar, tables and chairs block).")]
        [SerializeField] bool spritesBlock = true;
        [Tooltip("Cell to start in; (-1, -1) = the open cell nearest the middle with the most open neighbours.")]
        [SerializeField] Vector2Int spawnCell = new Vector2Int(-1, -1);

        /// <summary>
        /// INFERRED from data, NOT verified: which way an exit's turn (0x08 high byte, steps of 45 degrees) goes.
        /// Taken as relative to the heading you walk in with (turn 0 keeps it: every turn-0 link, such as the
        /// inn door and the 18/21 edges, then has you facing on into the new level). +1 = clockwise seen from
        /// above. Turns 4 (180 degrees) don't depend on it; turns 2, 6 and 7 (six exits in M) do.
        /// </summary>
        const int ExitTurnSign = 1;

        // Parsed at run time from the user's game data; never serialized.
        [NonSerialized] LevelsFile levelsFile;
        [NonSerialized] ResFile res4;
        [NonSerialized] Palette palette;
        [NonSerialized] GameInit init;
        [NonSerialized] ResFile res3;
        [NonSerialized] ItemTypes itemTypes;
        [NonSerialized] NpcTypes npcTypes;
        [NonSerialized] LevelTextureCache spriteCache;
        readonly Inventory inventory = new Inventory();

        /// <summary>
        /// INFERRED from data, not in docs: item and object shapes stand on row 127 of the 192-row shape space
        /// (the lowest drawn row of 203 of 248 item shapes in M; NPC shapes stand on row 191).
        /// </summary>
        const int ItemFloorRow = 127;
        /// <summary>NOT FROM DATA: how far in front of the player (in cells) E reaches for an item.</summary>
        public const float ItemReach = 1.0f;
        [NonSerialized] Level parsedLevel;
        [NonSerialized] LevelTextures levelTextures;
        [NonSerialized] LevelTextureCache textureCache;

        LevelMeshes meshes;
        HashSet<Vector2Int> doorCells = new HashSet<Vector2Int>();
        readonly List<Mesh> doorMeshes = new List<Mesh>();
        LevelPlay play;
        int currentLevel = -1;
        Vector2Int playerCell;
        ExitTarget? pendingExit;
        List<WallOverlay> overlays = new List<WallOverlay>();
        readonly List<string> overlaysSkipped = new List<string>();
        Mesh overlayMesh;
        OnScreenLog screenLog;
        GameObject root;
        FirstPersonController player;
        Camera topDown;
        float builtCell, builtRow;
        bool builtTint, builtTextured;

        /// <summary>For diagnostics (FacePixelCheck): the level and how it was built.</summary>
        public Level ParsedLevel => parsedLevel;
        public LevelTextures Textures => levelTextures;
        public LevelTextureCache TextureCache => textureCache;
        public LevelMeshes Meshes => meshes;
        /// <summary>Wall overlays (switch and lock pictures) drawn in the current level.</summary>
        public IReadOnlyList<WallOverlay> Overlays => overlays;
        public float CellSize => builtCell;
        public float RowHeight => builtRow;
        public bool IsTextured => builtTextured && levelTextures != null;
        /// <summary>Doors, triggers and exits of the current level.</summary>
        public LevelPlay Play => play;
        public FirstPersonController Player => player;
        /// <summary>The level now loaded (exits change it; the serialized start level stays as it is).</summary>
        public int CurrentLevel => currentLevel;
        /// <summary>Items carried, kept across levels.</summary>
        public Inventory Inventory => inventory;
        public ItemTypes ItemTypes => itemTypes;
        /// <summary>NPCS.DAT (names, shapes, sizes), or null before it is read.</summary>
        public NpcTypes NpcTypes => npcTypes;
        /// <summary>
        /// The level file the original game would write for level <paramref name="number"/> straight after loading it
        /// from LEVELS.DAT (LevelSave.FromLevel), or null if LEVELS.DAT isn't open. Without NPCS.DAT or INIT the NPCs'
        /// starting flags and the objects' stacking are left out.
        /// </summary>
        public LevelSave FreshSavedLevel(int number) =>
            levelsFile == null || number < 0 || number >= levelsFile.Count ? null : LevelSave.FromLevel(number, levelsFile.ReadRaw(number), npcTypes, init?.ObjectTypes);
        /// <summary>Game key in data-path.txt ("menzo").</summary>
        public string Game => game;
        /// <summary>The inspector's local data folder, or empty for data-path.txt.</summary>
        public string DataFolderOverride => localFolderOverride;
        public Vector2Int PlayerCell => playerCell;

        // Everything is set up in Awake, before the first frame is rendered, so the scene (which holds no
        // camera of its own) has the player's camera from frame one on an ordinary Play.
        void Awake()
        {
            try
            {
                string path = DataPaths.Resolve(game, "LEVELS.DAT", localFolderOverride, out string error);
                if (path == null) { Fail(error); return; }
                levelsFile = LevelsFile.Open(path);
            }
            catch (Exception ex)
            {
                Fail($"Failed to open LEVELS.DAT: {ex.GetType().Name}: {ex.Message}");
                return;
            }

            if (material == null)
            {
                var shader = Shader.Find("DreamForge/LevelUnlit");
                if (shader == null) { Fail("No material set and shader DreamForge/LevelUnlit not found."); return; }
                material = new Material(shader) { hideFlags = HideFlags.DontSave };
            }

            screenLog = GetComponent<OnScreenLog>();
            if (screenLog == null) screenLog = gameObject.AddComponent<OnScreenLog>();
            DeriveCellSize();
            if (GetComponent<InventoryPanel>() == null) gameObject.AddComponent<InventoryPanel>();
            if (GetComponent<PartyPanel>() == null) gameObject.AddComponent<PartyPanel>();
            if (GetComponent<GameFrame>() == null) gameObject.AddComponent<GameFrame>();
            if (GetComponent<PortraitEffects>() == null) gameObject.AddComponent<PortraitEffects>();
            if (GetComponent<MouseControls>() == null) gameObject.AddComponent<MouseControls>();
            // Interaction layer (Runtime/Interaction): examine, talk, dialogue box. The card and box first: the
            // Interactor finds them when it wakes.
            if (GetComponent<Interaction.ItemExamineCard>() == null) gameObject.AddComponent<Interaction.ItemExamineCard>();
            if (GetComponent<Interaction.DialogueBox>() == null) gameObject.AddComponent<Interaction.DialogueBox>();
            if (GetComponent<Interaction.Interactor>() == null) gameObject.AddComponent<Interaction.Interactor>();
            LoadTextures();
            var party = GetComponent<PartyPanel>();
            var save = party.Load() ? party.Save : null;
            if (startAtSavedPosition && save != null && LoadLevelAt(save.Level, new Vector2((float)save.X, (float)save.Y), SaveAngleToYaw(save.Angle)))
                Debug.Log($"[WALK] started where the save is: level {save.Level} at ({save.X:0.###}, {save.Y:0.###}), angle {save.Angle}");
            else
                LoadLevel(levelNumber, spawnCell.x >= 0 ? spawnCell : (Vector2Int?)null, 0f);
        }

        /// <summary>
        /// INFERRED from data, NOT verified in the game: the save's angle (state block +0x44) is in degrees with
        /// the same convention as spawn facing and the player's yaw (0 = towards y+1, clockwise seen from above).
        /// Both sample saves hold 180 in the inn at (6.5, 4.5) and (6.09, 4.5), which faces the bar.
        /// </summary>
        public static float SaveAngleToYaw(int angle) => Mathf.Repeat(angle, 360f);

        /// <summary>
        /// Loads <paramref name="number"/> with the player at grid position <paramref name="pos"/> (cell + fraction,
        /// as in saves and spawns) facing <paramref name="yaw"/>. Returns false if the level can't be loaded.
        /// </summary>
        public bool LoadLevelAt(int number, Vector2 pos, float yaw)
        {
            var cell = new Vector2Int(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
            if (!LoadLevel(number, cell, yaw) || currentLevel != number) return false;
            if (playerCell == cell)   // not moved to another cell because the saved one is closed
            {
                player.Teleport(LevelGeometryBuilder.GridToWorld(pos.x, pos.y, cellSize) + Vector3.up * 0.05f, yaw);
                ClearOfBlockers();
            }
            return true;
        }

        /// <summary>
        /// Loads level <paramref name="number"/> and puts the player in <paramref name="cell"/> (null = the
        /// automatic choice) facing <paramref name="yaw"/> degrees (0 = towards y+1). Returns false if the
        /// level can't be read (the current one stays).
        /// </summary>
        /// <summary>
        /// Every level entered this session, as the player left it. Documented: the game saves each level's
        /// state separately (docs/formats/levels.md, "Saved levels"), so a level is read from LEVELS.DAT only
        /// on the first visit. Cleared when Play stops (nothing is written to disk).
        /// </summary>
        readonly Dictionary<int, LevelPlay> visited = new Dictionary<int, LevelPlay>();

        /// <summary>Levels kept with their state (for tests).</summary>
        public int VisitedLevels => visited.Count;

        /// <summary>Forgets every visited level's state, so each is read afresh on its next visit.</summary>
        public void ForgetVisitedLevels() => visited.Clear();

        /// <summary>
        /// Raised when a level's play state is made fresh (the first visit this Play session), before it is
        /// built: listeners may change it (Interaction.ProgressSave removes picked-up items and places dropped ones).
        /// </summary>
        public event Action<int, LevelPlay> LevelCreated;

        public bool LoadLevel(int number, Vector2Int? cell, float yaw)
        {
            Level next;
            // Keep the level being left as it is now (doors, walls, records, items) for when the player returns.
            play?.SaveDoorStates();
            bool returning = visited.TryGetValue(number, out var kept);
            try
            {
                if (returning) next = kept.Level;
                else
                {
                    next = levelsFile.ReadLevel(number, LevelLayout.ForGame(game));
                    foreach (var w in next.Warnings) Debug.LogWarning($"[WALK] level {number}: {w}");
                }
            }
            catch (Exception ex)
            {
                if (parsedLevel == null) Fail($"Failed to read level {number}: {ex.GetType().Name}: {ex.Message}");
                else Debug.LogError($"[WALK] failed to read level {number}: {ex.GetType().Name}: {ex.Message}");
                return false;
            }

            parsedLevel = next;
            currentLevel = number;
            levelTextures = res4 != null && init != null ? new LevelTextures(res4, parsedLevel.Header, init) : null;
            var ignored = new List<string>();
            doorCells = LevelPlay.DoorCells(parsedLevel, ignored);
            foreach (var w in ignored) Debug.LogWarning($"[WALK] level {number}: {w}");
            if (returning) play = kept;
            else
            {
                play = new LevelPlay(parsedLevel, inventory, itemTypes);
                play.ExitTaken += t => pendingExit = t;
                play.ItemTaken += it => { if (it.Sprite != null) it.Sprite.SetActive(false); };
                play.Said += screenLog.Add;
                play.WallChanged += _ => wallsChanged = true;
                play.ItemDropped += it => ItemSprite(it);
                visited[number] = play;
                LevelCreated?.Invoke(number, play);   // saved progress puts back picked-up and dropped items
            }
            pendingExit = null;
            Build();

            var spawn = cell ?? PickSpawn(parsedLevel);
            if (!InMap(spawn) || !parsedLevel.At(spawn.x, spawn.y).IsOpen)
            {
                var near = NearestOpen(parsedLevel, spawn);
                Debug.LogWarning($"[WALK] level {number}: cell {spawn} is not an open cell; using {near}.");
                spawn = near;
            }
            if (player == null) CreatePlayer(spawn, yaw);
            else player.Teleport(CellCentre(spawn) + Vector3.up * 0.05f, yaw);
            ClearOfBlockers();
            playerCell = spawn;   // arriving doesn't fire the cell's floor trigger or exit
            screenLog.Add($"{(returning ? "returned to" : "entered")} level {number} at ({spawn.x}, {spawn.y})");
            LogSummary(spawn);
            return true;
        }

        /// <summary>RES4 + COLORS + INIT. If any is missing the level still loads, in debug colours.</summary>
        void LoadTextures()
        {
            res4 = null;
            palette = null;
            init = null;
            try
            {
                string resPath = DataPaths.Resolve(game, "RES4", localFolderOverride, out string e1);
                string colorsPath = DataPaths.Resolve(game, "COLORS", localFolderOverride, out string e2);
                string initPath = DataPaths.Resolve(game, "INIT", localFolderOverride, out string e3);
                if (resPath == null || colorsPath == null || initPath == null)
                    Debug.LogWarning($"[WALK] no textures, using debug colours: {e1 ?? e2 ?? e3}");
                else
                {
                    res4 = ResFile.Open(resPath);
                    var colors = ColorsFile.Open(colorsPath);
                    foreach (var w in colors.Warnings) Debug.LogWarning($"[WALK] COLORS: {w}");
                    palette = colors.Get(Palette3D);
                    init = GameInit.Open(initPath);
                    foreach (var w in init.Warnings) Debug.LogWarning($"[WALK] INIT: {w}");
                }
                string res3Path = DataPaths.Resolve(game, "RES3", localFolderOverride, out string e4);
                string objectsPath = DataPaths.Resolve(game, "OBJECTS.DAT", localFolderOverride, out string e5);
                if (res3Path != null && palette != null) res3 = ResFile.Open(res3Path);
                else Debug.LogWarning($"[WALK] no item sprites: {e4 ?? "no palette"}");
                if (objectsPath != null) itemTypes = ItemTypes.Open(objectsPath);
                else Debug.LogWarning($"[WALK] no item names: {e5}");
                string npcsPath = DataPaths.Resolve(game, "NPCS.DAT", localFolderOverride, out string e6);
                if (npcsPath != null) npcTypes = NpcTypes.Open(npcsPath);
                else Debug.LogWarning($"[WALK] no NPC sprites: {e6}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WALK] no textures, using debug colours: {ex.GetType().Name}: {ex.Message}");
                res4 = null;
                palette = null;
                init = null;
            }
            textureCache = new LevelTextureCache(res4, palette, material);
            hdFolder = DataPaths.HdFolder(game, localFolderOverride);
            if (hdOverrides && hdFolder != null) textureCache.OverrideFolder = System.IO.Path.Combine(hdFolder, "RES4");
            spriteCache = res3 != null ? new LevelTextureCache(res3, palette, material, spriteCanvas: true) : null;
            if (spriteCache != null && hdOverrides && hdFolder != null) spriteCache.OverrideFolder = System.IO.Path.Combine(hdFolder, "RES3");
        }

        void Update()
        {
            if (parsedLevel == null || root == null) return;

            var keys = Keyboard.current;
            if (keys != null && player.InputEnabled && (keys.minusKey.wasPressedThisFrame || keys.equalsKey.wasPressedThisFrame))
            {
                SetTexelAspect(texelAspect + (keys.equalsKey.wasPressedThisFrame ? TexelAspectStep : -TexelAspectStep));
                screenLog.Add($"texel aspect {texelAspect:0.00}: cell {cellSize:0.00} m, row {rowHeight:0.00} m " +
                              $"(dartboard width/height {texelAspect * 33f / 53f:0.00})");
            }
            DeriveCellSize();
            if (player != null && (!Mathf.Approximately(player.Eye.transform.localPosition.y, rowHeight * eyeHeight) ||
                                   !Mathf.Approximately(player.Eye.fieldOfView, verticalFov)))
                ConfigurePlayer();
            ApplyProjection();
            if (!Mathf.Approximately(cellSize, builtCell) || !Mathf.Approximately(rowHeight, builtRow) ||
                tintVanishingWalls != builtTint || textured != builtTextured)
                Rebuild();
            if (wallsChanged) RebuildWalls();

            var kb = Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame)
                SetTopDown(!topDown.enabled);
            if (kb != null && kb.eKey.wasPressedThisFrame && player.InputEnabled)
                UseFacing();
        }

        void OnDestroy()
        {
            meshes?.Destroy();
            foreach (var m in doorMeshes) if (m != null) Destroy(m);
            if (overlayMesh != null) Destroy(overlayMesh);
            textureCache?.Dispose();
            spriteCache?.Dispose();
            if (spriteQuad != null) Destroy(spriteQuad);
        }

        // ---- geometry ----

        void Build()
        {
            meshes?.Destroy();
            foreach (var m in doorMeshes) if (m != null) Destroy(m);
            doorMeshes.Clear();
            if (root != null)
            {
                root.SetActive(false);   // Destroy waits for the end of the frame; hide its renderers and colliders now
                Destroy(root);
            }

            var settings = new LevelGeometrySettings
                { CellSize = cellSize, RowHeight = rowHeight, TintVanishingWalls = tintVanishingWalls };
            meshes = LevelGeometryBuilder.Build(parsedLevel, settings, textured ? levelTextures : null, doorCells);
            builtCell = cellSize;
            builtRow = rowHeight;
            builtTint = tintVanishingWalls;
            builtTextured = textured;

            root = new GameObject($"Level {currentLevel} (generated)");
            root.transform.SetParent(transform, false);
            Part("Floor", meshes.Floor, collide: true);
            Part("Ceiling", meshes.Ceiling, collide: false);
            Part("Walls", meshes.Walls, collide: true);
            Part("WallTops", meshes.WallTops, collide: false);   // only visible from above
            BuildDoors(settings);
            BuildOverlays(settings);
            BuildSprites();
            PlaceTopDownCamera();

            if (IsTextured)
            {
                foreach (var w in levelTextures.Warnings) Debug.LogWarning($"[WALK] level {currentLevel}: {w}");
                foreach (var w in textureCache.Warnings.Distinct()) Debug.LogWarning($"[WALK] level {currentLevel}: {w}");
                if (spriteCache != null && spriteCache.Overridden.Count > 0)
                    Debug.Log($"[HD] {spriteCache.Overridden.Count} sprite(s) from {spriteCache.OverrideFolder}: {string.Join(", ", spriteCache.Overridden.OrderBy(k => k))}");
                if (textureCache.Overridden.Count > 0)
                    Debug.Log($"[HD] {textureCache.Overridden.Count} texture(s) from {textureCache.OverrideFolder}: {string.Join(", ", textureCache.Overridden.OrderBy(k => k))}");
                textureCache.Warnings.Clear();
            }
        }

        Mesh spriteQuad;
        GameObject spritesParent;

        /// <summary>Parent of the current level's item, object and NPC sprites (diagnostics hide it to see the walls).</summary>
        public GameObject SpritesRoot => spritesParent;

        GameObject blockersParent;

        /// <summary>Parent of the current level's object and NPC colliders.</summary>
        public GameObject BlockersRoot => blockersParent;

        /// <summary>
        /// A vertical capsule of <paramref name="radius"/> metres at grid position <paramref name="pos"/> that
        /// stops the player. It spans the level's full height, so the player can't step over it.
        /// </summary>
        GameObject AddBlocker(string name, Vector2 pos, float radius)
        {
            if (!spritesBlock || radius <= 0f) return null;
            var go = new GameObject(name);
            go.transform.SetParent(blockersParent.transform, false);
            var at = LevelGeometryBuilder.GridToWorld(pos.x, pos.y, cellSize);
            go.transform.localPosition = new Vector3(at.x, 0f, at.z);
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = radius;
            c.height = meshes.WallHeight + 2f * radius;
            c.center = new Vector3(0f, meshes.WallHeight / 2f, 0f);
            return go;
        }

        /// <summary>
        /// INFERRED from data, not in docs: an object's footprint is a circle as wide as its widest drawn view
        /// (frame 0). Object types have no size field. A bar piece is a thin slice from the front and the
        /// bar's full depth from the side, so the row of pieces makes one solid counter.
        /// </summary>
        float ObjectRadius(int first, int views)
        {
            int widest = 0;
            for (int v = 0; v < Math.Max(1, views); v++) widest = Math.Max(widest, spriteCache.DrawnWidth(first + v));
            return widest * (cellSize / WallFaceTexels) / 2f;
        }

        /// <summary>NPCS.DAT +0x18, documented as a fraction of a cell; INFERRED: in 1/65536ths (like spawn fractions).</summary>
        const float NpcRadiusUnit = 65536f;

        GameObject PlaceSprite(string name, int entry, Vector2 pos, float topY)
        {
            float texW = cellSize / WallFaceTexels, texH = rowHeight / WallTexture.WallHeight;
            var size = spriteCache.Size(entry);
            var go = new GameObject(name);
            go.transform.SetParent(spritesParent.transform, false);
            var at = LevelGeometryBuilder.GridToWorld(pos.x, pos.y, cellSize);
            go.transform.localPosition = new Vector3(at.x, topY, at.z);
            go.transform.localScale = new Vector3(size.x * texW, size.y * texH, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = spriteQuad;
            go.AddComponent<MeshRenderer>().sharedMaterial = spriteCache.Material(entry);
            go.AddComponent<Billboard>();
            return go;
        }

        /// <summary>
        /// Swaps a sprite's <see cref="Billboard"/> for <see cref="SpriteViews"/> when its type has more than one
        /// view (frame 0: entries first .. first + views - 1). See SpriteViews for the inferred facing rules.
        /// </summary>
        /// <summary>
        /// The picture (from the type's first shape) drawn for view <paramref name="v"/> of <paramref name="views"/>.
        /// INFERRED from data, not observed in game: 16-view objects have only 8 pictures, and view v uses picture
        /// v mod 8. The bar's 8 pictures (RES3 1966-1973) turn through half a turn in 22.5-degree steps (0 end-on,
        /// 4 the full side, 5-7 mirroring 3-1), and a counter block looks the same after 180 degrees. Reading 16
        /// pictures from the first shape took the next type's pictures instead (the bar showed the chair's from
        /// behind). Other view counts use one picture per view.
        /// </summary>
        public static int PictureForView(int v, int views) => views == 16 ? v % 8 : v;

        void AddViews(GameObject go, int first, int views, int facing)
        {
            if (views < 2) return;
            float texW = cellSize / WallFaceTexels, texH = rowHeight / WallTexture.WallHeight;
            var mats = new Material[views];
            var scales = new Vector3[views];
            for (int v = 0; v < views; v++)
            {
                int entry = first + PictureForView(v, views);
                if (!spriteCache.IsDrawn(entry)) continue;
                var size = spriteCache.Size(entry);
                mats[v] = spriteCache.Material(entry);
                scales[v] = new Vector3(size.x * texW, size.y * texH, 1f);
            }
            Destroy(go.GetComponent<Billboard>());
            go.AddComponent<SpriteViews>().Init(mats, scales, facing * SpawnFacingDegrees);
        }

        /// <summary>INFERRED from data (see <see cref="SpriteViews"/>): one step of a spawn's facing, clockwise from y+1.</summary>
        const float SpawnFacingDegrees = 45f;

        /// <summary>Gives an item lying in the level its sprite. False if its type has no drawable shape.</summary>
        bool ItemSprite(WorldItem it)
        {
            if (spriteCache == null || init == null || itemTypes == null || spritesParent == null) return false;
            var type = itemTypes[it.Type];
            int entry = type == null ? -1 : init.ItemShapeBase + type.ShapeBase;
            if (!spriteCache.IsDrawn(entry)) return false;
            it.Sprite = PlaceSprite($"Item {it.Type} {type.Name}", entry, it.Position,
                                    (ItemFloorRow + 1) * rowHeight / WallTexture.WallHeight);
            return true;
        }

        /// <summary>
        /// NOT FROM DATA: drops inventory entry <paramref name="index"/> half a cell in front of the player,
        /// or at their feet if that spot is in a wall. Returns false if there is no such entry.
        /// </summary>
        public bool DropItem(int index)
        {
            if (play == null || player == null) return false;
            var p = player.transform.position / cellSize;
            var f = player.transform.forward;
            var at = new Vector2(p.x, p.z) + new Vector2(f.x, f.z).normalized * 0.5f;
            if (play.Blocks(new Vector2Int(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y)))) at = new Vector2(p.x, p.z);
            return play.Drop(index, at) != null;
        }

        /// <summary>
        /// INFERRED from data, not in docs: an object type's height offset (INIT, +8) is how many rows its
        /// shape is lowered, negated. The 163 types with -64 have shapes ending on row 127 (2,694 of their
        /// spawns), which -64 puts on the floor (row 191); the 20 with 0 end on row 191 already. The value 191
        /// (17 types, shapes starting at row 0) is taken as "hangs from the ceiling".
        /// </summary>
        const int ObjectHangsFromCeiling = 191;

        /// <summary>What <see cref="BuildSprites"/> drew in the current level (for tests and the summary).</summary>
        public string SpriteStats { get; private set; } = "";
        public int SpritesMissing { get; private set; }

        /// <summary>
        /// Items, objects and NPCs, as sprites that turn to face the camera: shape view 0 (frame 0) from RES3,
        /// one texel per wall texel, the canvas centred on the spawn position. Vertical placement: items stand
        /// on <see cref="ItemFloorRow"/>, objects follow their type's height offset
        /// (<see cref="ObjectHangsFromCeiling"/>), NPCs stand on row 191 (documented). Visual only.
        /// </summary>
        void BuildSprites()
        {
            SpriteStats = "";
            SpritesMissing = 0;
            if (spriteCache == null || init == null) return;
            if (spriteQuad == null)
            {
                // Unit quad: x -0.5..0.5, y -1..0, so the object's position is the top centre of the canvas.
                spriteQuad = new Mesh { name = "Sprite quad", hideFlags = HideFlags.DontSave };
                spriteQuad.SetVertices(new[] { new Vector3(-0.5f, -1, 0), new Vector3(0.5f, -1, 0),
                                               new Vector3(0.5f, 0, 0), new Vector3(-0.5f, 0, 0) });
                spriteQuad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                spriteQuad.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
                spriteQuad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                spriteQuad.RecalculateBounds();
            }
            float texH = rowHeight / WallTexture.WallHeight;
            spritesParent = new GameObject("Sprites");
            spritesParent.transform.SetParent(root.transform, false);
            blockersParent = new GameObject("Blockers");
            blockersParent.transform.SetParent(root.transform, false);
            var missing = new List<string>();
            GameObject Place(string name, int entry, Vector2 pos, float topY) => PlaceSprite(name, entry, pos, topY);

            int items = 0, objects = 0, npcs = 0, noBody = 0, absent = 0;
            if (itemTypes != null)
                foreach (var it in play.Items)
                {
                    if (it.Taken) continue;
                    if (!ItemSprite(it)) { missing.Add($"item {it.Type}"); continue; }
                    items++;
                }
            foreach (var o in play.Objects)
            {
                var type = o.Type >= 0 && o.Type < init.ObjectTypes.Length ? init.ObjectTypes[o.Type] : null;
                int entry = type == null ? -1 : init.ObjectShapeBase + type.ShapeBase;
                if (!spriteCache.IsDrawn(entry)) { missing.Add($"object {o.Type}"); continue; }
                float top = type.HeightOffset == ObjectHangsFromCeiling ? meshes.WallHeight
                          : (WallTexture.WallHeight + type.HeightOffset) * texH;
                o.Sprite = Place($"Object {o.Type}", entry, o.Position, top);
                AddViews(o.Sprite, init.ObjectShapeBase + type.ShapeBase, type.Views, o.Facing);
                if (type.HeightOffset != ObjectHangsFromCeiling)
                    AddBlocker($"Object {o.Type}", o.Position, ObjectRadius(init.ObjectShapeBase + type.ShapeBase, type.Views));
                objects++;
            }
            if (npcTypes != null)
                foreach (var n in play.Npcs)
                {
                    if (!n.Present) { absent++; continue; }
                    var type = npcTypes[n.Type];
                    if (type == null) { missing.Add($"npc {n.Type}"); continue; }
                    // INFERRED from data, not in docs: NPC types with no views or no collision radius (Drizzt,
                    // Matron Mother, Galeb Duhr, two priestesses) are script characters with no body of their own.
                    if (type.Views == 0 || type.Radius == 0) { noBody++; continue; }
                    // View 0 of frame 0; if that is an empty stub (Spider Mage draws only views 2-4), the first
                    // drawn view of frame 0.
                    int entry = -1;
                    for (int v = 0; v < Math.Max(1, type.Views) && entry < 0; v++)
                        if (spriteCache.IsDrawn(init.NpcShapeBase + type.ShapeBase + v)) entry = init.NpcShapeBase + type.ShapeBase + v;
                    if (entry < 0) { missing.Add($"npc {n.Type}"); continue; }
                    string carried = n.Carried.Count > 0 ? $" carrying {string.Join(", ", n.Carried)}" : "";
                    n.Sprite = Place($"NPC {n.Type} {type.Name}{carried}", entry, n.Position, WallTexture.WallHeight * texH);
                    AddViews(n.Sprite, init.NpcShapeBase + type.ShapeBase, type.Views, n.Facing);
                    n.Blocker = AddBlocker($"NPC {n.Type}", n.Position, type.Radius / NpcRadiusUnit * cellSize);
                    npcs++;
                }
            SpritesMissing = missing.Count;
            SpriteStats = $"sprites: {items} items, {objects} objects, {npcs} NPCs ({noBody} with no body, {absent} dead or gone); missing shapes {missing.Count}; blockers {blockersParent.transform.childCount}";
            if (missing.Count > 0)
                Debug.LogWarning($"[WALK] level {currentLevel}: no drawable shape for {string.Join(", ", missing.Distinct())}");
        }

        /// <summary>Switch and lock pictures on their wall faces (textured mode only).</summary>
        void BuildOverlays(LevelGeometrySettings settings)
        {
            if (overlayMesh != null) Destroy(overlayMesh);
            overlayMesh = null;
            overlays = new List<WallOverlay>();
            overlaysSkipped.Clear();
            if (!(textured && levelTextures != null)) return;
            overlays = WallOverlays.Find(parsedLevel, levelTextures, doorCells, overlaysSkipped);
            var part = LevelGeometryBuilder.BuildOverlays(parsedLevel, settings, overlays);
            overlayMesh = part.Mesh;
            Part("Overlays", part, collide: false);
        }

        /// <summary>One moving piece per door cell. A rebuild keeps each door's open/closed state.</summary>
        void BuildDoors(LevelGeometrySettings settings)
        {
            var was = new Dictionary<Vector2Int, bool>(play.SavedDoorStates);
            foreach (var kv in play.Doors) if (kv.Value != null) was[kv.Key] = kv.Value.WantsOpen;
            play.ClearDoors();
            foreach (var c in doorCells)
            {
                var part = LevelGeometryBuilder.BuildDoor(parsedLevel, settings, textured ? levelTextures : null, c.x, c.y, doorCells);
                doorMeshes.Add(part.Mesh);
                var go = new GameObject($"Door ({c.x}, {c.y})");
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = part.Keys.Select(textureCache.Material).ToArray();
                var door = go.AddComponent<Door>();
                door.Init(c, cellSize, meshes.WallHeight);
                var cc = c;
                door.Occupied = () => playerCell == cc;
                if (was.TryGetValue(c, out bool open) && open) { door.SetOpen(true); door.Finish(); }
                play.AddDoor(door);
            }
        }

        void Part(string name, MeshPart part, bool collide)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = part.Keys.Select(textureCache.Material).ToArray();
            if (collide && part.Mesh.vertexCount > 0) go.AddComponent<MeshCollider>().sharedMesh = part.Mesh;
        }

        bool wallsChanged;

        /// <summary>
        /// A trigger list changed wall types ("set wall"): rebuild the level's geometry from the changed cells.
        /// The whole level is rebuilt (doors keep their state, taken items stay taken); a cell that became open
        /// loses its door. Public so tests can apply it straight away.
        /// </summary>
        public void RebuildWalls()
        {
            wallsChanged = false;
            doorCells = LevelPlay.DoorCells(parsedLevel);
            Build();
            if (!parsedLevel.At(playerCell.x, playerCell.y).IsOpen)
                Debug.LogWarning($"[WALK] level {currentLevel}: a wall was set on the player's cell ({playerCell.x}, {playerCell.y})");
        }

        void Rebuild()
        {
            // Keep the player at the same place in grid units.
            Vector3 p = player.transform.position;
            float oldCell = builtCell;
            Build();
            ConfigurePlayer();
            player.Teleport(new Vector3(p.x / oldCell * cellSize, 0.05f, p.z / oldCell * cellSize),
                            player.transform.eulerAngles.y);
            ClearOfBlockers();
            Debug.Log($"[WALK] rebuilt: {(IsTextured ? "textured" : "debug colours")}, cell {cellSize} m, " +
                      $"row height {rowHeight} m x {meshes.Rows} row(s)");
        }

        /// <summary>
        /// NOT FROM DATA: if the player arrives inside an object or NPC (an exit landing on a monster's spawn,
        /// or our own start cell on a chair), moves them to the nearest clear spot in the same cell.
        /// </summary>
        void ClearOfBlockers()
        {
            if (player == null || root == null || blockersParent == null || blockersParent.transform.childCount == 0) return;
            Physics.SyncTransforms();
            var cc = player.GetComponent<CharacterController>();
            bool Free(Vector3 feet)
            {
                var hits = Physics.OverlapCapsule(feet + Vector3.up * (cc.radius + 0.1f), feet + Vector3.up * (cc.height - cc.radius), cc.radius);
                foreach (var h in hits)
                    if (h.transform.IsChildOf(root.transform)) return false;   // ignores a level still being destroyed
                return true;
            }
            Vector3 start = player.transform.position;
            if (Free(start)) return;
            var cell = WorldToCell(start);
            float step = cellSize * 0.05f;
            for (int ring = 1; ring <= 10; ring++)
                for (int a = 0; a < 16; a++)
                {
                    float ang = a * Mathf.PI / 8f;
                    var at = start + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * (ring * step);
                    if (WorldToCell(at) != cell || !Free(at)) continue;
                    player.Teleport(at, player.transform.eulerAngles.y);
                    Physics.SyncTransforms();
                    return;
                }
            Debug.LogWarning($"[WALK] level {currentLevel}: the player is inside an object or NPC in cell {cell} with no clear spot in the cell");
        }

        // ---- player and cameras ----

        void CreatePlayer(Vector2Int cell, float yaw)
        {
            var go = new GameObject("Player");
            go.AddComponent<CharacterController>();
            player = go.AddComponent<FirstPersonController>();
            ConfigurePlayer();
            player.Eye.clearFlags = CameraClearFlags.SolidColor;
            player.Eye.backgroundColor = DebugPalette.Background;
            player.Teleport(CellCentre(cell) + Vector3.up * 0.05f, yaw);   // yaw 0 = facing +Z = towards y+1
            player.Moved += OnPlayerMoved;
            player.Hit += OnPlayerHit;
        }

        void ConfigurePlayer()
        {
            // Sized from one row so two-row levels don't make a giant player. The eye height is a guess.
            float height = rowHeight * 0.8f;
            float radius = rowHeight / 6f;   // 0.5 m at the default row height, whatever the cell width
            player.Configure(height, radius, rowHeight * eyeHeight);
            player.Eye.fieldOfView = verticalFov;
            ApplyProjection();
        }

        void PlaceTopDownCamera()
        {
            if (topDown == null)
            {
                var go = new GameObject("TopDownCamera");
                go.transform.SetParent(transform, false);
                topDown = go.AddComponent<Camera>();
                topDown.orthographic = true;
                topDown.clearFlags = CameraClearFlags.SolidColor;
                topDown.backgroundColor = DebugPalette.Background;
                topDown.enabled = false;
            }
            float w = parsedLevel.Width * cellSize, h = parsedLevel.Height * cellSize, top = meshes.WallHeight;
            float aspect = topDown.aspect > 0 ? topDown.aspect : 16f / 9f;
            topDown.orthographicSize = Mathf.Max(h / 2f, w / 2f / aspect) * 1.05f;
            topDown.nearClipPlane = 0.1f;
            topDown.farClipPlane = top * 4f + 10f;
            // Looking straight down with +Z (y+1) at the top of the screen and x to the right: the true view
            // from above, which is the ASCII map (y going down) flipped vertically.
            topDown.transform.SetPositionAndRotation(new Vector3(w / 2f, top * 2f + 5f, h / 2f),
                                                     Quaternion.Euler(90f, 0f, 0f));
        }

        void SetTopDown(bool on)
        {
            topDown.enabled = on;
            player.Eye.enabled = !on;
            player.InputEnabled = !on;
            if (on) PlaceTopDownCamera();   // refit to the current window aspect
        }

        /// <summary>Logs the error and shows a plain camera, so a failed load never leaves the Game view camera-less.</summary>
        void Fail(string message)
        {
            Debug.LogError($"[WALK] {message}");
            var cam = new GameObject("FallbackCamera").AddComponent<Camera>();
            cam.transform.SetParent(transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = DebugPalette.Background;
        }

        // ---- play ----

        void OnPlayerMoved()
        {
            var c = WorldToCell(player.transform.position);
            if (c != playerCell)
            {
                var from = playerCell;
                playerCell = c;
                play.LeaveCell(from);
                play.EnterCell(c);
            }
            if (pendingExit.HasValue)
            {
                var t = pendingExit.Value;
                pendingExit = null;
                TakeExit(t);
            }
        }

        void OnPlayerHit(ControllerColliderHit h)
        {
            if (Mathf.Abs(h.normal.y) > 0.5f) return;   // floor or ceiling
            if (blockersParent != null && h.collider.transform.parent == blockersParent.transform) return;   // object or NPC
            var c = WorldToCell(h.point - h.normal * 0.05f);
            if (c != playerCell) play.Bump(c);
        }

        void TakeExit(ExitTarget t)
        {
            if (t.Level == LevelPlay.WorldMapLevel)
            {
                Debug.Log("[PLAY] exit to the world map (level 99): not implemented; staying here");
                screenLog.Add("exit to the world map (level 99): not implemented");
                return;
            }
            if (t.Level < 0 || t.Level >= levelsFile.Count)
            {
                Debug.LogWarning($"[PLAY] exit to level {t.Level}: LEVELS.DAT has {levelsFile.Count} levels; staying here");
                return;
            }
            float yaw = player.transform.eulerAngles.y + ExitTurnSign * t.Turn * 45f;
            LoadLevel(t.Level, t.Cell, yaw);
        }

        /// <summary>Uses the wall face the player looks at, if it is within reach (E).</summary>
        /// <summary>How far the hand cursor reaches, in cells from the player (horizontal). NOT FROM DATA.</summary>
        public const float HandReach = 1.5f;

        /// <summary>
        /// What the mouse <paramref name="ray"/> points at within <see cref="HandReach"/>: the nearest item lying in
        /// the level (its sprite), or a wall face with a switch, lock or examine spot. A wall in front of an item
        /// hides it. Returns false if neither.
        /// </summary>
        public bool HandTarget(Ray ray, out WorldItem item, out Vector2Int cell, out int face)
        {
            item = null; cell = default; face = -1;
            if (play == null || player == null) return false;
            float reach = HandReach * cellSize;
            float wallDist = float.MaxValue;
            bool wallHit = false;
            foreach (var h in Physics.RaycastAll(ray, reach * 2f).OrderBy(h => h.distance))
            {
                if (blockersParent != null && h.collider.transform.IsChildOf(blockersParent.transform)) continue;   // not objects
                if (h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                wallDist = h.distance;
                if (Mathf.Abs(h.normal.y) <= 0.5f && HorizontalDistance(h.point) <= reach)
                {
                    cell = WorldToCell(h.point - h.normal * 0.05f);
                    face = LevelTextures.FaceTowards(Mathf.RoundToInt(h.normal.x), Mathf.RoundToInt(h.normal.z));
                    wallHit = play.CanUse(cell, face);
                }
                break;
            }
            float best = float.MaxValue;
            foreach (var it in play.Items)
            {
                if (it.Taken || it.Sprite == null) continue;
                if (!SpriteHit(it.Sprite.transform, ray, out float d) || d > wallDist || d >= best) continue;
                if (HorizontalDistance(it.Sprite.transform.position) > reach) continue;
                best = d;
                item = it;
            }
            if (item != null) return true;
            if (!wallHit) { face = -1; return false; }
            return true;
        }

        /// <summary>
        /// The NPC whose sprite the mouse <paramref name="ray"/> points at within <paramref name="reachCells"/>
        /// (horizontal), not hidden by a wall. For the talk cursor (Interaction.Interactor). NOT FROM DATA.
        /// </summary>
        public bool NpcTarget(Ray ray, float reachCells, out WorldNpc npc)
        {
            npc = null;
            if (play == null || player == null) return false;
            float reach = reachCells * cellSize, wallDist = float.MaxValue;
            foreach (var h in Physics.RaycastAll(ray, reach * 2f).OrderBy(h => h.distance))
            {
                if (IsBlocker(h.collider) || h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                wallDist = h.distance;
                break;
            }
            float best = float.MaxValue;
            foreach (var n in play.Npcs)
            {
                if (n.Sprite == null || !n.Present) continue;
                if (!SpriteHit(n.Sprite.transform, ray, out float d) || d > wallDist || d >= best) continue;
                if (HorizontalDistance(n.Sprite.transform.position) > reach) continue;
                best = d;
                npc = n;
            }
            return npc != null;
        }

        /// <summary>Whether <paramref name="c"/> is an object's or NPC's invisible blocker (not a wall).</summary>
        public bool IsBlocker(Collider c) => blockersParent != null && c.transform.IsChildOf(blockersParent.transform);

        /// <summary>
        /// Whether a wall or closed door stands between world points <paramref name="from"/> and
        /// <paramref name="to"/>, checked at the height of <paramref name="from"/> (blockers and the player don't count).
        /// </summary>
        public bool WallBetween(Vector3 from, Vector3 to)
        {
            to.y = from.y;
            var d = to - from;
            float len = d.magnitude;
            if (len < 1e-4f) return false;
            foreach (var h in Physics.RaycastAll(from, d / len, len))
            {
                if (IsBlocker(h.collider) || h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                return true;
            }
            return false;
        }

        /// <summary>Whether <paramref name="ray"/> meets a drawn (not transparent) pixel of a sprite card.</summary>
        static bool SpriteHit(Transform t, Ray ray, out float dist)
        {
            dist = 0;
            var plane = new Plane(t.forward, t.position);
            if (!plane.Raycast(ray, out dist)) return false;
            var local = t.InverseTransformPoint(ray.GetPoint(dist));   // the quad is x -0.5..0.5, y -1..0
            float u = local.x + 0.5f, v = local.y + 1f;
            if (u < 0 || u > 1 || v < 0 || v > 1) return false;
            var tex = t.GetComponent<Renderer>()?.sharedMaterial?.mainTexture as Texture2D;
            if (tex == null || !tex.isReadable) return true;
            return tex.GetPixel((int)(u * tex.width), (int)(v * tex.height)).a > 0.1f;
        }

        float HorizontalDistance(Vector3 p)
        {
            var d = p - player.transform.position;
            d.y = 0;
            return d.magnitude;
        }

        /// <summary>The hand cursor clicked along <paramref name="ray"/>: picks up the item or uses the wall it points at.</summary>
        public bool HandClick(Ray ray)
        {
            if (!HandTarget(ray, out var item, out var cell, out int face)) return false;
            if (item != null) return play.Take(item);
            return play.Use(cell, face);
        }

        public bool UseFacing()
        {
            // A wall in reach first (switches, locks, examine spots), then an item in front of the player.
            var eye = player.Eye.transform;
            string wall = null;
            // Objects' and NPCs' blockers are round, not walls (their slanted normals have no wall face): skip them.
            var hits = Physics.RaycastAll(eye.position, eye.forward, cellSize * 1.25f).OrderBy(h => h.distance)
                              .Where(h => !IsBlocker(h.collider) && h.collider.GetComponentInParent<FirstPersonController>() == null);
            var hit = hits.FirstOrDefault();
            if (hit.collider != null && Mathf.Abs(hit.normal.y) <= 0.5f &&
                (Mathf.Abs(hit.normal.x) > 0.9f || Mathf.Abs(hit.normal.z) > 0.9f))
            {
                var c = WorldToCell(hit.point - hit.normal * 0.05f);
                int face = LevelTextures.FaceTowards(Mathf.RoundToInt(hit.normal.x), Mathf.RoundToInt(hit.normal.z));
                if (play.Use(c, face)) return true;
                wall = $"wall ({c.x}, {c.y}) face {face}";
            }
            var p = player.transform.position / cellSize;
            var f = player.transform.forward;
            if (play.PickUp(new Vector2(p.x, p.z), new Vector2(f.x, f.z), ItemReach) != null) return true;
            Debug.Log($"[PLAY] nothing to use{(wall != null ? " on " + wall : "")}");
            screenLog.Add("nothing to use here");
            return false;
        }

        // ---- helpers ----

        public Vector2Int WorldToCell(Vector3 p) =>
            new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));

        static Vector2Int NearestOpen(Level lv, Vector2Int c)
        {
            var best = PickSpawn(lv);
            int bestD = int.MaxValue;
            for (int y = 0; y < lv.Height; y++)
            for (int x = 0; x < lv.Width; x++)
            {
                if (!lv.At(x, y).IsOpen) continue;
                int d = (x - c.x) * (x - c.x) + (y - c.y) * (y - c.y);
                if (d < bestD) { bestD = d; best = new Vector2Int(x, y); }
            }
            return best;
        }

        Vector3 CellCentre(Vector2Int c) => LevelGeometryBuilder.GridToWorld(c.x + 0.5f, c.y + 0.5f, cellSize);

        bool InMap(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < parsedLevel.Width && c.y < parsedLevel.Height;

        /// <summary>The open cell with the most open neighbours, nearest the middle of the map on ties.</summary>
        public static Vector2Int PickSpawn(Level lv)
        {
            var best = new Vector2Int(-1, -1);
            int bestOpen = -1;
            float bestDist = float.MaxValue;
            float cx = (lv.Width - 1) / 2f, cy = (lv.Height - 1) / 2f;
            for (int y = 0; y < lv.Height; y++)
            for (int x = 0; x < lv.Width; x++)
            {
                if (!lv.At(x, y).IsOpen) continue;
                int open = 0;
                if (x > 0 && lv.At(x - 1, y).IsOpen) open++;
                if (x + 1 < lv.Width && lv.At(x + 1, y).IsOpen) open++;
                if (y > 0 && lv.At(x, y - 1).IsOpen) open++;
                if (y + 1 < lv.Height && lv.At(x, y + 1).IsOpen) open++;
                float d = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                if (open > bestOpen || (open == bestOpen && d < bestDist))
                {
                    best = new Vector2Int(x, y); bestOpen = open; bestDist = d;
                }
            }
            return best;
        }

        void LogSummary(Vector2Int spawn)
        {
            var h = parsedLevel.Header;
            var sb = new StringBuilder();
            sb.Append($"[WALK] level {currentLevel}: {parsedLevel.Width}x{parsedLevel.Height}, cell {cellSize:0.###} m, " +
                      $"row height {rowHeight} m x {meshes.Rows} row(s), texel aspect {TexelAspect:0.###} = walls {meshes.WallHeight} m\n");
            sb.Append($"  open cells {meshes.OpenCells} (floor + ceiling quads), wall cells {meshes.WallCells}, " +
                      $"wall faces {meshes.WallFaces} (of them map edge {meshes.EdgeFaces}), vanishing walls {meshes.VanishingCells}\n");
            if (IsTextured)
            {
                string ceil = h.CeilingTile == -1 ? "sky (none drawn)" : $"tile {h.CeilingTile} -> RES4 {levelTextures.TileEntry(h.CeilingTile)}";
                sb.Append($"  textured: wall set {h.WallSet}, palette {Palette3D}; floor tile {h.FloorTile} -> RES4 " +
                          $"{levelTextures.TileEntry(h.FloorTile)}, ceiling {ceil} (tile axes match DOSBox; mirror/180 unknown); " +
                          $"wall textures {meshes.Walls.Keys.Count(k => k >= 0)} (masked {meshes.Walls.Keys.Count(textureCache.IsMasked)}, " +
                          $"{meshes.MaskedWallCells} masked wall cells get floor + ceiling); " +
                          $"placeholder quads {meshes.PlaceholderQuads}\n");
                sb.Append($"  wall overlays (switch and lock pictures) {overlays.Count}, skipped {overlaysSkipped.Count}" +
                          (overlaysSkipped.Count > 0 ? ": " + string.Join("; ", overlaysSkipped.Take(4)) + (overlaysSkipped.Count > 4 ? "; ..." : "") : "") + "\n");
            }
            else
                sb.Append($"  debug colours; ceiling: {(h.CeilingTile == -1 ? "sky (grey)" : "tile " + h.CeilingTile)}\n");
            sb.Append($"  spawn cell ({spawn.x}, {spawn.y}); doors {meshes.DoorCells}; items lying {play.Items.Count} " +
                      $"(carried by NPCs {play.CarriedItems}); inventory {inventory.Items.Count}\n  {SpriteStats}\n");
            sb.Append("  controls: hold the left button in the view to move or turn (zones), click portraits for the sheet and the top right button for the menu; W/S/up/down move, A/D and left/right strafe, keypad 7/9 turn (keypad like the arrow pad), Shift to run, M free mouse look (dev), E use (wall switches, locks) or pick up an item, I inventory ([ ] select, G drop), L on-screen log, - = texel aspect, 1-4 / C character sheet, P party panel, H game screen frame, O test portrait effect, Tab top-down view, Esc release\n");
            sb.Append("  wall-type legend (map char, index, debug RGB, cells):");
            foreach (var kv in meshes.WallTypeCells)
                sb.Append($"\n    {LevelReport.WallTypeChars[kv.Key]}  {kv.Key,2}  #{DebugPalette.Hex(DebugPalette.WallType(kv.Key))}  {kv.Value}");
            Debug.Log(sb.ToString());
        }
    }
}
