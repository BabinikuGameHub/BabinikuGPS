using System;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class GpsFixLogicTests
    {
        private static readonly GpsBannerConfig DefaultBanner = GpsBannerConfig.Default;

        [Test]
        public void IsFixUsable_FalseWhenNoFixOrStale()
        {
            Assert.IsFalse(GpsBannerState.IsFixUsable(false, 0.0, 10f, DefaultBanner));
            Assert.IsFalse(GpsBannerState.IsFixUsable(true, -1.0, 10f, DefaultBanner));
            Assert.IsFalse(GpsBannerState.IsFixUsable(true, double.NaN, 10f, DefaultBanner));
            Assert.IsFalse(GpsBannerState.IsFixUsable(true, DefaultBanner.StaleFixTimeoutSeconds + 0.1, 10f, DefaultBanner));
        }

        [Test]
        public void IsFixUsable_TrueWhenAccuracyUnderBoundOrRecent()
        {
            // Good indoor accuracy (45m <= 100m), even if user stood still for 30s (within 60s stale timeout)
            Assert.IsTrue(GpsBannerState.IsFixUsable(true, 30.0, 45f, DefaultBanner));

            // Coarse network fix (> 100m) is still usable while recent (<= 15s)
            Assert.IsTrue(GpsBannerState.IsFixUsable(true, 5.0, 180f, DefaultBanner));

            // Coarse network fix (> 100m) becomes unusable once no longer recent (> 15s)
            Assert.IsFalse(GpsBannerState.IsFixUsable(true, 20.0, 180f, DefaultBanner));

            // Unknown accuracy (0m, e.g. editor/mock) is usable while recent
            Assert.IsTrue(GpsBannerState.IsFixUsable(true, 5.0, 0f, DefaultBanner));
        }

        [Test]
        public void BannerState_StartupGraceAndClearOnFix()
        {
            var state = new GpsBannerState();

            // Within startup grace period: hidden even without fix
            Assert.AreEqual(
                GpsBannerStatus.Hidden,
                state.Evaluate(true, false, double.PositiveInfinity, 0f, 1.0, 0.5, DefaultBanner));

            // Past startup grace period without fix: shows searching banner
            Assert.AreEqual(
                GpsBannerStatus.SearchingForSignal,
                state.Evaluate(true, false, double.PositiveInfinity, 0f, 4.5, 0.5, DefaultBanner));

            // Usable fix arrives: immediately clears banner
            Assert.AreEqual(
                GpsBannerStatus.Hidden,
                state.Evaluate(true, true, 0.2, 35f, 5.0, 0.5, DefaultBanner));
        }

        [Test]
        public void BannerState_HysteresisDelaysWarningOnBriefDropout()
        {
            var state = new GpsBannerState();

            // Establish a usable fix first
            Assert.AreEqual(
                GpsBannerStatus.Hidden,
                state.Evaluate(true, true, 0.5, 20f, 1.0, 0.5, DefaultBanner));

            // Fix becomes unusable (stale > 60s): stays hidden during hysteresis window (< 5s)
            Assert.AreEqual(
                GpsBannerStatus.Hidden,
                state.Evaluate(true, true, 65.0, 20f, 66.0, 2.0, DefaultBanner));
            Assert.AreEqual(
                GpsBannerStatus.Hidden,
                state.Evaluate(true, true, 67.0, 20f, 68.0, 2.0, DefaultBanner));

            // Exceeds 5s continuously without usable fix -> shows banner
            Assert.AreEqual(
                GpsBannerStatus.SearchingForSignal,
                state.Evaluate(true, true, 68.5, 20f, 69.5, 1.5, DefaultBanner));

            // New usable fix arrives -> clears immediately and resets hysteresis
            Assert.AreEqual(
                GpsBannerStatus.Hidden,
                state.Evaluate(true, true, 0.1, 25f, 70.0, 0.5, DefaultBanner));

            // Another brief 2s dropout is hidden again
            Assert.AreEqual(
                GpsBannerStatus.Hidden,
                state.Evaluate(true, true, 65.0, 25f, 135.0, 2.0, DefaultBanner));
        }

        [Test]
        public void BannerState_PermissionDisabledOverridesImmediately()
        {
            var state = new GpsBannerState();
            Assert.AreEqual(
                GpsBannerStatus.PermissionOrServiceDisabled,
                state.Evaluate(false, true, 0.1, 10f, 0.5, 0.5, DefaultBanner));
        }

        [Test]
        public void IsValidCoordinate_RejectsNullIslandAndOutOfRange()
        {
            Assert.IsFalse(GpsFixLogic.IsValidCoordinate(0.0, 0.0));
            Assert.IsFalse(GpsFixLogic.IsValidCoordinate(double.NaN, 127.0));
            Assert.IsFalse(GpsFixLogic.IsValidCoordinate(37.5, double.PositiveInfinity));
            Assert.IsFalse(GpsFixLogic.IsValidCoordinate(91.0, 127.0));
            Assert.IsFalse(GpsFixLogic.IsValidCoordinate(37.5, -181.0));

            Assert.IsTrue(GpsFixLogic.IsValidCoordinate(37.5172, 127.0473));
        }

        [Test]
        public void ShouldPreferGpsOverNetwork_BalancesRecencyAndAccuracy()
        {
            const long baseMs = 1_700_000_000_000L;

            // Stale GPS (60s old, 5m) vs fresh Network (now, 30m) -> prefer Network
            Assert.IsFalse(GpsFixLogic.ShouldPreferGpsOverNetwork(baseMs - 60_000, 5f, baseMs, 30f));

            // Fresh GPS (now, 200m) vs 30s-old Network (15m) -> prefer GPS (significantly newer)
            Assert.IsTrue(GpsFixLogic.ShouldPreferGpsOverNetwork(baseMs, 200f, baseMs - 30_000, 15f));

            // Within 15s window: Network 15m vs GPS 80m -> prefer Network
            Assert.IsFalse(GpsFixLogic.ShouldPreferGpsOverNetwork(baseMs + 2_000, 80f, baseMs, 15f));

            // Within 15s window: GPS 8m vs Network 25m -> prefer GPS
            Assert.IsTrue(GpsFixLogic.ShouldPreferGpsOverNetwork(baseMs, 8f, baseMs + 2_000, 25f));
        }

        [Test]
        public void PositionFilter_RejectsNullIslandSpeedSpikeAndCoarseJump()
        {
            var filter = new GpsPositionFilter(GpsFilterConfig.Default);

            // Null island ignored
            Assert.IsFalse(filter.ProcessSample(0.0, 0.0, 0.0, 0.0, 10f, 1.0));
            Assert.IsFalse(filter.HasFix);

            // Initial valid fix accepted (Gangnam ~37.5N, 127.0E)
            Assert.IsTrue(filter.ProcessSample(37.5, 127.0, 14137574.0, 4509033.0, 15f, 2.0));
            Assert.IsTrue(filter.HasFix);

            // 100m spike in 1s (100 m/s > 15 m/s) rejected
            Assert.IsFalse(filter.ProcessSample(37.501, 127.0, 14137574.0, 4509150.0, 15f, 3.0));
            Assert.AreEqual(1, filter.RejectedCount);

            // Coarse 200m accuracy cell-tower jump while recent good fix (15m) exists -> rejected
            Assert.IsFalse(filter.ProcessSample(37.5001, 127.0, 14137574.0, 4509043.0, 200f, 4.0));
            Assert.AreEqual(2, filter.RejectedCount);

            // Normal walking step (2m in 2s) accepted
            Assert.IsTrue(filter.ProcessSample(37.50002, 127.0, 14137574.0, 4509035.5, 15f, 6.0));
            Assert.AreEqual(0, filter.RejectedCount);
        }

        [Test]
        public void PositionFilter_DeadbandSuppressesStationaryJitterButRefreshesTimestamp()
        {
            var filter = new GpsPositionFilter(GpsFilterConfig.Default);
            Assert.IsTrue(filter.ProcessSample(37.5, 127.0, 1000.0, 2000.0, 20f, 1.0));

            // 0.8m drift with 20m accuracy -> inside 1.5m deadband: position stays steady, time refreshes
            Assert.IsTrue(filter.ProcessSample(37.5, 127.0, 1000.8, 2000.0, 20f, 5.0));
            Assert.AreEqual(1000.0, filter.FilteredX, 1e-6);
            Assert.AreEqual(2000.0, filter.FilteredY, 1e-6);
            Assert.AreEqual(5.0, filter.LastAcceptedTime, 1e-6);
        }
    }
}
