// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using DreamForge.Formats;
using DreamForge.World;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: dialogue data (the game state behind conversations).
    ///
    /// The engine's side of <see cref="IDialogueWorld"/>: plot flags and the player's inventory list.
    /// - Plot flags live in the saved progress (<see cref="ProgressSave"/>, the Interactor's Progress): they
    ///   are kept between Play sessions in the engine's own file. NOT FROM DATA where the game keeps them.
    /// - give_item adds the item to the inventory list; take_item removes one if carried; has_item checks it.
    ///   Both are recorded in the saved progress, so they are put back when Play starts again.
    ///   Some has_item tests carry item 65535 with a count in their text ("party has 4 x GEM"); counts aren't
    ///   read, and 65535 is never carried, so those tests take the "otherwise" branch.
    /// - Other actions (recruit, npc_leaves, music, cinematic, drop_item) aren't done yet: they are reported
    ///   in the on-screen log and the console.
    ///
    /// To extend: handle a new action type in Conversation.Run, or here in <see cref="Unhandled"/>.
    /// </summary>
    public sealed class DialogueWorld : IDialogueWorld
    {
        readonly LevelLoader loader;
        readonly Interactor interactor;
        readonly OnScreenLog log;

        public DialogueWorld(LevelLoader loader, Interactor interactor, OnScreenLog log)
        {
            this.loader = loader;
            this.interactor = interactor;
            this.log = log;
            party = loader.GetComponent<PartyPanel>();
        }

        readonly PartyPanel party;

        ProgressSave Progress => interactor.Progress;

        public bool Flag(int flag) => Progress.Flags.Contains(flag);

        public void SetFlag(int flag, bool on)
        {
            Progress.SetFlag(flag, on);   // saved at once
            Debug.Log($"[DIALOGUE] plot flag {flag} {(on ? "set" : "cleared")}");
        }

        public bool HasItem(int item) => loader.Inventory.Has(item);

        IEnumerable<Character> Members()
        {
            var save = party != null ? party.Save : null;
            if (save == null) yield break;
            foreach (var c in save.Party) if (!c.IsEmpty) yield return c;
        }

        /// <summary>Party members in the loaded save; 1 with no save (the "[plural|singular]" choice then says "I").</summary>
        public int PartySize
        {
            get { int n = 0; foreach (var _ in Members()) n++; return n == 0 ? 1 : n; }
        }

        /// <summary>
        /// The first party member whose class (any of a multiclass's classes) or race matches
        /// <paramref name="test"/> ("ranger", "dwarf"), or null. Race names come from the game's own text.
        /// </summary>
        public string Passes(string test)
        {
            if (string.IsNullOrEmpty(test)) return null;
            foreach (var c in Members())
            {
                foreach (int cls in c.ClassIds)
                    if (cls >= 0 && string.Equals(EquipRules.ClassName(cls), test, System.StringComparison.OrdinalIgnoreCase)) return Name(c);
                if (party != null && string.Equals(party.RaceName(c).Trim(), test, System.StringComparison.OrdinalIgnoreCase)) return Name(c);
            }
            return null;
        }

        static string Name(Character c) =>
            System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase((c.Name ?? "").Trim().ToLowerInvariant());

        public void GiveItem(int item)
        {
            if (item < 0) return;
            loader.Inventory.Add(item);
            Progress.InventoryChanged();
            Say($"received the {interactor.Items.Name(item, loader.ItemTypes)}");
        }

        public void TakeItem(int item)
        {
            var items = loader.Inventory.Items;
            for (int i = 0; i < items.Count; i++)
                if (items[i] == item)
                {
                    loader.Inventory.RemoveAt(i);
                    Progress.InventoryChanged();
                    Say($"handed over the {interactor.Items.Name(item, loader.ItemTypes)}");
                    return;
                }
        }

        public void Unhandled(DialogueAction a) => Say($"(not done yet: {a})");

        void Say(string text)
        {
            log?.Add(text);
            Debug.Log($"[DIALOGUE] {text}");
        }
    }
}
