// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using DreamForge.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.World
{
    /// <summary>
    /// The original's mouse scheme: a visible game cursor, the 3D view split into movement zones (hold the left
    /// button to move or turn that way), and clickable screen parts: portraits open the character sheet, the
    /// menu button opens the game menu, and the play screen's arrow pad works like the zones.
    ///
    /// INFERRED from data (docs/formats/images.md, "Cursors and the play screen's controls"):
    /// - RES0 entry 58 holds the cursors (16 x 32, palette 0): 0 pointer, 1 talk, 2 attack (sword), 3 turn left,
    ///   4 forward, 5 turn right, 6 turn around left, 7 turn around right, 8 strafe left, 9 back, 10 strafe right,
    ///   11 hand.
    /// - The play screen's arrow pad (RES2 95) is a 3 x 3 grid: turn left / forward / turn right, turn around
    ///   left / forward / turn around right, strafe left / back / strafe right (its top middle button shows a
    ///   double arrow). The view zones follow the same grid; the middle does nothing (observed).
    /// - The menu button is the small bar at the top right of the play screen.
    /// - Over an item lying in reach, or a wall switch, lock or examine spot, the cursor is the hand (11); a
    ///   click picks the item up or uses the wall (E still does the same for what is in front).
    /// OBSERVED in the original (DOSBox, black-box; docs/formats/images.md "Observed in the original"): movement
    /// is smooth and continuous while a key is held, not stepped, so step mode is an option that is off.
    /// NOT FROM DATA: where the zone boundaries are, the speeds, the hand's reach, and each cursor's click
    /// point. They are live settings to dial in against the game. The attack cursor waits on combat.
    /// </summary>
    [DefaultExecutionOrder(-50)]   // before the player reads ExternalMove / ExternalTurn
    [RequireComponent(typeof(LevelLoader))]
    public sealed class MouseControls : MonoBehaviour
    {
        public enum Zone { None, TurnLeft, Forward, TurnRight, TurnAroundLeft, Use, TurnAroundRight, StrafeLeft, Back, StrafeRight }

        /// <summary>The 3 x 3 grid, row by row from the top (as on the play screen's arrow pad).</summary>
        static readonly Zone[] Grid =
        {
            Zone.TurnLeft, Zone.Forward, Zone.TurnRight,
            Zone.TurnAroundLeft, Zone.Use, Zone.TurnAroundRight,
            Zone.StrafeLeft, Zone.Back, Zone.StrafeRight,
        };

        public const int CursorEntry = 58;   // RES0
        public const int PointerCursor = 0, TalkCursor = 1, AttackCursor = 2, HandCursor = 11;

        [Header("View zones (live; fractions of the 3D view)")]
        [SerializeField, Range(0.05f, 0.5f)] float leftColumnEnd = 0.3125f;   // OBSERVED in the original: 5/16
        [SerializeField, Range(0.5f, 0.95f)] float rightColumnStart = 0.6875f;   // OBSERVED: 11/16
        [SerializeField, Range(0.05f, 0.5f)] float topRowEnd = 0.3125f;   // OBSERVED: 5/16
        [SerializeField, Range(0.5f, 0.95f)] float bottomRowStart = 0.6875f;   // OBSERVED: 11/16
        [Header("Speeds (live)")]
        [Tooltip("Mouse-held movement speed, as a multiple of walking speed.")]
        [SerializeField, Range(0.1f, 3f)] float moveSpeed = 1f;
        [Tooltip("Turn-around zones: degrees per second while held. OBSERVED roughly (about 68).")]
        [SerializeField, Range(10f, 360f)] float turnAroundSpeed = 68f;
        [Tooltip("Turning speed in degrees per second (mouse and keys).")]
        [SerializeField, Range(10f, 360f)] float turnSpeed = 53f;   // OBSERVED in the original: about 53 degrees a second
        [Header("Movement style")]
        [Tooltip("Off (default): smooth, continuous movement while the button is held, as observed in the original. " +
                 "On: each click moves one cell or turns 90 degrees (a grid-crawler option, NOT what the original does).")]
        [SerializeField] bool stepMovement;
        [Tooltip("Step mode: seconds per step.")]
        [SerializeField, Range(0.05f, 1f)] float stepSeconds = 0.3f;
        [Header("Developer")]
        [Tooltip("Free mouse look (FPS style): click locks the cursor, Esc releases. M toggles it.")]
        [SerializeField] bool freeMouseLook;
        [SerializeField] bool showZoneOutlines;

        /// <summary>Play screen regions (320 x 400 pixels), measured from RES2 95.</summary>
        public static readonly RectInt MenuButton = new RectInt(292, 3, 26, 15);
        public static readonly RectInt ArrowPad = new RectInt(134, 289, 52, 79);

        LevelLoader loader;
        PartyPanel party;
        GameFrame frame;
        Texture2D[] cursors;
        Vector2Int cursorSize;
        Zone held = Zone.None;
        bool menuOpen;
        string menuMessage;
        List<string> saves;

        public bool MenuOpen => menuOpen;
        public string MenuMessage => menuMessage;
        public Zone Held => held;
        public bool FreeMouseLook { get => freeMouseLook; set => freeMouseLook = value; }
        public bool StepMovement { get => stepMovement; set => stepMovement = value; }
        public bool Stepping => stepping;

        /// <summary>The mouse ray through GUI point <paramref name="p"/>, from the player's eye.</summary>
        public Ray RayAt(Vector2 p) => loader.Player.Eye.ScreenPointToRay(new Vector3(p.x, Screen.height - p.y, 0));

        /// <summary>Whether the hand cursor shows at <paramref name="p"/>: an item or usable wall in reach under it.</summary>
        public bool HandAt(Vector2 p) =>
            loader.Player != null && ViewRect().Contains(p) && loader.HandTarget(RayAt(p), out _, out _, out _);

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            party = GetComponent<PartyPanel>();
            frame = GetComponent<GameFrame>();
            weaponBoxes = GetComponent<WeaponBoxes>();
            if (weaponBoxes == null) weaponBoxes = gameObject.AddComponent<WeaponBoxes>();
        }

        WeaponBoxes weaponBoxes;

        /// <summary>The monster combat says the sword cursor shows for under <paramref name="p"/>, or null (combat decides, not the screen).</summary>
        WorldNpc MonsterAt(Vector2 p) =>
            loader.Player != null && weaponBoxes != null && ViewRect().Contains(p) && PadAt(p) == Zone.None
                ? weaponBoxes.Combat.TargetAt(RayAt(p)) : null;

        void Start()
        {
            var fx = GetComponent<PortraitEffects>();
            cursors = fx?.Frames(CursorEntry);
            if (fx != null) cursorSize = fx.OriginalSize(CursorEntry);
        }

        // ---- geometry (GUI coordinates: pixels, origin top left) ----

        /// <summary>The 3D view on screen: the play screen's viewport, or the whole screen without the frame.</summary>
        public Rect ViewRect() => frame != null && frame.Showing ? GameFrame.ToGui(GameFrame.Viewport) : new Rect(0, 0, Screen.width, Screen.height);

        /// <summary>The zone of the 3D view under <paramref name="p"/>, or None outside the view.</summary>
        public Zone ZoneAt(Vector2 p)
        {
            var v = ViewRect();
            if (!v.Contains(p)) return Zone.None;
            float fx = (p.x - v.x) / v.width, fy = (p.y - v.y) / v.height;
            int col = fx < leftColumnEnd ? 0 : fx < rightColumnStart ? 1 : 2;
            int row = fy < topRowEnd ? 0 : fy < bottomRowStart ? 1 : 2;
            return Grid[row * 3 + col];
        }

        /// <summary>The arrow pad button under <paramref name="p"/> (play screen only), or None.</summary>
        public Zone PadAt(Vector2 p)
        {
            if (frame == null || !frame.Showing) return Zone.None;
            var r = GameFrame.ToGui(ArrowPad);
            if (!r.Contains(p)) return Zone.None;
            int col = Mathf.Clamp((int)((p.x - r.x) / r.width * 3), 0, 2), row = Mathf.Clamp((int)((p.y - r.y) / r.height * 3), 0, 2);
            var z = Grid[row * 3 + col];
            return z == Zone.Use ? Zone.Forward : z;   // the pad's middle button is a forward arrow
        }

        /// <summary>The party slot whose portrait is under <paramref name="p"/>, or -1.</summary>
        public int PortraitAt(Vector2 p)
        {
            if (party == null || party.Save == null) return -1;
            for (int i = 0; i < SaveGame.PartySize; i++)
            {
                if (party.Save.Party[i].IsEmpty) continue;
                if (frame != null && frame.Showing) { if (GameFrame.ToGui(GameFrame.PortraitBoxes[i]).Contains(p)) return i; }
                else if (party.PanelShowing && party.PanelSlotRect(i).Contains(p)) return i;
            }
            return -1;
        }

        public Rect MenuRect() => frame != null && frame.Showing ? GameFrame.ToGui(MenuButton) : new Rect(Screen.width - 76, 6, 70, 24);

        bool Busy => menuOpen || (party != null && party.SheetVisible && party.Selected >= 0) || Interaction.DialogueBox.AnyOpen;

        Interaction.Interactor interactor;
        /// <summary>The NPC in talk reach under <paramref name="p"/> (Interaction.Interactor), or null.</summary>
        WorldNpc TalkAt(Vector2 p)
        {
            if (interactor == null) interactor = GetComponent<Interaction.Interactor>();
            return interactor != null && ViewRect().Contains(p) && PadAt(p) == Zone.None ? interactor.NpcUnderMouse(p) : null;
        }

        // ---- input ----

        /// <summary>What a left click at <paramref name="p"/> does (also used to drive it from code). Returns what happened.</summary>
        public string Press(Vector2 p)
        {
            if (menuOpen) return "menu open";
            if (MenuRect().Contains(p)) { OpenMenu(); return "menu"; }
            if (Busy) return "busy";
            string box = weaponBoxes?.Click(p);   // a weapon box: attack with that weapon
            if (box != null) return box;
            int slot = PortraitAt(p);
            if (slot >= 0) { party.OpenSheet(slot); return $"sheet {slot}"; }
            if (PadAt(p) == Zone.None && HandAt(p))
                return loader.HandClick(RayAt(p)) ? "hand: done" : "hand: nothing";
            // A monster click goes to combat, which picks the weapon (seen in the original: the sword cursor over a monster).
            var monster = MonsterAt(p);
            if (monster != null) return weaponBoxes.Combat.AttackWithAnyReady(monster) ? "attack" : "attack: not now";
            // NOT FROM DATA: the talk cursor (RES0 58 frame 1) shows over an NPC in reach; a click talks to it.
            var npc = TalkAt(p);
            if (npc != null) return interactor.Talk(npc) ? "talk" : "talk: nothing to say";
            var z = PadAt(p);
            if (z == Zone.None) z = ZoneAt(p);
            if (z == Zone.None) return "nothing";
            if (stepMovement && IsContinuous(z)) { StartStep(z); return "step " + z; }
            // OBSERVED in the original: the middle of the view shows the pointer and a click there neither moves
            // nor uses anything (items and switches are clicked with the hand cursor; E still uses).
            if (z == Zone.Use) return "middle: nothing";
            held = z;
            return z.ToString();
        }

        public void Release() => held = Zone.None;

        void Update()
        {
            var player = loader.Player;
            if (player == null) return;
            player.MouseLook = freeMouseLook;
            player.TurnSpeed = turnSpeed;
            player.ExternalMoveScale = moveSpeed;
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame) freeMouseLook = !freeMouseLook;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && menuOpen) CloseMenu();

            var mouse = Mouse.current;
            if (freeMouseLook || mouse == null) { held = Zone.None; return; }
            Vector2 p = mouse.position.ReadValue();
            p.y = Screen.height - p.y;   // to GUI coordinates
            if (stepping) { AdvanceStep(); return; }
            if (mouse.leftButton.wasPressedThisFrame) Press(p);
            if (!mouse.leftButton.isPressed) held = Zone.None;
            else if (held != Zone.None)
            {
                // follow the cursor between the continuous zones while the button is held
                var z = PadAt(p);
                if (z == Zone.None) z = ZoneAt(p);
                if (IsContinuous(z)) held = z;
            }
            Drive(held);
        }

        // ---- step mode (option, off by default) ----

        bool stepping;
        Vector3 stepTarget;
        float stepYaw, stepTime, stepStartYaw;
        Vector3 stepStart;

        void StartStep(Zone z)
        {
            var t = loader.Player.transform;
            float yaw = Mathf.Round(t.eulerAngles.y / 90f) * 90f;
            stepStart = t.position;
            stepStartYaw = t.eulerAngles.y;
            stepYaw = yaw;
            var cell = loader.WorldToCell(t.position);
            var centre = new Vector3((cell.x + 0.5f) * loader.CellSize, t.position.y, (cell.y + 0.5f) * loader.CellSize);
            Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            switch (z)
            {
                case Zone.Forward: stepTarget = centre + fwd * loader.CellSize; break;
                case Zone.Back: stepTarget = centre - fwd * loader.CellSize; break;
                case Zone.StrafeLeft: stepTarget = centre - right * loader.CellSize; break;
                case Zone.StrafeRight: stepTarget = centre + right * loader.CellSize; break;
                case Zone.TurnLeft: stepTarget = t.position; stepYaw = yaw - 90f; break;
                case Zone.TurnRight: stepTarget = t.position; stepYaw = yaw + 90f; break;
                case Zone.TurnAroundLeft: stepTarget = t.position; stepYaw = yaw - 180f; break;
                case Zone.TurnAroundRight: stepTarget = t.position; stepYaw = yaw + 180f; break;
            }
            stepTime = 0;
            stepping = true;
        }

        void AdvanceStep()
        {
            var player = loader.Player;
            stepTime += Time.deltaTime / stepSeconds;
            float k = Mathf.Clamp01(stepTime);
            float yaw = Mathf.LerpAngle(stepStartYaw, stepYaw, k);
            player.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var want = Vector3.Lerp(stepStart, stepTarget, k) - player.transform.position;
            want.y = 0;
            if (want.sqrMagnitude > 1e-8f) player.Move(want);   // with collision: a wall ends the step early
            if (k >= 1f) stepping = false;
        }

        static bool IsContinuous(Zone z) => z == Zone.Forward || z == Zone.Back || z == Zone.TurnLeft || z == Zone.TurnRight ||
                                            z == Zone.StrafeLeft || z == Zone.StrafeRight ||
                                            z == Zone.TurnAroundLeft || z == Zone.TurnAroundRight;

        /// <summary>Feeds one frame of movement for zone <paramref name="z"/> to the player.</summary>
        public void Drive(Zone z)
        {
            var player = loader.Player;
            if (player == null || Busy) return;
            switch (z)
            {
                case Zone.Forward: player.ExternalMove = new Vector2(0, 1); break;
                case Zone.Back: player.ExternalMove = new Vector2(0, -1); break;
                case Zone.StrafeLeft: player.ExternalMove = new Vector2(-1, 0); break;
                case Zone.StrafeRight: player.ExternalMove = new Vector2(1, 0); break;
                case Zone.TurnLeft: player.ExternalTurn = -1; break;
                case Zone.TurnRight: player.ExternalTurn = 1; break;
                // OBSERVED in the original: holding a turn-around zone turns continuously (N to W in about 1.3 s)
                case Zone.TurnAroundLeft: player.TurnBy(-turnAroundSpeed * Time.deltaTime); break;
                case Zone.TurnAroundRight: player.TurnBy(turnAroundSpeed * Time.deltaTime); break;
            }
        }

        // ---- menu ----

        public void OpenMenu()
        {
            menuOpen = true;
            menuMessage = null;
            saves = null;
            held = Zone.None;
            if (loader.Player != null) loader.Player.InputEnabled = false;
        }

        public void CloseMenu()
        {
            menuOpen = false;
            saves = null;
            if (loader.Player != null && !(party != null && party.SheetVisible)) loader.Player.InputEnabled = true;
        }

        /// <summary>Loads the save at <paramref name="path"/>: the party, then its level, position and facing.</summary>
        public bool LoadSave(string path)
        {
            if (party == null || !party.Load(path)) { menuMessage = $"could not load: {party?.LoadError}"; return false; }
            var s = party.Save;
            bool ok = loader.LoadLevelAt(s.Level, new Vector2((float)s.X, (float)s.Y), LevelLoader.SaveAngleToYaw(s.Angle));
            menuMessage = ok ? $"loaded '{s.Title}'" : $"loaded the party, but level {s.Level} failed";
            Debug.Log($"[MENU] {menuMessage} from {Path.GetFileName(Path.GetDirectoryName(path))}");
            if (ok) CloseMenu();
            return ok;
        }

        // ---- drawing ----

        void OnGUI()
        {
            GUI.depth = -100;   // over everything
            if (frame == null || !frame.Showing)
                if (GUI.Button(MenuRect(), "Menu") && !menuOpen) OpenMenu();
            if (menuOpen) DrawMenu();
            if (showZoneOutlines && !Busy) DrawZones();
            DrawCursor();
        }

        void DrawMenu()
        {
            float w = Mathf.Min(360, Screen.width - 20), h = Mathf.Min(saves != null ? 120 + saves.Count * 30 : 230, Screen.height - 20);
            var r = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
            GUI.Box(r, "Menu");
            float y = r.y + 28, bx = r.x + 20, bw = w - 40;
            if (saves == null)
            {
                if (GUI.Button(new Rect(bx, y, bw, 26), "Load")) { saves = party != null ? party.ListSaves() : new List<string>(); menuMessage = null; }
                y += 32;
                if (GUI.Button(new Rect(bx, y, bw, 26), "Save")) menuMessage = "Save: not built yet";
                y += 32;
                if (GUI.Button(new Rect(bx, y, bw, 26), "Options")) menuMessage = "Options: not built yet (the settings are on the LevelWalk object)";
                y += 32;
                if (GUI.Button(new Rect(bx, y, bw, 26), "Quit")) menuMessage = "Quit: not built yet";
                y += 32;
            }
            else
            {
                if (saves.Count == 0) { GUI.Label(new Rect(bx, y, bw, 26), "no saves found"); y += 30; }
                foreach (var path in saves)
                {
                    string label = $"{Path.GetFileName(Path.GetDirectoryName(path))}: {PartyPanel.SaveTitle(path) ?? "?"}";
                    if (GUI.Button(new Rect(bx, y, bw, 26), label)) LoadSave(path);
                    y += 30;
                }
                if (GUI.Button(new Rect(bx, y, bw, 26), "Back")) saves = null;
                y += 32;
            }
            if (menuMessage != null) GUI.Label(new Rect(bx, y, bw, 40), menuMessage);
            if (GUI.Button(new Rect(r.xMax - 30, r.y + 2, 26, 20), "X")) CloseMenu();
        }

        void DrawZones()
        {
            var v = ViewRect();
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, 0.35f);
            foreach (float fx in new[] { leftColumnEnd, rightColumnStart })
                GUI.DrawTexture(new Rect(v.x + fx * v.width, v.y, 1, v.height), Texture2D.whiteTexture);
            foreach (float fy in new[] { topRowEnd, bottomRowStart })
                GUI.DrawTexture(new Rect(v.x, v.y + fy * v.height, v.width, 1), Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>The cursor picture for the zone under the mouse (the pointer elsewhere).</summary>
        public int CursorFor(Vector2 p)
        {
            if (Busy || freeMouseLook) return PointerCursor;
            if (MenuRect().Contains(p) || PortraitAt(p) >= 0) return HandCursor;
            if (weaponBoxes != null && weaponBoxes.BoxAt(p, out _, out _)) return HandCursor;   // NOT FROM DATA: the hand over a clickable box
            // OBSERVED in the original: over the view the cursor stays the pointer until the button is held;
            // then it shows the arrow of the zone being driven.
            // The sword over a monster (RES0 58 frame 2): whether it shows is combat's call (ICombatInput.TargetAt).
            if (held == Zone.None) return PadAt(p) == Zone.None && HandAt(p) ? HandCursor : MonsterAt(p) != null ? AttackCursor : TalkAt(p) != null ? TalkCursor : PointerCursor;
            switch (held)
            {
                case Zone.TurnLeft: return 3;
                case Zone.Forward: return 4;
                case Zone.TurnRight: return 5;
                case Zone.TurnAroundLeft: return 6;
                case Zone.TurnAroundRight: return 7;
                case Zone.StrafeLeft: return 8;
                case Zone.Back: return 9;
                case Zone.StrafeRight: return 10;
                default: return PointerCursor;
            }
        }

        void DrawCursor()
        {
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool ours = cursors != null && cursors.Length > HandCursor && !locked;
            Cursor.visible = !ours && !locked;
            if (!ours || Event.current.type != EventType.Repaint) return;
            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 p = mouse.position.ReadValue();
            p.y = Screen.height - p.y;
            int k = CursorFor(p);
            var t = cursors[k];
            // one cursor pixel = one play screen pixel; the pointer clicks at its top left, arrows at their centre
            var s = GameFrame.ScreenRect();
            // sized from the original picture, so an HD cursor keeps the same size on screen
            int cw = cursorSize.x > 0 ? cursorSize.x : t.width, ch = cursorSize.y > 0 ? cursorSize.y : t.height;
            float w = cw * s.width / GameFrame.Width, h = ch * s.height / GameFrame.Height;
            var at = k == PointerCursor || k == HandCursor ? p : p - new Vector2(w / 2, h / 2);
            GUI.DrawTexture(new Rect(at.x, at.y, w, h), t);
        }

        void OnDisable() => Cursor.visible = true;
    }
}
