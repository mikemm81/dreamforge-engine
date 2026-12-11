// SPDX-License-Identifier: GPL-3.0-only
using DreamForge.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.Interaction
{
    /// <summary>What the player is looking at: an item lying in the level, an NPC, or nothing.</summary>
    public struct LookTarget
    {
        public WorldItem Item;
        public WorldNpc Npc;
        public bool IsNothing => Item == null && Npc == null;
    }

    /// <summary>
    /// SECTION: input / raycast.
    ///
    /// Each frame works out what is in front of the player (<see cref="Looking"/>) and shows it at the bottom of
    /// the view with the keys that apply. Keys:
    ///   X  examine the item in front (or, with the inventory list open (I), the selected carried item)
    ///   T  talk to the NPC in front
    ///   E  pick up the item in front (unchanged: LevelLoader.UseFacing, into the inventory list)
    ///   F5 save now (the game's save format, with the party's position; see ProgressSave)
    ///   F9 clear the saved progress (the remake's save folder and side file)
    /// With the mouse, the talk cursor shows over an NPC in reach and a click starts the conversation
    /// (MouseControls asks <see cref="NpcUnderMouse"/>).
    ///
    /// "In front" uses the same rule as E: the nearest item within reach (LevelLoader.ItemReach cells) inside a
    /// 60-degree cone ahead, or at the player's feet, so the item named here is the one E picks up. NPCs: the
    /// nearest within <see cref="talkReach"/> cells inside a 45-degree cone, with no wall in between.
    /// NOT FROM DATA: the reaches, cones and keys are the engine's own choices.
    ///
    /// It also owns the loaded data (<see cref="Items"/>, <see cref="Dialogues"/>, <see cref="Progress"/>), so the other sections find
    /// it in one place.
    ///
    /// To extend: a new kind of target (a door, a lever) gets a field in <see cref="LookTarget"/>, a test in
    /// <see cref="Look"/>, and a key in Update.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class Interactor : MonoBehaviour
    {
        [Tooltip("How far (in cells) T reaches for an NPC. NOT FROM DATA.")]
        [SerializeField, Range(0.5f, 4f)] float talkReach = 1.5f;
        [Tooltip("Show what is in front of the player at the bottom of the view.")]
        [SerializeField] bool showLookLabel = true;

        LevelLoader loader;
        DialogueBox dialogueBox;
        ItemExamineCard card;
        InventoryPanel inventoryPanel;
        OnScreenLog log;
        GUIStyle labelStyle, shadowStyle;
        DialogueWorld world;

        /// <summary>items.json (or the sample).</summary>
        public ItemCatalog Items { get; private set; }
        /// <summary>dialogue.json (or the sample).</summary>
        public DialogueLibrary Dialogues { get; private set; }
        /// <summary>Plot flags and conversation item changes, kept between Play sessions (ProgressSave).</summary>
        public ProgressSave Progress { get; private set; }
        /// <summary>What is in front of the player this frame.</summary>
        public LookTarget Looking { get; private set; }
        public float TalkReach { get => talkReach; set => talkReach = value; }

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            dialogueBox = GetComponent<DialogueBox>();
            card = GetComponent<ItemExamineCard>();
            inventoryPanel = GetComponent<InventoryPanel>();
            log = GetComponent<OnScreenLog>();
            Items = ItemCatalog.Load(loader.Game);
            Dialogues = DialogueLibrary.Load(loader.Game);
            // Saved progress, in the game's save format (ProgressSave): the party panel reads the remake's own save
            // folder if there is one, else the game folder's; that save becomes the base of every save. The shared
            // inventory comes back now, each level's items as the level is read. LevelLoader reads the party and
            // loads the first level after this.
            Progress = ProgressSave.Load(loader.Game);
            Progress.ApplyTo(loader.Inventory);
            Progress.LiveInventory = loader.Inventory;
            Progress.LivePosition = PartyPosition;
            Progress.FreshLevel = loader.FreshSavedLevel;
            loader.LevelCreated += Progress.ApplyTo;
            party = GetComponent<PartyPanel>();
            if (party != null)
            {
                party.PreferredSave = Progress.SaveDatPath;
                party.Loaded += PartyLoaded;
                if (party.Save != null) PartyLoaded(party.Save);   // already read (not the usual order)
            }
            PartyItems.Changed += PartyItemsChanged;
        }

        PartyPanel party;

        void PartyLoaded(Formats.SaveGame save) => Progress.ApplyTo(save, party.SavePath);
        void PartyItemsChanged() => Progress?.InventoryChanged();

        /// <summary>The party's level, grid position and yaw, for the save (null before a level is up).</summary>
        (int level, Vector2 position, float yaw)? PartyPosition()
        {
            var p = loader.Player;
            if (p == null || loader.Play == null || loader.CellSize <= 0) return null;
            var w = p.transform.position;
            return (loader.CurrentLevel, new Vector2(w.x / loader.CellSize, w.z / loader.CellSize), p.transform.eulerAngles.y);
        }

        void OnDestroy()
        {
            PartyItems.Changed -= PartyItemsChanged;   // a static event: don't keep a destroyed Interactor
            if (party != null) party.Loaded -= PartyLoaded;
        }

        /// <summary>Forgets the saved progress: deletes the remake's save folder and side file (F9 in Play).</summary>
        [ContextMenu("Clear saved progress")]
        public void ClearProgress()
        {
            Progress?.Clear();
            Say("saved progress cleared; nothing more is saved this session. Restart Play to start from the game's save");
        }

        /// <summary>Saves now, with the party's position (F5).</summary>
        [ContextMenu("Save now")]
        public void SaveNow()
        {
            if (Progress == null || Progress.Cleared) { Say("not saved: the progress was cleared this session (restart Play)"); return; }
            Progress.Save();
            Say($"saved (game format) to {Progress.SaveFolderPath}");
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame && !DialogueBox.AnyOpen) ClearProgress();
            if (kb != null && kb.f5Key.wasPressedThisFrame && !DialogueBox.AnyOpen) SaveNow();
            var player = loader.Player;
            if (player == null || loader.Play == null || DialogueBox.AnyOpen || !player.InputEnabled) { Looking = default; return; }
            Looking = Look();
            if (kb == null) return;
            if (kb.xKey.wasPressedThisFrame)
            {
                if (card != null && card.Visible) card.Hide();   // X again closes the card
                else ExamineKey();
            }
            if (kb.tKey.wasPressedThisFrame)
            {
                if (Looking.Npc != null) Talk(Looking.Npc);
                else Say("nobody in front to talk to");
            }
        }

        // ---- finding what is in front ----

        /// <summary>The item and the NPC in front of the player (either may be null).</summary>
        public LookTarget Look()
        {
            var t = new LookTarget();
            var player = loader.Player;
            if (player == null || loader.Play == null) return t;
            Vector3 p = player.transform.position / loader.CellSize, f = player.transform.forward;
            var pos = new Vector2(p.x, p.z);
            var fwd = new Vector2(f.x, f.z).normalized;
            t.Item = loader.Play.NearestItem(pos, fwd, LevelLoader.ItemReach);

            float best = float.MaxValue;
            foreach (var n in loader.Play.Npcs)
            {
                if (n.Sprite == null || !n.Present) continue;   // script characters with no body; dead or gone
                Vector2 d = n.Position - pos;
                float dist = d.magnitude;
                if (dist > talkReach || dist >= best) continue;
                if (dist > 0.01f && Vector2.Dot(d / dist, fwd) < 0.7f) continue;   // about 45 degrees either side
                if (loader.WallBetween(player.Eye.transform.position, n.Sprite.transform.position)) continue;
                best = dist;
                t.Npc = n;
            }
            return t;
        }

        /// <summary>The NPC under GUI point <paramref name="guiPoint"/> within talk reach, or null (for the talk cursor).</summary>
        public WorldNpc NpcUnderMouse(Vector2 guiPoint)
        {
            if (loader.Player == null || DialogueBox.AnyOpen) return null;
            var ray = loader.Player.Eye.ScreenPointToRay(new Vector3(guiPoint.x, Screen.height - guiPoint.y, 0));
            return loader.NpcTarget(ray, talkReach, out var npc) ? npc : null;
        }

        // ---- actions ----

        void ExamineKey()
        {
            // With the inventory list open, X examines the selected carried item.
            var carried = loader.Inventory.Items;
            if (inventoryPanel != null && inventoryPanel.Visible && carried.Count > 0)
            {
                Examine(carried[Mathf.Clamp(inventoryPanel.Selected, 0, carried.Count - 1)], carried: true);
                return;
            }
            if (Looking.Item != null) Examine(Looking.Item.Type, carried: false);
            else if (Looking.Npc != null) Say($"{NpcName(Looking.Npc)} (T to talk)");
            else Say("nothing in front to examine");
        }

        /// <summary>Shows the examine card for item type <paramref name="type"/>.</summary>
        public void Examine(int type, bool carried)
        {
            if (card == null) return;
            card.Show(type, carried);
            Debug.Log($"[ITEMS] examine item {type}: {Items.Name(type, loader.ItemTypes)}");
        }

        /// <summary>Starts the conversation of <paramref name="npc"/>, if dialogue.json has one.</summary>
        public bool Talk(WorldNpc npc)
        {
            if (npc == null || dialogueBox == null) return false;
            var type = loader.NpcTypes?[npc.Type];
            var d = Dialogues.ForNpc(npc.Type, type?.Name);
            if (d == null)
            {
                Say($"{NpcName(npc)} has nothing to say (no conversation for NPC {npc.Type} in dialogue.json)");
                return false;
            }
            card?.Hide();
            if (world == null) world = new DialogueWorld(loader, this, log);
            if (dialogueBox.Open(d, world)) return true;
            Say($"{NpcName(npc)} has nothing to say right now");
            return false;
        }

        /// <summary>An NPC's name for messages: its NPCS.DAT name in title case ("INNKEEPER" -> "Innkeeper").</summary>
        public string NpcName(WorldNpc npc)
        {
            string n = loader.NpcTypes?[npc.Type]?.Name;
            if (string.IsNullOrWhiteSpace(n)) return $"NPC {npc.Type}";
            return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(n.Trim().ToLowerInvariant());
        }

        void Say(string text)
        {
            log?.Add(text);
            Debug.Log($"[PLAY] {text}");
        }

        // ---- the look label ----

        /// <summary>The text of the look label, or null when nothing is in front.</summary>
        public string LookLabel()
        {
            var t = Looking;
            if (t.IsNothing) return null;
            if (t.Npc != null && (t.Item == null || Closer(t.Npc.Position, t.Item.Position)))
                return $"{NpcName(t.Npc)}    T talk";
            return $"{Items.Name(t.Item.Type, loader.ItemTypes)}    X examine   E pick up";
        }

        bool Closer(Vector2 a, Vector2 b)
        {
            var p = loader.Player.transform.position / loader.CellSize;
            var here = new Vector2(p.x, p.z);
            return (a - here).sqrMagnitude <= (b - here).sqrMagnitude;
        }

        void OnGUI()
        {
            if (!showLookLabel || DialogueBox.AnyOpen || (card != null && card.Visible)) return;
            string text = LookLabel();
            if (text == null) return;
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(13, Screen.height / 42), alignment = TextAnchor.MiddleCenter };
                labelStyle.normal.textColor = new Color(1f, 0.95f, 0.8f);
                shadowStyle = new GUIStyle(labelStyle);
                shadowStyle.normal.textColor = Color.black;
            }
            var mc = GetComponent<MouseControls>();
            var view = mc != null ? mc.ViewRect() : new Rect(0, 0, Screen.width, Screen.height);
            float h = labelStyle.fontSize + 10;
            var r = new Rect(view.x, view.yMax - h - 6, view.width, h);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, shadowStyle);
            GUI.Label(r, text, labelStyle);
        }
    }
}
