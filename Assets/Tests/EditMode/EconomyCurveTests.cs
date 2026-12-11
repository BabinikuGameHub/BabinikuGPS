using System;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class EconomyCurveTests
    {
        [Test]
        public void WalkSimulation_RealLv1XSquadMatchesFirstWeekAndSteadyBands()
        {
            EconomyConfig config = EconomyConfig.Default;
            long steady = SquadHarness.BestScore(200, 1, SquadHarness.XFamilies);
            long boosted = EconomyCurve.ApplyFirstWeekBoost(steady, 0, 0, config);
            Assert.That(steady, Is.InRange(5000, 10000));
            Assert.That(boosted, Is.InRange(10000, 20000));
            long threeKm = SquadHarness.BestScore(3000, 1, SquadHarness.XFamilies);
            Assert.LessOrEqual(threeKm, steady * 5);
        }

        [TestCase(100)]
        [TestCase(200)]
        [TestCase(500)]
        [TestCase(3000)]
        public void BestLv3SquadPaysAtMostThreeTimesTheBestLv1Squad(int side)
        {
            long lv1 = SquadHarness.BestScore(side, 1, SquadHarness.AllFamilies);
            long lv3 = SquadHarness.BestScore(side, 3, SquadHarness.AllFamilies);
            TestContext.WriteLine($"{side}m best Lv1={lv1}P best Lv3={lv3}P ratio={(double)lv3 / lv1:0.00}");
            Assert.Greater(lv3, lv1);
            Assert.LessOrEqual(lv3, lv1 * 3);
        }

        [Test]
        public void LegTaper_ScoreNeverDecreasesFromOneToThirtyKm()
        {
            EconomyConfig config = EconomyConfig.Default;
            long previous = 0;
            for (int meters = 1000; meters <= 30000; meters += 100)
            {
                long score = EconomyCurve.CalculateWalkPoints(EquilateralArea(meters), 1, meters, 0, config, 7);
                Assert.GreaterOrEqual(score, previous, meters + " m");
                previous = score;
            }
        }

        [Test]
        public void SimulationTable_ReportsPHeavyAndXSquadTotals()
        {
            foreach (int side in new[] { 100, 200, 500, 3000 })
            {
                string row = side + "m";
                foreach (int level in new[] { 1, 3 })
                {
                    long pHeavy = 0;
                    foreach (string x in SquadHarness.XFamilies)
                        pHeavy = Math.Max(pHeavy, SquadHarness.Evaluate(side,
                            new[] { "Daming", "Kumir", x }, new[] { level, level, level }).TotalScore);
                    long allX = SquadHarness.BestScore(side, level, SquadHarness.XFamilies);
                    row += $" | Lv{level} P-heavy={pHeavy}P 3-X={allX}P";
                }
                TestContext.WriteLine(row);
            }
        }

        [Test]
        public void ThreeLv1TipJarRemainsBelowHalfOfSteadyWalk()
        {
            int hourly = CafeIdleBonusLogic.ComputeHourlyRate(new[]
            {
                new CafeRosterEntry(1, 1), new CafeRosterEntry(1, 1), new CafeRosterEntry(1, 1)
            });
            int dailyIdle = hourly * 12;
            long steadyWalk = SquadHarness.BestScore(200, 1, SquadHarness.XFamilies);
            TestContext.WriteLine($"three Lv1 idle/day={dailyIdle}P; steady 200m Lv1 X walk={steadyWalk}P");
            Assert.LessOrEqual(dailyIdle, steadyWalk * 0.5);
        }

        [Test]
        public void LegTaper_IsIdentityBelowThresholdAndMonotonicAbove()
        {
            EconomyConfig config = EconomyConfig.Default;
            Assert.AreEqual(1, EconomyCurve.EffectiveArea(EquilateralArea(5000), 5000, config) / EquilateralArea(5000), 1e-6);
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
            Assert.AreEqual(7, EconomyCurve.GetCompletedResetDays(created, new DateTime(2026, 12, 8, 4, 0, 0)));
        }

        [Test]
        public void FirstWeekBoostIncludesTriangleAndDailyDepthBonuses()
        {
            EconomyConfig config = EconomyConfig.Default;
            Assert.AreEqual(14000, EconomyCurve.ApplyFirstWeekBoost(5000, 2000, 0, config));
            Assert.AreEqual(7000, EconomyCurve.ApplyFirstWeekBoost(5000, 2000, 7, config));
        }

        [Test]
        public void EvaluateEconomyExposesCurvedBaseAsPointsNotArea()
        {
            PinScoreBreakdown breakdown = PinScoringEngine.EvaluateEconomy(
                EquilateralArea(200), 200, Array.Empty<PinAbilityStep>(), EconomyConfig.Default);
            PropertyInfo roundedPoints = typeof(PinScoreBreakdown).GetProperty("BasePointsRounded");
            Assert.IsNotNull(roundedPoints, "Score breakdown must name its curved base value as points.");
            Assert.AreEqual(2101L, roundedPoints.GetValue(breakdown));
        }

        [Test]
        public void LegTaper_AtTenKmProducesBetweenOneAndOnePointFiveTimesFiveKmScore()
        {
            EconomyConfig config = EconomyConfig.Default;
            long fiveKm = EconomyCurve.CalculateWalkPoints(EquilateralArea(5000), 1, 5000, 0, config, 7);
            long tenKm = EconomyCurve.CalculateWalkPoints(EquilateralArea(10000), 1, 10000, 0, config, 7);
            Assert.That((double)tenKm / fiveKm, Is.InRange(1.0, 1.5));
        }

        [Test]
        public void FirstWeekBoost_EndsAtTheDayEightFourAmBoundary()
        {
            // Day 1 starts at Dec 1 04:00, so day 8 starts at Dec 8 04:00.
            DateTime created = new DateTime(2026, 12, 1, 4, 0, 0);
            EconomyConfig config = EconomyConfig.Default;
            Assert.AreEqual(12000, EconomyCurve.CalculateWalkSettlement(
                6000, 0, created, new DateTime(2026, 12, 8, 3, 59, 0), config));
            Assert.AreEqual(6000, EconomyCurve.CalculateWalkSettlement(
                6000, 0, created, new DateTime(2026, 12, 8, 4, 0, 0), config));
        }

        private static double EquilateralArea(double side) => Math.Sqrt(3) * side * side / 4;
    }
}
