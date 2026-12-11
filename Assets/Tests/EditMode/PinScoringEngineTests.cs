using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class PinScoringEngineTests
    {
        [Test]
        public void Evaluate_ClampsAndRoundsToLongRange()
        {
            PinScoreBreakdown huge = PinScoringEngine.Evaluate(double.MaxValue, null);
            Assert.AreEqual(long.MaxValue, huge.TotalScore);
            Assert.AreEqual(long.MaxValue, huge.BasePointsRounded);
            PinScoreBreakdown midpoint = PinScoringEngine.Evaluate(2.5, null);
            Assert.AreEqual(2L, midpoint.TotalScore);
        }

        [Test]
        public void SaturatingAdd_DoesNotWrapAtEitherBoundary()
        {
            Assert.AreEqual(long.MaxValue, PinScoringEngine.SaturatingAdd(long.MaxValue - 1, 2));
            Assert.AreEqual(long.MinValue, PinScoringEngine.SaturatingAdd(long.MinValue + 1, -2));
            Assert.AreEqual(long.MaxValue, PinScoringEngine.SaturatingAddNonNegative(long.MaxValue - 1, 2));
            Assert.AreEqual(long.MaxValue - 1, PinScoringEngine.SaturatingAddNonNegative(long.MaxValue - 1, -9));
        }

        [Test]
        public void Evaluate_MultiplicativeXAfterAdditiveX_IsOrderIndependent()
        {
            PinAbilityStep kumir = new PinAbilityStep(p => p + 500.0, null, false);
            PinAbilityStep ahab = new PinAbilityStep(null, x => x + 4.0, false);
            PinAbilityStep saruko = new PinAbilityStep(null, x => x * 2.0, true);

            // Base = 1000, P = +500 => 1500; additive X = 1 + 4 = 5; Saruko * 2 => 10; total = 15000.
            PinScoreBreakdown sarukoFirst = PinScoringEngine.Evaluate(
                1000.0,
                new List<PinAbilityStep> { saruko, ahab, kumir });
            PinScoreBreakdown sarukoLast = PinScoringEngine.Evaluate(
                1000.0,
                new List<PinAbilityStep> { kumir, ahab, saruko });

            Assert.AreEqual(15000, sarukoFirst.TotalScore);
            Assert.AreEqual(sarukoFirst.TotalScore, sarukoLast.TotalScore);
            Assert.AreEqual(500.0, sarukoFirst.AreaBonusP, 1e-6);
            Assert.AreEqual(10.0, sarukoFirst.MultiplierX, 1e-6);
        }

        [Test]
        public void Evaluate_MultipleMultiplicativeXSteps_StackMultiplicativelyAfterAdditives()
        {
            PinAbilityStep ahab = new PinAbilityStep(null, x => x + 2.0, false);       // X: 1 -> 3
            PinAbilityStep saruko1 = new PinAbilityStep(null, x => x * 1.3, true);    // X: * 1.3
            PinAbilityStep saruko3 = new PinAbilityStep(null, x => x * 2.0, true);    // X: * 2.0

            PinScoreBreakdown breakdown = PinScoringEngine.Evaluate(
                100.0,
                new List<PinAbilityStep> { saruko1, ahab, saruko3 });

            // X = (1 + 2) * 1.3 * 2.0 = 7.8; Total = 100 * 7.8 = 780
            Assert.AreEqual(7.8, breakdown.MultiplierX, 1e-6);
            Assert.AreEqual(780, breakdown.TotalScore);
        }

        [Test]
        public void Evaluate_ZeroOrNaNAreaWithAdditiveBonus_ClampsBaseSafely()
        {
            PinAbilityStep kumir = new PinAbilityStep(p => p + 200.0, null, false);
            PinScoreBreakdown breakdown = PinScoringEngine.Evaluate(
                double.NaN,
                new List<PinAbilityStep> { kumir });

            Assert.AreEqual(0.0, breakdown.BasePoints, 1e-6);
            Assert.AreEqual(200, breakdown.TotalScore);
        }
    }
}
