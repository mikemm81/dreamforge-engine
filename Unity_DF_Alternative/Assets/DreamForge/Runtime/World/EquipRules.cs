// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using DreamForge.Formats;

namespace DreamForge.World
{
    /// <summary>
    /// Where an item may go on a character and whether the character may use it (docs/formats/types.md,
    /// "Equipping").
    ///
    /// Slots (save record order from 0x58): 12, 13 rings; 14 right hand; 15 left hand; 16 body; 17 head;
    /// 18 neck (likely); 19 shoulder (quiver); 20 wrists.
    ///
    /// Sources, by strength:
    /// - OBSERVED in the original (DOSBox, quick-start save): hands take anything (a cleric took a long sword, a
    ///   mage scroll went into a hand); a cloak and armour share the body slot (a cloak dropped on the body
    ///   swapped out the armour); an item dropped anywhere on the figure goes to the slot its kind belongs to
    ///   (a cloak dropped on the head went to the body), and an item that isn't worn goes to the right hand; a
    ///   shield is accepted next to a two-handed bow, but then doesn't count (see <see cref="ArmourClass"/>).
    /// - FROM DATA: the item kind (+0x2F) gives the slot: 3 helm, 4 armour, 5 ring, 6 necklace, 7 bracers and
    ///   gauntlets, 8 cloaks and robes; saves hold bracers in slot 20 and quivers in slot 19. Kind 9 holds
    ///   exactly the blunt weapons (mace, quarterstaff, warhammer). OBJECTS.DAT holds no class or race mask.
    /// - FROM THE MANUAL (the class pages and "Character Mannequins"): clerics use mace, flail, staff, sling and
    ///   war hammer; mages dagger and staff and no armour; fighters, paladins, rangers and thieves all weapons;
    ///   a centaur wears only centaur armour, a kenku only kenku armour, and only a kenku wears kenku armour;
    ///   two rings at most, put on the hand pictures; the neck takes amulets.
    /// - AD&amp;D 2nd edition, INFERRED (the game's data and manual say nothing): mages and thieves use no
    ///   shields; thieves wear only leather, padded or elven chain armour.
    /// - NOT FROM THE GAME (a choice): the original was seen to ACCEPT a weapon the class can't use (the cleric's
    ///   long sword; the manual says such a weapon is "in hand" but not "ready"). With
    ///   <see cref="EnforceClassRules"/> on, such equips are refused instead, as asked; off reproduces the
    ///   original. Whether the original refuses armour on a mage was not seen (no pure mage in the quick start).
    /// </summary>
    public static class EquipRules
    {
        public const int Ring1 = 12, Ring2 = 13, RightHand = 14, LeftHand = 15, Body = 16, Head = 17, Neck = 18, Shoulder = 19, Wrists = 20;
        public const int KindShield = 2, KindHelm = 3, KindArmour = 4, KindRing = 5, KindNecklace = 6, KindWrists = 7, KindCloak = 8, KindBlunt = 9;
        public const int ClassFighter = 0, ClassPaladin = 1, ClassRanger = 2, ClassCleric = 3, ClassMage = 4, ClassThief = 5;
        public const int RaceCentaur = 6, RaceKenku = 7;

        /// <summary>Refuse equips the character's classes don't permit (off = the original's observed behaviour for hands).</summary>
        public static bool EnforceClassRules = true;

        public static bool IsHand(int slot) => slot == RightHand || slot == LeftHand;
        public static bool IsRing(int slot) => slot == Ring1 || slot == Ring2;

        /// <summary>Kind 1 containers named QUIVER (items 6 and 411) are what saves hold in slot 19.</summary>
        public static bool IsQuiver(ItemType t) => t != null && t.Kind == 1 && Has(t, "QUIVER");

        /// <summary>The slot an item is worn in, or -1 for an item held in a hand (weapons, shields, anything else).</summary>
        public static int WornSlot(ItemType t)
        {
            if (t == null) return -1;
            switch (t.Kind)
            {
                case KindArmour: case KindCloak: return Body;
                case KindHelm: return Head;
                case KindRing: return Ring1;
                case KindNecklace: return Neck;
                case KindWrists: return Wrists;
            }
            return IsQuiver(t) ? Shoulder : -1;
        }

