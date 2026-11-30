using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class GeoTriangleMathTests
    {
        private const double BaseLat = 37.5665;
        private const double BaseLon = 126.9780;
        // Near Seoul (~37.57N), 1 deg lat ~= 111,195 m; 1 deg lon ~= 88,180 m
        private const double DegLatPerMeter = 1.0 / 111194.9266;
        private const double DegLonPerMeter = 1.0 / 88182.0;

        [Test]
        public void HaversineMeters_IdenticalPoints_ReturnsZero()
        {
            double dist = GeoTriangleMath.HaversineMeters(BaseLat, BaseLon, BaseLat, BaseLon);
            Assert.AreEqual(0.0, dist, 1e-6);
        }

        [Test]
        public void FlatTriangleAreaSqM_CollinearOrInvalidTriangle_ClampsToZeroWithoutNaN()
        {
            double collinearArea = GeoTriangleMath.FlatTriangleAreaSqM(10.0, 20.0, 30.0);
            Assert.IsFalse(double.IsNaN(collinearArea));
            Assert.AreEqual(0.0, collinearArea, 1e-6);

            double overshootArea = GeoTriangleMath.FlatTriangleAreaSqM(10.0, 10.0, 25.0);
            Assert.IsFalse(double.IsNaN(overshootArea));
            Assert.AreEqual(0.0, overshootArea, 1e-6);
        }

        [Test]
        public void EvaluateTriangle_100mRightTriangle_ValidAreaAndNoSliverWarning()
        {
            double lat2 = BaseLat + 100.0 * DegLatPerMeter;
            double lon2 = BaseLon;
            double lat3 = BaseLat;
            double lon3 = BaseLon + 100.0 * DegLonPerMeter;

            TriangleMetrics metrics = GeoTriangleMath.EvaluateTriangle(
                BaseLat, BaseLon,
                lat2, lon2,
                lat3, lon3);

            Assert.AreEqual(5000.0, metrics.AreaSqM, 100.0);
            Assert.IsFalse(metrics.IsSliver);
            Assert.AreEqual(SliverWarningReason.None, metrics.SliverReason);
            Assert.Greater(metrics.MinAltitudeMeters, 60.0);
        }

        [Test]
        public void EvaluateTriangle_Tiny6mTriangle_FlagsTooSmallArea()
        {
            double lat2 = BaseLat + 6.0 * DegLatPerMeter;
            double lon3 = BaseLon + 6.0 * DegLonPerMeter;

            TriangleMetrics metrics = GeoTriangleMath.EvaluateTriangle(
                BaseLat, BaseLon,
                lat2, BaseLon,
                BaseLat, lon3);

            Assert.IsTrue(metrics.IsSliver);
            Assert.AreEqual(SliverWarningReason.TooSmallArea, metrics.SliverReason);
            Assert.Less(metrics.AreaSqM, GeoTriangleMath.DefaultMinAreaSqM);
        }

        [Test]
        public void EvaluateTriangle_LongNarrowCorridor_FlagsTooNarrowSliver()
        {
            // ~500m long walk along one axis with only ~1m sideways deviation:
            // Area is ~250 sqm (above 25 sqm) yet minimum altitude is ~1m (below 3m).
            double latMid = BaseLat + 250.0 * DegLatPerMeter;
            double latEnd = BaseLat + 500.0 * DegLatPerMeter;
            double lonOffset = BaseLon + 1.0 * DegLonPerMeter;

            TriangleMetrics metrics = GeoTriangleMath.EvaluateTriangle(
                BaseLat, BaseLon,
                latMid, lonOffset,
                latEnd, BaseLon);

            Assert.Greater(metrics.AreaSqM, GeoTriangleMath.DefaultMinAreaSqM);
            Assert.IsTrue(metrics.IsSliver);
            Assert.AreEqual(SliverWarningReason.TooNarrowSliver, metrics.SliverReason);
            Assert.Less(metrics.MinAltitudeMeters, GeoTriangleMath.DefaultMinAltitudeMeters);
        }
    }
}
