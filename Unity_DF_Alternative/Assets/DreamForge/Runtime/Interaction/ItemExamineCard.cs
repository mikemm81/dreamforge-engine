// SPDX-License-Identifier: GPL-3.0-only
using DreamForge.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: item handling (examine).
    ///
    /// The card that shows an examined item: its name, then its category, its other stats and its text from
    /// items.json (<see cref="ItemCatalog.Describe"/>). The Interactor opens and closes it (X). Esc also closes
    /// it, as does walking away.
    ///
    /// NOT FROM DATA: the card is the engine's own; the original's way of showing an item isn't drawn yet.
    ///
    /// To extend: to show the item's icon (RES1, OBJECTS.DAT +0x2D), draw it at the top of the card in OnGUI.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class ItemExamineCard : MonoBehaviour
    {
        LevelLoader loader;
        Interactor interactor;
        GUIStyle titleStyle, bodyStyle;
        int type = -1;
        bool carried;
        string title, body;
        int shownFrame;
        Vector3 shownAt;

        public bool Visible => type >= 0;
        /// <summary>The item type shown, or -1.</summary>
        public int Showing => type;
        public string Title => title;
        public string Body => body;

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
        }

        public void Show(int itemType, bool isCarried)
        {
            if (interactor == null) interactor = GetComponent<Interactor>();
            type = itemType;
            carried = isCarried;
            title = interactor.Items.Name(itemType, loader.ItemTypes);
            body = interactor.Items.Describe(itemType, loader.ItemTypes);
            shownFrame = Time.frameCount;
            shownAt = loader.Player != null ? loader.Player.transform.position : Vector3.zero;
        }

        public void Hide() => type = -1;

        void Update()
        {
            if (!Visible) return;
            var kb = Keyboard.current;
            if (Time.frameCount != shownFrame && kb != null && kb.escapeKey.wasPressedThisFrame) { Hide(); return; }
            if (!carried && loader.Player != null && (loader.Player.transform.position - shownAt).magnitude > loader.CellSize * 0.5f) Hide();
            if (DialogueBox.AnyOpen) Hide();
        }

        void OnGUI()
        {
            if (!Visible) return;
            if (titleStyle == null)
            {
                int size = Mathf.Max(13, Screen.height / 42);
                titleStyle = new GUIStyle(GUI.skin.label) { fontSize = size + 2, fontStyle = FontStyle.Bold };
                titleStyle.normal.textColor = new Color(1f, 0.85f, 0.5f);
                bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true };
                bodyStyle.normal.textColor = Color.white;
            }
            var mc = GetComponent<MouseControls>();
            var view = mc != null ? mc.ViewRect() : new Rect(0, 0, Screen.width, Screen.height);
            float pad = 10, w = Mathf.Min(view.width - 20, 460);
            float th = titleStyle.fontSize + 12;
            string footer = carried ? "(carried)   X or Esc to close" : "X or Esc to close";
            float bh = bodyStyle.CalcHeight(new GUIContent(body + "\n\n" + footer), w - 2 * pad);
            float h = Mathf.Min(pad + th + bh + pad, view.height - 20);
            var box = new Rect(view.center.x - w / 2, view.center.y - h / 2, w, h);
            GUI.color = new Color(0, 0, 0, 0.85f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Box(box, GUIContent.none);
            GUI.Label(new Rect(box.x + pad, box.y + pad, w - 2 * pad, th), title, titleStyle);
            GUI.Label(new Rect(box.x + pad, box.y + pad + th, w - 2 * pad, bh), body + "\n\n" + footer, bodyStyle);
        }
    }
}
