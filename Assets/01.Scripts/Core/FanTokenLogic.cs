using System;

namespace BabinikuGPS.Core
{
    public static class FanTokenLogic
    {
        public static int GetConvertibleCopies(int level, int ownedCount, int deployedCount)
        {
            if (level != CharacterPromotionLogic.MaxLevel) return 0;
            int available = CharacterPromotionLogic.GetAvailableForPromotion(ownedCount, deployedCount);
            return Math.Max(0, available - 1);
        }
    }
}
