using System;

namespace BabinikuGPS.Core
{
    /// <summary>Configurable additive X bonuses used by the five non-multiplicative X character abilities.</summary>
    public static class CharacterAbilityBalanceLogic
    {
        public static double GetAdditiveBonus(string family, int level, int[] otherCharacterLevels,
            bool allOtherPinsAreP, int matchingLevelOtherCount, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            string key = CharacterPromotionLogic.NormalizeCharacterBaseName(family).ToLowerInvariant();
            switch (key)
            {
                case "ahab":
                    return LevelValue(level, config.ahabXBonusLv1, config.ahabXBonusLv2, config.ahabXBonusLv3);
                case "hoshia":
                {
                    double perOtherLevel = LevelValue(level, config.hoshiaXPerOtherLevelLv1,
                        config.hoshiaXPerOtherLevelLv2, config.hoshiaXPerOtherLevelLv3);
                    int totalOtherLevels = 0;
                    if (otherCharacterLevels != null)
                        foreach (int otherLevel in otherCharacterLevels)
                            totalOtherLevels += Math.Max(0, otherLevel);
                    return perOtherLevel * totalOtherLevels;
                }
                case "lemomi":
                    return LevelValue(level, config.lemomiXBaseBonusLv1, config.lemomiXBaseBonusLv2,
                               config.lemomiXBaseBonusLv3)
                           + (allOtherPinsAreP
                               ? LevelValue(level, config.lemomiXTeamBonusLv1, config.lemomiXTeamBonusLv2,
                                   config.lemomiXTeamBonusLv3)
                               : 0);
                case "soruka":
                    return LevelValue(level, config.sorukaXBonusPerMatchingLevelLv1,
                        config.sorukaXBonusPerMatchingLevelLv2, config.sorukaXBonusPerMatchingLevelLv3)
                           * Math.Max(0, matchingLevelOtherCount);
                default:
                    return 0;
            }
        }

        public static double GetSarukoMultiplier(int level, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            return LevelValue(level, config.sarukoXMultiplierLv1, config.sarukoXMultiplierLv2,
                config.sarukoXMultiplierLv3, 1.0);
        }

        private static double LevelValue(int level, double lv1, double lv2, double lv3, double fallback = 0)
        {
            switch (level)
            {
                case 1: return lv1;
                case 2: return lv2;
                case 3: return lv3;
                default: return fallback;
            }
        }
    }
}
