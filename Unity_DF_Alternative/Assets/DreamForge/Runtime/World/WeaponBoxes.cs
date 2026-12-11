// SPDX-License-Identifier: GPL-3.0-only
using System;
using UnityEngine;

namespace DreamForge.World
{
    /// <summary>
    /// What the screen pieces (<see cref="WeaponBoxes"/> and the mouse's sword cursor and monster click) ask of
    /// combat. The screen code never decides which weapon a monster click uses, when a weapon is ready, or when the
    /// sword cursor shows: it asks here. Combat replaces <see cref="StandInCombat"/> by setting
    /// <see cref="WeaponBoxes.Combat"/>.
    /// </summary>
    public interface ICombatInput
    {
        /// <summary>How ready the weapon in <paramref name="hand"/> (0 right, 1 left) of party slot <paramref name="slot"/> is: 1 = ready, the box is dark below 1.</summary>
        float ReadyFraction(int slot, int hand);
        /// <summary>The weapon box was clicked: attack with that weapon. <paramref name="target"/> null = combat picks what is in front. False if nothing happened.</summary>
        bool Attack(int slot, int hand, WorldNpc target);
        /// <summary>A monster was clicked: combat picks the weapon. False if nothing happened.</summary>
        bool AttackWithAnyReady(WorldNpc target);
        /// <summary>The monster under the mouse ray the sword cursor should show for, or null.</summary>
        WorldNpc TargetAt(Ray ray);
        /// <summary>A weapon hit: party slot, hand, damage. Shown as a burst on that weapon's box.</summary>
        event Action<int, int, int> Hit;
    }

    /// <summary>
    /// STAND-IN, NOT FROM DATA, until combat exists: a fixed ready time and fixed damage so the boxes, the burst and
    /// the cursor can be seen working. It changes nothing in the game (no monster is hurt). A "monster" here is any
    /// NPC in reach that has no conversation. Replace by setting <see cref="WeaponBoxes.Combat"/>.
    /// </summary>
    public sealed class StandInCombat : ICombatInput
    {
        public const float ReadySeconds = 1.5f;   // NOT FROM DATA
        public const int Damage = 5;              // NOT FROM DATA
        public const float ReachCells = 2f;       // NOT FROM DATA

        readonly LevelLoader loader;
        readonly PartyPanel party;
        readonly Interaction.Interactor interactor;
        readonly float[,] readyAt = new float[4, 2];

        public event Action<int, int, int> Hit;

        public StandInCombat(LevelLoader loader)
        {
            this.loader = loader;
            party = loader.GetComponent<PartyPanel>();
            interactor = loader.GetComponent<Interaction.Interactor>();
        }

        bool HasWeapon(int slot, int hand) =>
            party?.Save != null && slot >= 0 && slot < party.Save.Party.Length && !party.Save.Party[slot].IsEmpty &&
            party.Save.Party[slot].Items[14 + hand] >= 0;

        public float ReadyFraction(int slot, int hand) =>
            slot < 0 || slot >= 4 || hand < 0 || hand > 1 ? 1f : Mathf.Clamp01(1f - (readyAt[slot, hand] - Time.time) / ReadySeconds);

        public bool Attack(int slot, int hand, WorldNpc target)
        {
            if (!HasWeapon(slot, hand) || ReadyFraction(slot, hand) < 1f) return false;
            readyAt[slot, hand] = Time.time + ReadySeconds;
            Hit?.Invoke(slot, hand, Damage);
            return true;
        }

        public bool AttackWithAnyReady(WorldNpc target)
        {
            for (int s = 0; s < 4; s++)
                for (int h = 0; h < 2; h++)
                    if (Attack(s, h, target)) return true;
            return false;
        }

        public WorldNpc TargetAt(Ray ray)
        {
            if (!loader.NpcTarget(ray, ReachCells, out var npc)) return null;
            return interactor != null && interactor.Dialogues != null &&
                   interactor.Dialogues.ForNpc(npc.Type, interactor.NpcName(npc)) != null ? null : npc;
        }
    }

    /// <summary>
    /// SECTION: combat screen pieces (screen side only; no to-hit, damage or timing here).
    ///
    /// Draws each character's two hand boxes on the play screen, with the item picture of the weapon in each hand
    /// (the same pictures as the inventory: <see cref="PartyPanel.ItemIcon"/>), darkens a box while its weapon
    /// recovers, shows the damage as a burst on the box when a weapon hits, and handles clicks on the boxes.
    ///
    /// Seen in the original (docs/lab.md): the hand boxes are above each portrait; clicking one attacks at once; a
    /// box goes dark until its weapon is ready; on a hit it shows a burst with the damage, cleared about a second
    /// later. NOT FROM DATA: the boxes' exact size and place (a guess: two boxes side by side above the portrait,
    /// each 24 x 38 of the play screen's 320 x 400 pixels, right hand on the left), the burst's look (an engine-made
    /// star; no burst picture is identified yet), the burst's length, and the darkness.
    ///
    /// Everything combat decides comes from <see cref="Combat"/> (an <see cref="ICombatInput"/>).
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class WeaponBoxes : MonoBehaviour
    {
        public const int BoxWidth = 24, BoxHeight = 38, Gap = 2;   // NOT FROM DATA
        public const float BurstSeconds = 1f;                       // lab: cleared "about a second later"

        LevelLoader loader;
        PartyPanel party;
        GameFrame frame;
        ICombatInput combat;
        Texture2D star;
        GUIStyle burstStyle;
        readonly float[,] burstAt = new float[4, 2];
        readonly int[,] burstDamage = new int[4, 2];

        /// <summary>Who answers for combat. A stand-in until the real one is set.</summary>
        public ICombatInput Combat
        {
            get { if (combat == null && loader != null) Combat = new StandInCombat(loader); return combat; }
            set
            {
                if (combat != null) combat.Hit -= OnHit;
                combat = value;
                if (combat != null) combat.Hit += OnHit;
            }
        }

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            party = GetComponent<PartyPanel>();
            frame = GetComponent<GameFrame>();
            for (int s = 0; s < 4; s++) for (int h = 0; h < 2; h++) burstAt[s, h] = -100f;
        }

