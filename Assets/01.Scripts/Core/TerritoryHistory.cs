using System;
using System.Collections.Generic;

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
        public int Score;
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

        private readonly List<TerritoryRecord> _records = new List<TerritoryRecord>();

        public IReadOnlyList<TerritoryRecord> Records => _records;
        public int Count => _records.Count;

        /// <summary>Sum of record areas. Overlaps are counted once per settlement (not a union).</summary>
        public double TotalAreaSqM
        {
            get
            {
                double total = 0.0;
                for (int i = 0; i < _records.Count; i++)
                    total += _records[i].AreaSqM;
                return total;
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
            int score)
        {
            if (!IsValidCorner(lat1, lon1) || !IsValidCorner(lat2, lon2) || !IsValidCorner(lat3, lon3))
                return false;

            double area = GeoTriangleMath.EvaluateTriangle(lat1, lon1, lat2, lon2, lat3, lon3).AreaSqM;
            if (double.IsNaN(area) || area < MinAreaSqM)
                return false;

            _records.Add(new TerritoryRecord
            {
                Lat1 = lat1, Lon1 = lon1,
                Lat2 = lat2, Lon2 = lon2,
                Lat3 = lat3, Lon3 = lon3,
                SettledOn = settledOn ?? string.Empty,
                Score = Math.Max(0, score),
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

        /// <summary>Builds a history from saved records. Null (old saves) gives an empty history; corrupt rows are dropped.</summary>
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

                TerritoryRecord copy = r.Clone();
                copy.SettledOn ??= string.Empty;
                copy.Score = Math.Max(0, copy.Score);
                if (double.IsNaN(copy.AreaSqM) || double.IsInfinity(copy.AreaSqM) || copy.AreaSqM <= 0.0)
                {
                    copy.AreaSqM = GeoTriangleMath.EvaluateTriangle(
                        copy.Lat1, copy.Lon1, copy.Lat2, copy.Lon2, copy.Lat3, copy.Lon3).AreaSqM;
                }

                if (double.IsNaN(copy.AreaSqM) || copy.AreaSqM < MinAreaSqM)
                    continue;

                history._records.Add(copy);
            }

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

        private static bool IsValidCorner(double lat, double lon)
        {
            return !double.IsNaN(lat) && !double.IsNaN(lon)
                && !double.IsInfinity(lat) && !double.IsInfinity(lon)
                && lat >= -90.0 && lat <= 90.0
                && lon >= -180.0 && lon <= 180.0;
        }
    }
}
