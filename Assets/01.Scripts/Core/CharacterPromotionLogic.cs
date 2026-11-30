using System;
using System.Text.RegularExpressions;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Pure C# rules for 5:1 duplicate character promotion (Lv.1 -> Lv.2 -> Lv.3) and name normalization.
    /// Only un-deployed copies (owned - deployed) can be consumed so active map pins are never invalidated.
    /// </summary>
    public static class CharacterPromotionLogic
    {
        public const int CostPerPromotion = 5;
        public const int MaxLevel = 3;

        private static readonly Regex LevelSuffixRegex = new Regex(
            @"\s*lv\.?\s*\d+\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string NormalizeCharacterBaseName(string characterName)
        {
            if (string.IsNullOrWhiteSpace(characterName))
                return string.Empty;

            return LevelSuffixRegex.Replace(characterName.Trim(), string.Empty).Trim();
        }

        public static int GetAvailableForPromotion(int ownedCount, int deployedCount)
        {
            int safeOwned = Math.Max(0, ownedCount);
            int safeDeployed = Math.Max(0, deployedCount);
            return Math.Max(0, safeOwned - safeDeployed);
        }

        public static bool CanPromote(
            int currentLevel,
            int ownedCount,
            int deployedCount,
            bool hasNextLevelTarget = true)
        {
            if (!hasNextLevelTarget)
                return false;

            if (currentLevel < 1 || currentLevel >= MaxLevel)
                return false;

            return GetAvailableForPromotion(ownedCount, deployedCount) >= CostPerPromotion;
        }

        public static bool TryComputePromotion(
            int currentLevel,
            int currentSourceOwned,
            int currentSourceDeployed,
            int currentTargetOwned,
            bool hasNextLevelTarget,
            out int nextSourceOwned,
            out int nextTargetOwned)
        {
            int safeSourceOwned = Math.Max(0, currentSourceOwned);
            int safeTargetOwned = Math.Max(0, currentTargetOwned);

            if (!CanPromote(currentLevel, safeSourceOwned, currentSourceDeployed, hasNextLevelTarget))
            {
                nextSourceOwned = safeSourceOwned;
                nextTargetOwned = safeTargetOwned;
                return false;
            }

            nextSourceOwned = safeSourceOwned - CostPerPromotion;
            nextTargetOwned = safeTargetOwned + 1;
            return true;
        }
    }
}
