using System;
using System.Collections.Generic;
using NUnit.Framework;
using BabinikuGPS.Core;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class DailyTriangleDepthLogicTests
    {
        private static TriangleMetrics Triangle(double a, double b, double c, SliverWarningReason reason = SliverWarningReason.None)
            => new TriangleMetrics(a, b, c, 100, 10, reason);

        [Test] public void ShapeBonus_TiersAndRejectsInvalidShapes()
        {
            Assert.AreEqual(DailyTriangleDepthLogic.NearEquilateralBonusP, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(10, 10, 10)).RewardPoints);
            Assert.AreEqual(DailyTriangleDepthLogic.NearEquilateralBonusP, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(10, 10, 8 - 1e-10)).RewardPoints);
            Assert.AreEqual(DailyTriangleDepthLogic.BalancedShapeBonusP, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(10, 10, 6.5)).RewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(10, 10, 5)).RewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(10, 9, 8, SliverWarningReason.TooSmallArea)).RewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(0, 1, 1)).RewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(double.NaN, 1, 1)).RewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateShapeBonus(Triangle(double.PositiveInfinity, 1, 1)).RewardPoints);
        }

        [Test] public void ObjectiveRotatesByGameDayAndUsesResetBoundary()
        {
            DateTime day1 = new DateTime(2026, 11, 26, 22, 0, 0);
            Assert.AreEqual(DailyTriangleDepthLogic.GetDailyObjective(new DateTime(2026, 11, 27, 3, 30, 0)).ObjectiveType, DailyTriangleDepthLogic.GetDailyObjective(day1).ObjectiveType);
            Assert.AreNotEqual(DailyTriangleDepthLogic.GetDailyObjective(day1).ObjectiveType, DailyTriangleDepthLogic.GetDailyObjective(new DateTime(2026, 11, 27, 4, 0, 0)).ObjectiveType);
            for (int i = 1; i < 6; i++) Assert.AreNotEqual(DailyTriangleDepthLogic.GetDailyObjective(day1.AddDays(i - 1)).ObjectiveType, DailyTriangleDepthLogic.GetDailyObjective(day1.AddDays(i)).ObjectiveType);
        }

        [Test] public void ObjectiveEvaluatesPinAndTriangleConditions()
        {
            DailyTrianglePin[] water = { new DailyTrianglePin(MapBiomeType.Waterfront, OnAirSpotCategory.None) };
            DailyTrianglePin[] nature = { new DailyTrianglePin(MapBiomeType.Nature, OnAirSpotCategory.None) };
            DailyTrianglePin[] station = { new DailyTrianglePin(MapBiomeType.Unknown, OnAirSpotCategory.Station) };
            DailyTrianglePin[] landmark = { new DailyTrianglePin(MapBiomeType.Unknown, OnAirSpotCategory.Landmark) };
            DailyTrianglePin[] mixed = { new DailyTrianglePin(MapBiomeType.Nature, OnAirSpotCategory.None), new DailyTrianglePin(MapBiomeType.Waterfront, OnAirSpotCategory.None) };
            var tri = Triangle(10, 9, 8);
            Assert.IsTrue(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TouchWaterfront, water, tri).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TouchWaterfront, nature, tri).IsCompleted);
            Assert.IsTrue(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TouchNature, nature, tri).IsCompleted);
            Assert.IsTrue(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.IncludeStation, station, tri).IsCompleted);
            Assert.IsTrue(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.IncludeLandmark, landmark, tri).IsCompleted);
            Assert.IsTrue(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.BalancedShape, mixed, tri).IsCompleted);
            Assert.IsTrue(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TwoDistinctBiomes, mixed, tri).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TouchNature, water, tri).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.IncludeStation, landmark, tri).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.IncludeLandmark, station, tri).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.BalancedShape, mixed, Triangle(10, 10, 5)).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TwoDistinctBiomes, nature, tri).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TouchWaterfront, null, tri).IsCompleted);
            Assert.IsFalse(DailyTriangleDepthLogic.EvaluateDailyObjective(DailyTriangleObjectiveType.TouchWaterfront, Array.Empty<DailyTrianglePin>(), tri).IsCompleted);
        }

        [Test] public void WeeklyStreakCountsCurrentWeekAndMilestonesOnce()
        {
            DateTime monday = new DateTime(2026, 11, 23);
            var dates = new List<string>();
            for (int i = 0; i < 3; i++) dates.Add(monday.AddDays(i).ToString("yyyy-MM-dd"));
            dates.Add("2026-11-25"); dates.Add("bad"); dates.Add("2026-11-30");
            var three = DailyTriangleDepthLogic.EvaluateWeeklyStreak(dates, new DateTime(2026, 11, 25, 12, 0, 0));
            Assert.AreEqual(3, three.SettledDaysThisWeek); Assert.AreEqual(DailyTriangleDepthLogic.ThreeDayStreakBonusP, three.MilestoneRewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateWeeklyStreak(dates, new DateTime(2026, 11, 26, 12, 0, 0)).MilestoneRewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateWeeklyStreak(null, DateTime.Now).SettledDaysThisWeek);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateWeeklyStreak(new List<string>(), DateTime.Now).SettledDaysThisWeek);
            Assert.AreEqual(1, DailyTriangleDepthLogic.EvaluateWeeklyStreak(new List<string> { "2026-11-22" }, new DateTime(2026, 11, 23, 3, 30, 0)).SettledDaysThisWeek);
            Assert.AreEqual(1, DailyTriangleDepthLogic.EvaluateWeeklyStreak(new List<string> { "2026-11-23" }, new DateTime(2026, 11, 23, 4, 0, 0)).SettledDaysThisWeek);

            var fiveDays = new List<string> { "2026-11-23", "2026-11-24", "2026-11-25", "2026-11-26", "2026-11-27" };
            Assert.AreEqual(DailyTriangleDepthLogic.FiveDayStreakBonusP, DailyTriangleDepthLogic.EvaluateWeeklyStreak(fiveDays, new DateTime(2026, 11, 27, 12, 0, 0)).MilestoneRewardPoints);
            Assert.AreEqual(0, DailyTriangleDepthLogic.EvaluateWeeklyStreak(fiveDays, new DateTime(2026, 11, 28, 12, 0, 0)).MilestoneRewardPoints);
            var sevenDays = new List<string>(fiveDays) { "2026-11-28", "2026-11-29" };
            Assert.AreEqual(DailyTriangleDepthLogic.SevenDayStreakBonusP, DailyTriangleDepthLogic.EvaluateWeeklyStreak(sevenDays, new DateTime(2026, 11, 29, 12, 0, 0)).MilestoneRewardPoints);
        }

        [Test] public void WeeklyWeekUsesMondayToSundayGameDayBoundaries()
        {
            Assert.AreEqual(1, DailyTriangleDepthLogic.EvaluateWeeklyStreak(new List<string> { "2026-11-21" }, new DateTime(2026, 11, 22, 3, 30, 0)).SettledDaysThisWeek);
            Assert.AreEqual(1, DailyTriangleDepthLogic.EvaluateWeeklyStreak(new List<string> { "2026-11-22" }, new DateTime(2026, 11, 23, 3, 30, 0)).SettledDaysThisWeek);
            Assert.AreEqual(1, DailyTriangleDepthLogic.EvaluateWeeklyStreak(new List<string> { "2026-11-23" }, new DateTime(2026, 11, 23, 4, 0, 0)).SettledDaysThisWeek);
        }
    }
}
