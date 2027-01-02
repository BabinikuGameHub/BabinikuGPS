using System;
using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class MovementSafetyLogicTests
    {
        private const double BaseLat = 37.5665;
        private const double BaseLon = 126.9780;
        private const double DegLatPerMeter = 180.0 / (Math.PI * GeoTriangleMath.EarthRadiusMeters);

        [TestCase(4.5, false)]
        [TestCase(12.0, false)]
        [TestCase(25.0, false)]
        [TestCase(25.1, true)]
        public void Evaluate_UsesStrictSpeedThreshold(double speedKmh, bool blocked)
        {
            MovementSafetyResult result = MovementSafetyLogic.Evaluate(MovingSamples(speedKmh, 2), 2.0);

            Assert.AreEqual(blocked, !result.CanPlacePin);
            Assert.AreEqual(blocked ? MovementBlockReason.SpeedTooHigh : MovementBlockReason.None, result.Reason);
            Assert.AreEqual(speedKmh, result.FilteredSpeedKmh, 0.15);
            AssertMessageMatchesAccess(result);
        }

        [Test]
        public void ComputeFilteredSpeedKmh_MedianSuppressesOneCoordinateSpike()
        {
            List<GpsMovementSample> samples = new List<GpsMovementSample>
            {
                Point(0, 0), Point(1.25, 1), Point(2.5, 2), Point(1000, 3), Point(5.0, 4), Point(6.25, 5)
            };

            double speed = MovementSafetyLogic.ComputeFilteredSpeedKmh(samples, 5.0);

            Assert.AreEqual(4.5, speed, 0.15);
            Assert.IsTrue(MovementSafetyLogic.Evaluate(samples, 5.0).CanPlacePin);
        }

        [Test]
        public void Evaluate_SustainedDrivingBlocksAndReturningToWalkingClearsBlock()
        {
            MovementSafetyResult driving = MovementSafetyLogic.Evaluate(MovingSamples(60.0, 5), 5.0);
            MovementSafetyResult walking = MovementSafetyLogic.Evaluate(MovingSamples(4.5, 5), 5.0);

            Assert.AreEqual(MovementBlockReason.SpeedTooHigh, driving.Reason);
            Assert.IsFalse(driving.CanPlacePin);
            Assert.IsTrue(walking.CanPlacePin);
        }

        [Test]
        public void ComputeFilteredSpeedKmh_EmptyOrSingleSampleReturnsZeroUnlessFreshReportedSpeedExists()
        {
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(null, 1.0));
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(new GpsMovementSample[0], 1.0));
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(new[] { Point(0, 0) }, 0.0));

            double reported = MovementSafetyLogic.ComputeFilteredSpeedKmh(
                new[] { new GpsMovementSample(BaseLat, BaseLon, 0, 5.0) }, 1.0);
            Assert.AreEqual(18.0, reported, 1e-9);

            double poorAccuracyReported = MovementSafetyLogic.ComputeFilteredSpeedKmh(
                new[] { new GpsMovementSample(BaseLat, BaseLon, 0, 5.0, double.PositiveInfinity) }, 1.0);
            Assert.AreEqual(0.0, poorAccuracyReported);
        }

        [Test]
        public void ComputeFilteredSpeedKmh_IgnoresZeroNegativeDtAndStaleSegments()
        {
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(
                new[] { Point(0, 0), Point(100, 0) }, 0.0));
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(
                new[] { Point(100, 1), Point(0, 0) }, 1.0));
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(
                new[] { Point(0, 0), Point(100, 100) }, 140.0));
        }

        [Test]
        public void ComputeFilteredSpeedKmh_IgnoresNonFiniteCoordinatesAndReportedSpeeds()
        {
            GpsMovementSample invalidCoordinates = new GpsMovementSample(double.NaN, BaseLon, 0);
            GpsMovementSample infiniteCoordinates = new GpsMovementSample(BaseLat, double.PositiveInfinity, 1);
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(
                new[] { invalidCoordinates, infiniteCoordinates }, 1.0));

            GpsMovementSample invalidSpeed = new GpsMovementSample(BaseLat, BaseLon, 0, double.NaN);
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(new[] { invalidSpeed }, 0));
            GpsMovementSample infiniteSpeed = new GpsMovementSample(BaseLat, BaseLon, 0, double.PositiveInfinity);
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(new[] { infiniteSpeed }, 0));
        }

        [Test]
        public void ComputeFilteredSpeedKmh_SkipsPoorAccuracySegments()
        {
            GpsMovementSample good = new GpsMovementSample(BaseLat, BaseLon, 0, double.NaN, 5);
            GpsMovementSample poor = new GpsMovementSample(BaseLat + DegLatPerMeter * 100, BaseLon, 1, double.NaN, 100);

            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(new[] { good, poor }, 1.0));

            GpsMovementSample infiniteAccuracy = new GpsMovementSample(
                BaseLat, BaseLon, 0, double.NaN, double.PositiveInfinity);
            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(
                new[] { infiniteAccuracy, Point(10, 1) }, 1.0));
        }

        [Test]
        public void Evaluate_AcceptsCustomThreshold()
        {
            MovementSafetyResult result = MovementSafetyLogic.Evaluate(MovingSamples(12.0, 2), 2.0,
                maxSpeedKmh: 10.0);

            Assert.IsFalse(result.CanPlacePin);
            Assert.AreEqual(MovementBlockReason.SpeedTooHigh, result.Reason);
        }

        [Test]
        public void Evaluate_MockLocationBlocksUnlessDeveloperOverrideIsEnabled()
        {
            MovementSafetyResult blocked = MovementSafetyLogic.Evaluate(MovingSamples(4.5, 2), 2.0,
                isMockLocation: true);
            MovementSafetyResult allowed = MovementSafetyLogic.Evaluate(MovingSamples(4.5, 2), 2.0,
                isMockLocation: true, allowMockLocationForDev: true);

            Assert.AreEqual(MovementBlockReason.MockLocationDetected, blocked.Reason);
            Assert.IsFalse(blocked.CanPlacePin);
            Assert.IsTrue(allowed.CanPlacePin);
            Assert.AreEqual(MovementBlockReason.None, allowed.Reason);
            AssertMessageMatchesAccess(blocked);
            AssertMessageMatchesAccess(allowed);
        }

        [Test]
        public void Evaluate_MockLocationHasPriorityOverHighSpeed()
        {
            MovementSafetyResult result = MovementSafetyLogic.Evaluate(MovingSamples(60.0, 2), 2.0,
                isMockLocation: true);

            Assert.AreEqual(MovementBlockReason.MockLocationDetected, result.Reason);
            Assert.IsFalse(result.CanPlacePin);
            AssertMessageMatchesAccess(result);
        }

        [Test]
        public void ComputeFilteredSpeedKmh_SkipsCrossEpoch300mPair()
        {
            var prev = new GpsMovementSample(BaseLat, BaseLon, 1.0, double.NaN, 10.0, trackingEpochNanos: 100L);
            var next = new GpsMovementSample(BaseLat + DegLatPerMeter * 300.0, BaseLon, 2.0, double.NaN, 10.0, trackingEpochNanos: 200L);

            Assert.AreEqual(0.0, MovementSafetyLogic.ComputeFilteredSpeedKmh(new[] { prev, next }, 2.0));
            Assert.IsTrue(MovementSafetyLogic.Evaluate(new[] { prev, next }, 2.0).CanPlacePin);

            // Disallowed mock sample still blocks even across epochs.
            MovementSafetyResult mockBlocked = MovementSafetyLogic.Evaluate(new[] { prev, next }, 2.0, isMockLocation: true);
            Assert.IsFalse(mockBlocked.CanPlacePin);
            Assert.AreEqual(MovementBlockReason.MockLocationDetected, mockBlocked.Reason);

            // Same-epoch fast pair still blocks.
            var sameEpochNext = new GpsMovementSample(BaseLat + DegLatPerMeter * 300.0, BaseLon, 2.0, double.NaN, 10.0, trackingEpochNanos: 100L);
            MovementSafetyResult fastBlocked = MovementSafetyLogic.Evaluate(new[] { prev, sameEpochNext }, 2.0);
            Assert.IsFalse(fastBlocked.CanPlacePin);
            Assert.AreEqual(MovementBlockReason.SpeedTooHigh, fastBlocked.Reason);
        }

        private static List<GpsMovementSample> MovingSamples(double speedKmh, int sampleCount)
        {
            double metersPerSecond = speedKmh / 3.6;
            List<GpsMovementSample> samples = new List<GpsMovementSample>();
            for (int i = 0; i < sampleCount; i++)
                samples.Add(Point(metersPerSecond * i, i));
            return samples;
        }

        private static GpsMovementSample Point(double northMeters, double timestamp)
        {
            return new GpsMovementSample(BaseLat + northMeters * DegLatPerMeter, BaseLon, timestamp,
                double.NaN, 5.0);
        }

        private static void AssertMessageMatchesAccess(MovementSafetyResult result)
        {
            if (result.CanPlacePin)
                Assert.AreEqual(string.Empty, result.KoreanMessage);
            else
                Assert.IsNotEmpty(result.KoreanMessage);
        }
    }
}
