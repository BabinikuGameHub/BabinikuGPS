using System;
using System.Collections.Generic;
using System.Globalization;

namespace BabinikuGPS.Core
{
    /// <summary>One settled triangle: 3 lat/lon corners, the day it was settled and its score.</summary>
    [Serializable]
    public class TerritoryRecord
    {
        public double Lat1;
        public double Lon1;
        public double Lat2;
        public double Lon2;
        public double Lat3;
        public double Lon3;
        public string SettledOn = string.Empty; // yyyy-MM-dd (local date of the settlement)
        public long Score;
        public double AreaSqM;

        public TerritoryRecord Clone()
        {
            return (TerritoryRecord)MemberwiseClone();
        }
    }

    /// <summary>
    /// Every triangle the player has ever settled (M7 territory history). Pure C#: the save layer stores
    /// <see cref="ToSaveData"/> and rebuilds with <see cref="FromSaveData"/>.
    /// </summary>
    public class TerritoryHistory
    {
        /// <summary>PlayerData version that introduced the territories list.</summary>
        public const int SaveVersion = 5;

        private const double MinAreaSqM = 1.0;
        private const double BboxDegEps = 1e-9;

        private readonly List<TerritoryRecord> _records = new List<TerritoryRecord>();
        private bool _totalAreaDirty = true;
        private double _cachedTotalAreaSqM;

        public IReadOnlyList<TerritoryRecord> Records => _records;
        public int Count => _records.Count;

        /// <summary>Overlap-free union area (m^2) of all settled territories.</summary>
        public double TotalAreaSqM
        {
            get
            {
                if (_totalAreaDirty)
                {
                    _cachedTotalAreaSqM = ComputeUnionAreaSqM();
                    _totalAreaDirty = false;
                }
                return _cachedTotalAreaSqM;
            }
        }

        public double TotalAreaKm2 => TotalAreaSqM / 1_000_000.0;

        public static bool NeedsUpgrade(int saveVersion)
        {
            return saveVersion < SaveVersion;
        }

        public bool Add(
            double lat1, double lon1,
            double lat2, double lon2,
            double lat3, double lon3,
            string settledOn,
            long score)
        {
            if (!IsValidCorner(lat1, lon1) || !IsValidCorner(lat2, lon2) || !IsValidCorner(lat3, lon3))
                return false;
            if (!HasDistinctCorners(lat1, lon1, lat2, lon2, lat3, lon3))
                return false;

            double area = GeoTriangleMath.EvaluateTriangle(lat1, lon1, lat2, lon2, lat3, lon3).AreaSqM;
            if (double.IsNaN(area) || double.IsInfinity(area) || area < 0.0)
                return false;

            if (!_totalAreaDirty)
            {
                double newMinLat = Math.Min(lat1, Math.Min(lat2, lat3));
                double newMaxLat = Math.Max(lat1, Math.Max(lat2, lat3));
                double newMinLon = Math.Min(lon1, Math.Min(lon2, lon3));
                double newMaxLon = Math.Max(lon1, Math.Max(lon2, lon3));

                bool overlapsAny = false;
                for (int i = 0; i < _records.Count; i++)
                {
                    TerritoryRecord r = _records[i];
                    double rMinLat = Math.Min(r.Lat1, Math.Min(r.Lat2, r.Lat3));
                    double rMaxLat = Math.Max(r.Lat1, Math.Max(r.Lat2, r.Lat3));
                    double rMinLon = Math.Min(r.Lon1, Math.Min(r.Lon2, r.Lon3));
                    double rMaxLon = Math.Max(r.Lon1, Math.Max(r.Lon2, r.Lon3));

                    if (newMinLat <= rMaxLat + BboxDegEps && rMinLat <= newMaxLat + BboxDegEps &&
                        newMinLon <= rMaxLon + BboxDegEps && rMinLon <= newMaxLon + BboxDegEps)
                    {
                        overlapsAny = true;
                        break;
                    }
                }

                if (!overlapsAny)
                    _cachedTotalAreaSqM += area;
                else
                    _totalAreaDirty = true;
            }

            _records.Add(new TerritoryRecord
            {
                Lat1 = lat1, Lon1 = lon1,
                Lat2 = lat2, Lon2 = lon2,
                Lat3 = lat3, Lon3 = lon3,
                SettledOn = settledOn ?? string.Empty,
                Score = Math.Max(0L, score),
                AreaSqM = area
            });
            return true;
        }

