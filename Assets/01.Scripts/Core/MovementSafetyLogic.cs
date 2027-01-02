using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public enum MovementBlockReason
    {
        None = 0,
        SpeedTooHigh = 1,
        MockLocationDetected = 2
    }

    public readonly struct GpsMovementSample
    {
        public readonly double Latitude;
        public readonly double Longitude;
        public readonly double TimestampSeconds;
        public readonly double ReportedSpeedMetersPerSecond;
        public readonly double HorizontalAccuracyMeters;
        public readonly long TrackingEpochNanos;

        public GpsMovementSample(
            double latitude,
            double longitude,
            double timestampSeconds,
            double reportedSpeedMetersPerSecond = double.NaN,
            double horizontalAccuracyMeters = double.NaN,
            long trackingEpochNanos = 0L)
        {
            Latitude = latitude;
            Longitude = longitude;
            TimestampSeconds = timestampSeconds;
            ReportedSpeedMetersPerSecond = reportedSpeedMetersPerSecond;
            HorizontalAccuracyMeters = horizontalAccuracyMeters;
            TrackingEpochNanos = trackingEpochNanos;
        }
    }

    public readonly struct MovementSafetyResult
    {
        public readonly bool CanPlacePin;
        public readonly MovementBlockReason Reason;
        public readonly double FilteredSpeedKmh;
        public readonly string KoreanMessage;

        public MovementSafetyResult(bool canPlacePin, MovementBlockReason reason, double filteredSpeedKmh, string koreanMessage)
        {
            CanPlacePin = canPlacePin;
            Reason = reason;
            FilteredSpeedKmh = filteredSpeedKmh;
            KoreanMessage = koreanMessage ?? string.Empty;
        }
    }

    /// <summary>Pure C# movement checks. A disallowed mock location takes priority over speed.</summary>
    public static class MovementSafetyLogic
    {
        public const double DefaultMaxSpeedKmh = 25.0;
        public const double DefaultMaxAccuracyMeters = 50.0;
        public const double DefaultMaxSampleAgeSeconds = 30.0;
        public const double DefaultMaxSegmentGapSeconds = 30.0;
        private const double MetersPerSecondToKmh = 3.6;
        private const double SpeedComparisonEpsilonKmh = 1e-6;

        /// <summary>
        /// Uses the median of valid consecutive GPS segment speeds. A short median window
        /// suppresses isolated coordinate spikes; accuracy, age, and time ordering gate segments.
        /// </summary>
        public static double ComputeFilteredSpeedKmh(
            IReadOnlyList<GpsMovementSample> samples,
            double nowTimestampSeconds,
            double maxAccuracyMeters = DefaultMaxAccuracyMeters,
            double maxSampleAgeSeconds = DefaultMaxSampleAgeSeconds,
            double maxSegmentGapSeconds = DefaultMaxSegmentGapSeconds)
        {
            if (samples == null || samples.Count == 0 || !IsFinite(nowTimestampSeconds))
                return 0.0;

            List<double> speeds = new List<double>();
            for (int i = 1; i < samples.Count; i++)
            {
                GpsMovementSample previous = samples[i - 1];
                GpsMovementSample current = samples[i];
                if (previous.TrackingEpochNanos != current.TrackingEpochNanos)
                    continue;
                if (!IsValidCoordinate(previous) || !IsValidCoordinate(current))
                    continue;
                if (!IsUsableAccuracy(previous.HorizontalAccuracyMeters, maxAccuracyMeters) ||
                    !IsUsableAccuracy(current.HorizontalAccuracyMeters, maxAccuracyMeters))
                    continue;
                if (!IsFinite(previous.TimestampSeconds) || !IsFinite(current.TimestampSeconds))
                    continue;

                double dt = current.TimestampSeconds - previous.TimestampSeconds;
                if (dt <= 0.0 || dt > maxSegmentGapSeconds ||
                    nowTimestampSeconds - current.TimestampSeconds < 0.0 ||
                    nowTimestampSeconds - current.TimestampSeconds > maxSampleAgeSeconds)
                    continue;

                double distance = GeoTriangleMath.HaversineMeters(
                    previous.Latitude, previous.Longitude, current.Latitude, current.Longitude);
                double speedKmh = distance / dt * MetersPerSecondToKmh;
                if (IsFinite(speedKmh))
                    speeds.Add(speedKmh);
            }

            if (speeds.Count == 0)
            {
                GpsMovementSample latest = samples[samples.Count - 1];
                if (IsValidCoordinate(latest) && IsUsableAccuracy(latest.HorizontalAccuracyMeters, maxAccuracyMeters) &&
                    IsFinite(latest.TimestampSeconds) &&
                    nowTimestampSeconds >= latest.TimestampSeconds &&
                    nowTimestampSeconds - latest.TimestampSeconds <= maxSampleAgeSeconds &&
                    IsFinite(latest.ReportedSpeedMetersPerSecond) && latest.ReportedSpeedMetersPerSecond >= 0.0)
                    return latest.ReportedSpeedMetersPerSecond * MetersPerSecondToKmh;
                return 0.0;
            }

            speeds.Sort();
            int middle = speeds.Count / 2;
            return speeds.Count % 2 == 1
                ? speeds[middle]
                : (speeds[middle - 1] + speeds[middle]) * 0.5;
        }

        public static MovementSafetyResult Evaluate(
            IReadOnlyList<GpsMovementSample> samples,
            double nowTimestampSeconds,
            bool isMockLocation = false,
            bool allowMockLocationForDev = false,
            double maxSpeedKmh = DefaultMaxSpeedKmh)
        {
            double speed = ComputeFilteredSpeedKmh(samples, nowTimestampSeconds);
            // Mock detection has explicit priority when both checks would block.
            if (isMockLocation && !allowMockLocationForDev)
                return new MovementSafetyResult(false, MovementBlockReason.MockLocationDetected, speed,
                    "모의 위치가 감지되어 핀을 설치할 수 없습니다.");
            if (IsFinite(maxSpeedKmh) && maxSpeedKmh >= 0.0 && speed > maxSpeedKmh + SpeedComparisonEpsilonKmh)
                return new MovementSafetyResult(false, MovementBlockReason.SpeedTooHigh, speed,
                    "이동 속도가 너무 빨라 핀을 설치할 수 없습니다. 잠시 멈춘 뒤 다시 시도해 주세요.");
            return new MovementSafetyResult(true, MovementBlockReason.None, speed, string.Empty);
        }

        private static bool IsValidCoordinate(GpsMovementSample sample)
        {
            return IsFinite(sample.Latitude) && IsFinite(sample.Longitude) &&
                   sample.Latitude >= -90.0 && sample.Latitude <= 90.0 &&
                   sample.Longitude >= -180.0 && sample.Longitude <= 180.0;
        }

        private static bool IsUsableAccuracy(double accuracy, double maxAccuracyMeters)
        {
            return double.IsNaN(accuracy) ||
                   IsFinite(accuracy) && accuracy >= 0.0 && accuracy <= maxAccuracyMeters;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
