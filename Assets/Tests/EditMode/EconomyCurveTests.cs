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
        public void WalkSimulation_MatchesFirstWeekAndSteadyBands()
        {
            EconomyConfig config = EconomyConfig.Default;
            double area200 = EquilateralArea(200);
            long steady = EconomyCurve.CalculateWalkPoints(area200, 3.0, 200, 0, config, int.MaxValue);
            long boosted = EconomyCurve.CalculateWalkPoints(area200, 3.0, 200, 0, config, 0);
            Assert.That(steady, Is.InRange(5000, 10000));
            Assert.That(boosted, Is.InRange(10000, 20000));
            Assert.That(Math.Abs(boosted - steady * 2), Is.LessThanOrEqualTo(1));
            long threeKm = EconomyCurve.CalculateWalkPoints(EquilateralArea(3000), 3.0, 3000, 0, config, int.MaxValue);
            Assert.LessOrEqual(threeKm, steady * 5);
        }

        [Test]
        public void SimulationTable_ReportsPOnlyAndXSquadTotals()
        {
            EconomyConfig config = EconomyConfig.Default;
            int[] sides = { 100, 200, 500, 3000 };
            double[] squadMultipliers = { 1.0, 3.0, 4.0 };
            string[] squadNames = { "P-only baseline", "Lv1 X baseline", "Lv3 X cap" };
            foreach (int side in sides)
            {
                double area = EquilateralArea(side);
                string row = side + "m";
                for (int i = 0; i < squadMultipliers.Length; i++)
                {
                    long points = EconomyCurve.CalculateWalkPoints(area, squadMultipliers[i], side, 0,
                        config, int.MaxValue);
                    row += $" | {squadNames[i]}={points}P";
                }
                TestContext.WriteLine(row);
            }

            long steady = EconomyCurve.CalculateWalkPoints(EquilateralArea(200), 3, 200, 0, config, 7);
            long boosted = EconomyCurve.CalculateWalkPoints(EquilateralArea(200), 3, 200, 0, config, 0);
            TestContext.WriteLine($"200m Lv1 X day1={boosted}P day8={steady}P");
            Assert.That(steady, Is.InRange(5000, 10000));
            Assert.That(boosted, Is.InRange(10000, 20000));
        }

        [Test]
        public void ThreeLv1TipJarRemainsBelowHalfOfSteadyWalk()
        {
            int hourly = CafeIdleBonusLogic.ComputeHourlyRate(new[]
            {
                new CafeRosterEntry(1, 1), new CafeRosterEntry(1, 1), new CafeRosterEntry(1, 1)
            });
            int dailyIdle = hourly * 12;
            long steadyWalk = EconomyCurve.CalculateWalkPoints(EquilateralArea(200), 3, 200, 0,
                EconomyConfig.Default, 7);
            TestContext.WriteLine($"three Lv1 idle/day={dailyIdle}P; steady 200m Lv1 X walk={steadyWalk}P");
            Assert.LessOrEqual(dailyIdle, steadyWalk * 0.5);
        }

        [Test]
        public void POnlySquadScoresWithinTwentyFivePercentOfLv1XSquad()
        {
            double basePoints = EconomyCurve.CalculateWalkPoints(EquilateralArea(150), 1, 150, 0,
                EconomyConfig.Default, 7);
            double pOnly = basePoints + EconomyConfig.Default.damingPBonusLv1 + EconomyConfig.Default.kumirPBonusLv1;
            double lv1X = basePoints * 4;
            TestContext.WriteLine($"150m P-only={pOnly:0}P, Lv1 X={lv1X:0}P, ratio={pOnly / lv1X:0.000}");
            Assert.GreaterOrEqual(pOnly / lv1X, 0.75);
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
            Assert.AreEqual(1995L, roundedPoints.GetValue(breakdown));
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
            DateTime created = new DateTime(2026, 12, 1, 4, 0, 0);
            DateTime beforeDayEight = new DateTime(2026, 12, 9, 3, 59, 0);
            DateTime dayEight = new DateTime(2026, 12, 9, 4, 0, 0);
            Assert.AreEqual(7, EconomyCurve.GetCompletedResetDays(created, beforeDayEight));
            Assert.AreEqual(8, EconomyCurve.GetCompletedResetDays(created, dayEight));
            Assert.AreEqual(6000, EconomyCurve.ApplyFirstWeekBoost(6000, 0, 7, EconomyConfig.Default));
            Assert.AreEqual(6000, EconomyCurve.ApplyFirstWeekBoost(6000, 0, 8, EconomyConfig.Default));
        }

        private static double EquilateralArea(double side) => Math.Sqrt(3) * side * side / 4;
    }
}
