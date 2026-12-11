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

        private static EconomyConfig defaultInstance;

        public static EconomyConfig Default
        {
            get
            {
                if (defaultInstance == null)
                {
                    defaultInstance = CreateInstance<EconomyConfig>();
                    defaultInstance.hideFlags = HideFlags.HideAndDontSave;
                }
                return defaultInstance;
            }
        }
    }
}
