using BabinikuGPS.Core;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Data;
using Mapbox.Unity.MeshGeneration.Enums;
using UnityEngine;

/// <summary>
/// Releases the old-zoom vector tiles that AbstractMap holds on screen after a tile-zoom switch, once the tiles of the new
/// zoom have all been built (or after a timeout, or if the map was recentred, which would misplace them).
/// </summary>
public class MapTileHoldManager : MonoBehaviour
{
    private AbstractMap _map;
    private Mapbox.Utils.Vector2d _centerAtHold;
    private int _zoomAtHold;
    private bool _tracking;

    /// <summary>Diagnostics: how many held-tile releases happened and how long the last hold lasted.</summary>
    public int ReleaseCount { get; private set; }
    public float LastHoldSeconds { get; private set; }

    private void Awake()
    {
        _map = GetComponent<AbstractMap>();
    }

    private void LateUpdate()
    {
        if (_map == null)
            return;

        if (_map.HeldTileCount == 0)
        {
            _tracking = false;
            return;
        }

        if (!_tracking)
        {
            _tracking = true;
            _centerAtHold = _map.CenterLatitudeLongitude;
            _zoomAtHold = _map.AbsoluteZoom;
        }

        float held = Time.realtimeSinceStartup - _map.HeldSince;
        bool recentred = !_map.CenterLatitudeLongitude.Equals(_centerAtHold) || _map.AbsoluteZoom != _zoomAtHold;
        bool allBuilt = AllCurrentTilesBuilt();

        if (recentred || TileZoomPolicy.ShouldReleaseHeldTiles(allBuilt, held))
        {
            LastHoldSeconds = held;
            ReleaseCount++;
            _map.ReleaseHeldTiles();
            _tracking = false;
        }
    }

    private bool AllCurrentTilesBuilt()
    {
        if (_map.MapVisualizer == null || _map.MapVisualizer.ActiveTiles == null)
            return false;

        int current = 0;
        foreach (var kv in _map.MapVisualizer.ActiveTiles)
        {
            if (_map.IsTileHeld(kv.Key))
                continue;

            UnityTile tile = kv.Value;
            if (tile == null)
                continue;

            current++;
            TilePropertyState state = tile.VectorDataState;
            bool done = state == TilePropertyState.Loaded || state == TilePropertyState.Error ||
                        state == TilePropertyState.None || state == TilePropertyState.Cancelled;
            if (!done)
                return false;
        }

        return current > 0;
    }
}