        void OnDestroy()
        {
            if (combat != null) combat.Hit -= OnHit;
            if (star != null) Destroy(star);
        }

        void OnHit(int slot, int hand, int damage)
        {
            if (slot < 0 || slot >= 4 || hand < 0 || hand > 1) return;
            burstAt[slot, hand] = Time.time;
            burstDamage[slot, hand] = damage;
        }

        bool Active => frame != null && frame.Showing && party != null && party.Save != null;

        /// <summary>The box of party slot <paramref name="slot"/>'s hand <paramref name="hand"/> (0 right, 1 left), in GUI pixels.</summary>
        public Rect BoxRect(int slot, int hand)
        {
            var p = GameFrame.PortraitBoxes[slot];
            return GameFrame.ToGui(new RectInt(p.x + hand * (BoxWidth + Gap), p.y - BoxHeight - 2, BoxWidth, BoxHeight));
        }

        /// <summary>The (slot, hand) of the box under <paramref name="p"/>, or false. Only boxes of characters in the party.</summary>
        public bool BoxAt(Vector2 p, out int slot, out int hand)
        {
            slot = hand = -1;
            if (!Active) return false;
            for (int s = 0; s < 4 && s < party.Save.Party.Length; s++)
            {
                if (party.Save.Party[s].IsEmpty) continue;
                for (int h = 0; h < 2; h++)
                    if (BoxRect(s, h).Contains(p)) { slot = s; hand = h; return true; }
            }
            return false;
        }

        /// <summary>A left click at <paramref name="p"/>: if on a weapon box, asks combat to attack with that weapon. Returns what happened, or null if not on a box.</summary>
        public string Click(Vector2 p)
        {
            if (!BoxAt(p, out int slot, out int hand)) return null;
            return Combat.Attack(slot, hand, null) ? $"attack {slot}/{hand}" : $"attack {slot}/{hand}: not now";
        }

        void OnGUI()
        {
            if (!Active) return;
            GUI.depth = 5;   // over the frame (10), under the panels
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            for (int s = 0; s < 4 && s < party.Save.Party.Length; s++)
            {
                var c = party.Save.Party[s];
                if (c.IsEmpty) continue;
                for (int h = 0; h < 2; h++)
                {
                    var r = BoxRect(s, h);
                    GUI.color = new Color(0f, 0f, 0f, 0.9f);
                    GUI.DrawTexture(r, Texture2D.whiteTexture);
                    int item = c.Items[14 + h];   // right hand, left hand
                    if (item >= 0)
                    {
                        var icon = party.ItemIcon(item);
                        if (icon != null)
                        {
                            float ih = r.height - 4, iw = ih / 2;
                            GUI.color = Color.white;
                            GUI.DrawTexture(new Rect(r.center.x - iw / 2, r.y + 2, iw, ih), icon);
                        }
                        if (Combat.ReadyFraction(s, h) < 1f)
                        {
                            GUI.color = new Color(0f, 0f, 0f, 0.75f);   // NOT FROM DATA: how dark
                            GUI.DrawTexture(r, Texture2D.whiteTexture);
                        }
                    }
                    float age = Time.time - burstAt[s, h];
                    if (age >= 0f && age < BurstSeconds) DrawBurst(r, burstDamage[s, h], age);
                }
            }
            GUI.color = old;
        }

        void DrawBurst(Rect r, int damage, float age)
        {
            if (star == null) star = MakeStar(32);
            if (burstStyle == null)
                burstStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
            var s = GameFrame.ScreenRect();
            burstStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(s.height / 400f * 14f));
            float size = Mathf.Max(r.width, r.height) * (1f + 0.25f * Mathf.Min(1f, age * 6f));
            var b = new Rect(r.center.x - size / 2, r.center.y - size / 2, size, size);
            GUI.color = new Color(1f, 0.85f, 0.2f, 1f - Mathf.Clamp01((age - 0.6f) / 0.4f));
            GUI.DrawTexture(b, star);
            burstStyle.normal.textColor = Color.black;
            GUI.Label(new Rect(b.x + 1, b.y + 1, b.width, b.height), damage.ToString(), burstStyle);
            burstStyle.normal.textColor = Color.white;
            GUI.Label(b, damage.ToString(), burstStyle);
        }

        /// <summary>An engine-made 12-point star (NOT FROM DATA: the original's burst picture isn't identified).</summary>
        static Texture2D MakeStar(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c, dy = y - c, d = Mathf.Sqrt(dx * dx + dy * dy) / c;
                    float a = Mathf.Atan2(dy, dx);
                    float edge = 0.62f + 0.38f * Mathf.Abs(Mathf.Cos(a * 6f));   // 12 points
                    px[y * n + x] = d <= edge ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }
    }
}
