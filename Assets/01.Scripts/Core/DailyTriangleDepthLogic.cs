using System;
using System.Collections.Generic;
using System.Globalization;

namespace BabinikuGPS.Core
{
    public enum DailyTriangleObjectiveType
    {
        TouchWaterfront = 0,
        TouchNature = 1,
        IncludeStation = 2,
        IncludeLandmark = 3,
        BalancedShape = 4,
        TwoDistinctBiomes = 5
    }

    public readonly struct ShapeBonusEvaluation
    {
        public readonly double RegularityRatio;
        public readonly int RewardPoints;
        public readonly string TierLabelKo;

        public ShapeBonusEvaluation(double regularityRatio, int rewardPoints, string tierLabelKo)
        { RegularityRatio = regularityRatio; RewardPoints = rewardPoints; TierLabelKo = tierLabelKo ?? string.Empty; }
    }

    public readonly struct DailyTrianglePin
    {
        public readonly MapBiomeType Biome;
        public readonly OnAirSpotCategory SpotCategory;

        public DailyTrianglePin(MapBiomeType biome, OnAirSpotCategory spotCategory)
        { Biome = biome; SpotCategory = spotCategory; }
    }

    public readonly struct DailyObjectiveDefinition
    {
        public readonly DailyTriangleObjectiveType ObjectiveType;
        public readonly string TitleKo;
        public readonly string DescriptionKo;
        public readonly int RewardPoints;

        public DailyObjectiveDefinition(DailyTriangleObjectiveType objectiveType, string titleKo, string descriptionKo, int rewardPoints)
        { ObjectiveType = objectiveType; TitleKo = titleKo ?? string.Empty; DescriptionKo = descriptionKo ?? string.Empty; RewardPoints = rewardPoints; }
    }

    public readonly struct DailyObjectiveEvaluation
    {
        public readonly bool IsCompleted;
        public readonly int RewardPoints;
        public readonly DailyObjectiveDefinition Objective;

        public DailyObjectiveEvaluation(bool isCompleted, DailyObjectiveDefinition objective)
        { IsCompleted = isCompleted; Objective = objective; RewardPoints = isCompleted ? objective.RewardPoints : 0; }
    }

    public readonly struct WeeklyStreakEvaluation
    {
        public readonly int SettledDaysThisWeek;
        public readonly int NextMilestoneDays;
        public readonly int MilestoneRewardPoints;
        public readonly string StatusTextKo;

        public WeeklyStreakEvaluation(int settledDaysThisWeek, int nextMilestoneDays, int milestoneRewardPoints, string statusTextKo)
        { SettledDaysThisWeek = settledDaysThisWeek; NextMilestoneDays = nextMilestoneDays; MilestoneRewardPoints = milestoneRewardPoints; StatusTextKo = statusTextKo ?? string.Empty; }
    }

    public readonly struct DailyDepthSettlementSummary
    {
        public readonly ShapeBonusEvaluation ShapeBonus;
        public readonly DailyObjectiveEvaluation DailyObjective;
        public readonly WeeklyStreakEvaluation WeeklyStreak;
        public readonly int TotalBonusPoints;

        public DailyDepthSettlementSummary(
            ShapeBonusEvaluation shapeBonus,
            DailyObjectiveEvaluation dailyObjective,
            WeeklyStreakEvaluation weeklyStreak)
        {
            ShapeBonus = shapeBonus;
            DailyObjective = dailyObjective;
            WeeklyStreak = weeklyStreak;
            TotalBonusPoints = shapeBonus.RewardPoints + dailyObjective.RewardPoints + weeklyStreak.MilestoneRewardPoints;
        }
    }

    /// <summary>Pure C# daily triangle shape, objective and weekly streak reward rules.</summary>
    public static class DailyTriangleDepthLogic
    {
        public static long CombineTotalScore(long pinScore, DailyDepthSettlementSummary depthSummary)
            => PinScoringEngine.SaturatingAddNonNegative(pinScore, depthSummary.TotalBonusPoints);

        public static double NearEquilateralThreshold => EconomyConfig.Default.nearEquilateralThreshold;
        public static double BalancedShapeThreshold => EconomyConfig.Default.balancedShapeThreshold;
        public const double ShapeThresholdEpsilon = 1e-9;
        public static int NearEquilateralBonusP => EconomyConfig.Default.nearEquilateralBonusP;
        public static int BalancedShapeBonusP => EconomyConfig.Default.balancedShapeBonusP;
        public static int WaterfrontObjectiveRewardP => EconomyConfig.Default.waterfrontObjectiveRewardP;
        public static int NatureObjectiveRewardP => EconomyConfig.Default.natureObjectiveRewardP;
        public static int StationObjectiveRewardP => EconomyConfig.Default.stationObjectiveRewardP;
        public static int LandmarkObjectiveRewardP => EconomyConfig.Default.landmarkObjectiveRewardP;
        public static int BalancedObjectiveRewardP => EconomyConfig.Default.balancedObjectiveRewardP;
        public static int DistinctBiomesObjectiveRewardP => EconomyConfig.Default.distinctBiomesObjectiveRewardP;
        public static int ThreeDayStreakBonusP => EconomyConfig.Default.threeDayStreakBonusP;
        public static int FiveDayStreakBonusP => EconomyConfig.Default.fiveDayStreakBonusP;
        public static int SevenDayStreakBonusP => EconomyConfig.Default.sevenDayStreakBonusP;