        /// <summary>Whether the item can physically go in the slot (backpack and hands take anything).</summary>
        public static bool Fits(ItemType t, int slot)
        {
            if (slot < Character.BackpackSlots || IsHand(slot)) return true;
            int w = WornSlot(t);
            return IsRing(slot) ? w == Ring1 : w == slot;
        }

        /// <summary>A weapon: kinds 9-11, or anything else with damage dice (bows, crossbow, slings, pick axe, javelin).
        /// Ammunition (kinds 13, 15) and spell items (no dice) are not.</summary>
        public static bool IsWeapon(ItemType t) =>
            t != null && (t.Kind == KindBlunt || t.Kind == 10 || t.Kind == 11 || (t.Kind == 0 && t.DamageDice > 0));

        public static bool IsTwoHanded(ItemType t) => t != null && t.Hands >= 2;

        /// <summary>
        /// Why <paramref name="c"/> may not have item <paramref name="t"/> in <paramref name="slot"/>, or null if
        /// they may. Backpack slots always accept.
        /// </summary>
        public static string Refusal(Character c, ItemType t, int slot)
        {
            if (t == null || slot < Character.BackpackSlots) return null;
            if (!Fits(t, slot)) return $"{t.Name} doesn't go there";
            string race = RaceRefusal(c, t, slot);
            if (race != null) return race;
            if (!EnforceClassRules) return null;
            var classes = c.ClassIds.Where(i => i >= 0).ToArray();
            if (classes.Length == 0) return null;
            // a multi-class character may use what any of their classes may use
            if (classes.Any(k => ClassPermits(k, t, slot))) return null;
            return $"{t.Name}: not usable by a {string.Join("/", classes.Select(ClassName))}";
        }

        /// <summary>The manual's race rules for armour (body slot, kind 4).</summary>
        static string RaceRefusal(Character c, ItemType t, int slot)
        {
            if (slot != Body || t.Kind != KindArmour) return null;
            bool centaurArmour = Has(t, "CENTAUR"), kenkuArmour = Has(t, "KENKU");
            if (c.Race == RaceCentaur && !centaurArmour) return "a centaur wears only centaur armour";
            if (c.Race == RaceKenku && !kenkuArmour) return "a kenku wears only kenku armour";
            if (c.Race != RaceKenku && kenkuArmour) return "only a kenku can wear kenku armour";
            return null;
        }

        /// <summary>Whether one class permits the item in the slot.</summary>
        public static bool ClassPermits(int cls, ItemType t, int slot)
        {
            if (IsHand(slot))
            {
                if (t.Kind == KindShield) return cls != ClassMage && cls != ClassThief;   // AD&D 2e (inferred)
                if (!IsWeapon(t)) return true;
                switch (cls)
                {
                    case ClassCleric: return t.Kind == KindBlunt || Has(t, "FLAIL") || Has(t, "SLING") || Has(t, "MACE") || Has(t, "STAFF") || Has(t, "HAMMER");
                    case ClassMage: return Has(t, "DAGGER") || Has(t, "STAFF");
                    default: return true;
                }
            }
            if (slot == Body && t.Kind == KindArmour)
            {
                if (cls == ClassMage) return false;   // manual: mages cannot wear armour
                if (cls == ClassThief) return Has(t, "LEATHER") || Has(t, "PADDED") || Has(t, "ELVEN CHAIN");   // AD&D 2e (inferred)
            }
            return true;
        }

        public static string ClassName(int cls)
        {
            switch (cls)
            {
                case ClassFighter: return "fighter";
                case ClassPaladin: return "paladin";
                case ClassRanger: return "ranger";
                case ClassCleric: return "cleric";
                case ClassMage: return "mage";
                case ClassThief: return "thief";
            }
            return "class " + cls;
        }

        static bool Has(ItemType t, string word) => t.Name != null && t.Name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
