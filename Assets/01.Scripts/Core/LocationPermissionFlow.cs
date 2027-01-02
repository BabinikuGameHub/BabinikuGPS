namespace BabinikuGPS.Core
{
    public enum LocationPermissionStep
    {
        Ready = 0,
        RequestAndWait = 1,
        WaitForResponse = 2,
        Denied = 3
    }

    /// <summary>
    /// Tracks Android runtime location permission state (fine + coarse fallback per Android 12+ rules)
    /// so location providers neither start listeners silently without permission nor hang forever waiting.
    /// </summary>
    public sealed class LocationPermissionFlow
    {
        public const string FineLocationPermission = "android.permission.ACCESS_FINE_LOCATION";
        public const string CoarseLocationPermission = "android.permission.ACCESS_COARSE_LOCATION";

        public static readonly string[] AndroidLocationPermissions =
        {
            FineLocationPermission,
            CoarseLocationPermission
        };

        private bool _requested;
        private bool _responseReceived;

        public bool HasRequested => _requested;
        public bool HasResponse => _responseReceived;

        public static LocationPrecisionMode GetPrecisionMode(bool hasFinePermission, bool hasCoarsePermission)
        {
            if (hasFinePermission)
                return LocationPrecisionMode.Precise;
            if (hasCoarsePermission)
                return LocationPrecisionMode.Approximate;
            return LocationPrecisionMode.Denied;
        }

        public void Reset()
        {
            _requested = false;
            _responseReceived = false;
        }

        public LocationPermissionStep Evaluate(bool hasFinePermission, bool hasCoarsePermission)
        {
            if (hasFinePermission || hasCoarsePermission)
                return LocationPermissionStep.Ready;

            if (!_requested)
            {
                _requested = true;
                _responseReceived = false;
                return LocationPermissionStep.RequestAndWait;
            }

            return _responseReceived
                ? LocationPermissionStep.Denied
                : LocationPermissionStep.WaitForResponse;
        }

        public void NotifyResponseReceived()
        {
            _responseReceived = true;
        }
    }
}
