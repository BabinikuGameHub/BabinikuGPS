namespace Mapbox.Unity.Map
{
	using System.Collections;
	using Mapbox.Unity.Location;
	using UnityEngine;

	public class InitializeMapWithLocationProvider : MonoBehaviour
	{
		[SerializeField]
		AbstractMap _map;

		ILocationProvider _locationProvider;
		bool _hasInitialized;
    
		private void Awake()
		{
			// Prevent double initialization of the map. 
			_map.InitializeOnStart = false;
		}

		//protected virtual IEnumerator Start()
		//{
		//	yield return null;
		//	_locationProvider = LocationProviderFactory.Instance.DefaultLocationProvider;
		//	_locationProvider.OnLocationUpdated += LocationProvider_OnLocationUpdated;
		//}

		void OnEnable()
		{
			// BabinikuGPS: every Map tab visit re-enables this; a second Initialize leaks factories and event handlers.
			if (!_hasInitialized)
				StartCoroutine(StartProcess());
		}

		void OnDisable()
		{
			Unsubscribe();
		}

		void Unsubscribe()
		{
			if (_locationProvider != null)
				_locationProvider.OnLocationUpdated -= LocationProvider_OnLocationUpdated;
		}

		IEnumerator StartProcess()
		{
			yield return null;
			if (_hasInitialized)
				yield break;
			Unsubscribe();
			_locationProvider = LocationProviderFactory.Instance.DefaultLocationProvider;
			_locationProvider.OnLocationUpdated += LocationProvider_OnLocationUpdated;
		}

		void LocationProvider_OnLocationUpdated(Unity.Location.Location location)
		{
			// BabinikuGPS: while the permission dialog is open the provider ticks (0, 0); wait for a real fix.
			if (_hasInitialized || !location.IsLocationServiceEnabled
				|| !BabinikuGPS.Core.GpsFixLogic.IsValidCoordinate(location.LatitudeLongitude.x, location.LatitudeLongitude.y))
				return;

			_hasInitialized = true;
			Unsubscribe();
			Debug.Log("Map Initialized");
			_map.Initialize(location.LatitudeLongitude, _map.AbsoluteZoom);
			MapTileErrorRetry.Attach(_map);
		}

	}
}
