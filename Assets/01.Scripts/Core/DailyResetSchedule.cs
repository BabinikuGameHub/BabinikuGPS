using System;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Computes daily 4:00 AM reset boundaries and countdowns in local time.
    /// </summary>
    public static class DailyResetSchedule
    {
        public const int DefaultResetHour = 4;

        public static DateTime GetLatestResetBoundary(DateTime now, int resetHour = DefaultResetHour)
        {
            DateTime todayReset = now.Date.AddHours(resetHour);
            return now >= todayReset ? todayReset : todayReset.AddDays(-1);
        }

        public static DateTime GetNextResetBoundary(DateTime now, int resetHour = DefaultResetHour)
        {
            DateTime todayReset = now.Date.AddHours(resetHour);
            return now < todayReset ? todayReset : todayReset.AddDays(1);
        }

        public static bool IsResetDue(DateTime lastResetTime, DateTime now, int resetHour = DefaultResetHour)
        {
            DateTime latestBoundary = GetLatestResetBoundary(now, resetHour);
            return lastResetTime < latestBoundary;
        }

        public static TimeSpan TimeUntilNextReset(DateTime now, int resetHour = DefaultResetHour)
        {
            TimeSpan remaining = GetNextResetBoundary(now, resetHour) - now;
            return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
        }
    }
}
