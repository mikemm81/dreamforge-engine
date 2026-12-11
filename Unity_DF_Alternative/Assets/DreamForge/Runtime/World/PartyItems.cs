// SPDX-License-Identifier: GPL-3.0-only
using DreamForge.Formats;

namespace DreamForge.World
{
    /// <summary>Where an item is: a character's backpack slot (0-11), or an entry of the shared inventory.</summary>
    public readonly struct ItemPlace
    {
        public const int Shared = -1;
        /// <summary>Party slot 0-3, or <see cref="Shared"/>.</summary>
        public readonly int Character;
        /// <summary>Backpack slot 0-11; for the shared inventory, the index in its list (-1 = append).</summary>
        public readonly int Slot;

        public ItemPlace(int character, int slot) { Character = character; Slot = slot; }
        public static ItemPlace InShared(int index) => new ItemPlace(Shared, index);
        public bool IsShared => Character == Shared;
        public override string ToString() => IsShared ? $"shared #{Slot}" : $"character {Character} backpack {Slot}";
    }

    /// <summary>
    /// Moves items between party members' backpacks and the shared inventory (the one E fills). Moves keep the
    /// item: nothing is created or lost. Only backpack slots take part; equipping is not done here.
    /// NOT FROM DATA: the game's own rules (weight, containers, who may carry what) aren't known yet, so any
    /// item may go into any empty backpack slot.
    /// </summary>
    public static class PartyItems
    {
        /// <summary>Raised after any party member's item slots change (a move here or on the character screen),
        /// so the saved progress can write the backpacks (Interaction.ProgressSave listens).</summary>
        public static event System.Action Changed;
        public static void RaiseChanged() => Changed?.Invoke();

        public static bool Move(SaveGame save, Inventory shared, ItemPlace from, ItemPlace to, out string error)
        {
            bool ok = MoveSlots(save, shared, from, to, out error);
            if (ok) RaiseChanged();
            return ok;
        }

        static bool MoveSlots(SaveGame save, Inventory shared, ItemPlace from, ItemPlace to, out string error)
        {
            error = null;
            if (save == null || shared == null) { error = "no party or no shared inventory"; return false; }
            if (!Valid(save, shared, from, true, out error) || !Valid(save, shared, to, false, out error)) return false;
            if (!from.IsShared && !to.IsShared && from.Character == to.Character && from.Slot == to.Slot) { error = "same slot"; return false; }

            int item = from.IsShared ? shared.Items[from.Slot] : save.Party[from.Character].Items[from.Slot];
            if (to.IsShared)
            {
                save.Party[from.Character].Items[from.Slot] = -1;
                shared.Add(item);
                return true;
            }
            int slot = to.Slot >= 0 ? to.Slot : FirstFree(save.Party[to.Character]);
            if (slot < 0) { error = $"{save.Party[to.Character].Name}'s backpack is full"; return false; }
            if (from.IsShared) shared.RemoveAt(from.Slot);
            else save.Party[from.Character].Items[from.Slot] = -1;
            save.Party[to.Character].Items[slot] = item;
            return true;
        }

        public static int FirstFree(Character c)
        {
            for (int s = 0; s < Character.BackpackSlots; s++) if (c.Items[s] < 0) return s;
            return -1;
        }

        /// <summary>Items in all party backpacks and the shared inventory (a move never changes it).</summary>
        public static int Count(SaveGame save, Inventory shared)
        {
            int n = shared?.Items.Count ?? 0;
            if (save != null)
                foreach (var c in save.Party)
                    if (!c.IsEmpty)
                        for (int s = 0; s < Character.BackpackSlots; s++) if (c.Items[s] >= 0) n++;
            return n;
        }

        static bool Valid(SaveGame save, Inventory shared, ItemPlace p, bool source, out string error)
        {
            error = null;
            if (p.IsShared)
            {
                if (source && (p.Slot < 0 || p.Slot >= shared.Items.Count)) error = $"no shared item #{p.Slot}";
                if (!source && p.Slot != -1) error = "items go to the end of the shared inventory";
                return error == null;
            }
            if (p.Character < 0 || p.Character >= save.Party.Length || save.Party[p.Character].IsEmpty) { error = $"no character in slot {p.Character}"; return false; }
            if (p.Slot < (source ? 0 : -1) || p.Slot >= Character.BackpackSlots) { error = $"no backpack slot {p.Slot}"; return false; }
            var items = save.Party[p.Character].Items;
            if (source && items[p.Slot] < 0) error = "that slot is empty";
            if (!source && p.Slot >= 0 && items[p.Slot] >= 0) error = "that slot is taken";
            return error == null;
        }
    }
}
