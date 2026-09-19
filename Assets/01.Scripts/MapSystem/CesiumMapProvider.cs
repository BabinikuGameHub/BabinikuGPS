using UnityEngine;
using System;
using MapSystem;

// Note: Uncomment these lines after installing the Cesium for Unity package
using CesiumForUnity;
using Unity.Mathematics;

namespace MapSystem
{
    public class CesiumMapProvider : MonoBehaviour, IMapProvider
    {
        public static CesiumMapProvider Instance;

        [SerializeField] private CesiumGeoreference _georeference;
        // [SerializeField] private CesiumGlobeAnchor _playerAnchor;
        
        [Header("Settings")]
        [SerializeField] private float _defaultHeight = 100.0f; // Height for "Zoom" calculation

        private MapVector2d _currentCenter;
        private float _currentZoom = 17f;

        public MapVector2d CurrentCenterLocation => _currentCenter;
        public float CurrentZoom => _currentZoom;

        public event Action OnMapInitialized;
        public event Action<MapVector2d> OnLocationUpdated;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            // Initialize Cesium here
            if (_georeference == null) _georeference = FindObjectOfType<CesiumGeoreference>();
            
            OnMapInitialized?.Invoke();
        }

        public Vector3 GeoToWorldPosition(MapVector2d latLon, bool clampToGround = true)
        {
            if (_georeference == null) return Vector3.zero;

            double3 ecef = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(latLon.y, latLon.x, 0));
            double3 unityPos = _georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecef);
            return new Vector3((float)unityPos.x, (float)unityPos.y, (float)unityPos.z);
        }

        public MapVector2d WorldToGeoPosition(Vector3 worldPos)
        {
            if (_georeference == null) return new MapVector2d(0,0);

            double3 ecef = _georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(worldPos.x, worldPos.y, worldPos.z));
            double3 llh = CesiumWgs84Ellipsoid.EarthCenteredEarthFixedToLongitudeLatitudeHeight(ecef);
            return new MapVector2d(llh.y, llh.x);
        }

        public void UpdateMapCenter(MapVector2d newCenter)
        {
            _currentCenter = newCenter;
            if (_georeference != null)
            {
                _georeference.SetOriginLongitudeLatitudeHeight(newCenter.y, newCenter.x, 0);
            }
            OnLocationUpdated?.Invoke(newCenter);
        }

        public void SetZoom(float zoomLevel)
        {
            _currentZoom = zoomLevel;
            // Convert zoom level to camera height or similar
            // Camera.main.transform.position = ...
        }

        public string LatLonToString(MapVector2d latLon)
        {
            return $"{latLon.x},{latLon.y}";
        }

        public MapVector2d StringToLatLon(string latLonString)
        {
            var split = latLonString.Split(',');
            if (split.Length >= 2 && double.TryParse(split[0], out double lat) && double.TryParse(split[1], out double lon))
            {
                return new MapVector2d(lat, lon);
            }
            return new MapVector2d(0, 0);
        }
    }
}
