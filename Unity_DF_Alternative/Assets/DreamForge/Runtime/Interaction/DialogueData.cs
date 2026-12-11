// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>A test on a choice ("condition_data"): a plot flag set or clear, or the party having an item.</summary>
    public sealed class DialogueCondition
    {
        public string Type;    // "flag_set", "flag_clear", "has_item"
        public int Flag = -1;
        public int Item = -1;
        public bool Negate;
    }

    /// <summary>
    /// One wording of a line or choice ("variants": {"test", "text"}). The test is a class ("ranger") or a race
    /// ("dwarf"), or "anyone"; the first wording whose test some party member passes is used, and that member
    /// says it.
    /// </summary>
    public sealed class DialogueVariant
    {
        public string Test;
        public string Text;

        internal static void Read(Dictionary<string, object> o, List<DialogueVariant> into)
        {
            foreach (var ve in MiniJson.List(o, "variants"))
            {
                var vo = MiniJson.Obj(ve);
                if (vo != null) into.Add(new DialogueVariant { Test = MiniJson.Str(vo, "test"), Text = MiniJson.Str(vo, "text") ?? "" });
            }
        }
    }

    /// <summary>A line as it will be shown: the wording picked for this party, and who says it (null = as the node says).</summary>
    public struct DialogueWording
    {
        public string Text;
        public string SaidBy;
    }

    /// <summary>One choice: its text and the id of the node it leads to (null = end).</summary>
    public sealed class DialogueChoice
    {
        public string Text;
        public string Next;
        /// <summary>Taken only if this holds (null = always).</summary>
        public DialogueCondition Condition;
        /// <summary>The "(Leave)" choice the extractor adds to every menu.</summary>
        public bool Leave;
        /// <summary>Other wordings ("variants"), picked by which party member passes a test.</summary>
        public readonly List<DialogueVariant> Variants = new List<DialogueVariant>();
        /// <summary>Empty text: an automatic step, taken without asking the player.</summary>
        public bool IsAutomatic => string.IsNullOrEmpty(Text);
    }

    /// <summary>Something that happens when a node is entered ("actions"): give or take an item, set a flag, ...</summary>
    public sealed class DialogueAction
    {
        public string Type;
        /// <summary>All the action's fields as text ("item" -> "163").</summary>
        public readonly Dictionary<string, string> Args = new Dictionary<string, string>();
        public int Int(string key) => Args.TryGetValue(key, out var v) && int.TryParse(v, out int i) ? i : -1;
        public override string ToString() => Type + " " + string.Join(", ", Args.Keys.Count == 0 ? new string[0] : FormatArgs());
        IEnumerable<string> FormatArgs() { foreach (var kv in Args) yield return $"{kv.Key} {kv.Value}"; }
    }

    /// <summary>One line of a conversation and the choices after it.</summary>
    public sealed class DialogueNode
    {
        public string Id;
        public string Text;
        /// <summary>Who says it: null = the conversation's speaker; "party", "portrait N", ...</summary>
        public string Speaker;
        /// <summary>The player picks a choice (otherwise choices are automatic steps).</summary>
        public bool Menu;
        /// <summary>The conversation is over after this node.</summary>
        public bool End;
        public readonly List<DialogueChoice> Choices = new List<DialogueChoice>();
        public readonly List<DialogueAction> Actions = new List<DialogueAction>();
        /// <summary>Other wordings of the line (party remarks), as for choices.</summary>
        public readonly List<DialogueVariant> Variants = new List<DialogueVariant>();
    }

    /// <summary>One conversation in dialogue.json: {"id", "speaker", "nodes": [...]}.</summary>
    public sealed class Dialogue
    {
        public string Id;
        public string Speaker;
        /// <summary>The NPC type this conversation belongs to ("npc_type", or "npc"), or null.</summary>
        public string Npc;
        /// <summary>Id of the first node ("start"); null = the first node in the list.</summary>
        public string StartId;
        public readonly List<DialogueNode> Nodes = new List<DialogueNode>();
        public bool IsSample;

        public DialogueNode Start => (StartId != null ? Node(StartId) : null) ?? (Nodes.Count > 0 ? Nodes[0] : null);

        public DialogueNode Node(string id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }
    }

    /// <summary>
    /// SECTION: dialogue data.
    ///
    /// Loads dialogue.json (see <see cref="ExtractedData"/> for where it is found) and finds the conversation
    /// for an NPC. Basic shape: a list of {"id", "speaker", "nodes": [{"id", "text", "choices": [{"text",
    /// "next"}]}]}. A choice's "next" names the node it leads to; null or missing ends the conversation.
    ///
    /// The extracted file adds fields (see its README.md), all optional, and all read here:
    ///   conversation: "npc_type" (which NPC it belongs to), "start" (first node id)
    ///   node: "speaker" (who says the line), "menu" (the player picks), "end", "actions"
    ///   choice: "condition_data" (flag or item test), "leave"; text "" means an automatic step
    ///   node and choice: "variants" (wordings picked by a party member's class or race)
    ///   text: "[plural|singular]", picked by party size
    ///
    /// Which conversation an NPC gets: the one whose "npc_type" (or "npc") is the NPC's type number, otherwise
    /// the one whose "speaker" is the NPC type's name (NPCS.DAT), ignoring case.
    ///
    /// To extend: read a new node field in <see cref="ParseNode"/> the same way "menu" is, then use it in
    /// <see cref="Conversation"/> or the dialogue box.
    /// </summary>
    public sealed class DialogueLibrary
    {
        readonly List<Dialogue> dialogues = new List<Dialogue>();

        public string Source { get; private set; }
        public IReadOnlyList<Dialogue> All => dialogues;

        public static DialogueLibrary Load(string game)
        {
            var lib = new DialogueLibrary();
            string text = ExtractedData.Read(game, "dialogue.json", out string source);
            lib.Source = source ?? "none";
            if (text == null) { Debug.LogWarning("[DIALOGUE] no dialogue.json and no sample: nobody can be talked to"); return lib; }
            try { lib.Add(MiniJson.Parse(text), source != null && source.StartsWith("SAMPLE")); }
            catch (FormatException e) { Debug.LogError($"[DIALOGUE] {source}: {e.Message}"); }
            Debug.Log($"[DIALOGUE] {lib.dialogues.Count} conversations from {lib.Source}");
            return lib;
        }

        /// <summary>Adds the conversations of a parsed dialogue.json (a list of objects).</summary>
        public void Add(object json, bool sample)
        {
            if (!(json is List<object> list)) { Debug.LogError("[DIALOGUE] dialogue.json should be a list [ ... ] of conversations"); return; }
            int broken = 0;
            foreach (var e in list)
            {
                var o = MiniJson.Obj(e);
                if (o == null) continue;
                var d = new Dialogue
                {
                    Id = MiniJson.Str(o, "id"), Speaker = MiniJson.Str(o, "speaker"),
                    Npc = MiniJson.Str(o, "npc_type") ?? MiniJson.Str(o, "npc"), StartId = MiniJson.Str(o, "start"), IsSample = sample,
                };
                foreach (var ne in MiniJson.List(o, "nodes"))
                {
                    var node = ParseNode(MiniJson.Obj(ne));
                    if (node != null) d.Nodes.Add(node);
                }
                foreach (var n in d.Nodes)
                    foreach (var c in n.Choices)
                        if (!string.IsNullOrEmpty(c.Next) && d.Node(c.Next) == null) broken++;
                if (d.Nodes.Count == 0) { Debug.LogWarning($"[DIALOGUE] '{d.Id}' has no nodes; skipped"); continue; }
                dialogues.Add(d);
            }
            if (broken > 0) Debug.LogWarning($"[DIALOGUE] {broken} choices lead to nodes that don't exist (they end the conversation)");
        }

        static DialogueNode ParseNode(Dictionary<string, object> no)
        {
            if (no == null) return null;
            var node = new DialogueNode
            {
                Id = MiniJson.Str(no, "id"), Text = MiniJson.Str(no, "text") ?? "", Speaker = MiniJson.Str(no, "speaker"),
                Menu = MiniJson.Str(no, "menu") == "true", End = MiniJson.Str(no, "end") == "true",
            };
            foreach (var ce in MiniJson.List(no, "choices"))
            {
                var co = MiniJson.Obj(ce);
                if (co == null) continue;
                var c = new DialogueChoice { Text = MiniJson.Str(co, "text") ?? "", Next = MiniJson.Str(co, "next"), Leave = MiniJson.Str(co, "leave") == "true" };
                var cd = MiniJson.Obj(co.TryGetValue("condition_data", out var v) ? v : null);
                if (cd != null)
                    c.Condition = new DialogueCondition
                    {
                        Type = MiniJson.Str(cd, "type"), Negate = MiniJson.Str(cd, "negate") == "true",
                        Flag = int.TryParse(MiniJson.Str(cd, "flag"), out int f) ? f : -1,
                        Item = int.TryParse(MiniJson.Str(cd, "item"), out int it) ? it : -1,
                    };
                DialogueVariant.Read(co, c.Variants);
                node.Choices.Add(c);
            }
            DialogueVariant.Read(no, node.Variants);
            foreach (var ae in MiniJson.List(no, "actions"))
            {
                var ao = MiniJson.Obj(ae);
                if (ao == null) continue;
                var a = new DialogueAction { Type = MiniJson.Str(ao, "type") };
                foreach (var kv in ao) if (kv.Key != "type") a.Args[kv.Key] = MiniJson.Text(kv.Value);
                node.Actions.Add(a);
            }
            return node;
        }

        /// <summary>The conversation with id <paramref name="id"/>, or null.</summary>
        public Dialogue Get(string id) => dialogues.Find(d => d.Id == id);

        /// <summary>The conversation for NPC type <paramref name="npcType"/> named <paramref name="npcName"/>, or null.</summary>
        public Dialogue ForNpc(int npcType, string npcName)
        {
            string t = npcType.ToString();
            var d = dialogues.Find(x => x.Npc == t);
            if (d != null || string.IsNullOrEmpty(npcName)) return d;
            return dialogues.Find(x => string.Equals(x.Speaker?.Trim(), npcName.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// A line as shown: "[plural|singular]" becomes the plural form, or the singular when
        /// <paramref name="plural"/> is false (the extractor's README: use the first form unless only one party
        /// member is able; the engine takes "able" as "in the party", INFERRED). Trimmed.
        /// </summary>
        public static string Clean(string text, bool plural = true) =>
            text == null ? "" : Regex.Replace(text, @"\[([^\[\]|]*)\|([^\[\]]*)\]", plural ? "$1" : "$2").Trim();
    }

    /// <summary>
    /// SECTION: dialogue data (the game state a conversation reads and changes).
    ///
    /// Plot flags and the party's items, as conversations see them. NOT FROM DATA: plot flags live only for this
    /// session (they start clear and are not saved; where the game keeps them isn't known yet). Items use the
    /// player's inventory list.
    ///
    /// To extend: when saves are read for plot flags, fill <see cref="Flags"/> from the save.
    /// </summary>
    public interface IDialogueWorld
    {
        bool Flag(int flag);
        void SetFlag(int flag, bool on);
        bool HasItem(int item);
        /// <summary>How many characters are in the party (for "[plural|singular]").</summary>
        int PartySize { get; }
        /// <summary>The name of the first party member who passes a variant test (a class or race), or null.</summary>
        string Passes(string test);
        void GiveItem(int item);
        void TakeItem(int item);
        /// <summary>Called for actions the engine can't do yet (recruit, music, ...), to report them.</summary>
        void Unhandled(DialogueAction a);
    }

    /// <summary>
    /// SECTION: dialogue data (the conversation in progress).
    ///
    /// Where a conversation is: the node shown now. It runs each node's actions when it is entered, takes
    /// automatic steps by itself (choices with empty text; with conditions, the first that holds), and stops at
    /// a node with a line to show or a menu to pick from. <see cref="Choose"/> follows one of
    /// <see cref="VisibleChoices"/>. Kept apart from the dialogue box so it can be tested without any UI.
    /// </summary>
    public sealed class Conversation
    {
        public Dialogue Dialogue { get; }
        readonly IDialogueWorld world;
        /// <summary>The node shown now, or null once the conversation is over.</summary>
        public DialogueNode Current { get; private set; }
        public bool IsOver => Current == null;
        /// <summary>Node ids entered, in order (for the console and tests).</summary>
        public readonly List<string> Path = new List<string>();
        /// <summary>What the node actions did, in order (for the console and tests).</summary>
        public readonly List<string> Done = new List<string>();

        /// <summary>Guard against a loop of automatic steps.</summary>
        const int MaxAutomaticSteps = 500;

        public Conversation(Dialogue d, IDialogueWorld world)
        {
            Dialogue = d;
            this.world = world;
            Enter(d?.Start);
        }

        /// <summary>The choices the player may pick now: a menu's choices whose conditions hold. Empty otherwise.</summary>
        public List<DialogueChoice> VisibleChoices
        {
            get
            {
                var list = new List<DialogueChoice>();
                if (Current == null || Current.End) return list;
                foreach (var c in Current.Choices)
                    if (!c.IsAutomatic && Holds(c.Condition)) list.Add(c);
                return list;
            }
        }

        /// <summary>
        /// The speaker of the current line: the conversation's speaker for "npc" (or none) and for "portrait N"
        /// (ASSUMED: the NPC speaking with face N shown; the portrait isn't drawn yet), "Party" for "party",
        /// otherwise the node's own ("party member 2").
        /// </summary>
        public string Speaker
        {
            get
            {
                string s = Current?.Speaker;
                string member = Line.SaidBy;
                if (member != null) return member;   // a variant picked a party member to say it
                if (string.IsNullOrEmpty(s) || s == "npc" || s.StartsWith("portrait ")) return Dialogue.Speaker;
                if (s == "party") return "Party";
                return s;
            }
        }

        /// <summary>
        /// Picks visible choice <paramref name="index"/>. With no visible choices (a line followed by an automatic
        /// step, or the end), any index carries on.
        /// </summary>
        public void Choose(int index)
        {
            if (Current == null) return;
            var visible = VisibleChoices;
            if (visible.Count > 0)
            {
                if (index < 0 || index >= visible.Count) return;
                Go(visible[index].Next);
                return;
            }
            Go(Current.End ? null : AutomaticNext(Current, out _));
        }

        public void End() => Current = null;

        /// <summary>The current line as shown to this party (wording, plural form, who says it).</summary>
        public DialogueWording Line => Current == null ? default : Word(Current.Text, Current.Variants);

        /// <summary>A choice as shown to this party.</summary>
        public DialogueWording ChoiceWording(DialogueChoice c) => Word(c.Text, c.Variants);

        /// <summary>
        /// Picks the wording: the first variant whose test a party member passes ("anyone" always passes and
        /// names nobody); without variants, the text itself. Then "[plural|singular]" by party size.
        /// </summary>
        DialogueWording Word(string text, List<DialogueVariant> variants)
        {
            string saidBy = null;
            foreach (var v in variants)
            {
                if (string.Equals(v.Test, "anyone", StringComparison.OrdinalIgnoreCase)) { text = v.Text; break; }
                string who = world.Passes(v.Test);
                if (who != null) { text = v.Text; saidBy = who; break; }
            }
            return new DialogueWording { Text = DialogueLibrary.Clean(text, world.PartySize != 1), SaidBy = saidBy };
        }

        bool Holds(DialogueCondition c)
        {
            if (c == null) return true;
            bool v;
            switch (c.Type)
            {
                case "flag_set": v = world.Flag(c.Flag); break;
                case "flag_clear": v = !world.Flag(c.Flag); break;
                case "has_item": v = world.HasItem(c.Item); break;
                default: v = false; break;
            }
            return c.Negate ? !v : v;
        }

        /// <summary>The next node of an automatic step: the first automatic choice whose condition holds.</summary>
        string AutomaticNext(DialogueNode n, out bool found)
        {
            foreach (var c in n.Choices)
                if (c.IsAutomatic && Holds(c.Condition)) { found = true; return c.Next; }
            found = false;
            return null;
        }

        void Go(string next) => Enter(string.IsNullOrEmpty(next) ? null : Dialogue.Node(next));

        /// <summary>Enters <paramref name="n"/> and keeps taking automatic steps until there is something to show.</summary>
        void Enter(DialogueNode n)
        {
            for (int step = 0; step < MaxAutomaticSteps; step++)
            {
                Current = n;
                if (n == null) return;
                Path.Add(n.Id);
                foreach (var a in n.Actions) Run(a);
                bool hasLine = Line.Text.Length > 0;
                if (hasLine || VisibleChoices.Count > 0) return;            // something to show
                if (n.End || n.Choices.Count == 0) { Current = null; return; }   // nothing to show and nowhere to go
                string next = AutomaticNext(n, out bool found);
                n = found && !string.IsNullOrEmpty(next) ? Dialogue.Node(next) : null;
            }
            Debug.LogWarning($"[DIALOGUE] '{Dialogue.Id}': more than {MaxAutomaticSteps} automatic steps; stopped");
            Current = null;
        }

        void Run(DialogueAction a)
        {
            switch (a.Type)
            {
                case "set_flag": world.SetFlag(a.Int("flag"), true); break;
                case "clear_flag": world.SetFlag(a.Int("flag"), false); break;
                case "toggle_flag": world.SetFlag(a.Int("flag"), !world.Flag(a.Int("flag"))); break;
                case "give_item": world.GiveItem(a.Int("item")); break;
                case "take_item": world.TakeItem(a.Int("item")); break;
                default: world.Unhandled(a); break;
            }
            Done.Add(a.ToString());
        }
    }
}
