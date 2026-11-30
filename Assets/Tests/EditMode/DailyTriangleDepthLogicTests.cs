using System;
using System.Collections.Generic;
using NUnit.Framework;
using BabinikuGPS.Core;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class DailyTriangleDepthLogicTests
    {
        [Test]
        public void CombineTotalScore_AddsDepthBonusWithLongSaturation()
        {
            var summary = new DailyDepthSettlementSummary(
                new ShapeBonusEvaluation(1, 10, ""),
                new DailyObjectiveEvaluation(false, new DailyObjectiveDefinition(DailyTriangleObjectiveType.TouchNature, "", "", 0)),
                new WeeklyStreakEvaluation(0, 0, 5, ""));
            Assert.AreEqual(long.MaxValue, DailyTriangleDepthLogic.CombineTotalScore(long.MaxValue - 3, summary));
            Assert.AreEqual(15L, DailyTriangleDepthLogic.CombineTotalScore(0, summary));
        }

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

        [Test] public void EvaluateSettlementDepth_SumsShapeObjectiveAndStreakWhenIncludingToday()
        {
            // Find a day whose daily objective is BalancedShape so our near-equilateral triangle completes it.
            DateTime wednesday = new DateTime(2026, 11, 25, 14, 0, 0); // Wed of 2026-11-23..29 week
            DailyObjectiveDefinition obj = DailyTriangleDepthLogic.GetDailyObjective(wednesday);
            // Provide pins that satisfy every possible pin-based objective as well as BalancedShape.
            DailyTrianglePin[] allPins =
            {
                new DailyTrianglePin(MapBiomeType.Waterfront, OnAirSpotCategory.Station),
                new DailyTrianglePin(MapBiomeType.Nature, OnAirSpotCategory.Landmark)
            };
            TriangleMetrics equilateral = Triangle(10, 10, 10);
            var priorDates = new List<string> { "2026-11-23", "2026-11-24" };

            DailyDepthSettlementSummary previewWithToday = DailyTriangleDepthLogic.EvaluateSettlementDepth(
                wednesday, allPins, equilateral, priorDates, includeTodayAsSettled: true);

            Assert.AreEqual(DailyTriangleDepthLogic.NearEquilateralBonusP, previewWithToday.ShapeBonus.RewardPoints);
            Assert.IsTrue(previewWithToday.DailyObjective.IsCompleted);
            Assert.AreEqual(obj.RewardPoints, previewWithToday.DailyObjective.RewardPoints);
            Assert.AreEqual(3, previewWithToday.WeeklyStreak.SettledDaysThisWeek);
            Assert.AreEqual(DailyTriangleDepthLogic.ThreeDayStreakBonusP, previewWithToday.WeeklyStreak.MilestoneRewardPoints);
            Assert.AreEqual(
                DailyTriangleDepthLogic.NearEquilateralBonusP + obj.RewardPoints + DailyTriangleDepthLogic.ThreeDayStreakBonusP,
                previewWithToday.TotalBonusPoints);
            // Input list was not mutated.
            Assert.AreEqual(2, priorDates.Count);

            // Without includeTodayAsSettled, prior dates remain 2 and streak reward is 0.
            DailyDepthSettlementSummary withoutToday = DailyTriangleDepthLogic.EvaluateSettlementDepth(
                wednesday, allPins, equilateral, priorDates, includeTodayAsSettled: false);
            Assert.AreEqual(2, withoutToday.WeeklyStreak.SettledDaysThisWeek);
            Assert.AreEqual(0, withoutToday.WeeklyStreak.MilestoneRewardPoints);
            Assert.AreEqual(
                DailyTriangleDepthLogic.NearEquilateralBonusP + obj.RewardPoints,
                withoutToday.TotalBonusPoints);
        }

        [Test] public void EvaluateSettlementDepth_DoesNotDoubleCountTodayAndRespectsPreResetBoundary()
        {
            // 2026-11-26 02:30 local belongs to game day 2026-11-25 (Wednesday).
            DateTime preReset = new DateTime(2026, 11, 26, 2, 30, 0);
            var alreadySettled = new List<string> { "2026-11-23", "2026-11-24", "2026-11-25" };
            TriangleMetrics flat = Triangle(10, 10, 4);

            DailyDepthSettlementSummary summary = DailyTriangleDepthLogic.EvaluateSettlementDepth(
                preReset, Array.Empty<DailyTrianglePin>(), flat, alreadySettled, includeTodayAsSettled: true);

            Assert.AreEqual(0, summary.ShapeBonus.RewardPoints);
            Assert.IsFalse(summary.DailyObjective.IsCompleted);
            Assert.AreEqual(3, summary.WeeklyStreak.SettledDaysThisWeek);
            Assert.AreEqual(DailyTriangleDepthLogic.ThreeDayStreakBonusP, summary.WeeklyStreak.MilestoneRewardPoints);
            Assert.AreEqual(DailyTriangleDepthLogic.ThreeDayStreakBonusP, summary.TotalBonusPoints);
        }

        [Test] public void EvaluateSettlementDepth_HandlesNullSettledDates()
        {
            DateTime day = new DateTime(2026, 11, 23, 12, 0, 0);
            DailyDepthSettlementSummary summary = DailyTriangleDepthLogic.EvaluateSettlementDepth(
                day, null, Triangle(10, 10, 10), null, includeTodayAsSettled: true);
            Assert.AreEqual(1, summary.WeeklyStreak.SettledDaysThisWeek);
            Assert.AreEqual(0, summary.WeeklyStreak.MilestoneRewardPoints);
            Assert.AreEqual(DailyTriangleDepthLogic.NearEquilateralBonusP, summary.TotalBonusPoints);
        }
    }
}
