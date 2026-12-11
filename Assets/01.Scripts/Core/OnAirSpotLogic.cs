using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public enum OnAirSpotCategory
    {
        None = 0,
        Landmark = 1,
        Station = 2
    }

    public readonly struct OnAirSpotCandidate
    {
        public readonly string SpotId;
        public readonly string Name;
        public readonly double Latitude;
        public readonly double Longitude;
        public readonly OnAirSpotCategory Category;

        public int BonusP => OnAirSpotLogic.GetBonusP(Category);

        public OnAirSpotCandidate(
            string spotId,
            string name,
            double latitude,
            double longitude,
            OnAirSpotCategory category)
        {
            SpotId = spotId ?? string.Empty;
            Name = name ?? string.Empty;
            Latitude = latitude;
            Longitude = longitude;
            Category = category;
        }
    }

    /// <summary>
    /// Pure C# rules for procedural On-Air Spots derived from Mapbox vector POI / transit labels:
    /// ~100m grid deduplication, deterministic spot IDs, 35m pin snap lookup, and daily bonus steps.
    /// </summary>
    public static class OnAirSpotLogic
    {
        public const double DefaultSnapRadiusMeters = 35.0;
        public const int LandmarkBonusP = 800;
        public const int StationBonusP = 1500;
        public const double GridLatStepDeg = 0.0009;
        public const double GridLonStepDeg = 0.0011;

        public static int GetBonusP(OnAirSpotCategory category)
            => GetBonusP(category, EconomyConfig.Default);

        public static int GetBonusP(OnAirSpotCategory category, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            switch (category)
            {
                case OnAirSpotCategory.Landmark: return config.landmarkSpotBonusP;
                case OnAirSpotCategory.Station: return config.stationSpotBonusP;
                default:
                    return 0;
            }
        }

        public static string GetCategoryDisplayName(OnAirSpotCategory category)
        {
            switch (category)
            {
                case OnAirSpotCategory.Station:
                    return "방송 역 스팟";
                case OnAirSpotCategory.Landmark:
                    return "방송 명소 스팟";
                default:
                    return "스팟 없음";
            }
        }

        public static (long LatCell, long LonCell) ComputeGridCell(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || double.IsInfinity(latitude) ||
                double.IsNaN(longitude) || double.IsInfinity(longitude))
            {
                return (0L, 0L);
            }

            long latCell = (long)Math.Floor(latitude / GridLatStepDeg);
            long lonCell = (long)Math.Floor(longitude / GridLonStepDeg);
            return (latCell, lonCell);
        }

        public static string BuildSpotId(
            OnAirSpotCategory category,
            string name,
            double latitude,
            double longitude)
        {
            (long latCell, long lonCell) = ComputeGridCell(latitude, longitude);
            string normalizedName = string.IsNullOrWhiteSpace(name)
                ? "spot"
                : name.Trim().ToLowerInvariant();
            string payload = $"{(int)category}|{latCell}|{lonCell}|{normalizedName}";

            // Deterministic FNV-1a 64-bit hash (String.GetHashCode is randomized per process).
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < payload.Length; i++)
            {
                hash ^= payload[i];
                hash *= 1099511628211UL;
            }

            return $"{(int)category}_{latCell}_{lonCell}_{hash:x16}";
        }

        public static List<OnAirSpotCandidate> DeduplicateCandidates(IEnumerable<OnAirSpotCandidate> rawCandidates)
        {
            List<OnAirSpotCandidate> result = new List<OnAirSpotCandidate>();
            if (rawCandidates == null)
                return result;

            Dictionary<(long, long), OnAirSpotCandidate> byCell = new Dictionary<(long, long), OnAirSpotCandidate>();
            foreach (OnAirSpotCandidate candidate in rawCandidates)
            {
                if (candidate.Category == OnAirSpotCategory.None)
                    continue;

                if (double.IsNaN(candidate.Latitude) || double.IsInfinity(candidate.Latitude) ||
                    double.IsNaN(candidate.Longitude) || double.IsInfinity(candidate.Longitude))
                {
                    continue;
                }

                string spotId = string.IsNullOrEmpty(candidate.SpotId)
                    ? BuildSpotId(candidate.Category, candidate.Name, candidate.Latitude, candidate.Longitude)
                    : candidate.SpotId;

                OnAirSpotCandidate normalized = new OnAirSpotCandidate(
                    spotId,
                    candidate.Name,
                    candidate.Latitude,
                    candidate.Longitude,
                    candidate.Category);

                (long, long) cell = ComputeGridCell(normalized.Latitude, normalized.Longitude);
                if (!byCell.TryGetValue(cell, out OnAirSpotCandidate existing) ||
                    IsHigherPriority(normalized, existing))
                {
                    byCell[cell] = normalized;
                }
            }

            foreach (KeyValuePair<(long, long), OnAirSpotCandidate> kv in byCell)
                result.Add(kv.Value);

            result.Sort((a, b) => string.CompareOrdinal(a.SpotId, b.SpotId));
            return result;
        }

        private static bool IsHigherPriority(OnAirSpotCandidate candidate, OnAirSpotCandidate existing)
        {
            if (candidate.Category != existing.Category)
                return (int)candidate.Category > (int)existing.Category;

            bool candNamed = !string.IsNullOrWhiteSpace(candidate.Name);
            bool existNamed = !string.IsNullOrWhiteSpace(existing.Name);
            if (candNamed != existNamed)
                return candNamed;

            return string.CompareOrdinal(candidate.SpotId, existing.SpotId) < 0;
        }

        public static bool TryFindSnapSpot(
            double latitude,
            double longitude,
            IReadOnlyList<OnAirSpotCandidate> spots,
            ISet<string> claimedTodayIds,
            ISet<string> reservedPinSpotIds,
            double maxSnapRadiusMeters,
            out OnAirSpotCandidate matchedSpot,
            out double distanceMeters)
        {
            matchedSpot = default;
            distanceMeters = double.PositiveInfinity;

            if (spots == null || spots.Count == 0 || maxSnapRadiusMeters <= 0.0)
                return false;

            if (double.IsNaN(latitude) || double.IsInfinity(latitude) ||
                double.IsNaN(longitude) || double.IsInfinity(longitude))
            {
                return false;
            }

            bool found = false;
            double bestDistance = double.PositiveInfinity;
            OnAirSpotCandidate bestSpot = default;

            for (int i = 0; i < spots.Count; i++)
            {
                OnAirSpotCandidate spot = spots[i];
                if (spot.Category == OnAirSpotCategory.None || string.IsNullOrEmpty(spot.SpotId))
                    continue;

                if (claimedTodayIds != null && claimedTodayIds.Contains(spot.SpotId))
                    continue;

                if (reservedPinSpotIds != null && reservedPinSpotIds.Contains(spot.SpotId))
                    continue;

                double dist = GeoTriangleMath.HaversineMeters(
                    latitude,
                    longitude,
                    spot.Latitude,
                    spot.Longitude);

                if (dist <= maxSnapRadiusMeters)
                {
                    if (!found ||
                        dist < bestDistance - 1e-6 ||
                        (Math.Abs(dist - bestDistance) <= 1e-6 && (int)spot.Category > (int)bestSpot.Category))
                    {
                        found = true;
                        bestDistance = dist;
                        bestSpot = spot;
                    }
                }
            }

            if (!found)
                return false;

            matchedSpot = bestSpot;
            distanceMeters = bestDistance;
            return true;
        }

        public static PinAbilityStep CreateSpotBonusStep(OnAirSpotCategory category)
        {
            int bonus = GetBonusP(category);
            if (bonus <= 0)
                return default;

            double bonusDouble = bonus;
            return new PinAbilityStep(p => p + bonusDouble, null, false);
        }
    }
}
