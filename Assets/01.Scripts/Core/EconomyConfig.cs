using UnityEngine;

namespace BabinikuGPS.Core
{
    [CreateAssetMenu(menuName = "BabinikuGPS/Economy Config")]
    public sealed class EconomyConfig : ScriptableObject
    {
        public const double DefaultPointsPerSqrtSquareMeter = 19.0;
        public const double DefaultSqrtAreaSoftCapMeters = 520.0;
        public const double DefaultMaxSquadMultiplier = 4.0;
        public const double DefaultLegSoftCapMeters = 5000.0;
        public const double DefaultFirstWeekMultiplier = 2.0;
        public const int DefaultFirstWeekDays = 7;
        public const int SinglePullCost = 1000;
        public const int TenPullCost = 10000;

        public double pointsPerSqrtSquareMeter = DefaultPointsPerSqrtSquareMeter;
        public double sqrtAreaSoftCapMeters = DefaultSqrtAreaSoftCapMeters;
        public double maxSquadMultiplier = DefaultMaxSquadMultiplier;
        public double legSoftCapMeters = DefaultLegSoftCapMeters;
        public double firstWeekMultiplier = DefaultFirstWeekMultiplier;
        public int firstWeekDays = DefaultFirstWeekDays;
        public int newSavePoints = 10000;
        public int lv1CafeHourlyRate = 30;
        public int lv2CafeHourlyRate = 90;
        public int lv3CafeHourlyRate = 200;
        public int extraCopyCafeHourlyRate = 5;
        public int maxCafeExtraCopies = 30;
        public double maxCafeAccumulationHours = 12.0;
        public int minCafeClaimPoints = 10;
        public double dailyDepthFirstWeekMultiplier = DefaultFirstWeekMultiplier;
        public int damingPBonusLv1 = 2600;
        public int damingPBonusLv2 = 4800;
        public int damingPBonusLv3 = 7500;
        public int kumirPBonusLv1 = 900;
        public int kumirPBonusLv2 = 1500;
        public int kumirPBonusLv3 = 2200;
        public double biomeBonusPLevel1 = 400;
        public double biomeBonusPLevel2 = 700;
        public double biomeBonusPLevel3 = 1200;
        public double biomeBonusXLevel1 = 0.5;
        public double biomeBonusXLevel2 = 1.0;
        public double biomeBonusXLevel3 = 1.5;
        public int landmarkSpotBonusP = 800;
        public int stationSpotBonusP = 1500;
        public double nearEquilateralThreshold = 0.80;
        public double balancedShapeThreshold = 0.65;
        public int nearEquilateralBonusP = 1500;
        public int balancedShapeBonusP = 700;
        public int waterfrontObjectiveRewardP = 1200;
        public int natureObjectiveRewardP = 1000;
        public int stationObjectiveRewardP = 1500;
        public int landmarkObjectiveRewardP = 1000;
        public int balancedObjectiveRewardP = 1200;
        public int distinctBiomesObjectiveRewardP = 1200;
        public int threeDayStreakBonusP = 1500;
        public int fiveDayStreakBonusP = 3000;
        public int sevenDayStreakBonusP = 6000;

#if UNITY_EDITOR
        [System.NonSerialized] public int devResetDayOffset;
#endif

        private static EconomyConfig defaultInstance;

        public static EconomyConfig Default
        {
            get
            {
                if (defaultInstance == null)
                {
                    defaultInstance = Resources.Load<EconomyConfig>("EconomyConfig");
                    if (defaultInstance == null)
                    {
                        defaultInstance = CreateInstance<EconomyConfig>();
                        defaultInstance.hideFlags = HideFlags.HideAndDontSave;
                    }
                }
                return defaultInstance;
            }
        }
    }
}
