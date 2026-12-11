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
            int completedDays = GetEffectiveCompletedResetDays(creationResetDay, nowLocal, config);
            return ApplyFirstWeekBoost(triangleScore, dailyDepthBonuses, completedDays, config);
        }

        public static int GetEffectiveCompletedResetDays(DateTime creationResetDay, DateTime nowLocal,
            EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            int completedDays = GetCompletedResetDays(creationResetDay, nowLocal);
#if UNITY_EDITOR
            completedDays = Math.Max(0, completedDays + config.devResetDayOffset);
#endif
            return Math.Max(0, completedDays);
        }

        public static bool IsFirstWeekBoostActive(int completedResetDays, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            return completedResetDays >= 0 && completedResetDays < Math.Max(0, config.firstWeekDays)
                && config.firstWeekMultiplier > 1.0;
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

        public static double EvaluateBasePoints(double areaSqM, double longestLegMeters, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            double area = EffectiveArea(areaSqM, longestLegMeters, config);
            double sqrtArea = Math.Sqrt(area);
            double softCap = Math.Max(1, config.sqrtAreaSoftCapMeters);
            return sqrtArea / (1.0 + sqrtArea / softCap) * Math.Max(0, config.pointsPerSqrtSquareMeter);
        }

        public static long CalculateWalkPoints(double areaSqM, double squadMultiplier, double longestLegMeters,
            double flatBonuses, EconomyConfig config, int completedResetDays = int.MaxValue)
        {
            config = config ?? EconomyConfig.Default;
            double multiplier = double.IsNaN(squadMultiplier) || double.IsInfinity(squadMultiplier)
                ? 1 : Math.Max(1, Math.Min(Math.Max(1, config.maxSquadMultiplier), squadMultiplier));
            double basePoints = EvaluateBasePoints(areaSqM, longestLegMeters, config);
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
            if (!IsFirstWeekBoostActive(completedResetDays, config))
                return settlement;
            double boosted = settlement * Math.Max(1, config.firstWeekMultiplier);
            return double.IsInfinity(boosted) || boosted >= long.MaxValue
                ? long.MaxValue : (long)Math.Round(boosted, MidpointRounding.ToEven);
        }
    }
}
