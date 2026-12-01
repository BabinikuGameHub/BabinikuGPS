using System;

namespace BabinikuGPS.Core
{
    public enum GpsBannerStatus
    {
        Hidden = 0,
        SearchingForSignal = 1,
        PermissionOrServiceDisabled = 2,
    }

    public readonly struct GpsBannerConfig
    {
        public readonly float MaxUsableAccuracyMeters;
        public readonly double RecentFixWindowSeconds;
        public readonly double StaleFixTimeoutSeconds;
        public readonly double StartupGraceSeconds;
        public readonly double ShowDelayWithoutUsableFixSeconds;

        public GpsBannerConfig(
            float maxUsableAccuracyMeters,
            double recentFixWindowSeconds,
            double staleFixTimeoutSeconds,
            double startupGraceSeconds,
            double showDelayWithoutUsableFixSeconds)
        {
            MaxUsableAccuracyMeters = maxUsableAccuracyMeters;
            RecentFixWindowSeconds = recentFixWindowSeconds;
            StaleFixTimeoutSeconds = staleFixTimeoutSeconds;
            StartupGraceSeconds = startupGraceSeconds;
            ShowDelayWithoutUsableFixSeconds = showDelayWithoutUsableFixSeconds;
        }

        public static GpsBannerConfig Default => new GpsBannerConfig(
            maxUsableAccuracyMeters: 100f,
            recentFixWindowSeconds: 15.0,
            staleFixTimeoutSeconds: 60.0,
            startupGraceSeconds: 4.0,
            showDelayWithoutUsableFixSeconds: 5.0);
    }

    /// <summary>
    /// Stateful hysteresis evaluator for the GPS status banner so brief indoor
    /// accuracy dips or startup warm-up do not flash or stick the warning banner.
    /// </summary>
    public sealed class GpsBannerState
    {
        private bool _hasEverHadUsableFix;
        private double _unusableDurationSeconds;

        public bool HasEverHadUsableFix => _hasEverHadUsableFix;

        public static bool IsFixUsable(
            bool hasAnyFix,
            double secondsSinceLastFix,
            float lastAccuracyMeters,
            GpsBannerConfig config)
        {
            if (!hasAnyFix || double.IsNaN(secondsSinceLastFix) || secondsSinceLastFix < 0.0)
                return false;

            if (secondsSinceLastFix > config.StaleFixTimeoutSeconds)
                return false;

            bool accuracyUnderBound = !float.IsNaN(lastAccuracyMeters)
                && lastAccuracyMeters > 0f
                && lastAccuracyMeters <= config.MaxUsableAccuracyMeters;

            return accuracyUnderBound || secondsSinceLastFix <= config.RecentFixWindowSeconds;
        }

        public GpsBannerStatus Evaluate(
            bool locationServiceEnabled,
            bool hasAnyFix,
            double secondsSinceLastFix,
            float lastAccuracyMeters,
            double elapsedSinceStartSeconds,
            double deltaSeconds,
            GpsBannerConfig config)
        {
            if (!locationServiceEnabled)
            {
                _unusableDurationSeconds = 0.0;
                return GpsBannerStatus.PermissionOrServiceDisabled;
            }

            if (IsFixUsable(hasAnyFix, secondsSinceLastFix, lastAccuracyMeters, config))
            {
                _hasEverHadUsableFix = true;
                _unusableDurationSeconds = 0.0;
                return GpsBannerStatus.Hidden;
            }

            if (!_hasEverHadUsableFix)
            {
                return elapsedSinceStartSeconds >= config.StartupGraceSeconds
                    ? GpsBannerStatus.SearchingForSignal
                    : GpsBannerStatus.Hidden;
            }

            if (deltaSeconds > 0.0 && !double.IsNaN(deltaSeconds))
                _unusableDurationSeconds += deltaSeconds;

            return _unusableDurationSeconds >= config.ShowDelayWithoutUsableFixSeconds
                ? GpsBannerStatus.SearchingForSignal
                : GpsBannerStatus.Hidden;
        }

        public void Reset()
        {
            _hasEverHadUsableFix = false;
            _unusableDurationSeconds = 0.0;
        }
    }

