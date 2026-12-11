using System;
using System.Linq;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class GachaOddsLogicTests
    {
        [TestCase(0, 1)]
        [TestCase(89, 1)]
        [TestCase(90, 2)]
        [TestCase(98, 2)]
        [TestCase(99, 3)]
        public void RollLevel_MapsEveryRateBoundary(int roll, int expected)
        {
            Assert.AreEqual(expected, GachaOddsLogic.RollLevel(roll));
        }

        [Test]
        public void RollLevel_RejectsOutOfRangeRolls()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => GachaOddsLogic.RollLevel(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => GachaOddsLogic.RollLevel(100));
        }

        [Test]
        public void Constants_DescribeExactlyOneHundredPercent()
        {
            Assert.AreEqual(100, GachaOddsLogic.TotalWeight);
            Assert.AreEqual(100, GachaOddsLogic.Lv1RatePercent + GachaOddsLogic.Lv2RatePercent + GachaOddsLogic.Lv3RatePercent);
        }

        [Test]
        public void Roll_EnforcesPityAtFiftiethAndResetsAfterNaturalLv3()
        {
            Assert.AreEqual(3, GachaOddsLogic.Roll(1, 49, new Random(1)).Levels[0]);
            GachaPullResult natural = GachaOddsLogic.Roll(1, 29, new FixedRandom(99));
            Assert.AreEqual(0, natural.PityCounter);
            GachaPullResult one = GachaOddsLogic.Roll(1, 3, new FixedRandom(0));
            Assert.AreEqual(4, one.PityCounter);
        }

        [Test]
        public void GuidedPullGuaranteesBothPinTypesWithoutChangingPullCount()
        {
            bool[] allX = GuidedPullLogic.EnsurePAndX(new[] { false, false, false, false, false, false, false, false, false, false });
            bool[] allP = GuidedPullLogic.EnsurePAndX(new[] { true, true, true, true, true, true, true, true, true, true });
            Assert.IsTrue(Array.Exists(allX, isP => isP));
            Assert.IsTrue(Array.Exists(allX, isP => !isP));
            Assert.IsTrue(Array.Exists(allP, isP => isP));
            Assert.IsTrue(Array.Exists(allP, isP => !isP));
            Assert.AreEqual(10, allX.Length);
            Assert.AreEqual(10, allP.Length);
        }

        [Test]
        public void TenPull_GuaranteesLevelTwoOrHigherAndCountsPity()
        {
            GachaPullResult result = GachaOddsLogic.Roll(10, 0, new FixedRandom(0));
            Assert.GreaterOrEqual(Array.ConvertAll(result.Levels, level => level >= 2 ? 1 : 0).Sum(), 1);
            Assert.AreEqual(10, result.PityCounter);
            GachaPullResult pityInBatch = GachaOddsLogic.Roll(10, 45, new FixedRandom(0));
            Assert.AreEqual(3, pityInBatch.Levels[4]);
            Assert.AreEqual(5, pityInBatch.PityCounter);
        }

        private sealed class FixedRandom : Random
        {
            private readonly int value;
            public FixedRandom(int value) { this.value = value; }
            public override int Next(int minValue, int maxValue) => Math.Min(maxValue - 1, Math.Max(minValue, value));
        }
    }
}
