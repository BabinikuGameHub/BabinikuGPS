using System;

namespace BabinikuGPS.Core
{
    public enum LocationPrecisionMode
    {
        Denied = 0,
        Approximate = 1,
        Precise = 2,
    }

    public enum NativeLocationWaitReason
    {
        None = 0,
        PermissionDenied = 1,
        ServiceOff = 2,
        WaitingForBinding = 3,
        WaitingForFix = 4,
    }

    public readonly struct NativeLocationPermissionSnapshot
    {
        public readonly bool HasFinePermission;
        public readonly bool HasCoarsePermission;

        public NativeLocationPermissionSnapshot(bool hasFinePermission, bool hasCoarsePermission)
        {
            HasFinePermission = hasFinePermission;
            HasCoarsePermission = hasCoarsePermission;
        }

        public LocationPrecisionMode Mode => LocationPermissionFlow.GetPrecisionMode(HasFinePermission, HasCoarsePermission);
        public bool HasAnyPermission => HasFinePermission || HasCoarsePermission;
    }

    public readonly struct NativeFixSample
    {
        public readonly bool HasSample;
        public readonly double Latitude;
        public readonly double Longitude;
        public readonly float AccuracyMeters;
        public readonly long TimeUtcMs;
        public readonly long ElapsedRealtimeNanos;
        public readonly string Provider;
        public readonly bool HasBearing;
        public readonly float BearingDegrees;
        public readonly float? SpeedMetersPerSecond;

        public NativeFixSample(
            bool hasSample,
            double latitude,
            double longitude,
            float accuracyMeters,
            long timeUtcMs,
            long elapsedRealtimeNanos,
            string provider,
            bool hasBearing = false,
            float bearingDegrees = 0f,
            float? speedMetersPerSecond = null)
        {
            HasSample = hasSample;
            Latitude = latitude;
            Longitude = longitude;
            AccuracyMeters = accuracyMeters;
            TimeUtcMs = timeUtcMs;
            ElapsedRealtimeNanos = elapsedRealtimeNanos;
            Provider = provider;
            HasBearing = hasBearing;
            BearingDegrees = bearingDegrees;
            SpeedMetersPerSecond = speedMetersPerSecond;
        }
    }

    public readonly struct NativeBindingSnapshot
    {
        public readonly bool ServiceAvailable;
        public readonly int RegisteredProviderMask;
        public readonly long BindingEpochNanos;
        public readonly int BoundPrecisionMode;
        public readonly bool IsGnssStatusRegistered;
        public readonly bool IsGpsEnabled;
        public readonly bool HasGpsFix;
        public readonly int SatellitesInView;
        public readonly int SatellitesUsedInFix;
        public readonly float DeviceOrientation;
        public readonly NativeFixSample NetworkFix;
        public readonly NativeFixSample GpsFix;

        public NativeBindingSnapshot(
            bool serviceAvailable,
            int registeredProviderMask,
            long bindingEpochNanos,
            int boundPrecisionMode,
            bool isGnssStatusRegistered,
            bool isGpsEnabled,
            bool hasGpsFix,
            int satellitesInView,
            int satellitesUsedInFix,
            float deviceOrientation,
            NativeFixSample networkFix,
            NativeFixSample gpsFix)
        {
            ServiceAvailable = serviceAvailable;
            RegisteredProviderMask = registeredProviderMask;
            BindingEpochNanos = bindingEpochNanos;
            BoundPrecisionMode = boundPrecisionMode;
            IsGnssStatusRegistered = isGnssStatusRegistered;
            IsGpsEnabled = isGpsEnabled;
            HasGpsFix = hasGpsFix;
            SatellitesInView = satellitesInView;
            SatellitesUsedInFix = satellitesUsedInFix;
            DeviceOrientation = deviceOrientation;
            NetworkFix = networkFix;
            GpsFix = gpsFix;
        }
    }

    public interface INativeLocationAdapter
    {
        bool EnsureActivity();
        bool EnsureInstances();
        NativeLocationPermissionSnapshot ReadPermissions();
        void RequestPermissions(string[] permissions, Action onComplete);
        int ReconcileListeners(float minDistanceMeters, long minTimeMs);
        NativeBindingSnapshot ReadSnapshot();
        void StopLocationListeners();
        void StopSensorListeners();
        void Dispose();
    }

    public delegate long ElapsedRealtimeNanosProvider();

    public static class NativeLocationConstants
    {
        public const int ProviderBitNetwork = 1;
        public const int ProviderBitGps = 2;

        public const float MaxPinAccuracyMeters = 30f;
        public const double MaxPinFixAgeSeconds = 15.0;
        public const double MaxCoarseFixAgeSeconds = 900.0;
        public const long NanosPerSecond = 1_000_000_000L;

        public static double ElapsedAgeSeconds(long nowNanos, long captureNanos)
        {
            if (nowNanos <= 0L || captureNanos <= 0L || captureNanos > nowNanos)
                return double.PositiveInfinity;
            return (nowNanos - captureNanos) / (double)NanosPerSecond;
        }
    }
}
