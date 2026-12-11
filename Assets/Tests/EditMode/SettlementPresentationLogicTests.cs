using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class SettlementPresentationLogicTests
    {
        [Test]
        public void BreakdownRowsLabelCurvedBaseInPointsAndShowFirstWeekMultiplier()
        {
            PinScoreBreakdown breakdown = new PinScoreBreakdown(5000, 0, 1, 5000);
            DailyDepthSettlementSummary depth = new DailyDepthSettlementSummary(
                new ShapeBonusEvaluation(1, 486, ""),
                new DailyObjectiveEvaluation(true, new DailyObjectiveDefinition(DailyTriangleObjectiveType.TouchNature, "", "", 300)),
                new WeeklyStreakEvaluation(3, 5, 200, ""));

            var rows = SettlementPresentationLogic.BuildRows(breakdown, depth, 11972, true, EconomyConfig.Default.firstWeekMultiplier);

            Assert.AreEqual("기본 점수", rows[0].Label);
            Assert.AreEqual("5,000 P", rows[0].Value);
            Assert.IsTrue(rows.Exists(row => row.Label == "첫 주 보너스" && row.Value == "×2"));
            Assert.AreEqual("11,972 P", rows[rows.Count - 1].Value);
        }
    }
}
