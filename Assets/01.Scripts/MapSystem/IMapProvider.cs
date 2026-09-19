using UnityEngine;
using System;

namespace MapSystem
{
    public interface IMapProvider
    {
        // Properties
        MapVector2d CurrentCenterLocation { get; }
        float CurrentZoom { get; } // For Cesium, this might be altitude-derived
        
        // Events
        event Action OnMapInitialized;
        event Action<MapVector2d> OnLocationUpdated;

        // Methods
        Vector3 GeoToWorldPosition(MapVector2d latLon, bool clampToGround = true);
        MapVector2d WorldToGeoPosition(Vector3 worldPos);
        
        void UpdateMapCenter(MapVector2d newCenter);
        void SetZoom(float zoomLevel); // Abstract zoom level (e.g. 1-20)
        
        // Utility
        string LatLonToString(MapVector2d latLon);
        MapVector2d StringToLatLon(string latLonString);
    }
}
