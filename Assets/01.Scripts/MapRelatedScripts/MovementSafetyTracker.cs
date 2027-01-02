using System;
using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Unity.Location;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Runtime tracker that maintains a bounded rolling ring buffer of GPS samples
/// and evaluates movement speed and Android mock-location safety before pin placement.
/// </summary>
public class MovementSafetyTracker : MonoBehaviour
{
    private const int SampleCapacity = 12;

    public static MovementSafetyTracker Instance { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [SerializeField] private bool _allowMockLocationForDev = true;
#else
    [SerializeField] private bool _allowMockLocationForDev = false;
#endif

    private readonly GpsMovementSample[] _ringBuffer = new GpsMovementSample[SampleCapacity];
    private readonly List<GpsMovementSample> _orderedScratch = new List<GpsMovementSample>(SampleCapacity);
    private int _writeIndex;
    private int _count;

    private ILocationProvider _locationProvider;
    private long _lastSampleEpochNanos;
    private long _lastSampleCaptureNanos;

    public bool AllowMockLocationForDev
    {
        get => _allowMockLocationForDev;
        set => _allowMockLocationForDev = value;
    }

    public int SampleCount => _count;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static MovementSafetyTracker EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        MovementSafetyTracker existing = FindObjectOfType<MovementSafetyTracker>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("MovementSafetyTracker");
        return go.AddComponent<MovementSafetyTracker>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        EnsureSubscribed();
    }

    // The tracker starts in the first scene, before the map scene's LocationProviderFactory exists.
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureSubscribed();
    }

    private void OnDestroy()
    {
        if (_locationProvider != null)
        {
            _locationProvider.OnLocationUpdated -= OnLocationUpdated;
            _locationProvider = null;
        }

        if (Instance == this)
            Instance = null;
    }

    private void EnsureSubscribed()
    {
        if (_locationProvider != null)
            return;

        if (LocationProviderFactory.Instance == null || LocationProviderFactory.Instance.DefaultLocationProvider == null)
            return;

        _locationProvider = LocationProviderFactory.Instance.DefaultLocationProvider;
        _locationProvider.OnLocationUpdated += OnLocationUpdated;
    }

    private void OnLocationUpdated(Location location)
    {
        if (!location.IsLocationUpdated)
            return;

        double sampleTimeSeconds = Time.realtimeSinceStartupAsDouble;
        long trackingEpochNanos = 0L;

        if (_locationProvider is DeviceLocationProviderAndroidNative nativeProvider)
        {
            if (nativeProvider.ReadLivePermissions().Mode != LocationPrecisionMode.Precise)
                return;
            if (location.AndroidTrackingEpochNanos <= 0L
                || location.AndroidFixElapsedRealtimeNanos < location.AndroidTrackingEpochNanos)
                return;
            if (location.AndroidTrackingEpochNanos == _lastSampleEpochNanos
                && location.AndroidFixElapsedRealtimeNanos == _lastSampleCaptureNanos)
                return;

            _lastSampleEpochNanos = location.AndroidTrackingEpochNanos;
            _lastSampleCaptureNanos = location.AndroidFixElapsedRealtimeNanos;
            trackingEpochNanos = location.AndroidTrackingEpochNanos;
            sampleTimeSeconds = location.AndroidFixElapsedRealtimeNanos / (double)NativeLocationConstants.NanosPerSecond;
        }

        double speedMps = location.SpeedMetersPerSecond.HasValue
            ? location.SpeedMetersPerSecond.Value
            : double.NaN;
        double accuracyMeters = location.Accuracy >= 0f
            ? location.Accuracy
            : double.NaN;

        RecordSample(new GpsMovementSample(
            location.LatitudeLongitude.x,
            location.LatitudeLongitude.y,
            sampleTimeSeconds,
            speedMps,
            accuracyMeters,
            trackingEpochNanos));
    }

    public void RecordSample(GpsMovementSample sample)
    {
        _ringBuffer[_writeIndex] = sample;
        _writeIndex = (_writeIndex + 1) % SampleCapacity;
        if (_count < SampleCapacity)
            _count++;
    }

    public MovementSafetyResult EvaluateCurrentSafety()
    {
        EnsureSubscribed();

        _orderedScratch.Clear();
        int oldestIndex = (_writeIndex - _count + SampleCapacity) % SampleCapacity;
        for (int i = 0; i < _count; i++)
        {
            int idx = (oldestIndex + i) % SampleCapacity;
            _orderedScratch.Add(_ringBuffer[idx]);
        }

        double nowSeconds = _locationProvider is DeviceLocationProviderAndroidNative nativeProvider
            ? nativeProvider.GetElapsedRealtimeNanos() / (double)NativeLocationConstants.NanosPerSecond
            : Time.realtimeSinceStartupAsDouble;

        return MovementSafetyLogic.Evaluate(
            _orderedScratch,
            nowSeconds,
            isMockLocation: IsMockLocationDetected(),
            allowMockLocationForDev: _allowMockLocationForDev);
    }

    public static bool IsMockLocationDetected()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            if (activity == null)
                return false;

            using AndroidJavaObject locationManager = activity.Call<AndroidJavaObject>("getSystemService", "location");
            if (locationManager == null)
                return false;

            int sdkInt = GetAndroidSdkInt();
            if (sdkInt < 18)
                return false;

            string[] providers = { "gps", "network", "fused" };
            for (int i = 0; i < providers.Length; i++)
            {
                try
                {
                    using AndroidJavaObject androidLocation = locationManager.Call<AndroidJavaObject>("getLastKnownLocation", providers[i]);
                    if (androidLocation == null)
                        continue;

                    bool isMock = sdkInt >= 31
                        ? androidLocation.Call<bool>("isMock")
                        : androidLocation.Call<bool>("isFromMockProvider");

                    if (isMock)
                        return true;
                }
                catch (Exception)
                {
                    // Ignore unsupported provider queries on specific devices.
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[MovementSafetyTracker] Mock location check failed safely: {ex.Message}");
        }
#endif
        return false;
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private static int GetAndroidSdkInt()
    {
        try
        {
            using AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION");
            return version.GetStatic<int>("SDK_INT");
        }
        catch (Exception)
        {
            return 0;
        }
    }
#endif
}
