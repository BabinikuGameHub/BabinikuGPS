using System;

namespace BabinikuGPS.Core
{
    public enum SliverWarningReason
    {
        None = 0,
        TooSmallArea = 1,
        TooNarrowSliver = 2
    }

    public readonly struct TriangleMetrics
    {
        public readonly double SideAB;
        public readonly double SideBC;
        public readonly double SideCA;
        public readonly double PerimeterMeters;
        public readonly double AreaSqM;
        public readonly double MinAltitudeMeters;
        public readonly SliverWarningReason SliverReason;

        public bool IsSliver => SliverReason != SliverWarningReason.None;

        public TriangleMetrics(
            double sideAB,
            double sideBC,
            double sideCA,
            double areaSqM,
            double minAltitudeMeters,
            SliverWarningReason sliverReason)
        {
            SideAB = sideAB;
            SideBC = sideBC;
            SideCA = sideCA;
            PerimeterMeters = sideAB + sideBC + sideCA;
            AreaSqM = areaSqM;
            MinAltitudeMeters = minAltitudeMeters;
            SliverReason = sliverReason;
        }
    }

    /// <summary>
    /// Pure C# geodesic distance, Heron triangle area, and degenerate-sliver detector.
    /// </summary>
    public static class GeoTriangleMath
    {
        public const double EarthRadiusMeters = 6371000.0;
        public const double MinPinSpacingMeters = 5.0;
        public const double DefaultMinAreaSqM = 25.0;
        public const double DefaultMinAltitudeMeters = 3.0;

        public static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
        {
            double dLat = DegToRad(lat2 - lat1);
            double dLon = DegToRad(lon2 - lon1);
            double a = Math.Sin(dLat * 0.5) * Math.Sin(dLat * 0.5) +
                       Math.Cos(DegToRad(lat1)) * Math.Cos(DegToRad(lat2)) *
                       Math.Sin(dLon * 0.5) * Math.Sin(dLon * 0.5);
            a = Math.Max(0.0, Math.Min(1.0, a));
            double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
            return EarthRadiusMeters * c;
        }

        public static double FlatTriangleAreaSqM(double a, double b, double c)
        {
            double s = (a + b + c) * 0.5;
            double radicand = s * (s - a) * (s - b) * (s - c);
            return Math.Sqrt(Math.Max(0.0, radicand));
        }

        public static TriangleMetrics EvaluateTriangle(
            double lat1,
            double lon1,
            double lat2,
            double lon2,
            double lat3,
            double lon3,
            double minAreaSqM = DefaultMinAreaSqM,
            double minAltitudeMeters = DefaultMinAltitudeMeters)
        {
            double ab = HaversineMeters(lat1, lon1, lat2, lon2);
            double bc = HaversineMeters(lat2, lon2, lat3, lon3);
            double ca = HaversineMeters(lat3, lon3, lat1, lon1);
            double area = FlatTriangleAreaSqM(ab, bc, ca);

            double maxSide = Math.Max(ab, Math.Max(bc, ca));
            double minAltitude = maxSide > 1e-9 ? (2.0 * area) / maxSide : 0.0;

            SliverWarningReason reason = SliverWarningReason.None;
            if (area < minAreaSqM)
            {
                reason = SliverWarningReason.TooSmallArea;
            }
            else if (minAltitude < minAltitudeMeters)
            {
                reason = SliverWarningReason.TooNarrowSliver;
            }

            return new TriangleMetrics(ab, bc, ca, area, minAltitude, reason);
        }

        private static double DegToRad(double degrees)
        {
            return degrees * Math.PI / 180.0;
        }
    }
}
