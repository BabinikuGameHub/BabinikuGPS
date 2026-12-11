using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public readonly struct SettlementPresentationRow
    {
        public readonly string Label;
        public readonly string Value;

        public SettlementPresentationRow(string label, string value)
        {
            Label = label ?? string.Empty;
            Value = value ?? string.Empty;
        }
    }

    public static class SettlementPresentationLogic
    {
        public static List<SettlementPresentationRow> BuildRows(PinScoreBreakdown breakdown,
            DailyDepthSettlementSummary depthSummary, long totalScore, bool firstWeekBoostActive,
            double firstWeekMultiplier)
        {
            List<SettlementPresentationRow> rows = new List<SettlementPresentationRow>
            {
                new SettlementPresentationRow("기본 점수", $"{breakdown.BasePointsRounded:N0} P"),
                new SettlementPresentationRow("캐릭터 보너스", $"+{breakdown.AreaBonusRounded:N0} P"),
                new SettlementPresentationRow("배수", $"×{breakdown.MultiplierX:0.##}"),
                new SettlementPresentationRow("모양 보너스", $"+{depthSummary.ShapeBonus.RewardPoints:N0} P"),
                new SettlementPresentationRow("오늘 목표", $"+{depthSummary.DailyObjective.RewardPoints:N0} P"),
                new SettlementPresentationRow("주간 보너스", $"+{depthSummary.WeeklyStreak.MilestoneRewardPoints:N0} P"),
            };
            if (firstWeekBoostActive)
                rows.Add(new SettlementPresentationRow("첫 주 보너스", $"×{firstWeekMultiplier:0.##}"));
            rows.Add(new SettlementPresentationRow("최종 합계", $"{totalScore:N0} P"));
            return rows;
        }
    }
}
