// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.World
{
    /// <summary>
    /// A few lines in the top-left corner showing what just happened (doors, switches, exits, level loads),
    /// so play-testing doesn't need the Unity console. L toggles it. Lines fade out after a while.
    /// </summary>
    public sealed class OnScreenLog : MonoBehaviour
    {
        [SerializeField, Min(1)] int maxLines = 6;
        [SerializeField, Min(1f)] float secondsShown = 8f;
        [SerializeField] bool visible = true;

        struct Line { public string Text; public float Time; }
        readonly List<Line> lines = new List<Line>();
        GUIStyle style, shadow;

        public bool Visible { get => visible; set => visible = value; }

        /// <summary>The lines now kept, oldest first (for tests).</summary>
        public IEnumerable<string> Lines { get { foreach (var l in lines) yield return l.Text; } }

        public void Add(string text)
        {
            lines.Add(new Line { Text = text, Time = Time.unscaledTime });
            while (lines.Count > maxLines) lines.RemoveAt(0);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.lKey.wasPressedThisFrame) visible = !visible;
        }

        void OnGUI()
        {
            if (!visible || lines.Count == 0) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 45), richText = false };
                shadow = new GUIStyle(style);
                shadow.normal.textColor = Color.black;
            }
            float h = style.fontSize + 6, y = 8;
            foreach (var l in lines)
            {
                float age = Time.unscaledTime - l.Time;
                if (age > secondsShown) continue;
                float a = Mathf.Clamp01((secondsShown - age) / 1.5f);
                var r = new Rect(10, y, Screen.width - 20, h);
                shadow.normal.textColor = new Color(0, 0, 0, a);
                GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), l.Text, shadow);
                style.normal.textColor = new Color(1, 1, 0.85f, a);
                GUI.Label(r, l.Text, style);
                y += h;
            }
        }
    }
}
