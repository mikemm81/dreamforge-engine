// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using DreamForge.World;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: dialogue data (the game state behind conversations).
    ///
    /// The engine's side of <see cref="IDialogueWorld"/>: plot flags and the player's inventory list.
    /// - Plot flags: NOT FROM DATA where the game keeps them, so they live for this session only (they start
    ///   clear and are not saved). <see cref="Flags"/> can be set from code to try other branches.
    /// - give_item adds the item to the inventory list; take_item removes one if carried; has_item checks it.
    ///   Some has_item tests carry item 65535 with a count in their text ("party has 4 x GEM"); counts aren't
    ///   read, and 65535 is never carried, so those tests take the "otherwise" branch.
    /// - Other actions (recruit, npc_leaves, music, cinematic, drop_item) aren't done yet: they are reported
    ///   in the on-screen log and the console.
    ///
    /// To extend: handle a new action type in Conversation.Run, or here in <see cref="Unhandled"/>.
    /// </summary>
    public sealed class DialogueWorld : IDialogueWorld
    {
        /// <summary>Plot flags set this session (shared by all conversations).</summary>
        public static readonly HashSet<int> Flags = new HashSet<int>();

        readonly LevelLoader loader;
        readonly Interactor interactor;
        readonly OnScreenLog log;

        public DialogueWorld(LevelLoader loader, Interactor interactor, OnScreenLog log)
        {
            this.loader = loader;
            this.interactor = interactor;
            this.log = log;
        }

        public bool Flag(int flag) => Flags.Contains(flag);

        public void SetFlag(int flag, bool on)
        {
            if (on) Flags.Add(flag); else Flags.Remove(flag);
            Debug.Log($"[DIALOGUE] plot flag {flag} {(on ? "set" : "cleared")}");
        }

        public bool HasItem(int item) => loader.Inventory.Has(item);

        public void GiveItem(int item)
        {
            if (item < 0) return;
            loader.Inventory.Add(item);
            Say($"received the {interactor.Items.Name(item, loader.ItemTypes)}");
        }

        public void TakeItem(int item)
        {
            var items = loader.Inventory.Items;
            for (int i = 0; i < items.Count; i++)
                if (items[i] == item) { loader.Inventory.RemoveAt(i); Say($"handed over the {interactor.Items.Name(item, loader.ItemTypes)}"); return; }
        }

        public void Unhandled(DialogueAction a) => Say($"(not done yet: {a})");

        void Say(string text)
        {
            log?.Add(text);
            Debug.Log($"[DIALOGUE] {text}");
        }
    }
}
