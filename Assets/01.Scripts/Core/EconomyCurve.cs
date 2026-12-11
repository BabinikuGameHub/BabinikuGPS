using System;

namespace BabinikuGPS.Core
{
    public static class EconomyCurve
    {
        public static int GetCompletedResetDays(DateTime creationResetDay, DateTime nowLocal)
        {
            DateTime created = creationResetDay == default
                ? DailyResetSchedule.GetLatestResetBoundary(nowLocal)
                : DailyResetSchedule.GetLatestResetBoundary(creationResetDay);
            DateTime current = DailyResetSchedule.GetLatestResetBoundary(nowLocal);
            return Math.Max(0, (current.Date - created.Date).Days);
        }

        public static long CalculateWalkSettlement(long triangleScore, int dailyDepthBonuses,
            DateTime creationResetDay, DateTime nowLocal, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            int completedDays = GetCompletedResetDays(creationResetDay, nowLocal);
#if UNITY_EDITOR
            completedDays = Math.Max(0, completedDays + config.devResetDayOffset);
#endif
            return ApplyFirstWeekBoost(triangleScore, dailyDepthBonuses, completedDays, config);
        }

        public static double EffectiveArea(double areaSqM, double longestLegMeters, EconomyConfig config)
        {
            if (double.IsNaN(areaSqM) || double.IsInfinity(areaSqM) || areaSqM <= 0)
                return 0;
            config = config ?? EconomyConfig.Default;
            double leg = double.IsNaN(longestLegMeters) || double.IsInfinity(longestLegMeters)
                ? 0 : Math.Max(0, longestLegMeters);
            double cap = Math.Max(1, config.legSoftCapMeters);
            return leg <= cap ? areaSqM : areaSqM * cap / leg;
        }

        public static long CalculateWalkPoints(double areaSqM, double squadMultiplier, double longestLegMeters,
            double flatBonuses, EconomyConfig config, int completedResetDays = int.MaxValue)
        {
            config = config ?? EconomyConfig.Default;
            double area = EffectiveArea(areaSqM, longestLegMeters, config);
            double multiplier = double.IsNaN(squadMultiplier) || double.IsInfinity(squadMultiplier)
                ? 1 : Math.Max(1, Math.Min(Math.Max(1, config.maxSquadMultiplier), squadMultiplier));
            double sqrtArea = Math.Sqrt(area);
            double softCap = Math.Max(1, config.sqrtAreaSoftCapMeters);
            double basePoints = sqrtArea / (1.0 + sqrtArea / softCap) * Math.Max(0, config.pointsPerSqrtSquareMeter);
            double total = (basePoints + Math.Max(0, flatBonuses)) * multiplier;
            if (double.IsNaN(total) || total <= 0) return 0;
            if (double.IsInfinity(total) || total >= long.MaxValue) return long.MaxValue;
            long points = (long)Math.Round(total, MidpointRounding.ToEven);
            return ApplyFirstWeekBoost(points, 0, completedResetDays, config);
        }

        public static long ApplyFirstWeekBoost(long triangleScore, int dailyDepthBonuses,
            int completedResetDays, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            long settlement = PinScoringEngine.SaturatingAddNonNegative(triangleScore, dailyDepthBonuses);
            if (completedResetDays < 0 || completedResetDays >= Math.Max(0, config.firstWeekDays))
                return settlement;
            double boosted = settlement * Math.Max(1, config.firstWeekMultiplier);
            return double.IsInfinity(boosted) || boosted >= long.MaxValue
                ? long.MaxValue : (long)Math.Round(boosted, MidpointRounding.ToEven);
        }
    }
}