        public List<TerritoryRecord> ToSaveData()
        {
            List<TerritoryRecord> copy = new List<TerritoryRecord>(_records.Count);
            for (int i = 0; i < _records.Count; i++)
                copy.Add(_records[i].Clone());
            return copy;
        }

        /// <summary>
        /// Builds a history from saved records. Null (old saves) gives an empty history; corrupt rows
        /// (including rows with degenerate corners, as SaveVersion 5 always stored corners) are dropped.
        /// </summary>
        public static TerritoryHistory FromSaveData(IEnumerable<TerritoryRecord> saved)
        {
            TerritoryHistory history = new TerritoryHistory();
            if (saved == null)
                return history;

            foreach (TerritoryRecord r in saved)
            {
                if (r == null)
                    continue;
                if (!IsValidCorner(r.Lat1, r.Lon1) || !IsValidCorner(r.Lat2, r.Lon2) || !IsValidCorner(r.Lat3, r.Lon3))
                    continue;
                if (!HasDistinctCorners(r.Lat1, r.Lon1, r.Lat2, r.Lon2, r.Lat3, r.Lon3))
                    continue;

                double geomArea = GeoTriangleMath.EvaluateTriangle(r.Lat1, r.Lon1, r.Lat2, r.Lon2, r.Lat3, r.Lon3).AreaSqM;
                if (double.IsNaN(geomArea) || double.IsInfinity(geomArea) || geomArea < 0.0)
                    continue;

                TerritoryRecord copy = r.Clone();
                copy.SettledOn ??= string.Empty;
                copy.Score = Math.Max(0L, copy.Score);
                if (double.IsNaN(copy.AreaSqM) || double.IsInfinity(copy.AreaSqM) || copy.AreaSqM < 0.0 ||
                    (copy.AreaSqM == 0.0 && geomArea > 0.0))
                    copy.AreaSqM = geomArea;

                history._records.Add(copy);
            }

            history._totalAreaDirty = true;
            return history;
        }

        /// <summary>Centroid and the larger of the lat/lon spans (degrees) of a record.</summary>
        public static void GetFootprint(TerritoryRecord r, out double centerLat, out double centerLon, out double extentDegrees)
        {
            centerLat = (r.Lat1 + r.Lat2 + r.Lat3) / 3.0;
            centerLon = (r.Lon1 + r.Lon2 + r.Lon3) / 3.0;

            double latSpan = Math.Max(r.Lat1, Math.Max(r.Lat2, r.Lat3)) - Math.Min(r.Lat1, Math.Min(r.Lat2, r.Lat3));
            double lonSpan = Math.Max(r.Lon1, Math.Max(r.Lon2, r.Lon3)) - Math.Min(r.Lon1, Math.Min(r.Lon2, r.Lon3));
            extentDegrees = Math.Max(latSpan, lonSpan);
        }

        /// <summary>True when the triangle spans less than <paramref name="minScreenFraction"/> of the camera distance, so a dot is drawn instead.</summary>
        public static bool ShouldDrawAsDot(double extentWorldUnits, double cameraDistance, double minScreenFraction)
        {
            if (cameraDistance <= 0.0)
                return false;
            return extentWorldUnits / cameraDistance < minScreenFraction;
        }

        /// <summary>Formats a local timestamp into its game-day date string aligned to the 04:00 daily reset boundary.</summary>
        public static string FormatGameDayDate(DateTime localTime)
        {
            return DailyResetSchedule.GetLatestResetBoundary(localTime).Date
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>Returns distinct settled game-day dates ("yyyy-MM-dd") from this history.</summary>
        public List<string> GetSettledGameDayDates()
        {
            return ExtractSettledGameDayDates(_records);
        }

        /// <summary>
        /// Extracts distinct "yyyy-MM-dd" game-day date strings from territory records.
        /// Date-only "yyyy-MM-dd" values are kept as game-day dates; full timestamps are aligned via <see cref="DailyResetSchedule.GetLatestResetBoundary"/>.
        /// </summary>
        public static List<string> ExtractSettledGameDayDates(IReadOnlyList<TerritoryRecord> records)
        {
            List<string> result = new List<string>();
            if (records == null || records.Count == 0)
                return result;

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < records.Count; i++)
            {
                TerritoryRecord record = records[i];
                if (record == null || string.IsNullOrWhiteSpace(record.SettledOn))
                    continue;

                string raw = record.SettledOn.Trim();
                string normalized;
                if (DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dateOnly))
                {
                    normalized = dateOnly.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
                else if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime timestamp))
                {
                    normalized = FormatGameDayDate(timestamp);
                }
                else
                {
                    continue;
                }

