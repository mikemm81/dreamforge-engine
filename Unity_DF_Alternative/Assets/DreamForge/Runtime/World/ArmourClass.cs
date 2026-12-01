// SPDX-License-Identifier: GPL-3.0-only
using System;
using DreamForge.Formats;

namespace DreamForge.World
{
    /// <summary>
    /// A character's armour class from the save's base AC and what they wear.
    ///
    /// INFERRED from data (docs/formats/types.md, "Armour class"):
    /// - Every equipped item (slots 12-20) adds its OBJECTS.DAT +0x34 (s8). 35 armours, 6 shields, 3 helms and
    ///   the protection items use it, and it gives the published AD&D values (leather and padded 8, ring 7,
    ///   chain 5, banded 4, plate 3, shield 1 better), except scale mail (5 here, 6 in the rules).
    /// - Every item with a non-zero +0x34 also subtracts its magic plus (+0x37): Drizzt's chain mail is -5 with
    ///   +4, as in his published mithral chain mail +4. OBSERVED for a cloak in the original: the cloak of
    ///   protection (-1, plus 2) counts -3 (a cleric with DEX 9 and a shield went from 7 to 6 when it replaced
    ///   padded armour; the elf with DEX 18 went from 1 to 3 when it replaced elven chain mail).
    /// - OBSERVED: while one hand holds a two-handed item (+0x35 = 2), the other hand's item doesn't count: a
    ///   shield next to the composite bow left AC 1, and taking the bow away made it 0. (The manual: "items in
    ///   the other hand are unavailable".) Seen with the bow in the right hand; the left-hand case is inferred.
    /// NOT FROM DATA: the dexterity adjustment is the published AD&D 2nd edition table. It fits every AC seen
    /// (DEX 18: -4, DEX 9: 0).
    /// </summary>
    public static class ArmourClass
    {
        public const int KindShield = 2, KindArmour = 4;

        public struct Result
        {
            public int Base, Items, Magic, Dexterity;
            public int Total => Base + Items + Magic + Dexterity;
            public override string ToString() =>
                $"{Total} (base {Base}, worn {Signed(Items)}" + (Magic != 0 ? $", magic {Signed(Magic)}" : "") +
                (Dexterity != 0 ? $", DEX {Signed(Dexterity)}" : "") + ")";
            static string Signed(int v) => v > 0 ? $"+{v}" : v.ToString();
        }

        public static Result Compute(Character c, ItemTypes items)
        {
            var r = new Result { Base = c.BaseArmourClass, Dexterity = DexterityAdjustment(c.Ability[1]) };
            if (items == null) return r;
            int unavailable = UnavailableHand(c, items);
            for (int s = Character.BackpackSlots; s < Character.ItemSlots; s++)
            {
                var t = items[c.Items[s]];
                if (t == null || s == unavailable) continue;
                r.Items += t.ArmourClass;
                if (t.ArmourClass != 0) r.Magic -= t.MagicPlus;
            }
            return r;
        }

        /// <summary>The hand whose item doesn't count because the other hand holds a two-handed item, or -1.</summary>
        public static int UnavailableHand(Character c, ItemTypes items)
        {
            if (items == null) return -1;
            if (EquipRules.IsTwoHanded(items[c.Items[EquipRules.RightHand]])) return EquipRules.LeftHand;
            if (EquipRules.IsTwoHanded(items[c.Items[EquipRules.LeftHand]])) return EquipRules.RightHand;
            return -1;
        }

        /// <summary>AD&amp;D 2nd edition defensive adjustment for dexterity (published rules, not game data).</summary>
        public static int DexterityAdjustment(int dex)
        {
            if (dex <= 3) return 4;
            if (dex <= 6) return 7 - dex;       // 4: +3, 5: +2, 6: +1
            if (dex <= 14) return 0;
            if (dex <= 18) return 14 - dex;     // 15: -1 ... 18: -4
            if (dex <= 20) return -4;
            if (dex <= 23) return -5;
            return -6;
        }
    }
}
