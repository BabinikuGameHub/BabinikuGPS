using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class MapZoomLogicTests
    {
        [Test]
        public void ZoomRange_IsWorldToStreet()
        {
            Assert.AreEqual(2f, MapZoomLogic.MinZoom, 1e-6f);
            Assert.AreEqual(18.5f, MapZoomLogic.MaxZoom, 1e-6f);
            Assert.AreEqual(2f, MapZoomLogic.ClampZoom(-5f), 1e-6f);
            Assert.AreEqual(18.5f, MapZoomLogic.ClampZoom(40f), 1e-6f);
            Assert.AreEqual(9.25f, MapZoomLogic.ClampZoom(9.25f), 1e-6f);
        }

        [Test]
        public void ZoomStepMultiplier_IsOneAtCityLevelAndGrowsWhenZoomedOut()
        {
            Assert.AreEqual(1f, MapZoomLogic.ZoomStepMultiplier(18.5f), 1e-6f);
            Assert.AreEqual(1f, MapZoomLogic.ZoomStepMultiplier(14f), 1e-6f);
            Assert.Greater(MapZoomLogic.ZoomStepMultiplier(10f), 1.5f);
            Assert.Greater(MapZoomLogic.ZoomStepMultiplier(2f), MapZoomLogic.ZoomStepMultiplier(10f));
            Assert.LessOrEqual(MapZoomLogic.ZoomStepMultiplier(2f), 4f);
        }

        [Test]
        public void ZoomStepMultiplier_NeverDecreasesAsZoomDrops()
        {
            float previous = MapZoomLogic.ZoomStepMultiplier(18.5f);
            for (float z = 18f; z >= 2f; z -= 0.5f)
            {
                float m = MapZoomLogic.ZoomStepMultiplier(z);
                Assert.GreaterOrEqual(m, previous - 1e-6f, $"zoom {z}");
                previous = m;
            }
        }

        [Test]
        public void Pitch_KeepsCityTiltAndBlendsToTopDown()
        {
            Assert.AreEqual(42f, MapZoomLogic.PitchForZoom(18.5f), 1e-3f);
            Assert.AreEqual(62f, MapZoomLogic.PitchForZoom(13f), 1e-3f);
            Assert.AreEqual(MapZoomLogic.TopDownPitch, MapZoomLogic.PitchForZoom(8f), 1e-3f);
            Assert.AreEqual(MapZoomLogic.TopDownPitch, MapZoomLogic.PitchForZoom(2f), 1e-3f);
            Assert.That(MapZoomLogic.TopDownPitch, Is.InRange(85f, 90f));
        }

        [Test]
        public void Pitch_IsMonotonicAndContinuous()
        {
            float previous = MapZoomLogic.PitchForZoom(18.5f);
            for (float z = 18.4f; z >= 2f; z -= 0.1f)
            {
                float p = MapZoomLogic.PitchForZoom(z);
                Assert.GreaterOrEqual(p, previous - 1e-4f, $"zoom {z}");
                Assert.Less(p - previous, 3f, $"jump near zoom {z}");
                previous = p;
            }
        }

        [Test]
        public void Orbit_IsFreeInCityAndLockedAtWorldScale()
        {
            Assert.IsTrue(MapZoomLogic.IsOrbitAllowed(17f));
            Assert.IsTrue(MapZoomLogic.IsOrbitAllowed(12f));
            Assert.IsFalse(MapZoomLogic.IsOrbitAllowed(9f));
            Assert.IsFalse(MapZoomLogic.IsOrbitAllowed(2f));
            Assert.AreEqual(1f, MapZoomLogic.OrbitFactor(14f), 1e-6f);
            Assert.AreEqual(0f, MapZoomLogic.OrbitFactor(9f), 1e-6f);
            float mid = MapZoomLogic.OrbitFactor(10.5f);
            Assert.That(mid, Is.GreaterThan(0f).And.LessThan(1f));
        }

        [Test]
        public void EffectiveYaw_EasesToNorthUpWhenZoomedOut()
        {
            Assert.AreEqual(75f, MapZoomLogic.EffectiveYaw(75f, 16f), 1e-4f);
            Assert.AreEqual(0f, MapZoomLogic.EffectiveYaw(75f, 5f), 1e-4f);
            // 350 degrees is 10 degrees west of north, not 350 degrees of rotation.
            Assert.AreEqual(-10f, MapZoomLogic.EffectiveYaw(350f, 16f), 1e-3f);
            Assert.AreEqual(0f, MapZoomLogic.EffectiveYaw(350f, 3f), 1e-4f);
            float eased = MapZoomLogic.EffectiveYaw(90f, 10.5f);
            Assert.That(eased, Is.GreaterThan(0f).And.LessThan(90f));
        }

        [Test]
        public void DetailVisibility_FollowsZoom()
        {
            Assert.IsTrue(MapZoomLogic.ShowCityDetail(17f));
            Assert.IsTrue(MapZoomLogic.ShowCityDetail(13f));
            Assert.IsFalse(MapZoomLogic.ShowCityDetail(12.9f));
            Assert.IsFalse(MapZoomLogic.ShowCityDetail(2f));
            Assert.IsTrue(MapZoomLogic.ShowPlayerAsCharacter(13f));
            Assert.IsFalse(MapZoomLogic.ShowPlayerAsCharacter(9f));
        }

        [Test]
        public void MarkerScale_KeepsScreenSizeOnceCameraIsFartherThanReference()
        {
            Assert.AreEqual(1f, MapZoomLogic.MarkerScale(60f, 115f), 1e-6f);
            Assert.AreEqual(1f, MapZoomLogic.MarkerScale(115f, 115f), 1e-6f);
            Assert.AreEqual(4f, MapZoomLogic.MarkerScale(460f, 115f), 1e-4f);
            Assert.AreEqual(1f, MapZoomLogic.MarkerScale(500f, 0f), 1e-6f);
        }

        [Test]
        public void NearClip_GrowsWithDistanceButStaysUsable()
        {
            Assert.AreEqual(0.3f, MapZoomLogic.NearClipForDistance(115f), 1e-4f);
            Assert.Greater(MapZoomLogic.NearClipForDistance(3_000_000f), 1000f);
            Assert.Less(MapZoomLogic.NearClipForDistance(3_000_000f), 3_000_000f);
        }
    }
}