        private static readonly DailyTriangleObjectiveType[] ObjectiveRotation =
        {
            DailyTriangleObjectiveType.TouchWaterfront, DailyTriangleObjectiveType.TouchNature,
            DailyTriangleObjectiveType.IncludeStation, DailyTriangleObjectiveType.IncludeLandmark,
            DailyTriangleObjectiveType.BalancedShape, DailyTriangleObjectiveType.TwoDistinctBiomes
        };

        public static ShapeBonusEvaluation EvaluateShapeBonus(TriangleMetrics metrics)
        {
            double a = metrics.SideAB, b = metrics.SideBC, c = metrics.SideCA;
            if (metrics.IsSliver || !IsPositiveFinite(a) || !IsPositiveFinite(b) || !IsPositiveFinite(c))
                return new ShapeBonusEvaluation(0.0, 0, string.Empty);

            double ratio = Math.Min(a, Math.Min(b, c)) / Math.Max(a, Math.Max(b, c));
            if (ratio + ShapeThresholdEpsilon >= NearEquilateralThreshold)
                return new ShapeBonusEvaluation(ratio, NearEquilateralBonusP, "정삼각형 보너스");
            if (ratio + ShapeThresholdEpsilon >= BalancedShapeThreshold)
                return new ShapeBonusEvaluation(ratio, BalancedShapeBonusP, "균형 삼각형 보너스");
            return new ShapeBonusEvaluation(ratio, 0, string.Empty);
        }

        public static DailyObjectiveDefinition GetDailyObjective(DateTime nowLocal)
        {
            DateTime gameDay = DailyResetSchedule.GetLatestResetBoundary(nowLocal).Date;
            long dayNumber = (gameDay.Ticks / TimeSpan.TicksPerDay);
            int index = (int)(((dayNumber % ObjectiveRotation.Length) + ObjectiveRotation.Length) % ObjectiveRotation.Length);
            return GetDefinition(ObjectiveRotation[index]);
        }

        public static DailyObjectiveEvaluation EvaluateDailyObjective(DateTime nowLocal, IReadOnlyList<DailyTrianglePin> pins, TriangleMetrics metrics)
            => EvaluateDailyObjective(GetDailyObjective(nowLocal).ObjectiveType, pins, metrics);

        public static DailyObjectiveEvaluation EvaluateDailyObjective(DailyTriangleObjectiveType objectiveType, IReadOnlyList<DailyTrianglePin> pins, TriangleMetrics metrics)
        {
            bool completed = false;
            if (pins != null)
            {
                bool waterfront = false, nature = false, station = false, landmark = false;
                MapBiomeType firstBiome = MapBiomeType.Unknown;
                bool distinctBiomes = false;
                for (int i = 0; i < pins.Count; i++)
                {
                    DailyTrianglePin pin = pins[i];
                    waterfront |= pin.Biome == MapBiomeType.Waterfront;
                    nature |= pin.Biome == MapBiomeType.Nature;
                    station |= pin.SpotCategory == OnAirSpotCategory.Station;
                    landmark |= pin.SpotCategory == OnAirSpotCategory.Landmark;
                    if (pin.Biome != MapBiomeType.Unknown)
                    {
                        if (firstBiome == MapBiomeType.Unknown) firstBiome = pin.Biome;
                        else if (pin.Biome != firstBiome) distinctBiomes = true;
                    }
                }
                switch (objectiveType)
                {
                    case DailyTriangleObjectiveType.TouchWaterfront: completed = waterfront; break;
                    case DailyTriangleObjectiveType.TouchNature: completed = nature; break;
                    case DailyTriangleObjectiveType.IncludeStation: completed = station; break;
                    case DailyTriangleObjectiveType.IncludeLandmark: completed = landmark; break;
                    case DailyTriangleObjectiveType.BalancedShape:
                        ShapeBonusEvaluation shape = EvaluateShapeBonus(metrics);
                        completed = shape.RewardPoints > 0 && shape.RegularityRatio + ShapeThresholdEpsilon >= BalancedShapeThreshold;
                        break;
                    case DailyTriangleObjectiveType.TwoDistinctBiomes: completed = distinctBiomes; break;
                }
            }
            return new DailyObjectiveEvaluation(completed, GetDefinition(objectiveType));
        }

