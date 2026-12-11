using System;

namespace BabinikuGPS.Core
{
    public static class FanTokenLogic
    {
        public static int GetConvertibleCopies(int level, int ownedCount, int deployedCount)
        {
            if (level != CharacterPromotionLogic.MaxLevel) return 0;
            int available = CharacterPromotionLogic.GetAvailableForPromotion(ownedCount, deployedCount);
            int maxConvertible = Math.Max(0, Math.Max(0, ownedCount) - 1);
            return Math.Min(available, maxConvertible);
        }
    }
}