                if (seen.Add(normalized))
                    result.Add(normalized);
            }

            return result;
        }

        private double ComputeUnionAreaSqM()
        {
            int n = _records.Count;
            if (n == 0)
                return 0.0;
            if (n == 1)
                return _records[0].AreaSqM;

            double[] minLat = new double[n];
            double[] maxLat = new double[n];
            double[] minLon = new double[n];
            double[] maxLon = new double[n];

            for (int i = 0; i < n; i++)
            {
                TerritoryRecord r = _records[i];
                minLat[i] = Math.Min(r.Lat1, Math.Min(r.Lat2, r.Lat3));
                maxLat[i] = Math.Max(r.Lat1, Math.Max(r.Lat2, r.Lat3));
                minLon[i] = Math.Min(r.Lon1, Math.Min(r.Lon2, r.Lon3));
                maxLon[i] = Math.Max(r.Lon1, Math.Max(r.Lon2, r.Lon3));
            }

            const double degToRad = Math.PI / 180.0;
            const double metersPerDegLat = GeoTriangleMath.EarthRadiusMeters * degToRad;

            // Sort indices by minLat so connected-component discovery can prune once minLat exceeds maxLat.
            int[] sortedByMinLat = new int[n];
            for (int i = 0; i < n; i++)
                sortedByMinLat[i] = i;
            Array.Sort(sortedByMinLat, (a, b) => minLat[a].CompareTo(minLat[b]));

            bool[] visited = new bool[n];
            List<int> component = new List<int>();
            Queue<int> queue = new Queue<int>();
            double total = 0.0;

            for (int s = 0; s < n; s++)
            {
                int start = sortedByMinLat[s];
                if (visited[start])
                    continue;

                visited[start] = true;
                component.Clear();
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    component.Add(cur);
                    double curMaxLatLimit = maxLat[cur] + BboxDegEps;

                    for (int k = 0; k < n; k++)
                    {
                        int j = sortedByMinLat[k];
                        if (minLat[j] > curMaxLatLimit)
                            break;
                        if (visited[j])
                            continue;
                        if (minLat[cur] <= maxLat[j] + BboxDegEps &&
                            minLon[cur] <= maxLon[j] + BboxDegEps && minLon[j] <= maxLon[cur] + BboxDegEps)
                        {
                            visited[j] = true;
                            queue.Enqueue(j);
                        }
                    }
                }

                if (component.Count == 1)
                {
                    total += _records[component[0]].AreaSqM;
                    continue;
                }

                double sumLat = 0.0;
                double sumLon = 0.0;
                for (int c = 0; c < component.Count; c++)
                {
                    TerritoryRecord r = _records[component[c]];
                    sumLat += r.Lat1 + r.Lat2 + r.Lat3;
                    sumLon += r.Lon1 + r.Lon2 + r.Lon3;
                }

                double invVerts = 1.0 / (component.Count * 3.0);
                double refLat = sumLat * invVerts;
                double refLon = sumLon * invVerts;
                double metersPerDegLon = metersPerDegLat * Math.Cos(refLat * degToRad);

                List<double[]> polys = new List<double[]>(component.Count);
                for (int c = 0; c < component.Count; c++)
                {
                    TerritoryRecord r = _records[component[c]];
                    polys.Add(new[]
                    {
                        (r.Lon1 - refLon) * metersPerDegLon, (r.Lat1 - refLat) * metersPerDegLat,
                        (r.Lon2 - refLon) * metersPerDegLon, (r.Lat2 - refLat) * metersPerDegLat,
                        (r.Lon3 - refLon) * metersPerDegLon, (r.Lat3 - refLat) * metersPerDegLat
                    });
                }

                total += PolygonUnionArea.Compute(polys);
            }

            return total;
        }

        private static bool IsValidCorner(double lat, double lon)
        {
            return !double.IsNaN(lat) && !double.IsNaN(lon)
                && !double.IsInfinity(lat) && !double.IsInfinity(lon)
                && lat >= -90.0 && lat <= 90.0
                && lon >= -180.0 && lon <= 180.0;
        }

        private static bool HasDistinctCorners(double lat1, double lon1, double lat2, double lon2, double lat3, double lon3)
        {
            bool same12 = lat1 == lat2 && lon1 == lon2;
            bool same23 = lat2 == lat3 && lon2 == lon3;
            bool same31 = lat3 == lat1 && lon3 == lon1;
            return !same12 && !same23 && !same31;
        }
    }
}
