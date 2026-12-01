// SPDX-License-Identifier: GPL-3.0-only
namespace DreamForge.World
{
    /// <summary>
    /// Experience needed for each level, per class. NOT FROM GAME DATA: these are the published AD&amp;D 2nd edition
    /// tables (warrior, paladin and ranger, priest, wizard, rogue). They reproduce all three "XP TO NEXT LEVEL" values
    /// seen in the original (DOSBox, quick-start save): fighter 5 with 17,502 -> 14,498; mage 4 with 17,502 -> 2,498;
    /// cleric 6 with 35,004 -> 19,996. Class ids are the T order: fighter, paladin, ranger, cleric, mage, thief.
    /// </summary>
    public static class Experience
    {
        // XP at which level n + 1 starts (index 0 = level 1); past the end each level adds the last step.
        static readonly long[] Fighter = { 0, 2000, 4000, 8000, 16000, 32000, 64000, 125000, 250000, 500000, 750000 };
        static readonly long[] PaladinRanger = { 0, 2250, 4500, 9000, 18000, 36000, 75000, 150000, 300000, 600000, 900000 };
        static readonly long[] Cleric = { 0, 1500, 3000, 6000, 13000, 27500, 55000, 110000, 225000, 450000, 675000 };
        static readonly long[] Mage = { 0, 2500, 5000, 10000, 20000, 40000, 60000, 90000, 135000, 250000, 375000 };
        static readonly long[] Thief = { 0, 1250, 2500, 5000, 10000, 20000, 40000, 70000, 110000, 160000, 220000 };
        /// <summary>XP needed to reach <paramref name="level"/> in class <paramref name="classId"/>, or -1 if unknown.</summary>
        public static long ForLevel(int classId, int level)
        {
            long[] t; long step;
            switch (classId)
            {
                case 0: t = Fighter; step = 250000; break;
                case 1: case 2: t = PaladinRanger; step = 300000; break;
                case 3: t = Cleric; step = 225000; break;
                case 4: t = Mage; step = 375000; break;
                case 5: t = Thief; step = 220000; break;
                default: return -1;
            }
            if (level < 1) return 0;
            if (level <= t.Length) return t[level - 1];
            return t[t.Length - 1] + (level - t.Length) * step;
        }

        /// <summary>XP still needed for the next level (never below 0), or -1 if the class is unknown.</summary>
        public static long ToNext(int classId, int level, long xp)
        {
            long next = ForLevel(classId, level + 1);
            return next < 0 ? -1 : System.Math.Max(0, next - xp);
        }
    }
}
