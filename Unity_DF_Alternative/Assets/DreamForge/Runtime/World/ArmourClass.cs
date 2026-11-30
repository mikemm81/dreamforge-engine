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
    /// - Armour and shields (kinds 4 and 2) also subtract their magic plus (+0x37): Drizzt's chain mail is -5
    ///   with +4, as in his published mithral chain mail +4.
    /// - The magic plus of cloaks and rings is NOT applied: the cloaks of protection hold -1 with +1 or +2 and
    ///   the ring of protection -1 with +0, so how they combine is unclear (a fork, see the docs).
    /// NOT FROM DATA: the dexterity adjustment is the published AD&D 2nd edition table; whether and how the game
    /// applies it is not known.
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
            for (int s = Character.BackpackSlots; s < Character.ItemSlots; s++)
            {
                var t = items[c.Items[s]];
                if (t == null) continue;
                r.Items += t.ArmourClass;
                if (t.ArmourClass != 0 && (t.Kind == KindArmour || t.Kind == KindShield)) r.Magic -= t.MagicPlus;
            }
            return r;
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
