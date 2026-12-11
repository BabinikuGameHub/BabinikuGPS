using System;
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
        public void PinScale_ShrinksScreenFractionWhenZoomedOutAndStaysVisibleAtWorldScale()
        {
            const float refDist = 115f;
            float atRef = MapZoomLogic.PinScale(refDist, refDist);
            float atCity = MapZoomLogic.PinScale(refDist * 16f, refDist);     // zoom 13
            float atCountry = MapZoomLogic.PinScale(refDist * 2048f, refDist); // zoom 6
            float atWorld = MapZoomLogic.PinScale(refDist * 32768f, refDist);  // zoom 2

            // Screen size = PinScale / (distance / refDist) shrinks from street to country scale
            Assert.Less(atCountry / 2048f, atCity / 16f);
            Assert.Less(atCity / 16f, atRef);
            // Still visible (constant small screen fraction) at world scale
            Assert.AreEqual(atCountry / 2048f, atWorld / 32768f, 1e-4f);
            Assert.Greater(atWorld / 32768f, 0.15f);
            Assert.Less(atCountry / 2048f, 0.30f);
        }

        [Test]
        public void PinScale_IsMonotonicWithDistanceAndHandlesInvalidInputs()
        {
            const float refDist = 115f;
            float previous = MapZoomLogic.PinScale(refDist * 0.25f, refDist);
            for (float z = 18.5f; z >= 2f; z -= 0.5f)
            {
                float dist = refDist * (float)Math.Pow(2d, 17d - z);
                float s = MapZoomLogic.PinScale(dist, refDist);
                Assert.GreaterOrEqual(s, previous - 1e-5f, $"zoom {z}");
                previous = s;
            }

            Assert.Greater(MapZoomLogic.PinScale(0f, refDist), 0f);
            Assert.Greater(MapZoomLogic.PinScale(refDist, 0f), 0f);
            Assert.Greater(MapZoomLogic.PinScale(float.NaN, refDist), 0f);
            Assert.Greater(MapZoomLogic.PinScale(float.PositiveInfinity, refDist), 0f);
        }

        [Test]
        public void NearClip_GrowsWithDistanceButStaysUsable()
        {
            Assert.AreEqual(0.3f, MapZoomLogic.NearClipForDistance(115f), 1e-4f);
            Assert.GreaterOrEqual(MapZoomLogic.NearClipForDistance(3_000_000f), 60_000f);
            Assert.Less(MapZoomLogic.NearClipForDistance(3_000_000f), 3_000_000f);
        }

        [TestCase(150d, 100d, 17f)]
        [TestCase(15000d, 10000d, 10f)]
        [TestCase(2000000d, 1200000d, 3f)]
        public void FitZoom_CoversStreetCityAndWorldScaleBounds(double halfWidth, double halfDepth, float expectedAtOrBelowZoom)
        {
            double tanHalfFov = Math.Tan(55d * Math.PI / 360d);
            double sinPitch = Math.Sin(72d * Math.PI / 180d);
            const double aspect = 1.7d;
            const double padding = 1.45d;
            float zoom = MapZoomLogic.FitZoomForBounds(
                halfWidth, halfDepth, aspect, tanHalfFov, sinPitch, padding,
                referenceDistance: 115d, referenceZoom: 17d, minZoom: 2d, maxZoom: 18.5d);

            Assert.That(zoom, Is.LessThanOrEqualTo(expectedAtOrBelowZoom));
            Assert.That(zoom, Is.InRange(2f, 18.5f));
            double requiredDistance = Math.Max(
                halfDepth * sinPitch / tanHalfFov,
                halfWidth / (aspect * tanHalfFov)) * padding;
            double actualDistance = 115d * Math.Pow(2d, 17d - zoom);
            Assert.That(actualDistance, Is.GreaterThanOrEqualTo(requiredDistance - Math.Max(1d, requiredDistance * 1e-6d)));
        }

        [Test]
        public void FitZoom_ClampsInvalidAndExtremeBoundsSafely()
        {
            float empty = MapZoomLogic.FitZoomForBounds(0d, 0d, 1.7, 0.52, 0.95, 1.45, 115d, 17d, 2d, 18.5d);
            float huge = MapZoomLogic.FitZoomForBounds(double.MaxValue, double.MaxValue, 1.7, 0.52, 0.95, 1.45, 115d, 17d, 2d, 18.5d);
            float invalid = MapZoomLogic.FitZoomForBounds(double.NaN, double.PositiveInfinity, 1.7, 0.52, 0.95, 1.45, 115d, 17d, 2d, 18.5d);

            Assert.That(empty, Is.InRange(2f, 18.5f));
            Assert.AreEqual(2f, huge, 1e-6f);
            Assert.That(invalid, Is.InRange(2f, 18.5f));
        }
    }
}
