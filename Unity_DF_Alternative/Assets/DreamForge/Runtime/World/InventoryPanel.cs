// SPDX-License-Identifier: GPL-3.0-only
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.World
{
    /// <summary>
    /// A plain list of what the player carries, top right. I toggles it; while it is open, [ and ] move the
    /// selection and G drops the selected item. NOT FROM DATA: the game's own inventory screen (icons at
    /// OBJECTS.DAT +0x2D) isn't drawn yet; this is a stand-in for play-testing.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class InventoryPanel : MonoBehaviour
    {
        [SerializeField] bool visible;

        LevelLoader loader;
        GUIStyle style, shadow;
        int selected;

        public bool Visible { get => visible; set => visible = value; }
        public int Selected => selected;

        Interaction.Interactor interactor;

        void Awake() => loader = GetComponent<LevelLoader>();

        void Start() => interactor = GetComponent<Interaction.Interactor>();

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || loader.Inventory == null) return;
            if (kb.iKey.wasPressedThisFrame) visible = !visible;
            if (!visible) return;
            int n = loader.Inventory.Items.Count;
            if (kb.leftBracketKey.wasPressedThisFrame) selected--;
            if (kb.rightBracketKey.wasPressedThisFrame) selected++;
            selected = n == 0 ? 0 : (selected % n + n) % n;
            if (kb.gKey.wasPressedThisFrame && n > 0) loader.DropItem(selected);
        }

        void OnGUI()
        {
            if (!visible || loader.Inventory == null) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 45), alignment = TextAnchor.UpperRight };
                shadow = new GUIStyle(style);
                shadow.normal.textColor = Color.black;
            }
            var items = loader.Inventory.Items;
            float h = style.fontSize + 6, y = 8, w = Screen.width * 0.4f, x = Screen.width - w - 10;
            void Line(string text, Color c)
            {
                GUI.Label(new Rect(x + 1, y + 1, w, h), text, shadow);
                style.normal.textColor = c;
                GUI.Label(new Rect(x, y, w, h), text, style);
                y += h;
            }
            Line($"Inventory ({items.Count})", new Color(1, 0.85f, 0.5f));
            if (items.Count == 0) Line("(empty)", Color.gray);
            for (int i = 0; i < items.Count; i++)
            {
                // names and categories from items.json (Interaction.ItemCatalog), else OBJECTS.DAT
                string name = interactor != null ? interactor.Items.Name(items[i], loader.ItemTypes)
                            : loader.ItemTypes != null ? loader.ItemTypes.Name(items[i]).ToLowerInvariant() : $"item {items[i]}";
                string category = interactor?.Items.Get(items[i])?.Category;
                if (!string.IsNullOrEmpty(category)) name += $"  ({category})";
                Line((i == selected ? "> " : "") + name, i == selected ? Color.white : new Color(0.8f, 0.8f, 0.75f));
            }
            Line("[ ] select   X examine   G drop   I close", Color.gray);
        }
    }
}
