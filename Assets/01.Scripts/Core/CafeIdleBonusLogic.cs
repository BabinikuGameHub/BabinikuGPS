using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public readonly struct CafeRosterEntry
    {
        public readonly int Level;
        public readonly int OwnedCount;

        public CafeRosterEntry(int level, int ownedCount)
        {
            Level = level;
            OwnedCount = ownedCount;
        }
    }

    public readonly struct CafeIdleStatus
    {
        public readonly int HourlyRate;
        public readonly int PendingPoints;
        public readonly double ElapsedHours;
        public readonly bool IsCapped;
        public readonly bool CanClaim;

        public CafeIdleStatus(
            int hourlyRate,
            int pendingPoints,
            double elapsedHours,
            bool isCapped,
            bool canClaim)
        {
            HourlyRate = hourlyRate;
            PendingPoints = pendingPoints;
            ElapsedHours = elapsedHours;
            IsCapped = isCapped;
            CanClaim = canClaim;
        }
    }

    /// <summary>
    /// Pure C# rules for the Cafe idle tip jar bonus (12h accumulation cap, min claim threshold 10 P).
    /// </summary>
    public static class CafeIdleBonusLogic
    {
        public const double MaxAccumulationHours = 12.0;
        public const int MinClaimablePoints = 10;
        public const int ExtraCopyRatePerHour = 5;
        public const int MaxCountedExtraCopies = 30;

        public static int GetBaseHourlyRateForLevel(int level)
        {
            switch (level)
            {
                case 1:
                    return 30;
                case 2:
                    return 90;
                case 3:
                    return 200;
                default:
                    return 0;
            }
        }

        public static int ComputeHourlyRate(IReadOnlyList<CafeRosterEntry> roster)
        {
            if (roster == null || roster.Count == 0)
                return 0;

            long totalRate = 0;
            int countedExtraCopies = 0;

            for (int i = 0; i < roster.Count; i++)
            {
                CafeRosterEntry entry = roster[i];
                if (entry.OwnedCount <= 0)
                    continue;

                int baseRate = GetBaseHourlyRateForLevel(entry.Level);
                if (baseRate <= 0)
                    continue;

                totalRate += baseRate;

                int extra = entry.OwnedCount - 1;
                if (extra > 0 && countedExtraCopies < MaxCountedExtraCopies)
                {
                    int usable = Math.Min(extra, MaxCountedExtraCopies - countedExtraCopies);
                    totalRate += (long)usable * ExtraCopyRatePerHour;
                    countedExtraCopies += usable;
                }
            }

            if (totalRate <= 0)
                return 0;

            return totalRate >= int.MaxValue ? int.MaxValue : (int)totalRate;
        }

        public static CafeIdleStatus Evaluate(
            long lastClaimUtcTicks,
            long nowUtcTicks,
            int hourlyRate)
        {
            int safeRate = Math.Max(0, hourlyRate);
            if (safeRate == 0 || lastClaimUtcTicks <= 0 || nowUtcTicks <= lastClaimUtcTicks)
            {
                return new CafeIdleStatus(safeRate, 0, 0.0, false, false);
            }

            double rawHours = TimeSpan.FromTicks(nowUtcTicks - lastClaimUtcTicks).TotalHours;
            if (double.IsNaN(rawHours) || double.IsInfinity(rawHours) || rawHours <= 0.0)
            {
                return new CafeIdleStatus(safeRate, 0, 0.0, false, false);
            }

            bool isCapped = rawHours >= MaxAccumulationHours;
            double clampedHours = Math.Min(MaxAccumulationHours, rawHours);
            double rawPoints = Math.Floor(safeRate * clampedHours + 1e-9);
            int pending = rawPoints >= int.MaxValue
                ? int.MaxValue
                : Math.Max(0, (int)rawPoints);

            bool canClaim = pending >= MinClaimablePoints;
            return new CafeIdleStatus(safeRate, pending, clampedHours, isCapped, canClaim);
        }
    }
}
