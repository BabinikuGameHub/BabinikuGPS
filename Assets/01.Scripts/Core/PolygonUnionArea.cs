using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Exact pure-C# 2D polygon union area solver using vertical slab decomposition
    /// (sweep-line over vertex and edge-intersection X coordinates).
    /// </summary>
    public static class PolygonUnionArea
    {
        private readonly struct Segment
        {
            public readonly int PolyId;
            public readonly double X0;
            public readonly double Y0;
            public readonly double X1;
            public readonly double Y1;
            public readonly double MinX;
            public readonly double MaxX;
            public readonly double MinY;
            public readonly double MaxY;
            public readonly int DeltaWinding;

            public Segment(int polyId, double x0, double y0, double x1, double y1, int deltaWinding)
            {
                PolyId = polyId;
                X0 = x0;
                Y0 = y0;
                X1 = x1;
                Y1 = y1;
                MinX = x0 < x1 ? x0 : x1;
                MaxX = x0 > x1 ? x0 : x1;
                MinY = y0 < y1 ? y0 : y1;
                MaxY = y0 > y1 ? y0 : y1;
                DeltaWinding = deltaWinding;
            }

            public double EvalY(double x)
            {
                double dx = X1 - X0;
                double t = (x - X0) / dx;
                return Y0 + t * (Y1 - Y0);
            }
        }

        private readonly struct ActiveSeg
        {
            public readonly int PolyId;
            public readonly int DeltaWinding;
            public readonly double YMid;

            public ActiveSeg(int polyId, int deltaWinding, double yMid)
            {
                PolyId = polyId;
                DeltaWinding = deltaWinding;
                YMid = yMid;
            }
        }

        public static double SignedArea(double[] xy)
        {
            if (xy == null || xy.Length < 6 || (xy.Length & 1) != 0)
                return 0.0;

            double ox = xy[0];
            double oy = xy[1];
            if (!IsFinite(ox) || !IsFinite(oy))
                return 0.0;

            int n = xy.Length / 2;
            double sum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double x1 = xy[i * 2];
                double y1 = xy[i * 2 + 1];
                if (!IsFinite(x1) || !IsFinite(y1))
                    return 0.0;

                int next = (i + 1) % n;
                double x2 = xy[next * 2];
                double y2 = xy[next * 2 + 1];
                if (!IsFinite(x2) || !IsFinite(y2))
                    return 0.0;

                sum += (x1 - ox) * (y2 - oy) - (x2 - ox) * (y1 - oy);
            }

            return 0.5 * sum;
        }

        public static double Compute(IReadOnlyList<double[]> polygons)
        {
            if (polygons == null || polygons.Count == 0)
                return 0.0;

            List<int> validIndices = new List<int>(polygons.Count);
            List<int> orientations = new List<int>(polygons.Count);
            double originX = 0.0;
            double originY = 0.0;
            bool hasOrigin = false;

            for (int i = 0; i < polygons.Count; i++)
            {
                double[] poly = polygons[i];
                double area = SignedArea(poly);
                if (Math.Abs(area) <= 1e-12)
                    continue;

                if (!hasOrigin)
                {
                    originX = poly[0];
                    originY = poly[1];
                    hasOrigin = true;
                }

                validIndices.Add(i);
                orientations.Add(area > 0.0 ? 1 : -1);
            }

            int polyCount = validIndices.Count;
            if (polyCount == 0)
                return 0.0;

            if (polyCount == 1)
                return Math.Abs(SignedArea(polygons[validIndices[0]]));

            List<Segment> segments = new List<Segment>(polyCount * 4);
            List<double> rawXs = new List<double>(polyCount * 4);
            double maxCoordAbs = 1.0;

            for (int p = 0; p < polyCount; p++)
            {
                double[] poly = polygons[validIndices[p]];
                int orient = orientations[p];
                int n = poly.Length / 2;

                for (int i = 0; i < n; i++)
                {
                    int next = (i + 1) % n;
                    double x0 = poly[i * 2] - originX;
                    double y0 = poly[i * 2 + 1] - originY;
                    double x1 = poly[next * 2] - originX;
                    double y1 = poly[next * 2 + 1] - originY;

                    maxCoordAbs = Math.Max(maxCoordAbs, Math.Max(Math.Abs(x0), Math.Abs(y0)));
                    maxCoordAbs = Math.Max(maxCoordAbs, Math.Max(Math.Abs(x1), Math.Abs(y1)));

                    rawXs.Add(x0);

                    if (x0 == x1)
                        continue;

                    int deltaWinding = (x1 > x0 ? 1 : -1) * orient;
                    segments.Add(new Segment(p, x0, y0, x1, y1, deltaWinding));
                }
            }

            if (segments.Count == 0)
                return 0.0;

            double epsX = 1e-11 * maxCoordAbs;
            double epsBox = 1e-9 * maxCoordAbs;
            double epsDet = 1e-14 * maxCoordAbs * maxCoordAbs;

            // Add all segment-segment intersection X coordinates.
            for (int i = 0; i < segments.Count; i++)
            {
                Segment a = segments[i];
                for (int j = i + 1; j < segments.Count; j++)
                {
                    Segment b = segments[j];
                    if (a.MaxX + epsBox < b.MinX || b.MaxX + epsBox < a.MinX)
                        continue;
                    if (a.MaxY + epsBox < b.MinY || b.MaxY + epsBox < a.MinY)
                        continue;

                    double dxA = a.X1 - a.X0;
                    double dyA = a.Y1 - a.Y0;
                    double dxB = b.X1 - b.X0;
                    double dyB = b.Y1 - b.Y0;
                    double denom = dxA * dyB - dyA * dxB;
                    if (Math.Abs(denom) <= epsDet)
                        continue;

                    double rx = b.X0 - a.X0;
                    double ry = b.Y0 - a.Y0;
                    double t = (rx * dyB - ry * dxB) / denom;
                    double u = (rx * dyA - ry * dxA) / denom;

                    if (t >= -1e-9 && t <= 1.0 + 1e-9 && u >= -1e-9 && u <= 1.0 + 1e-9)
                    {
                        double tClamped = Math.Max(0.0, Math.Min(1.0, t));
                        rawXs.Add(a.X0 + tClamped * dxA);
                    }
                }
            }

            rawXs.Sort();

            List<double> xs = new List<double>(rawXs.Count);
            for (int i = 0; i < rawXs.Count; i++)
            {
                double x = rawXs[i];
                if (xs.Count == 0 || x - xs[xs.Count - 1] > epsX)
                    xs.Add(x);
            }

            if (xs.Count < 2)
                return 0.0;

            int[] winding = new int[polyCount];
            List<ActiveSeg> active = new List<ActiveSeg>(segments.Count);
            double totalArea = 0.0;

            for (int k = 0; k < xs.Count - 1; k++)
            {
                double xLeft = xs[k];
                double xRight = xs[k + 1];
                double width = xRight - xLeft;
                if (width <= 2.0 * epsX)
                    continue;

                double xMid = 0.5 * (xLeft + xRight);
                active.Clear();

                for (int i = 0; i < segments.Count; i++)
                {
                    Segment seg = segments[i];
                    if (seg.MinX < xMid && xMid < seg.MaxX)
                        active.Add(new ActiveSeg(seg.PolyId, seg.DeltaWinding, seg.EvalY(xMid)));
                }

                if (active.Count == 0)
                    continue;

                active.Sort((a, b) => a.YMid.CompareTo(b.YMid));

                Array.Clear(winding, 0, polyCount);
                int coveredPolys = 0;
                double prevY = active[0].YMid;

                for (int i = 0; i < active.Count; i++)
                {
                    ActiveSeg seg = active[i];
                    if (coveredPolys > 0 && seg.YMid > prevY)
                        totalArea += width * (seg.YMid - prevY);

                    prevY = seg.YMid;

                    int p = seg.PolyId;
                    bool wasInside = winding[p] != 0;
                    winding[p] += seg.DeltaWinding;
                    bool isInside = winding[p] != 0;

                    if (!wasInside && isInside)
                        coveredPolys++;
                    else if (wasInside && !isInside)
                        coveredPolys--;
                }
            }

            return totalArea;
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
