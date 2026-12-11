using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public readonly struct PinAbilityStep
    {
        public readonly Func<double, double> ApplyP;
        public readonly Func<double, double> ApplyX;
        public readonly bool IsMultiplicativeX;

        public PinAbilityStep(
            Func<double, double> applyP,
            Func<double, double> applyX,
            bool isMultiplicativeX)
        {
            ApplyP = applyP;
            ApplyX = applyX;
            IsMultiplicativeX = isMultiplicativeX;
        }
    }

    public readonly struct PinScoreBreakdown
    {
        public readonly double BaseAreaSqM;
        public readonly double AreaBonusP;
        public readonly double MultiplierX;
        public readonly long TotalScore;

        public long BaseAreaRounded => ClampDoubleToNonNegativeLong(Math.Round(BaseAreaSqM, MidpointRounding.ToEven));
        public long AreaBonusRounded => ClampDoubleToNonNegativeLong(Math.Round(AreaBonusP, MidpointRounding.ToEven));

        public PinScoreBreakdown(double baseAreaSqM, double areaBonusP, double multiplierX, long totalScore)
        {
            BaseAreaSqM = baseAreaSqM;
            AreaBonusP = areaBonusP;
            MultiplierX = multiplierX;
            TotalScore = totalScore;
        }

        private static long ClampDoubleToNonNegativeLong(double value)
        {
            if (double.IsNaN(value) || value <= 0.0) return 0L;
            if (double.IsInfinity(value) || value >= 9223372036854774784.0) return long.MaxValue;
            return (long)value;
        }
    }

    /// <summary>
    /// Evaluates triangle pin abilities in two deterministic passes (additive P/X first,
    /// multiplicative X second) so pin drop order never changes the settled score.
    /// </summary>
    public static class PinScoringEngine
    {
        public static PinScoreBreakdown EvaluateEconomy(double baseAreaSqM, double longestLegMeters,
            IReadOnlyList<PinAbilityStep> steps, EconomyConfig config, int completedResetDays = int.MaxValue)
        {
            config = config ?? EconomyConfig.Default;
            double effectiveArea = EconomyCurve.EffectiveArea(baseAreaSqM, longestLegMeters, config);
            double sqrtArea = Math.Sqrt(effectiveArea);
            double softCap = Math.Max(1, config.sqrtAreaSoftCapMeters);
            double curvedBase = sqrtArea / (1.0 + sqrtArea / softCap) * Math.Max(0, config.pointsPerSqrtSquareMeter);
            PinScoreBreakdown breakdown = Evaluate(curvedBase, steps, Math.Max(1, config.maxSquadMultiplier));
            if (completedResetDays >= 0 && completedResetDays < Math.Max(0, config.firstWeekDays))
            {
                double boosted = breakdown.TotalScore * Math.Max(1, config.firstWeekMultiplier);
                long total = double.IsInfinity(boosted) || boosted >= long.MaxValue
                    ? long.MaxValue : (long)Math.Round(boosted, MidpointRounding.ToEven);
                return new PinScoreBreakdown(breakdown.BaseAreaSqM, breakdown.AreaBonusP, breakdown.MultiplierX, total);
            }
            return breakdown;
        }

        public static PinScoreBreakdown Evaluate(double baseAreaSqM, IReadOnlyList<PinAbilityStep> steps)
            => Evaluate(baseAreaSqM, steps, double.MaxValue);

        private static PinScoreBreakdown Evaluate(double baseAreaSqM, IReadOnlyList<PinAbilityStep> steps, double maxMultiplier)
        {
            double safeBase = double.IsNaN(baseAreaSqM) || double.IsInfinity(baseAreaSqM)
                ? 0.0
                : Math.Max(0.0, baseAreaSqM);

            double areaPlus = 0.0;
            double multiplier = 1.0;

            if (steps != null && steps.Count > 0)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    bool wantMultiplicative = pass == 1;
                    for (int i = 0; i < steps.Count; i++)
                    {
                        PinAbilityStep step = steps[i];
                        if (step.IsMultiplicativeX != wantMultiplicative)
                            continue;

                        if (step.ApplyP != null)
                            areaPlus = step.ApplyP(areaPlus);
                        if (step.ApplyX != null)
                            multiplier = step.ApplyX(multiplier);
                    }
                }
            }

            multiplier = Math.Max(1, Math.Min(maxMultiplier, multiplier));
            double rawTotal = (safeBase + areaPlus) * multiplier;
            long total = ClampDoubleToNonNegativeLong(Math.Round(rawTotal, MidpointRounding.ToEven));

            return new PinScoreBreakdown(safeBase, areaPlus, multiplier, total);
        }

        private static long ClampDoubleToNonNegativeLong(double value)
        {
            if (double.IsNaN(value) || value <= 0.0) return 0L;
            if (double.IsInfinity(value) || value >= 9223372036854774784.0) return long.MaxValue;
            return (long)value;
        }

        public static long SaturatingAdd(long a, long b)
        {
            if (b > 0 && a > long.MaxValue - b) return long.MaxValue;
            if (b < 0 && a < long.MinValue - b) return long.MinValue;
            return a + b;
        }

        public static long SaturatingAddNonNegative(long current, long delta)
        {
            current = Math.Max(0L, current);
            return SaturatingAdd(current, Math.Max(0L, delta));
        }
    }
}
