using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class CharacterPromotionLogicTests
    {
        [Test]
        public void TryComputePromotion_FiveAvailableCopies_ConsumesFiveAndGrantsNextLevel()
        {
            bool ok = CharacterPromotionLogic.TryComputePromotion(
                currentLevel: 1,
                currentSourceOwned: 5,
                currentSourceDeployed: 0,
                currentTargetOwned: 0,
                hasNextLevelTarget: true,
                out int nextSource,
                out int nextTarget);

            Assert.IsTrue(ok);
            Assert.AreEqual(0, nextSource);
            Assert.AreEqual(1, nextTarget);
        }

        [Test]
        public void CanPromote_BlocksWhenOneCopyIsDeployedOnMap()
        {
            // 5 owned - 1 deployed = 4 available (< 5 required)
            Assert.AreEqual(4, CharacterPromotionLogic.GetAvailableForPromotion(5, 1));
            Assert.IsFalse(CharacterPromotionLogic.CanPromote(1, 5, 1, true));

            bool ok = CharacterPromotionLogic.TryComputePromotion(
                1, 5, 1, 2, true, out int nextSource, out int nextTarget);
            Assert.IsFalse(ok);
            Assert.AreEqual(5, nextSource);
            Assert.AreEqual(2, nextTarget);
        }

        [Test]
        public void TryComputePromotion_SixOwnedWithOneDeployed_SucceedsAndKeepsDeployedCopy()
        {
            bool ok = CharacterPromotionLogic.TryComputePromotion(
                currentLevel: 2,
                currentSourceOwned: 6,
                currentSourceDeployed: 1,
                currentTargetOwned: 1,
                hasNextLevelTarget: true,
                out int nextSource,
                out int nextTarget);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, nextSource);
            Assert.AreEqual(2, nextTarget);
        }

        [Test]
        public void CanPromote_BlocksAtMaxLevelOrMissingTarget()
        {
            Assert.IsFalse(CharacterPromotionLogic.CanPromote(3, 10, 0, true));
            Assert.IsFalse(CharacterPromotionLogic.CanPromote(2, 10, 0, false));
            Assert.IsFalse(CharacterPromotionLogic.CanPromote(0, 10, 0, true));
            Assert.AreEqual(0, CharacterPromotionLogic.GetAvailableForPromotion(-2, 3));
        }

        [Test]
        public void NormalizeCharacterBaseName_StripsLevelSuffixVariants()
        {
            Assert.AreEqual("에이하브", CharacterPromotionLogic.NormalizeCharacterBaseName("에이하브"));
            Assert.AreEqual("에이하브", CharacterPromotionLogic.NormalizeCharacterBaseName("에이하브 Lv.2"));
            Assert.AreEqual("다밍", CharacterPromotionLogic.NormalizeCharacterBaseName("다밍 Lv.3"));
            Assert.AreEqual("호시아", CharacterPromotionLogic.NormalizeCharacterBaseName("호시아 lv2"));
            Assert.AreEqual("사루코", CharacterPromotionLogic.NormalizeCharacterBaseName("  사루코   lv. 3 "));
            Assert.AreEqual(string.Empty, CharacterPromotionLogic.NormalizeCharacterBaseName("   "));
        }

        [Test]
        public void FanTokens_OnlyConvertUnneededLevelThreeDuplicates()
        {
            Assert.AreEqual(0, FanTokenLogic.GetConvertibleCopies(1, 10, 0));
            Assert.AreEqual(0, FanTokenLogic.GetConvertibleCopies(2, 10, 0));
            Assert.AreEqual(0, FanTokenLogic.GetConvertibleCopies(3, 1, 0));
            Assert.AreEqual(3, FanTokenLogic.GetConvertibleCopies(3, 4, 1));
        }

        [Test]
        public void FanTokens_ConvertNewCopiesEvenWhenAnotherCopyIsDeployed()
        {
            Assert.AreEqual(3, FanTokenLogic.GetConvertibleCopies(3, 4, 1));
            Assert.AreEqual(1, FanTokenLogic.GetConvertibleCopies(3, 2, 1));
            Assert.AreEqual(0, FanTokenLogic.GetConvertibleCopies(3, 1, 1));
        }
    }
}
