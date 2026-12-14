using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Exact pure-C# 2D polygon union area solver using vertical slab decomposition
    /// (sweep-line over vertex and edge-intersection X coordinates).
    /// <para>
    /// Contract: accepts <b>simple</b> 2D polygons (CCW or CW, non-self-intersecting) as flat
    /// <c>[x0, y0, x1, y1, ...]</c> arrays. Duplicate consecutive vertices and collinear edges are
    /// supported. Self-intersecting polygons (such as bow-ties) are outside the contract; shapes
    /// whose signed area cancels to zero return <c>0</c>.
    /// </para>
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
            public readonly double Dx;
            public readonly double Dy;
            public readonly double Slope;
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
                Dx = x1 - x0;
                Dy = y1 - y0;
                Slope = Dy / Dx;
                MinX = x0 < x1 ? x0 : x1;
                MaxX = x0 > x1 ? x0 : x1;
                MinY = y0 < y1 ? y0 : y1;
                MaxY = y0 > y1 ? y0 : y1;
                DeltaWinding = deltaWinding;
            }

            public double EvalY(double x)
            {
                return Y0 + (x - X0) * Slope;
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

        /// <summary>
        /// Computes the exact 2D union area of simple polygons. Null, degenerate, non-finite, or
        /// zero-signed-area polygons are ignored without throwing.
        /// </summary>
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

            // Sort segments by MinX for sweep-and-prune intersection discovery and sweep-line slab evaluation.
            segments.Sort((a, b) => a.MinX.CompareTo(b.MinX));

            double epsBox = 1e-11 * maxCoordAbs;

            // Add segment-segment intersection X coordinates using X-sorted sweep-and-prune
            // and scale-invariant determinant tolerance (relative to segment lengths, not component extent).
            for (int i = 0; i < segments.Count; i++)
            {
                Segment a = segments[i];
                double aMaxXLimit = a.MaxX + epsBox;
                double scaleA = Math.Abs(a.Dx) + Math.Abs(a.Dy);

                for (int j = i + 1; j < segments.Count; j++)
                {
                    Segment b = segments[j];
                    if (b.MinX > aMaxXLimit)
                        break;
                    if (a.MaxY + epsBox < b.MinY || b.MaxY + epsBox < a.MinY)
                        continue;

                    double denom = a.Dx * b.Dy - a.Dy * b.Dx;
                    double scaleB = Math.Abs(b.Dx) + Math.Abs(b.Dy);
                    double epsDet = 1e-12 * scaleA * scaleB;
                    if (Math.Abs(denom) <= epsDet)
                        continue;

                    double rx = b.X0 - a.X0;
                    double ry = b.Y0 - a.Y0;
                    double t = (rx * b.Dy - ry * b.Dx) / denom;
                    double u = (rx * a.Dy - ry * a.Dx) / denom;

                    if (t >= -1e-9 && t <= 1.0 + 1e-9 && u >= -1e-9 && u <= 1.0 + 1e-9)
                    {
                        double tClamped = Math.Max(0.0, Math.Min(1.0, t));
                        rawXs.Add(a.X0 + tClamped * a.Dx);
                    }
                }
            }

            rawXs.Sort();

            // Deduplicate X coordinates using local scale so ULP-level jitter is merged without
            // collapsing narrow valid geometry near the origin when other geometry is far away.
            List<double> xs = new List<double>(rawXs.Count);
            for (int i = 0; i < rawXs.Count; i++)
            {
                double x = rawXs[i];
                if (xs.Count == 0)
                {
                    xs.Add(x);
                }
                else
                {
                    double prevX = xs[xs.Count - 1];
                    double localScale = Math.Max(1.0, Math.Max(Math.Abs(prevX), Math.Abs(x)));
                    if (x - prevX > 1e-13 * localScale)
                        xs.Add(x);
                }
            }

            if (xs.Count < 2)
                return 0.0;

            int[] winding = new int[polyCount];
            List<int> activeIndices = new List<int>(64);
            List<ActiveSeg> active = new List<ActiveSeg>(64);
            int segCursor = 0;
            double totalArea = 0.0;

            for (int k = 0; k < xs.Count - 1; k++)
            {
                double xLeft = xs[k];
                double xRight = xs[k + 1];
                double width = xRight - xLeft;
                double xMid = 0.5 * (xLeft + xRight);
                if (width <= 0.0 || xMid <= xLeft || xMid >= xRight)
                    continue;

                while (segCursor < segments.Count && segments[segCursor].MinX < xMid)
                {
                    if (xMid < segments[segCursor].MaxX)
                        activeIndices.Add(segCursor);
                    segCursor++;
                }

                active.Clear();
                int write = 0;
                for (int i = 0; i < activeIndices.Count; i++)
                {
                    int idx = activeIndices[i];
                    Segment seg = segments[idx];
                    if (seg.MaxX <= xMid)
                        continue;

                    activeIndices[write++] = idx;
                    active.Add(new ActiveSeg(seg.PolyId, seg.DeltaWinding, seg.EvalY(xMid)));
                }
                if (write < activeIndices.Count)
                    activeIndices.RemoveRange(write, activeIndices.Count - write);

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
