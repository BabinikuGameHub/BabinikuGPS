using System;

namespace BabinikuGPS.Core
{
    public readonly struct GachaPullResult
    {
        public readonly int[] Levels;
        public readonly int PityCounter;
        public GachaPullResult(int[] levels, int pityCounter) { Levels = levels; PityCounter = pityCounter; }
    }

    public static class GachaOddsLogic
    {
        public const int Lv3Pity = 50;
        public const int TotalWeight = 100;
        public const int Lv1RatePercent = 90;
        public const int Lv2RatePercent = 9;
        public const int Lv3RatePercent = 1;

        public static string BuildOddsDescription()
            => $"Lv.1 {Lv1RatePercent}% · Lv.2 {Lv2RatePercent}% · Lv.3 {Lv3RatePercent}%\n10회 뽑기: Lv.2 이상 1명 확정";

        public static int RollLevel(int roll0To99)
        {
            if (roll0To99 < 0 || roll0To99 >= TotalWeight)
                throw new ArgumentOutOfRangeException(nameof(roll0To99));
            if (roll0To99 < Lv1RatePercent) return 1;
            if (roll0To99 < Lv1RatePercent + Lv2RatePercent) return 2;
            return 3;
        }

        public static int RollLevel(Random rng)
        {
            if (rng == null) throw new ArgumentNullException(nameof(rng));
            return RollLevel(rng.Next(0, TotalWeight));
        }

        public static GachaPullResult Roll(int count, int pityCounter, Random rng)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (rng == null) throw new ArgumentNullException(nameof(rng));
            int[] levels = new int[count];
            int pity = Math.Max(0, pityCounter);
            bool hasLv2Plus = false;
            for (int i = 0; i < count; i++)
            {
                pity++;
                int level = pity >= Lv3Pity ? 3 : RollLevel(rng);
                levels[i] = level;
                if (level == 3) pity = 0;
                if (level >= 2) hasLv2Plus = true;
            }
            if (count == 10 && !hasLv2Plus)
            {
                // Guarantee an upgrade while preserving the pull count already advanced above.
                levels[9] = 2;
            }
            return new GachaPullResult(levels, pity);
        }
    }
}
