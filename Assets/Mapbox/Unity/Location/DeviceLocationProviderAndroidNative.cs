namespace Mapbox.Unity.Location
{
	using UnityEngine;
	using System.Collections;
	using System;
	using BabinikuGPS.Core;
	using Mapbox.Utils;

	public class DeviceLocationProviderAndroidNative : AbstractLocationProvider, IDisposable
	{
		/// <summary>
		/// The minimum distance (measured in meters) a device must move laterally before location is updated.
		/// Native Android registrations always request 0 m so the filter's 1.5 m deadband owns stationary jitter
		/// and a weak first fix cannot suppress a later accurate stationary fix.
		/// </summary>
		[SerializeField]
		[Tooltip("The minimum distance (measured in meters) a device must move laterally before location is updated. Higher values like 500 imply less overhead.")]
		float _updateDistanceInMeters = 0.0f;

		/// <summary>
		/// The minimum time interval between location updates, in milliseconds.
		/// </summary>
		[SerializeField]
		[Tooltip("The minimum time interval between location updates, in milliseconds. It's reasonable to not go below 500ms.")]
		long _updateTimeInMilliSeconds = 1000;

		private const float WatchdogIntervalSeconds = 1f;

		private bool _disposed;
		private static readonly object _lock = new object();
		private Coroutine _pollLocation;
		private bool _pausedByApp;

		private INativeLocationAdapter _adapter;
		private ElapsedRealtimeNanosProvider _elapsedNanosProvider;
		private readonly LocationPermissionFlow _permissionFlow = new LocationPermissionFlow();

		private LocationPrecisionMode _lastPrecisionMode = LocationPrecisionMode.Denied;
		private NativeLocationWaitReason _waitReason = NativeLocationWaitReason.WaitingForBinding;
		private long _lastPublishedEpochNanos;
		private long _lastPublishedCaptureNanos;
		private bool _lastPublishedPinQualified;
		private long _acceptedEpochNanos;
		private long _acceptedCaptureNanos;
		private long _filterAcceptedEpochNanos;
		private long _filterAcceptedCaptureNanos;
		private bool _hasUsableCoarseFix;

		internal NativeLocationWaitReason WaitReason => _waitReason;
		internal LocationPrecisionMode CurrentPrecisionMode => _lastPrecisionMode;
		internal bool HasUsableCoarseFix => _hasUsableCoarseFix;
		internal long CurrentBindingEpochNanos => _currentLocation.AndroidTrackingEpochNanos;

		~DeviceLocationProviderAndroidNative() { Dispose(false); }

		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		protected virtual void Dispose(bool disposeManagedResources)
		{
			if (!_disposed)
			{
				if (disposeManagedResources)
				{
					shutdown();
				}
				_disposed = true;
			}
		}

		private INativeLocationAdapter EnsureAdapter()
		{
			if (_adapter != null)
				return _adapter;

#if UNITY_ANDROID && !UNITY_EDITOR
			_adapter = new AndroidJniLocationAdapter();
#endif
			return _adapter;
		}

		internal long GetElapsedRealtimeNanos()
		{
			if (_elapsedNanosProvider != null)
				return _elapsedNanosProvider();

#if UNITY_ANDROID && !UNITY_EDITOR
			return AndroidJniLocationAdapter.GetSystemElapsedRealtimeNanos();
#else
			return (long)(Time.realtimeSinceStartupAsDouble * NativeLocationConstants.NanosPerSecond);
#endif
		}

		internal NativeLocationPermissionSnapshot ReadLivePermissions()
		{
			if (_adapter != null)
				return _adapter.ReadPermissions();

#if UNITY_ANDROID && !UNITY_EDITOR
			return new NativeLocationPermissionSnapshot(
				UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.FineLocationPermission),
				UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.CoarseLocationPermission));
#else
			return new NativeLocationPermissionSnapshot(true, true);
#endif
		}

		internal void SetAcceptedPinCaptureNanos(long epochNanos, long captureNanos)
		{
			if (epochNanos <= 0L || captureNanos <= 0L)
				return;

			if (epochNanos != _acceptedEpochNanos || captureNanos > _acceptedCaptureNanos)
			{
				_acceptedEpochNanos = epochNanos;
				_acceptedCaptureNanos = captureNanos;
			}
		}

		internal void SetLastFilterCaptureNanos(long epochNanos, long captureNanos)
		{
			if (epochNanos <= 0L || captureNanos <= 0L)
				return;

			if (epochNanos != _filterAcceptedEpochNanos || captureNanos > _filterAcceptedCaptureNanos)
			{
				_filterAcceptedEpochNanos = epochNanos;
				_filterAcceptedCaptureNanos = captureNanos;
			}
		}

		internal void ResetAcceptedPinCapture()
		{
			_acceptedEpochNanos = 0L;
			_acceptedCaptureNanos = 0L;
			_filterAcceptedEpochNanos = 0L;
			_filterAcceptedCaptureNanos = 0L;
		}

		private void shutdown()
		{
			lock (_lock)
			{
				if (_adapter == null)
					return;

				try
				{
					_adapter.StopLocationListeners();
				}
				catch (Exception)
				{
					Debug.LogError("[DeviceLocationProviderAndroidNative] Stop location listeners failed.");
				}

				try
				{
					_adapter.StopSensorListeners();
				}
				catch (Exception)
				{
					Debug.LogError("[DeviceLocationProviderAndroidNative] Stop sensor listeners failed.");
				}

				try
				{
					_adapter.Dispose();
				}
				catch (Exception)
				{
					Debug.LogError("[DeviceLocationProviderAndroidNative] Adapter dispose failed.");
				}

				_adapter = null;
			}
		}

		private void InvalidateSnapshot(bool serviceEnabled, bool initializing, NativeLocationWaitReason waitReason)
		{
			_currentLocation.LatitudeLongitude = default;
			_currentLocation.Provider = null;
			_currentLocation.AndroidTrackingEpochNanos = 0L;
			_currentLocation.AndroidFixElapsedRealtimeNanos = 0L;
			_currentLocation.Accuracy = 0f;
			_currentLocation.Timestamp = 0.0;
			_currentLocation.TimestampDevice = 0.0;
			_currentLocation.SpeedMetersPerSecond = null;
			_currentLocation.HasGpsFix = null;
			_currentLocation.SatellitesInView = null;
			_currentLocation.SatellitesUsed = null;
			_currentLocation.IsLocationUpdated = false;
			_currentLocation.IsUserHeadingUpdated = false;
			_currentLocation.IsPinQualified = false;
			_currentLocation.IsLocationServiceEnabled = serviceEnabled;
			_currentLocation.IsLocationServiceInitializing = initializing;
			_waitReason = waitReason;
			_hasUsableCoarseFix = false;
			_lastPublishedEpochNanos = 0L;
			_lastPublishedCaptureNanos = 0L;
			_lastPublishedPinQualified = false;
		}

		protected virtual void OnDestroy()
		{
			StopTracking();
		}

		protected virtual void OnDisable()
		{
			_pausedByApp = false;
			StopTracking();
		}

		// Backgrounding does not call OnDisable, so GPS and sensor listeners would keep running.
		// The permission dialog itself pauses the app: _permissionFlow is kept so resume never re-prompts.
		protected virtual void OnApplicationPause(bool paused)
		{
			if (paused)
			{
				_pausedByApp = true;
				StopTracking();
			}
			else if (_pausedByApp && isActiveAndEnabled)
			{
				_pausedByApp = false;
				StartTracking();
			}
		}

		private void StopTracking()
		{
			if (_pollLocation != null)
			{
				StopCoroutine(_pollLocation);
				_pollLocation = null;
			}

			if (_adapter != null)
			{
				try
				{
					_adapter.StopLocationListeners();
				}
				catch (Exception)
				{
					Debug.LogError("[DeviceLocationProviderAndroidNative] Stop location listeners failed.");
				}

				try
				{
					_adapter.StopSensorListeners();
				}
				catch (Exception)
				{
					Debug.LogError("[DeviceLocationProviderAndroidNative] Stop sensor listeners failed.");
				}
			}

			ResetAcceptedPinCapture();
			InvalidateSnapshot(serviceEnabled: false, initializing: false, waitReason: NativeLocationWaitReason.WaitingForBinding);
		}

		void OnEnable()
		{
			Debug.Log("Android Location Provider enabled");

			if (!enabled) { return; }
			if (!transform.gameObject.activeInHierarchy) { return; }

			_pollLocation = null;
			_permissionFlow.Reset();
			ResetAcceptedPinCapture();
			InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
			StartTracking();
		}

		private void StartTracking()
		{
			InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);

			if ((Application.platform == RuntimePlatform.Android || _adapter != null) && isActiveAndEnabled)
			{
				if (_pollLocation == null)
				{
					_pollLocation = StartCoroutine(locationRoutine());
				}
			}
		}

		internal LocationPermissionStep EvaluatePermissionStep(bool hasFinePermission, bool hasCoarsePermission, Action<string[], Action> requester = null)
		{
			LocationPermissionStep step = _permissionFlow.Evaluate(hasFinePermission, hasCoarsePermission);
			if (step == LocationPermissionStep.RequestAndWait)
			{
				if (requester != null)
					requester(LocationPermissionFlow.AndroidLocationPermissions, _permissionFlow.NotifyResponseReceived);
				else
					RequestAndroidLocationPermission(_permissionFlow.NotifyResponseReceived);
			}
			return step;
		}

		private void RequestAndroidLocationPermission(Action onComplete)
		{
			if (_adapter != null)
			{
				_adapter.RequestPermissions(LocationPermissionFlow.AndroidLocationPermissions, onComplete);
				return;
			}
#if UNITY_ANDROID && !UNITY_EDITOR
			int remaining = LocationPermissionFlow.AndroidLocationPermissions.Length;
			bool completed = false;
			void Finish()
			{
				if (completed)
					return;
				completed = true;
				onComplete?.Invoke();
			}

			var callbacks = new UnityEngine.Android.PermissionCallbacks();
			callbacks.PermissionGranted += _ => Finish();
			callbacks.PermissionDenied += _ =>
			{
				remaining--;
				if (remaining <= 0)
					Finish();
			};
			callbacks.PermissionDeniedAndDontAskAgain += _ =>
			{
				remaining--;
				if (remaining <= 0)
					Finish();
			};
			UnityEngine.Android.Permission.RequestUserPermissions(LocationPermissionFlow.AndroidLocationPermissions, callbacks);
#else
			onComplete?.Invoke();
#endif
		}

		private float NormalPollSeconds()
		{
			return _updateTimeInMilliSeconds < 500 ? 0.5f : _updateTimeInMilliSeconds / 1000.0f;
		}

		private IEnumerator locationRoutine()
		{
			while (true)
			{
				float waitSeconds = TickOnce();
				yield return new WaitForSecondsRealtime(waitSeconds);
			}
		}

		internal float TickOnce()
		{
			INativeLocationAdapter adapter = EnsureAdapter();
			if (adapter == null)
			{
				InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			bool hasActivity = false;
			try
			{
				hasActivity = adapter.EnsureActivity();
			}
			catch (Exception)
			{
				Debug.LogWarning("[DeviceLocationProviderAndroidNative] Activity lookup failed.");
			}

			if (!hasActivity)
			{
				InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			NativeLocationPermissionSnapshot perms;
			try
			{
				perms = adapter.ReadPermissions();
			}
			catch (Exception)
			{
				perms = new NativeLocationPermissionSnapshot(false, false);
			}

			LocationPrecisionMode mode = perms.Mode;
			bool precisionChanged = mode != _lastPrecisionMode;
			if (precisionChanged)
			{
				ResetAcceptedPinCapture();
				_lastPublishedEpochNanos = 0L;
				_lastPublishedCaptureNanos = 0L;
				_lastPublishedPinQualified = false;
				_hasUsableCoarseFix = false;
				_lastPrecisionMode = mode;
			}

			LocationPermissionStep permissionStep = EvaluatePermissionStep(perms.HasFinePermission, perms.HasCoarsePermission);
			if (permissionStep != LocationPermissionStep.Ready)
			{
				try
				{
					adapter.StopLocationListeners();
				}
				catch (Exception)
				{
					Debug.LogWarning("[DeviceLocationProviderAndroidNative] Stop location listeners failed during permission wait.");
				}

				InvalidateSnapshot(
					serviceEnabled: false,
					initializing: permissionStep != LocationPermissionStep.Denied,
					waitReason: NativeLocationWaitReason.PermissionDenied);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			bool hasInstances = false;
			try
			{
				hasInstances = adapter.EnsureInstances();
			}
			catch (Exception)
			{
				Debug.LogWarning("[DeviceLocationProviderAndroidNative] Native instance creation failed.");
			}

			if (!hasInstances)
			{
				InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			int registeredMask = 0;
			try
			{
				// Always request minDistance = 0 so stationary accurate fixes are never suppressed by Android displacement filtering.
				registeredMask = adapter.ReconcileListeners(0f, _updateTimeInMilliSeconds);
			}
			catch (Exception)
			{
				Debug.LogWarning("[DeviceLocationProviderAndroidNative] Reconcile failed.");
				InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			NativeBindingSnapshot snapshot;
			try
			{
				snapshot = adapter.ReadSnapshot();
			}
			catch (Exception)
			{
				Debug.LogWarning("[DeviceLocationProviderAndroidNative] Snapshot read failed.");
				InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			_currentLocation.DeviceOrientation = snapshot.DeviceOrientation;

			if (!snapshot.ServiceAvailable)
			{
				ResetAcceptedPinCapture();
				InvalidateSnapshot(serviceEnabled: false, initializing: true, waitReason: NativeLocationWaitReason.ServiceOff);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			if (registeredMask <= 0 || snapshot.RegisteredProviderMask <= 0 || snapshot.BindingEpochNanos <= 0L)
			{
				InvalidateSnapshot(serviceEnabled: true, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			if (snapshot.BoundPrecisionMode != (int)mode)
			{
				InvalidateSnapshot(serviceEnabled: true, initializing: true, waitReason: NativeLocationWaitReason.WaitingForBinding);
				SendLocation(_currentLocation);
				return WatchdogIntervalSeconds;
			}

			long nowNanos = GetElapsedRealtimeNanos();
			_currentLocation.IsLocationServiceEnabled = true;

			if (mode == LocationPrecisionMode.Approximate)
			{
				TickApproximate(snapshot, nowNanos);
				return NormalPollSeconds();
			}

			TickPrecise(snapshot, nowNanos);
			return NormalPollSeconds();
		}

		private void TickApproximate(NativeBindingSnapshot snapshot, long nowNanos)
		{
			NativeFixSample net = snapshot.NetworkFix;
			bool hasUsableCoarse = (snapshot.RegisteredProviderMask & NativeLocationConstants.ProviderBitNetwork) != 0
				&& net.HasSample
				&& GpsFixLogic.IsUsableCoarseFix(
					net.Latitude,
					net.Longitude,
					net.AccuracyMeters,
					net.ElapsedRealtimeNanos,
					nowNanos);

			if (!hasUsableCoarse)
			{
				InvalidateSnapshot(serviceEnabled: true, initializing: true, waitReason: NativeLocationWaitReason.WaitingForFix);
				_currentLocation.DeviceOrientation = snapshot.DeviceOrientation;
				SendLocation(_currentLocation);
				return;
			}

			bool isDistinctCapture = net.ElapsedRealtimeNanos != _lastPublishedCaptureNanos
				|| snapshot.BindingEpochNanos != _lastPublishedEpochNanos;

			_hasUsableCoarseFix = true;
			_waitReason = NativeLocationWaitReason.None;
			_currentLocation.IsLocationServiceInitializing = false;
			_currentLocation.IsPinQualified = false;
			_currentLocation.HasGpsFix = null;
			_currentLocation.SatellitesInView = null;
			_currentLocation.SatellitesUsed = null;
			_currentLocation.AndroidTrackingEpochNanos = snapshot.BindingEpochNanos;
			_currentLocation.AndroidFixElapsedRealtimeNanos = net.ElapsedRealtimeNanos;

			if (isDistinctCapture)
			{
				PopulateSampleFields(net);
				_currentLocation.IsLocationUpdated = true;
				_currentLocation.TimestampDevice = UnixTimestampUtils.To(DateTime.UtcNow);
				_lastPublishedEpochNanos = snapshot.BindingEpochNanos;
				_lastPublishedCaptureNanos = net.ElapsedRealtimeNanos;
				_lastPublishedPinQualified = false;
			}
			else
			{
				_currentLocation.IsLocationUpdated = false;
				_currentLocation.IsUserHeadingUpdated = false;
			}

			SendLocation(_currentLocation);
		}

		private void TickPrecise(NativeBindingSnapshot snapshot, long nowNanos)
		{
			_hasUsableCoarseFix = false;

			NativeFixSample gps = (snapshot.RegisteredProviderMask & NativeLocationConstants.ProviderBitGps) != 0
				? snapshot.GpsFix
				: default;
			NativeFixSample net = (snapshot.RegisteredProviderMask & NativeLocationConstants.ProviderBitNetwork) != 0
				? snapshot.NetworkFix
				: default;

			long minAllowedCapture = 0L;
			if (snapshot.BindingEpochNanos == _acceptedEpochNanos && _acceptedCaptureNanos > minAllowedCapture)
				minAllowedCapture = _acceptedCaptureNanos;
			if (snapshot.BindingEpochNanos == _filterAcceptedEpochNanos && _filterAcceptedCaptureNanos > minAllowedCapture)
				minAllowedCapture = _filterAcceptedCaptureNanos;

			bool hasCandidate = GpsFixLogic.SelectBestPreciseCandidate(
				gps,
				net,
				snapshot.BindingEpochNanos,
				nowNanos,
				minAllowedCapture,
				out NativeFixSample selected,
				out NativeCandidateTier tier);

			if (!hasCandidate)
			{
				bool hadExistingValid = GpsFixLogic.IsValidCoordinate(_currentLocation.LatitudeLongitude.x, _currentLocation.LatitudeLongitude.y)
					&& _currentLocation.AndroidTrackingEpochNanos == snapshot.BindingEpochNanos;

				if (hadExistingValid)
				{
					bool stillQualified = GpsFixLogic.IsPinQualifiedPrecise(
						_currentLocation.LatitudeLongitude.x,
						_currentLocation.LatitudeLongitude.y,
						_currentLocation.Accuracy,
						_currentLocation.AndroidFixElapsedRealtimeNanos,
						snapshot.BindingEpochNanos,
						nowNanos);

					bool qualChanged = stillQualified != _lastPublishedPinQualified;
					_currentLocation.IsPinQualified = stillQualified;
					_currentLocation.IsLocationUpdated = false;
					_currentLocation.IsUserHeadingUpdated = false;
					_currentLocation.IsLocationServiceInitializing = !stillQualified;
					_waitReason = stillQualified ? NativeLocationWaitReason.None : NativeLocationWaitReason.WaitingForFix;
					ApplySatelliteFields(snapshot);
					_lastPublishedPinQualified = stillQualified;
					if (qualChanged)
						SendLocation(_currentLocation);
					return;
				}

				InvalidateSnapshot(serviceEnabled: true, initializing: true, waitReason: NativeLocationWaitReason.WaitingForFix);
				_currentLocation.DeviceOrientation = snapshot.DeviceOrientation;
				SendLocation(_currentLocation);
				return;
			}

			bool isPinQualified = tier == NativeCandidateTier.PinQualified;
			bool isNewCapture = selected.ElapsedRealtimeNanos != _lastPublishedCaptureNanos
				|| snapshot.BindingEpochNanos != _lastPublishedEpochNanos;

			PopulateSampleFields(selected);
			_currentLocation.AndroidTrackingEpochNanos = snapshot.BindingEpochNanos;
			_currentLocation.AndroidFixElapsedRealtimeNanos = selected.ElapsedRealtimeNanos;
			_currentLocation.IsPinQualified = isPinQualified;
			_currentLocation.IsLocationServiceEnabled = true;
			_currentLocation.IsLocationServiceInitializing = false;
			_currentLocation.IsLocationUpdated = isNewCapture;
			_currentLocation.TimestampDevice = UnixTimestampUtils.To(DateTime.UtcNow);
			_waitReason = NativeLocationWaitReason.None;
			ApplySatelliteFields(snapshot);

			_lastPublishedEpochNanos = snapshot.BindingEpochNanos;
			_lastPublishedCaptureNanos = selected.ElapsedRealtimeNanos;
			_lastPublishedPinQualified = isPinQualified;

			SendLocation(_currentLocation);
		}

		private void PopulateSampleFields(NativeFixSample sample)
		{
			_currentLocation.LatitudeLongitude = new Vector2d(sample.Latitude, sample.Longitude);
			_currentLocation.Accuracy = sample.AccuracyMeters;
			_currentLocation.Timestamp = sample.TimeUtcMs / 1000.0;
			_currentLocation.Provider = sample.Provider;

			if (!sample.HasBearing)
			{
				_currentLocation.IsUserHeadingUpdated = false;
			}
			else
			{
				_currentLocation.IsUserHeadingUpdated = sample.BearingDegrees != _currentLocation.UserHeading;
				_currentLocation.UserHeading = sample.BearingDegrees;
			}

			_currentLocation.SpeedMetersPerSecond = sample.SpeedMetersPerSecond;
		}

		private void ApplySatelliteFields(NativeBindingSnapshot snapshot)
		{
			if (!snapshot.IsGpsEnabled || !snapshot.IsGnssStatusRegistered)
			{
				_currentLocation.HasGpsFix = null;
				_currentLocation.SatellitesInView = null;
				_currentLocation.SatellitesUsed = null;
				return;
			}

			_currentLocation.HasGpsFix = snapshot.HasGpsFix;
			_currentLocation.SatellitesInView = snapshot.SatellitesInView;
			_currentLocation.SatellitesUsed = snapshot.SatellitesUsedInFix;
		}

		internal bool IsPinQualifiedAtNow()
		{
			NativeLocationPermissionSnapshot perms = ReadLivePermissions();
			if (perms.Mode != LocationPrecisionMode.Precise)
				return false;

			if (!_currentLocation.IsLocationServiceEnabled || !_currentLocation.IsPinQualified)
				return false;

			return GpsFixLogic.IsPinQualifiedPrecise(
				_currentLocation.LatitudeLongitude.x,
				_currentLocation.LatitudeLongitude.y,
				_currentLocation.Accuracy,
				_currentLocation.AndroidFixElapsedRealtimeNanos,
				_currentLocation.AndroidTrackingEpochNanos,
				GetElapsedRealtimeNanos());
		}

		internal bool IsUsableCoarseAtNow()
		{
			if (!_currentLocation.IsLocationServiceEnabled)
				return false;

			return GpsFixLogic.IsUsableCoarseFix(
				_currentLocation.LatitudeLongitude.x,
				_currentLocation.LatitudeLongitude.y,
				_currentLocation.Accuracy,
				_currentLocation.AndroidFixElapsedRealtimeNanos,
				GetElapsedRealtimeNanos());
		}

#if UNITY_ANDROID && !UNITY_EDITOR
		private sealed class AndroidJniLocationAdapter : INativeLocationAdapter
		{
			private AndroidJavaObject _activityContext;
			private AndroidJavaObject _gpsInstance;
			private AndroidJavaObject _sensorInstance;
			private bool _sensorsRunning;

			public static long GetSystemElapsedRealtimeNanos()
			{
				try
				{
					using AndroidJavaClass clock = new AndroidJavaClass("android.os.SystemClock");
					return clock.CallStatic<long>("elapsedRealtimeNanos");
				}
				catch (Exception)
				{
					return 0L;
				}
			}

			public bool EnsureActivity()
			{
				if (_activityContext != null)
					return true;

				using AndroidJavaClass activityClass = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
				_activityContext = activityClass.GetStatic<AndroidJavaObject>("currentActivity");
				return _activityContext != null;
			}

			public bool EnsureInstances()
			{
				if (_activityContext == null)
					return false;

				if (_gpsInstance == null)
				{
					using AndroidJavaClass androidGps = new AndroidJavaClass("com.mapbox.android.unity.AndroidGps");
					_gpsInstance = androidGps.CallStatic<AndroidJavaObject>("instance", _activityContext);
				}

				if (_sensorInstance == null)
				{
					try
					{
						using AndroidJavaClass androidSensors = new AndroidJavaClass("com.mapbox.android.unity.AndroidSensors");
						_sensorInstance = androidSensors.CallStatic<AndroidJavaObject>("instance", _activityContext);
					}
					catch (Exception)
					{
						Debug.LogWarning("[DeviceLocationProviderAndroidNative] Sensor listener init failed.");
					}
				}

				if (_sensorInstance != null && !_sensorsRunning)
				{
					try
					{
						_sensorInstance.Call("startSensorListeners");
						_sensorsRunning = true;
					}
					catch (Exception)
					{
						_sensorsRunning = false;
						Debug.LogWarning("[DeviceLocationProviderAndroidNative] Sensor listener start failed.");
					}
				}

				return _gpsInstance != null;
			}

			public NativeLocationPermissionSnapshot ReadPermissions()
			{
				bool hasFine = UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.FineLocationPermission);
				bool hasCoarse = UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.CoarseLocationPermission);
				return new NativeLocationPermissionSnapshot(hasFine, hasCoarse);
			}

			public void RequestPermissions(string[] permissions, Action onComplete)
			{
				int remaining = permissions.Length;
				bool completed = false;
				void Finish()
				{
					if (completed)
						return;
					completed = true;
					onComplete?.Invoke();
				}

				var callbacks = new UnityEngine.Android.PermissionCallbacks();
				callbacks.PermissionGranted += _ => Finish();
				callbacks.PermissionDenied += _ =>
				{
					remaining--;
					if (remaining <= 0)
						Finish();
				};
				callbacks.PermissionDeniedAndDontAskAgain += _ =>
				{
					remaining--;
					if (remaining <= 0)
						Finish();
				};
				UnityEngine.Android.Permission.RequestUserPermissions(permissions, callbacks);
			}

			public int ReconcileListeners(float minDistanceMeters, long minTimeMs)
			{
				if (_gpsInstance == null)
					return 0;
				return _gpsInstance.Call<int>("reconcileLocationListeners", 0f, minTimeMs);
			}

			public NativeBindingSnapshot ReadSnapshot()
			{
				if (_gpsInstance == null)
					return default;

				float orientation = 0f;
				if (_sensorInstance != null)
				{
					try
					{
						orientation = _sensorInstance.Call<float>("getOrientation");
					}
					catch (Exception)
					{
						orientation = 0f;
					}
				}

				bool serviceAvailable = _gpsInstance.Call<bool>("getIsLocationServiceAvailable");
				int registeredMask = _gpsInstance.Call<int>("getRegisteredProviderMask");
				long bindingEpochNanos = _gpsInstance.Call<long>("getBindingEpochNanos");
				int boundPrecisionMode = _gpsInstance.Call<int>("getBoundPrecisionMode");
				bool gnssRegistered = _gpsInstance.Call<bool>("isGnssStatusRegistered");
				bool isGpsEnabled = _gpsInstance.Call<bool>("getIsGpsEnabled");
				bool hasGpsFix = gnssRegistered && isGpsEnabled && _gpsInstance.Get<bool>("hasGpsFix");
				int satInView = gnssRegistered && isGpsEnabled ? _gpsInstance.Get<int>("satellitesInView") : 0;
				int satUsed = gnssRegistered && isGpsEnabled ? _gpsInstance.Get<int>("satellitesUsedInFix") : 0;

				NativeFixSample networkFix = ReadLocationField("lastKnownLocationNetwork");
				NativeFixSample gpsFix = ReadLocationField("lastKnownLocationGps");

				return new NativeBindingSnapshot(
					serviceAvailable,
					registeredMask,
					bindingEpochNanos,
					boundPrecisionMode,
					gnssRegistered,
					isGpsEnabled,
					hasGpsFix,
					satInView,
					satUsed,
					orientation,
					networkFix,
					gpsFix);
			}

			private NativeFixSample ReadLocationField(string fieldName)
			{
				try
				{
					using AndroidJavaObject loc = _gpsInstance.Get<AndroidJavaObject>(fieldName);
					if (loc == null)
						return default;

					double lat = loc.Call<double>("getLatitude");
					double lng = loc.Call<double>("getLongitude");
					float acc = loc.Call<float>("getAccuracy");
					long timeMs = loc.Call<long>("getTime");
					long elapsedNanos = loc.Call<long>("getElapsedRealtimeNanos");
					string provider = loc.Call<string>("getProvider");
					bool hasBearing = loc.Call<bool>("hasBearing");
					float bearing = hasBearing ? loc.Call<float>("getBearing") : 0f;
					float? speed = null;
					if (loc.Call<bool>("hasSpeed"))
						speed = loc.Call<float>("getSpeed");

					return new NativeFixSample(true, lat, lng, acc, timeMs, elapsedNanos, provider, hasBearing, bearing, speed);
				}
				catch (Exception)
				{
					return default;
				}
			}

			public void StopLocationListeners()
			{
				_gpsInstance?.Call("stopLocationListeners");
			}

			public void StopSensorListeners()
			{
				_sensorsRunning = false;
				_sensorInstance?.Call("stopSensorListeners");
			}

			public void Dispose()
			{
				_sensorsRunning = false;
				_gpsInstance?.Dispose();
				_gpsInstance = null;
				_sensorInstance?.Dispose();
				_sensorInstance = null;
				_activityContext?.Dispose();
				_activityContext = null;
			}
		}
#endif
	}
}
