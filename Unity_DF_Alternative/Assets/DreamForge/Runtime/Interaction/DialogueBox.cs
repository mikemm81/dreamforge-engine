// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using DreamForge.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: dialogue UI.
    ///
    /// The box at the bottom of the 3D view while a conversation is open: who is speaking, the line, and the
    /// choices as numbered buttons. Click a choice or press its number key. A line with no choices shows
    /// "Continue" (or "End" at the end): Space, Enter or a click goes on. Esc ends the conversation at any
    /// point. While it is open, walking, the mouse zones and the other keys are paused.
    ///
    /// The rules of a conversation (automatic steps, conditions, actions) are in <see cref="Conversation"/>;
    /// this only shows it and passes on the player's pick.
    ///
    /// NOT FROM DATA: the look and the controls are the engine's own; the original game's conversation screen
    /// (its own font) isn't drawn yet; a "portrait N" line shows RES1 face 720+N.
    ///
    /// To extend: the drawing is all in OnGUI. To show the speaker's portrait, draw it left of the text there;
    /// to play the line's voice ("speech" in dialogue.json), react in <see cref="Choose"/> when the node changes.
    /// </summary>
    [RequireComponent(typeof(LevelLoader))]
    public sealed class DialogueBox : MonoBehaviour
    {
        /// <summary>True while any dialogue box is open (other input code checks this to stay out of the way).</summary>
        public static bool AnyOpen { get; private set; }

        LevelLoader loader;
        MouseControls mouse;
        PartyPanel party;
        OnScreenLog log;
        Conversation conversation;
        GUIStyle nameStyle, textStyle, choiceStyle;
        bool openedThisFrame;

        public Conversation Conversation => conversation;
        public bool IsOpen => conversation != null && !conversation.IsOver;

        void Awake()
        {
            loader = GetComponent<LevelLoader>();
            mouse = GetComponent<MouseControls>();
            party = GetComponent<PartyPanel>();
            log = GetComponent<OnScreenLog>();
        }

        /// <summary>Opens <paramref name="d"/> at its first node. False if it has nothing to show right now.</summary>
        public bool Open(Dialogue d, IDialogueWorld world)
        {
            if (d == null) return false;
            conversation = new Conversation(d, world);
            Debug.Log($"[DIALOGUE] talking to {d.Speaker} ('{d.Id}'): {string.Join(" > ", conversation.Path)}");
            if (conversation.IsOver) { Close(); return false; }
            openedThisFrame = true;
            AnyOpen = true;
            if (loader.Player != null) loader.Player.InputEnabled = false;
            return true;
        }

        /// <summary>Picks visible choice <paramref name="index"/> (0 = the first); with none, goes on.</summary>
        public void Choose(int index)
        {
            if (!IsOpen) return;
            var visible = conversation.VisibleChoices;
            if (visible.Count > 0 && (index < 0 || index >= visible.Count)) return;
            string picked = visible.Count > 0 ? conversation.ChoiceWording(visible[index]).Text : "(go on)";
            int before = conversation.Path.Count;
            conversation.Choose(index);
            string went = string.Join(" > ", conversation.Path.GetRange(before, conversation.Path.Count - before));
            Debug.Log($"[DIALOGUE] chose \"{picked}\" -> {(went.Length > 0 ? went : "")}{(conversation.IsOver ? " (end)" : "")}");
            if (conversation.IsOver) Close();
        }

        public void Close()
        {
            if (conversation != null)
            {
                Debug.Log($"[DIALOGUE] ended '{conversation.Dialogue.Id}' after {string.Join(" > ", conversation.Path)}");
                log?.Add($"ended the conversation with {Title(conversation.Dialogue.Speaker)}");
            }
            conversation = null;
            AnyOpen = false;
            bool otherScreenOpen = (mouse != null && mouse.MenuOpen) || (party != null && party.SheetVisible);
            if (loader.Player != null && !otherScreenOpen) loader.Player.InputEnabled = true;
        }

        void Update()
        {
            if (!IsOpen) return;
            if (openedThisFrame) { openedThisFrame = false; return; }   // the key that opened it doesn't also answer
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) { conversation.End(); Close(); return; }
            var visible = conversation.VisibleChoices;
            if (visible.Count == 0)
            {
                if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Choose(0);
                return;
            }
            var digits = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key, kb.digit7Key, kb.digit8Key, kb.digit9Key };
            for (int i = 0; i < digits.Length && i < visible.Count; i++)
                if (digits[i].wasPressedThisFrame) { Choose(i); return; }
        }

        void OnDisable() { if (IsOpen) Close(); }

        /// <summary>"INNKEEPER" -> "Innkeeper" (names in the data are in capitals).</summary>
        static string Title(string s) =>
            string.IsNullOrEmpty(s) ? "?" : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());

        void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -50;   // over the play screen, under the menu and cursor
            if (nameStyle == null)
            {
                int size = Mathf.Max(13, Screen.height / 42);
                nameStyle = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = FontStyle.Bold, wordWrap = false };
                nameStyle.normal.textColor = new Color(1f, 0.85f, 0.5f);
                textStyle = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true };
                textStyle.normal.textColor = Color.white;
                choiceStyle = new GUIStyle(GUI.skin.button) { fontSize = size, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            }
            var node = conversation.Current;
            var visible = conversation.VisibleChoices;
            string text = conversation.Line.Text;
            var view = mouse != null ? mouse.ViewRect() : new Rect(0, 0, Screen.width, Screen.height);
            float pad = 10, line = nameStyle.fontSize + 10, w = view.width - 2 * pad, iw = w - 2 * pad;
            // a line spoken with "portrait N" shows that face at the left (a clean placeholder if it can't be drawn)
            int face = FaceNumber(node.Speaker);
            float ph = Mathf.Clamp(view.height * 0.22f, 80f, 160f), pw = ph * 0.6f;   // the original's pictures are 48 x 80
            if (face >= 0) iw -= pw + pad;
            float textH = text.Length > 0 ? textStyle.CalcHeight(new GUIContent(text), iw) : 0;
            var labels = new List<string>();
            if (visible.Count == 0) labels.Add(node.End || !HasNext(node) ? "End   (Space)" : "Continue   (Space)");
            else for (int i = 0; i < visible.Count; i++)
            {
                // a wording picked for a party member's class or race is said by that member
                var wording = conversation.ChoiceWording(visible[i]);
                labels.Add($"{i + 1}. {(wording.SaidBy != null ? wording.SaidBy + ": " : "")}{wording.Text}");
            }
            var heights = labels.ConvertAll(l => Mathf.Max(choiceStyle.fontSize + 14, choiceStyle.CalcHeight(new GUIContent(l), iw)));
            float h = pad + line + textH + pad + pad;
            foreach (var bh in heights) h += bh + 4;
            if (face >= 0) h = Mathf.Max(h, ph + 2 * pad);
            h = Mathf.Min(h, view.height - 2 * pad);
            var box = new Rect(view.x + pad, view.yMax - pad - h, w, h);

            GUI.color = new Color(0, 0, 0, 0.85f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Box(box, GUIContent.none);

            float x = box.x + pad, y = box.y + pad;
            if (face >= 0)
            {
                var pic = new Rect(x, y, pw, ph);
                var tex = party != null ? party.Face(face) : null;
                if (tex != null) GUI.DrawTexture(pic, tex);
                else
                {
                    GUI.color = new Color(0.18f, 0.16f, 0.14f, 1f);
                    GUI.DrawTexture(pic, Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Box(pic, "?", nameStyle);
                }
                x += pw + pad;
            }
            string who = Title(conversation.Speaker);
            if (conversation.Dialogue.IsSample) who += "   [sample conversation]";
            GUI.Label(new Rect(x, y, iw, line), who, nameStyle);
            y += line;
            if (textH > 0) GUI.Label(new Rect(x, y, iw, textH), text, textStyle);
            y += textH + pad;
            for (int i = 0; i < labels.Count; i++)
            {
                if (GUI.Button(new Rect(x, y, iw, heights[i]), labels[i], choiceStyle)) { Choose(i); return; }
                y += heights[i] + 4;
            }
        }

        /// <summary>N of a node speaker "portrait N", or -1.</summary>
        static int FaceNumber(string speaker) =>
            speaker != null && speaker.StartsWith("portrait ") && int.TryParse(speaker.Substring(9), out int n) ? n : -1;

        static bool HasNext(DialogueNode n)
        {
            foreach (var c in n.Choices) if (!string.IsNullOrEmpty(c.Next)) return true;
            return false;
        }
    }
}