        public static WeeklyStreakEvaluation EvaluateWeeklyStreak(IReadOnlyList<string> settledGameDayDates, DateTime nowLocal)
        {
            DateTime gameDay = DailyResetSchedule.GetLatestResetBoundary(nowLocal).Date;
            DateTime weekStart = gameDay.AddDays(-(((int)gameDay.DayOfWeek + 6) % 7));
            DateTime weekEnd = weekStart.AddDays(7);
            HashSet<DateTime> distinct = new HashSet<DateTime>();
            if (settledGameDayDates != null)
            {
                for (int i = 0; i < settledGameDayDates.Count; i++)
                {
                    DateTime parsed;
                    if (DateTime.TryParseExact(settledGameDayDates[i], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                    {
                        DateTime date = parsed.Date;
                        if (date >= weekStart && date < weekEnd && date <= gameDay) distinct.Add(date);
                    }
                }
            }
            int count = distinct.Count;
            bool settledToday = distinct.Contains(gameDay);
            int reward = !settledToday ? 0 : count == 3 ? ThreeDayStreakBonusP : count == 5 ? FiveDayStreakBonusP : count == 7 ? SevenDayStreakBonusP : 0;
            int next = count < 3 ? 3 : count < 5 ? 5 : count < 7 ? 7 : 0;
            string status = next == 0 ? "이번 주 주간 보너스를 모두 달성했어요" : "이번 주 정산 " + count + "일 · " + next + "일 달성까지";
            return new WeeklyStreakEvaluation(count, next, reward, status);
        }

        public static DailyDepthSettlementSummary EvaluateSettlementDepth(
            DateTime nowLocal,
            IReadOnlyList<DailyTrianglePin> pins,
            TriangleMetrics metrics,
            IReadOnlyList<string> settledGameDayDates,
            bool includeTodayAsSettled)
        {
            ShapeBonusEvaluation shapeBonus = EvaluateShapeBonus(metrics);
            DailyObjectiveEvaluation dailyObjective = EvaluateDailyObjective(nowLocal, pins, metrics);

            IReadOnlyList<string> datesForStreak = settledGameDayDates;
            if (includeTodayAsSettled)
            {
                string todayGameDay = DailyResetSchedule.GetLatestResetBoundary(nowLocal).Date
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                List<string> combined = settledGameDayDates != null
                    ? new List<string>(settledGameDayDates.Count + 1)
                    : new List<string>(1);
                if (settledGameDayDates != null)
                {
                    for (int i = 0; i < settledGameDayDates.Count; i++)
                        combined.Add(settledGameDayDates[i]);
                }
                combined.Add(todayGameDay);
                datesForStreak = combined;
            }

            WeeklyStreakEvaluation weeklyStreak = EvaluateWeeklyStreak(datesForStreak, nowLocal);
            return new DailyDepthSettlementSummary(shapeBonus, dailyObjective, weeklyStreak);
        }

        private static DailyObjectiveDefinition GetDefinition(DailyTriangleObjectiveType type)
        {
            switch (type)
            {
                case DailyTriangleObjectiveType.TouchWaterfront: return new DailyObjectiveDefinition(type, "물가 탐험", "물가 근처에 핀 1개 이상 설치하기", WaterfrontObjectiveRewardP);
                case DailyTriangleObjectiveType.TouchNature: return new DailyObjectiveDefinition(type, "자연 탐험", "공원/자연 지형에 핀 1개 이상 설치하기", NatureObjectiveRewardP);
                case DailyTriangleObjectiveType.IncludeStation: return new DailyObjectiveDefinition(type, "방송 역 스팟", "방송 역 스팟 1곳 이상 포함하기", StationObjectiveRewardP);
                case DailyTriangleObjectiveType.IncludeLandmark: return new DailyObjectiveDefinition(type, "방송 명소 스팟", "방송 명소 스팟 1곳 이상 포함하기", LandmarkObjectiveRewardP);
                case DailyTriangleObjectiveType.BalancedShape: return new DailyObjectiveDefinition(type, "균형 삼각형", "균형 잡힌 삼각형 완성하기", BalancedObjectiveRewardP);
                case DailyTriangleObjectiveType.TwoDistinctBiomes: return new DailyObjectiveDefinition(type, "지형 연결", "서로 다른 지형 2곳 이상 연결하기", DistinctBiomesObjectiveRewardP);
                default: return new DailyObjectiveDefinition(type, string.Empty, string.Empty, 0);
            }
        }

        private static bool IsPositiveFinite(double value) => value > 0.0 && !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
