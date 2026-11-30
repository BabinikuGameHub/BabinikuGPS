using System;

namespace BabinikuGPS.Core
{
    public static class GachaOddsLogic
    {
        public const int TotalWeight = 100;
        public const int Lv1RatePercent = 90;
        public const int Lv2RatePercent = 9;
        public const int Lv3RatePercent = 1;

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
    }
}
