using System;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class EconomyCurveTests
    {
        [Test]
        public void WalkSimulation_MatchesFirstWeekAndSteadyBands()
        {
            EconomyConfig config = EconomyConfig.Default;
            double area200 = EquilateralArea(200);
            long steady = EconomyCurve.CalculateWalkPoints(area200, 3.0, 200, 0, config, int.MaxValue);
            long boosted = EconomyCurve.CalculateWalkPoints(area200, 3.0, 200, 0, config, 0);
            Assert.That(steady, Is.InRange(5000, 10000));
            Assert.That(boosted, Is.InRange(10000, 20000));
            Assert.AreEqual(steady * 2, boosted);
            long threeKm = EconomyCurve.CalculateWalkPoints(EquilateralArea(3000), 3.0, 3000, 0, config, int.MaxValue);
            Assert.LessOrEqual(threeKm, steady * 5);
        }

        [Test]
        public void LegTaper_IsIdentityBelowThresholdAndMonotonicAbove()
        {
            EconomyConfig config = EconomyConfig.Default;
            Assert.AreEqual(1, EconomyCurve.EffectiveArea(EquilateralArea(5000), 5000, config), 1e-6);
            Assert.AreEqual(.5, EconomyCurve.EffectiveArea(EquilateralArea(10000), 10000, config) / EquilateralArea(10000), 1e-6);
            double previous = 0;
            for (int km = 1; km <= 10; km++)
            {
                double score = EconomyCurve.EffectiveArea(EquilateralArea(km * 1000), km * 1000, config);
                Assert.GreaterOrEqual(score, previous);
                previous = score;
            }
        }

        [Test]
        public void FirstWeekUsesFourAmResetBoundaries()
        {
            DateTime created = new DateTime(2026, 12, 1, 4, 0, 0);
            Assert.AreEqual(0, EconomyCurve.GetCompletedResetDays(created, new DateTime(2026, 12, 2, 3, 59, 0)));
            Assert.AreEqual(1, EconomyCurve.GetCompletedResetDays(created, new DateTime(2026, 12, 2, 4, 0, 0)));
            Assert.AreEqual(7, EconomyCurve.GetCompletedResetDays(created, new DateTime(2026, 12, 9, 4, 0, 0)));
        }

        private static double EquilateralArea(double side) => Math.Sqrt(3) * side * side / 4;
    }
}
