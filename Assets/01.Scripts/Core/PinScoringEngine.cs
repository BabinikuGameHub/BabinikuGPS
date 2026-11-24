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
        public readonly int TotalScore;

        public int BaseAreaRounded => (int)Math.Round(BaseAreaSqM, MidpointRounding.ToEven);
        public int AreaBonusRounded => (int)Math.Round(AreaBonusP, MidpointRounding.ToEven);

        public PinScoreBreakdown(double baseAreaSqM, double areaBonusP, double multiplierX, int totalScore)
        {
            BaseAreaSqM = baseAreaSqM;
            AreaBonusP = areaBonusP;
            MultiplierX = multiplierX;
            TotalScore = totalScore;
        }
    }

    /// <summary>
    /// Evaluates triangle pin abilities in two deterministic passes (additive P/X first,
    /// multiplicative X second) so pin drop order never changes the settled score.
    /// </summary>
    public static class PinScoringEngine
    {
        public static PinScoreBreakdown Evaluate(double baseAreaSqM, IReadOnlyList<PinAbilityStep> steps)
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

            double rawTotal = (safeBase + areaPlus) * multiplier;
            if (double.IsNaN(rawTotal) || double.IsInfinity(rawTotal) || rawTotal <= 0.0)
                return new PinScoreBreakdown(safeBase, areaPlus, multiplier, 0);

            int total = rawTotal >= int.MaxValue
                ? int.MaxValue
                : (int)Math.Round(rawTotal, MidpointRounding.ToEven);

            return new PinScoreBreakdown(safeBase, areaPlus, multiplier, total);
        }
    }
}
