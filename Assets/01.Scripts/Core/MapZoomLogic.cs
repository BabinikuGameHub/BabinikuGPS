using System;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Pure zoom-to-camera rules for the world-scale map (M7): zoom range, zoom step size, pitch curve,
    /// orbit lock, detail visibility and marker scaling. MapCameraController is a thin adapter over this.
    /// </summary>
    public static class MapZoomLogic
    {
        public const float MinZoom = 2f;
        public const float MaxZoom = 18.5f;

        /// <summary>Pitch used when looking straight-ish down at world scale (spec: ~85-90 degrees).</summary>
        public const float TopDownPitch = 88f;

        /// <summary>Zoom where the city tilt (closePitch..farPitch) ends and the blend to top-down starts.</summary>
        public const float CityTiltEndZoom = 13f;

        /// <summary>Zoom where the camera is fully top-down.</summary>
        public const float TopDownZoom = 8f;

        /// <summary>Below this zoom the orbit is locked north-up; it is fully free from OrbitFreeZoom.</summary>
        public const float OrbitLockZoom = 10f;
        public const float OrbitFreeZoom = 12f;

        /// <summary>Street/city detail (beacons, radar, character marker) is shown from this zoom.</summary>
        public const float CityDetailZoom = 13f;

        private const float FullStepAboveZoom = 14f;
        private const float MaxStepMultiplier = 3f;

        private const float PinMinScale = 0.25f;
        private const float PinNearScreenFactor = 0.7f;
        private const float PinFarScreenFactor = 0.22f;
        private const float PinShrinkZoomSpan = 11f;

        public static float ClampZoom(float zoom)
        {
            if (float.IsNaN(zoom))
                return MaxZoom;
            return Math.Max(MinZoom, Math.Min(MaxZoom, zoom));
        }

        /// <summary>Multiplier for pinch/scroll zoom deltas: 1 at city level, up to 3 at world scale.</summary>
        public static float ZoomStepMultiplier(float zoom)
        {
            float z = Math.Max(MinZoom, Math.Min(FullStepAboveZoom, zoom));
            float t = (FullStepAboveZoom - z) / (FullStepAboveZoom - MinZoom);
            return 1f + t * (MaxStepMultiplier - 1f);
        }

        public static float PitchForZoom(float zoom, float closePitch = 42f, float farPitch = 62f)
        {
            float z = ClampZoom(zoom);
            if (z >= CityTiltEndZoom)
            {
                float t = InverseLerp(MaxZoom, CityTiltEndZoom, z);
                return Lerp(closePitch, farPitch, t);
            }

            if (z <= TopDownZoom)
                return TopDownPitch;

            float blend = InverseLerp(CityTiltEndZoom, TopDownZoom, z);
            return Lerp(farPitch, TopDownPitch, SmoothStep(blend));
        }

        /// <summary>0 = orbit locked (north-up), 1 = free orbit.</summary>
        public static float OrbitFactor(float zoom)
        {
            return SmoothStep(InverseLerp(OrbitLockZoom, OrbitFreeZoom, zoom));
        }

        public static bool IsOrbitAllowed(float zoom)
        {
            return zoom >= (OrbitLockZoom + OrbitFreeZoom) * 0.5f;
        }

        /// <summary>
        /// The yaw to render: the player's chosen yaw (wrapped to -180..180 so 350 means 10 degrees west)
        /// scaled toward 0 (north-up) as the camera zooms out.
        /// </summary>
        public static float EffectiveYaw(float userYawDegrees, float zoom)
        {
            return WrapDegrees(userYawDegrees) * OrbitFactor(zoom);
        }

        public static bool ShowCityDetail(float zoom)
        {
            return zoom >= CityDetailZoom;
        }

        /// <summary>Below city level the player is drawn as a dot instead of the chibi sprite.</summary>
        public static bool ShowPlayerAsCharacter(float zoom)
        {
            return zoom >= CityDetailZoom;
        }

        /// <summary>
        /// Scale factor that keeps a marker the same size on screen once the camera is farther than the
        /// reference distance. Closer than that, markers keep their natural world size.
        /// </summary>
        public static float MarkerScale(float cameraDistance, float referenceDistance)
        {
            if (referenceDistance <= 0f || cameraDistance <= referenceDistance)
                return 1f;
            return cameraDistance / referenceDistance;
        }

        /// <summary>
        /// Scale factor for placed character pins. Tapers the screen-space footprint as the camera
        /// zooms out so street-sized sprites stay crisp at country/world scale without dominating the map.
        /// </summary>
        public static float PinScale(float cameraDistance, float referenceDistance)
        {
            if (referenceDistance <= 0f || cameraDistance <= 0f ||
                float.IsNaN(cameraDistance) || float.IsNaN(referenceDistance) ||
                float.IsInfinity(cameraDistance) || float.IsInfinity(referenceDistance))
                return PinNearScreenFactor;

            float ratio = cameraDistance / referenceDistance;
            if (ratio <= 1f)
                return Math.Max(PinMinScale, ratio * PinNearScreenFactor);

            double zoomOutSteps = Math.Log(ratio, 2d);
            float t = SmoothStep(Math.Min(1f, (float)(zoomOutSteps / PinShrinkZoomSpan)));
            float screenFactor = Lerp(PinNearScreenFactor, PinFarScreenFactor, t);
            return Math.Max(PinMinScale, ratio * screenFactor);
        }

        /// <summary>Near plane that grows with camera distance so the depth buffer still works at world scale.</summary>
        public static float NearClipForDistance(float cameraDistance)
        {
            if (cameraDistance <= 500f)
                return Math.Max(0.3f, cameraDistance * 0.002f);
            return Math.Max(1f, cameraDistance * 0.03f);
        }

        /// <summary>
        /// Returns the zoom needed to fit yaw-projected half-bounds in the camera view. Inputs use
        /// double precision so large Mercator/world-scale spans don't overflow during the fit math.
        /// </summary>
        public static float FitZoomForBounds(
            double halfWidth, double halfDepth, double aspect, double tanHalfFov, double sinPitch,
            double padding, double referenceDistance, double referenceZoom, double minZoom, double maxZoom)
        {
            halfWidth = NonNegativeFiniteOrMax(halfWidth);
            halfDepth = NonNegativeFiniteOrMax(halfDepth);
            aspect = PositiveFiniteOr(aspect, 0.25d);
            tanHalfFov = PositiveFiniteOr(tanHalfFov, 0.01d);
            sinPitch = double.IsNaN(sinPitch) || double.IsInfinity(sinPitch)
                ? 0d : Math.Max(0d, Math.Min(1d, sinPitch));
            padding = PositiveFiniteOr(padding, 1d);
            referenceDistance = PositiveFiniteOr(referenceDistance, 1d);
            referenceZoom = double.IsNaN(referenceZoom) || double.IsInfinity(referenceZoom) ? 0d : referenceZoom;
            if (double.IsNaN(minZoom) || double.IsInfinity(minZoom)) minZoom = MinZoom;
            if (double.IsNaN(maxZoom) || double.IsInfinity(maxZoom)) maxZoom = MaxZoom;
            if (minZoom > maxZoom)
            {
                double swap = minZoom;
                minZoom = maxZoom;
                maxZoom = swap;
            }

            double verticalDistance = halfDepth * sinPitch / tanHalfFov;
            double horizontalDistance = halfWidth / (aspect * tanHalfFov);
            double requiredDistance = Math.Max(1d, Math.Max(verticalDistance, horizontalDistance) * padding);
            double zoom = referenceZoom - Math.Log(requiredDistance / referenceDistance, 2d);

            if (double.IsNaN(zoom))
                zoom = minZoom;
            return (float)Math.Max(minZoom, Math.Min(maxZoom, zoom));
        }

        private static double NonNegativeFiniteOrMax(double value)
        {
            if (double.IsNaN(value) || value < 0d) return 0d;
            return double.IsPositiveInfinity(value) ? double.MaxValue : value;
        }

        private static double PositiveFiniteOr(double value, double fallback)
        {
            return value <= 0d || double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
        }

        public static float WrapDegrees(float degrees)
        {
            float d = degrees % 360f;
            if (d > 180f) d -= 360f;
            else if (d < -180f) d += 360f;
            return d;
        }

        private static float InverseLerp(float a, float b, float v)
        {
            if (Math.Abs(b - a) < 1e-6f)
                return 0f;
            float t = (v - a) / (b - a);
            return Math.Max(0f, Math.Min(1f, t));
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        private static float SmoothStep(float t)
        {
            return t * t * (3f - 2f * t);
        }
    }
}