    public readonly struct GpsFilterConfig
    {
        public readonly float ReferenceAccuracyMeters;
        public readonly float MaxBlend;
        public readonly float MaxSpeedMetersPerSecond;
        public readonly int MaxRejectedFixes;
        public readonly float MaxRejectSeconds;
        public readonly float JitterDeadbandMeters;
        public readonly float DegradedAccuracyRatio;
        public readonly float GoodAccuracyThresholdMeters;
        public readonly float MaxAcceptableAccuracyForJumpMeters;

        public GpsFilterConfig(
            float referenceAccuracyMeters,
            float maxBlend,
            float maxSpeedMetersPerSecond,
            int maxRejectedFixes,
            float maxRejectSeconds,
            float jitterDeadbandMeters,
            float degradedAccuracyRatio,
            float goodAccuracyThresholdMeters,
            float maxAcceptableAccuracyForJumpMeters)
        {
            ReferenceAccuracyMeters = referenceAccuracyMeters;
            MaxBlend = maxBlend;
            MaxSpeedMetersPerSecond = maxSpeedMetersPerSecond;
            MaxRejectedFixes = maxRejectedFixes;
            MaxRejectSeconds = maxRejectSeconds;
            JitterDeadbandMeters = jitterDeadbandMeters;
            DegradedAccuracyRatio = degradedAccuracyRatio;
            GoodAccuracyThresholdMeters = goodAccuracyThresholdMeters;
            MaxAcceptableAccuracyForJumpMeters = maxAcceptableAccuracyForJumpMeters;
        }

        public static GpsFilterConfig Default => new GpsFilterConfig(
            referenceAccuracyMeters: 20f,
            maxBlend: 0.5f,
            maxSpeedMetersPerSecond: 15f,
            maxRejectedFixes: 5,
            maxRejectSeconds: 10f,
            jitterDeadbandMeters: 1.5f,
            degradedAccuracyRatio: 3f,
            goodAccuracyThresholdMeters: 30f,
            maxAcceptableAccuracyForJumpMeters: 100f);
    }

    /// <summary>
    /// Pure GPS coordinate validation, provider selection, and smoothing/outlier filter.
    /// </summary>
    public static class GpsFixLogic
    {
        public static bool IsValidCoordinate(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || double.IsInfinity(latitude) ||
                double.IsNaN(longitude) || double.IsInfinity(longitude))
                return false;

            if (latitude < -90.0 || latitude > 90.0 || longitude < -180.0 || longitude > 180.0)
                return false;

            // Reject (0, 0) Null Island emitted before a real fix is ready
            if (Math.Abs(latitude) < 1e-6 && Math.Abs(longitude) < 1e-6)
                return false;

            return true;
        }

        /// <summary>
        /// Chooses between Android GPS and Network locations without letting a stale
        /// high-accuracy GPS fix or a coarse newer network fix ping-pong each other.
        /// </summary>
        public static bool ShouldPreferGpsOverNetwork(
            long gpsTimestampMs,
            float gpsAccuracyMeters,
            long networkTimestampMs,
            float networkAccuracyMeters,
            long significantTimeDeltaMs = 15000L)
        {
            long timeDelta = gpsTimestampMs - networkTimestampMs;
            if (timeDelta > significantTimeDeltaMs)
                return true;
            if (timeDelta < -significantTimeDeltaMs)
                return false;

            bool gpsHasAcc = !float.IsNaN(gpsAccuracyMeters) && gpsAccuracyMeters > 0f;
            bool netHasAcc = !float.IsNaN(networkAccuracyMeters) && networkAccuracyMeters > 0f;

            if (gpsHasAcc && netHasAcc)
            {
                if (Math.Abs(gpsAccuracyMeters - networkAccuracyMeters) > 0.5f)
                    return gpsAccuracyMeters < networkAccuracyMeters;
            }
            else if (gpsHasAcc != netHasAcc)
            {
                return gpsHasAcc;
            }

            return gpsTimestampMs >= networkTimestampMs;
        }

