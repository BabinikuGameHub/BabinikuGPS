using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class OnboardingHintLogicTests
    {
        [Test]
        public void FirstPinHintOnlyShowsForNewPlayersWhoHaveNotSettledATriangle()
        {
            Assert.IsTrue(OnboardingHintLogic.ShouldShowFirstPinHint(true, 0));
            Assert.IsFalse(OnboardingHintLogic.ShouldShowFirstPinHint(false, 0));
            Assert.IsFalse(OnboardingHintLogic.ShouldShowFirstPinHint(true, 1));
        }
    }
}
