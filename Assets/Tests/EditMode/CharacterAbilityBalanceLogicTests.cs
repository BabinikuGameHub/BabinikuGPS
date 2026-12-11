using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class CharacterAbilityBalanceLogicTests
    {
        private static readonly string[] XFamilies = { "Ahab", "Hoshia", "Lemomi", "Soruka", "Saruko" };

        [TestCase(1, 2.25, 2.55)]
        [TestCase(2, 3.0, 3.55)]
        [TestCase(3, 4.0, 4.0)]
        public void RealUniqueFamilyXSquadsFollowPlannerMultiplierTargets(int level, double minimum, double maximum)
        {
            List<string> squad = new List<string>(3);
            EvaluateCombinations(0, level, minimum, maximum, squad);
        }

        private static void EvaluateCombinations(int start, int level, double minimum, double maximum, List<string> squad)
        {
            if (squad.Count == 3)
            {
                List<PinAbilityStep> steps = new List<PinAbilityStep>();
                foreach (string family in squad)
                {
                    int[] otherLevels = { level, level };
                    double addition = CharacterAbilityBalanceLogic.GetAdditiveBonus(family, level, otherLevels, false, 2, EconomyConfig.Default);
                    bool multiplicative = family == "Saruko";
                    double multiplier = multiplicative
                        ? CharacterAbilityBalanceLogic.GetSarukoMultiplier(level, EconomyConfig.Default)
                        : 1.0;
                    steps.Add(new PinAbilityStep(null, x => multiplicative ? x * multiplier : x + addition, multiplicative));
                }

                PinScoreBreakdown result = PinScoringEngine.EvaluateEconomy(0, 0, steps, EconomyConfig.Default);
                Assert.That(result.MultiplierX, Is.InRange(minimum, maximum),
                    $"Unexpected Lv.{level} X multiplier for {string.Join(" + ", squad)}.");
                return;
            }

            for (int i = start; i < XFamilies.Length; i++)
            {
                squad.Add(XFamilies[i]);
                EvaluateCombinations(i + 1, level, minimum, maximum, squad);
                squad.RemoveAt(squad.Count - 1);
            }
        }
    }
}