        public static double GroundDistanceMeters(
            double ax, double ay,
            double bx, double by,
            double latitudeDeg)
        {
            double dx = bx - ax;
            double dy = by - ay;
            return Math.Sqrt(dx * dx + dy * dy) * Math.Cos(latitudeDeg * (Math.PI / 180.0));
        }
    }

    public sealed class GpsPositionFilter
    {
        private GpsFilterConfig _config;
        private bool _hasFix;
        private double _filteredX;
        private double _filteredY;
        private double _lastAcceptedX;
        private double _lastAcceptedY;
        private double _lastAcceptedTime;
        private float _lastAcceptedAccuracy;
        private int _rejectedCount;

        public GpsPositionFilter(GpsFilterConfig config)
        {
            _config = config;
        }

        public bool HasFix => _hasFix;
        public double FilteredX => _filteredX;
        public double FilteredY => _filteredY;
        public double LastAcceptedTime => _lastAcceptedTime;
        public float LastAcceptedAccuracyMeters => _lastAcceptedAccuracy;
        public int RejectedCount => _rejectedCount;

        public void UpdateConfig(GpsFilterConfig config)
        {
            _config = config;
        }

        public void Reset()
        {
            _hasFix = false;
            _filteredX = 0.0;
            _filteredY = 0.0;
            _lastAcceptedX = 0.0;
            _lastAcceptedY = 0.0;
            _lastAcceptedTime = 0.0;
            _lastAcceptedAccuracy = 0f;
            _rejectedCount = 0;
        }

        public bool ProcessSample(
            double latitude,
            double longitude,
            double mercatorX,
            double mercatorY,
            float accuracyMeters,
            double nowSeconds)
        {
            if (!GpsFixLogic.IsValidCoordinate(latitude, longitude) ||
                double.IsNaN(mercatorX) || double.IsInfinity(mercatorX) ||
                double.IsNaN(mercatorY) || double.IsInfinity(mercatorY))
            {
                return false;
            }

            if (!_hasFix)
            {
                _filteredX = mercatorX;
                _filteredY = mercatorY;
                AcceptSample(mercatorX, mercatorY, accuracyMeters, nowSeconds);
                _hasFix = true;
                return true;
            }

            double elapsed = Math.Max(nowSeconds - _lastAcceptedTime, 0.1);
            double groundDistance = GpsFixLogic.GroundDistanceMeters(
                _lastAcceptedX, _lastAcceptedY, mercatorX, mercatorY, latitude);

            bool hasRecentGoodFix = _lastAcceptedAccuracy > 0f
                && _lastAcceptedAccuracy <= _config.GoodAccuracyThresholdMeters
                && (nowSeconds - _lastAcceptedTime) <= _config.MaxRejectSeconds;

            if (hasRecentGoodFix
                && accuracyMeters > _config.MaxAcceptableAccuracyForJumpMeters
                && accuracyMeters > _lastAcceptedAccuracy * _config.DegradedAccuracyRatio)
            {
                _rejectedCount++;
                return false;
            }

            bool tooFast = groundDistance / elapsed > _config.MaxSpeedMetersPerSecond;
            bool rejectedTooLong = _rejectedCount >= _config.MaxRejectedFixes
                || (nowSeconds - _lastAcceptedTime) > _config.MaxRejectSeconds;

            if (tooFast && !rejectedTooLong)
            {
                _rejectedCount++;
                return false;
            }

            if (!tooFast && groundDistance < _config.JitterDeadbandMeters && accuracyMeters > 5f)
            {
                _lastAcceptedTime = nowSeconds;
                if (accuracyMeters > 0f && !float.IsNaN(accuracyMeters))
                    _lastAcceptedAccuracy = accuracyMeters;
                _rejectedCount = 0;
                return true;
            }

            double effectiveAccuracy = !float.IsNaN(accuracyMeters) && accuracyMeters > 0f
                ? Math.Max(accuracyMeters, 1.0)
                : Math.Max(_config.ReferenceAccuracyMeters, 1.0);

            double blend = tooFast
                ? 1.0
                : Math.Min(1.0, Math.Max(0.0, _config.ReferenceAccuracyMeters / effectiveAccuracy)) * _config.MaxBlend;

            _filteredX += (mercatorX - _filteredX) * blend;
            _filteredY += (mercatorY - _filteredY) * blend;

            AcceptSample(mercatorX, mercatorY, accuracyMeters, nowSeconds);
            return true;
        }

        private void AcceptSample(double mercatorX, double mercatorY, float accuracyMeters, double nowSeconds)
        {
            _lastAcceptedX = mercatorX;
            _lastAcceptedY = mercatorY;
            _lastAcceptedTime = nowSeconds;
            _lastAcceptedAccuracy = accuracyMeters;
            _rejectedCount = 0;
        }
    }
}
