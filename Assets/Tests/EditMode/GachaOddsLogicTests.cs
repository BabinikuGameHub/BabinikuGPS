using System;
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
    }
}
