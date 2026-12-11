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
        public double pointsPerSqrtSquareMeter = DefaultPointsPerSqrtSquareMeter;
        public double sqrtAreaSoftCapMeters = DefaultSqrtAreaSoftCapMeters;
        public double maxSquadMultiplier = DefaultMaxSquadMultiplier;
        public double legSoftCapMeters = DefaultLegSoftCapMeters;
        public double firstWeekMultiplier = DefaultFirstWeekMultiplier;
        public int firstWeekDays = DefaultFirstWeekDays;
        public int newSavePoints = 10000;
        public int singlePullCost = 1000;
        public int tenPullCost = 10000;
        public int lv1CafeHourlyRate = 30;
        public int lv2CafeHourlyRate = 90;
        public int lv3CafeHourlyRate = 200;
        public int extraCopyCafeHourlyRate = 5;
        public int maxCafeExtraCopies = 30;
        public double maxCafeAccumulationHours = 12.0;
        public int minCafeClaimPoints = 10;
        public int damingPBonusLv1 = 2600;
        public int damingPBonusLv2 = 4800;
        public int damingPBonusLv3 = 7500;
        public int kumirPBonusLv1 = 900;
        public int kumirPBonusLv2 = 1500;
        public int kumirPBonusLv3 = 2200;
        public double biomeBonusPLevel1 = 100;
        public double biomeBonusPLevel2 = 175;
        public double biomeBonusPLevel3 = 300;
        public double biomeBonusXLevel1 = 0.05;
        public double biomeBonusXLevel2 = 0.10;
        public double biomeBonusXLevel3 = 0.15;
        public int landmarkSpotBonusP = 100;
        public int stationSpotBonusP = 200;
        public double ahabXBonusLv1 = 0.5;
        public double ahabXBonusLv2 = 0.75;
        public double ahabXBonusLv3 = 1.5;
        public double hoshiaXPerOtherLevelLv1 = 0.25;
        public double hoshiaXPerOtherLevelLv2 = 0.1875;
        public double hoshiaXPerOtherLevelLv3 = 0.25;
        public double lemomiXBaseBonusLv1 = 0.5;
        public double lemomiXBaseBonusLv2 = 0.75;
        public double lemomiXBaseBonusLv3 = 1.5;
        public double lemomiXTeamBonusLv1 = 0.2;
        public double lemomiXTeamBonusLv2 = 0.3;
        public double lemomiXTeamBonusLv3 = 0.5;
        public double sorukaXBonusPerMatchingLevelLv1 = 0.25;
        public double sorukaXBonusPerMatchingLevelLv2 = 0.375;
        public double sorukaXBonusPerMatchingLevelLv3 = 0.75;
        public double sarukoXMultiplierLv1 = 1.25;
        public double sarukoXMultiplierLv2 = 1.20;
        public double sarukoXMultiplierLv3 = 1.05;
        public double nearEquilateralThreshold = 0.80;
        public double balancedShapeThreshold = 0.65;
        public int nearEquilateralBonusP = 350;
        public int balancedShapeBonusP = 150;
        public int waterfrontObjectiveRewardP = 350;
        public int natureObjectiveRewardP = 300;
        public int stationObjectiveRewardP = 350;
        public int landmarkObjectiveRewardP = 250;
        public int balancedObjectiveRewardP = 300;
        public int distinctBiomesObjectiveRewardP = 300;
        public int threeDayStreakBonusP = 300;
        public int fiveDayStreakBonusP = 500;
        public int sevenDayStreakBonusP = 800;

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
