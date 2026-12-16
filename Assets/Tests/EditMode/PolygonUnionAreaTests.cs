using System.Collections.Generic;
using System.Diagnostics;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class PolygonUnionAreaTests
    {
        private const double Tol = 1e-9;
        private const int WarmupRuns = 2;
        private const int MeasuredRuns = 9;

        private static double[] Rect(double x0, double y0, double x1, double y1)
        {
            return new[] { x0, y0, x1, y0, x1, y1, x0, y1 };
        }

        private static double[] Reverse(double[] xy)
        {
            int n = xy.Length / 2;
            double[] r = new double[xy.Length];
            for (int i = 0; i < n; i++)
            {
                r[i * 2] = xy[(n - 1 - i) * 2];
                r[i * 2 + 1] = xy[(n - 1 - i) * 2 + 1];
            }
            return r;
        }

        private static double Union(params double[][] polys)
        {
            return PolygonUnionArea.Compute(new List<double[]>(polys));
        }

        [Test]
        public void SignedArea_CcwPositive_CwNegative()
        {
            double[] sq = Rect(0, 0, 2, 3);
            Assert.AreEqual(6.0, PolygonUnionArea.SignedArea(sq), Tol);
            Assert.AreEqual(-6.0, PolygonUnionArea.SignedArea(Reverse(sq)), Tol);
        }

        [Test]
        public void Disjoint_SumsAreas()
        {
            Assert.AreEqual(4.0 + 9.0, Union(Rect(0, 0, 2, 2), Rect(10, 10, 13, 13)), Tol);
        }

        [Test]
        public void Identical_CountsOnce()
        {
            Assert.AreEqual(4.0, Union(Rect(0, 0, 2, 2), Rect(0, 0, 2, 2)), Tol);
            Assert.AreEqual(4.0, Union(Rect(0, 0, 2, 2), Rect(0, 0, 2, 2), Rect(0, 0, 2, 2)), Tol);
        }

        [Test]
        public void PartialOverlap_ExactAnalyticalArea()
        {
            // 4 + 4 - 1 (overlap is [1,2]x[1,2])
            Assert.AreEqual(7.0, Union(Rect(0, 0, 2, 2), Rect(1, 1, 3, 3)), Tol);
        }

        [Test]
        public void Nested_InnerIgnored()
        {
            Assert.AreEqual(100.0, Union(Rect(0, 0, 10, 10), Rect(2, 2, 4, 4)), Tol);
            Assert.AreEqual(100.0, Union(Rect(2, 2, 4, 4), Rect(0, 0, 10, 10)), Tol);
        }

        [Test]
        public void ThreeWayMutualOverlap_InclusionExclusion()
        {
            // A=[0,4]x[0,4] B=[2,6]x[0,4] C=[1,5]x[2,6]
            // |A|=|B|=|C|=16; A&B=2*4=8; A&C=3*2=6; B&C=3*2=6; A&B&C=[2,4]x[2,4]=4
            Assert.AreEqual(48.0 - 8.0 - 6.0 - 6.0 + 4.0, Union(Rect(0, 0, 4, 4), Rect(2, 0, 6, 4), Rect(1, 2, 5, 6)), Tol);
        }

        [Test]
        public void ThreeTrianglesMutualOverlap_Analytical()
        {
            double[] a = { 0, 0, 6, 0, 0, 6 };
            double[] b = { 0, 0, 6, 0, 6, 6 };
            // a: x+y<=6, x,y>=0 ; b: 0<=y<=x<=6. Overlap = triangle (0,0),(6,0),(3,3) area 9. Union = 18+18-9
            Assert.AreEqual(27.0, Union(a, b), Tol);
        }

        [Test]
        public void ConcaveL_OverlappedByRectFillingNotch()
        {
            // L: 3x3 square minus the [1,3]x[1,3] notch = area 5
            double[] l = { 0, 0, 3, 0, 3, 1, 1, 1, 1, 3, 0, 3 };
            Assert.AreEqual(5.0, Union(l), Tol);
            // rect in the notch touching the L along edges: no overlap -> 5 + 4
            Assert.AreEqual(9.0, Union(l, Rect(1, 1, 3, 3)), Tol);
            // rect sticking half into the L: [0.5,2]x[0.5,2] overlaps L in [0.5,1]x[0.5,1] + [1,2]x[0.5,1] + [0.5,1]x[1,2]
            double overlap = 0.25 + 0.5 + 0.5;
            Assert.AreEqual(5.0 + 2.25 - overlap, Union(l, Rect(0.5, 0.5, 2, 2)), Tol);
        }

        [Test]
        public void ConcaveNotchNotCovered_ByBridgingRect()
        {
            // U shape (area 8: 4x3 minus [1,3]x[1,3] notch... = 12-4) and a rect spanning the notch mouth outside the U
            double[] u = { 0, 0, 4, 0, 4, 3, 3, 3, 3, 1, 1, 1, 1, 3, 0, 3 };
            Assert.AreEqual(8.0, Union(u), Tol);
            // rect [0,4]x[3,4] sits on top, touching only along edges at y=3 -> adds 4
            Assert.AreEqual(12.0, Union(u, Rect(0, 3, 4, 4)), Tol);
            // rect [-1,5]x[2,4] overlaps the arms above y=2: arms area 1*1*2=2, plus nothing in the notch
            // union = 8 + 12 - 2 = 18
            Assert.AreEqual(18.0, Union(u, Rect(-1, 2, 5, 4)), Tol);
        }

        [Test]
        public void SharedEdge_NoDoubleCountNoGap()
        {
            Assert.AreEqual(8.0, Union(Rect(0, 0, 2, 2), Rect(2, 0, 4, 2)), Tol);
            // partial shared edge
            Assert.AreEqual(4.0 + 2.0, Union(Rect(0, 0, 2, 2), Rect(2, 1, 3, 3)), Tol);
        }

        [Test]
        public void SharedVertex_OnlyTouching()
        {
            Assert.AreEqual(8.0, Union(Rect(0, 0, 2, 2), Rect(2, 2, 4, 4)), Tol);
        }

        [Test]
        public void VertexTouchingEdgeMidpoint()
        {
            double[] tri = { 1, 2, 0, 4, 2, 4 }; // apex on the top edge of the square
            Assert.AreEqual(4.0 + 2.0, Union(Rect(0, 0, 2, 2), tri), Tol);
        }

        [Test]
        public void CollinearOverlappingEdges_SameSideOverlap()
        {
            // both share bottom line y=0 with different x extents
            Assert.AreEqual(2.0 * 3.0 + 2.0 * 3.0 - 1.0 * 2.0, Union(Rect(0, 0, 3, 2), Rect(2, 0, 5, 2)), Tol);
        }

        [Test]
        public void ReversedWinding_SameAsCcw()
        {
            double[] a = Rect(0, 0, 2, 2);
            double[] b = Rect(1, 1, 3, 3);
            Assert.AreEqual(7.0, Union(Reverse(a), b), Tol);
            Assert.AreEqual(7.0, Union(a, Reverse(b)), Tol);
            Assert.AreEqual(7.0, Union(Reverse(a), Reverse(b)), Tol);
            Assert.AreEqual(4.0, Union(a, Reverse(a)), Tol);
        }

        [Test]
        public void OrderIndependent()
        {
            double[] a = Rect(0, 0, 4, 4), b = Rect(2, 0, 6, 4), c = Rect(1, 2, 5, 6);
            double expected = Union(a, b, c);
            Assert.AreEqual(expected, Union(c, b, a), Tol);
            Assert.AreEqual(expected, Union(b, a, c), Tol);
        }

        [Test]
        public void Degenerate_ReturnZeroWithoutNaN()
        {
            Assert.AreEqual(0.0, PolygonUnionArea.Compute(null), 0.0);
            Assert.AreEqual(0.0, Union(), 0.0);
            Assert.AreEqual(0.0, Union((double[])null), 0.0);
            Assert.AreEqual(0.0, Union(new double[0]), 0.0);
            Assert.AreEqual(0.0, Union(new double[] { 0, 0, 1, 1 }), 0.0);
            Assert.AreEqual(0.0, Union(new double[] { 0, 0, 1, 1, 2, 2 }), 0.0); // collinear
            Assert.AreEqual(0.0, Union(new double[] { 1, 1, 1, 1, 1, 1 }), 0.0);
            Assert.AreEqual(0.0, Union(new double[] { 0, 0, 1 }), 0.0); // odd length
            Assert.AreEqual(0.0, Union(new double[] { 0, 0, double.NaN, 1, 1, 0 }), 0.0);
            Assert.AreEqual(0.0, Union(new double[] { 0, 0, double.PositiveInfinity, 1, 1, 0 }), 0.0);
        }

        [Test]
        public void Degenerate_IgnoredAlongsideValidPolygons()
        {
            Assert.AreEqual(4.0, Union(null, Rect(0, 0, 2, 2), new double[] { 0, 0, 5, 5, 9, 9 }, new double[] { 0, 0, 1, 1 }), Tol);
        }

        [Test]
        public void ManyOverlappingGrid_MatchesCoveredCells()
        {
            // 5x5 unit cells covered by overlapping 2x2 tiles stepped by 1 -> union = [0,5]x[0,5] = 25
            List<double[]> tiles = new List<double[]>();
            for (int x = 0; x < 4; x++)
                for (int y = 0; y < 4; y++)
                    tiles.Add(Rect(x + 0.0, y + 0.0, x + 2.0, y + 2.0));
            Assert.AreEqual(25.0, PolygonUnionArea.Compute(tiles), 1e-9);
        }

        [Test]
        public void NarrowTriangle_WithLargeComponentExtent_PreservesArea()
        {
            // Distant square forces large maxCoordAbs (1e6), while narrow triangle has width 1.5e-5 and area 7.5e-5.
            double[] farSquare = Rect(1_000_000.0, 0.0, 1_000_002.0, 2.0);
            double[] narrowTri = { 0.0, 0.0, 1.5e-5, 0.0, 0.0, 10.0 };
            Assert.AreEqual(4.0 + 7.5e-5, Union(farSquare, narrowTri), 1e-9);
        }

        [Test]
        public void NearParallelCrossing_WithLargeComponentExtent_ComputesExactUnion()
        {
            // Distant square forces large maxCoordAbs (1e6), while two thin triangles cross at (0.5, 0.001)
            // with |denom| = 0.004 < 1e-14 * (1e6)^2.
            double[] farSquare = Rect(1_000_000.0, 0.0, 1_000_001.0, 1.0);
            double[] triA = { 0.0, 0.0, 1.0, 0.002, 0.0, 0.002 }; // area 0.001
            double[] triB = { 0.0, 0.002, 1.0, 0.0, 0.0, 0.0 };   // area 0.001, intersection area 0.0005
            Assert.AreEqual(1.0 + 0.0015, Union(farSquare, triA, triB), 1e-9);
        }

        [Test]
        public void DuplicateConsecutiveVerticesAndCollinearMidPoints_HandledCleanly()
        {
            double[] rectWithDupesAndCollinear =
            {
                0, 0,
                0, 0,       // duplicate vertex
                1, 0,       // collinear midpoint on bottom edge
                2, 0,
                2, 2,
                2, 2,       // duplicate vertex
                1, 2,       // collinear midpoint on top edge
                0, 2
            };
            Assert.AreEqual(4.0, Union(rectWithDupesAndCollinear), Tol);
            Assert.AreEqual(7.0, Union(rectWithDupesAndCollinear, Rect(1, 1, 3, 3)), Tol);
        }

        [Test]
        public void SelfIntersectingBowTie_ZeroSignedArea_ReturnsZeroWithoutNaN()
        {
            // Symmetric bow-tie has zero signed area; contract is simple polygons only.
            double[] bowTie = { 0, 0, 2, 2, 2, 0, 0, 2 };
            Assert.AreEqual(0.0, PolygonUnionArea.SignedArea(bowTie), 0.0);
            Assert.AreEqual(0.0, Union(bowTie), 0.0);
        }

        [Test]
        public void DenseCluster_225OverlappingSquares_WithinBudget()
        {
            // 15x15 overlapping 2x2 tiles stepped by 1 -> union = [0,16]x[0,16] = 256
            List<double[]> tiles = new List<double[]>(225);
            for (int x = 0; x < 15; x++)
                for (int y = 0; y < 15; y++)
                    tiles.Add(Rect(x + 0.0, y + 0.0, x + 2.0, y + 2.0));

            Stopwatch sw = Stopwatch.StartNew();
            double area = PolygonUnionArea.Compute(tiles);
            sw.Stop();

            Assert.AreEqual(256.0, area, 1e-6);
            Assert.Less(sw.ElapsedMilliseconds, 250, $"Dense 225-polygon union took {sw.ElapsedMilliseconds} ms");
        }

        // Wall-clock budgets flake: the same 200-triangle union measured 220-290 ms on a quiet PC and 600-2000 ms
        // while other processes load the CPU, so a fixed millisecond limit either flakes or has to be so loose it
        // proves nothing. Instead each round times a fixed reference workload next to the solver and the test
        // asserts on the median solver/reference ratio. Machine speed cancels out; a real slowdown does not.
        // Baseline (6000.5.2f1 EditMode, quiet and fully CPU-loaded): ratio 5-8. Budget 20 gives ~2.5x headroom,
        // and a 3x or larger slowdown of the solver fails it (a 5x slowdown measures ~30).
        private const double MaxSolverToReferenceRatio = 20.0;

        private static double ReferenceWork()
        {
            // Same op mix as the solver: comparison-delegate sort plus floating-point math, fixed size and seed.
            System.Random rng = new System.Random(12345);
            List<double> v = new List<double>(40000);
            for (int i = 0; i < 40000; i++) v.Add(rng.NextDouble());
            double acc = 0.0;
            for (int rep = 0; rep < 8; rep++)
            {
                v.Sort((a, b) => a.CompareTo(b));
                for (int i = 0; i < v.Count; i++) acc += v[i] * 0.5 + 1.0 / (1.0 + v[i]);
                v.Reverse();
            }
            return acc;
        }

        private static double Median(double[] values)
        {
            double[] sorted = (double[])values.Clone();
            System.Array.Sort(sorted);
            return sorted[sorted.Length / 2];
        }

        [Test]
        public void DenseCluster_200IntersectingTriangles_WithinBudget()
        {
            // 200 overlapping diagonal triangles in a tight cluster with many pairwise edge intersections.
            List<double[]> tris = new List<double[]>(200);
            for (int i = 0; i < 200; i++)
            {
                double ox = (i % 10) * 0.5;
                double oy = (i / 10) * 0.25;
                double skew = (i % 7) * 0.15;
                tris.Add(new[]
                {
                    ox, oy,
                    ox + 3.0 + skew, oy + 0.5,
                    ox + 1.0, oy + 3.0 - skew * 0.5
                });
            }

            double firstArea = PolygonUnionArea.Compute(tris);
            Assert.Greater(firstArea, 0.0);

            double[] ratios = new double[MeasuredRuns];
            double[] solverMs = new double[MeasuredRuns];
            for (int r = 0; r < WarmupRuns + MeasuredRuns; r++)
            {
                Stopwatch reference = Stopwatch.StartNew();
                ReferenceWork();
                reference.Stop();

                Stopwatch solver = Stopwatch.StartNew();
                double area = PolygonUnionArea.Compute(tris);
                solver.Stop();

                Assert.AreEqual(firstArea, area, 0.0, "Union area must be deterministic across runs");
                if (r < WarmupRuns)
                    continue; // JIT and cache warm-up rounds are excluded

                ratios[r - WarmupRuns] = solver.Elapsed.TotalMilliseconds / reference.Elapsed.TotalMilliseconds;
                solverMs[r - WarmupRuns] = solver.Elapsed.TotalMilliseconds;
            }

            double medianRatio = Median(ratios);
            Assert.Less(medianRatio, MaxSolverToReferenceRatio,
                $"Dense 200-triangle union is {medianRatio:F1}x the reference workload (budget {MaxSolverToReferenceRatio:F0}x, normal 5-8x); median solver time {Median(solverMs):F0} ms");
        }
    }
}
