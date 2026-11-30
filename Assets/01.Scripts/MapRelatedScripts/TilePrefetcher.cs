using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Map;
using Mapbox.Unity;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Data;
using Mapbox.Unity.MeshGeneration.Enums;
using UnityEngine;

/// <summary>
/// Warms the Mapbox cache with vector tile DATA (no meshes) for the zoom levels one above and one below the current view,
/// so the next tile-zoom switch reads from cache instead of the network. Runs only when the view is settled.
/// </summary>
public class TilePrefetcher : MonoBehaviour
{
    private const float CheckSeconds = 0.5f;
    private const float SettleSeconds = 0.6f;
    private const int MaxRequestsPerPass = 32;
    private const int RememberLimit = 1024;

    private AbstractMap _map;
    private MapCameraController _camera;
    private float _nextCheck;
    private int _lastPassZoom = -1;
    private long _lastPassSignature;

    private readonly HashSet<CanonicalTileId> _requested = new HashSet<CanonicalTileId>();
    private readonly List<CanonicalTileId> _pending = new List<CanonicalTileId>(32);

    /// <summary>Diagnostics.</summary>
    public int RequestedCount { get; private set; }
    public int CompletedCount { get; private set; }

    private void Awake()
    {
        _map = GetComponent<AbstractMap>();
    }

    private void Update()
    {
        if (!MapZoomTuning.Prefetch || _map == null || Time.unscaledTime < _nextCheck)
            return;
        _nextCheck = Time.unscaledTime + CheckSeconds;

        if (_camera == null)
            _camera = MapCameraController.Instance;
        if (_camera == null || _camera.SecondsSinceZoomInput < SettleSeconds)
            return;
        if (_map.HeldTileCount > 0 || _map.MapVisualizer == null)
            return;

        string tilesetId = TilesetId();
        if (string.IsNullOrEmpty(tilesetId) || MapboxAccess.Instance == null)
            return;

        int zoom = _map.AbsoluteZoom;
        long signature = 17;
        _pending.Clear();

        foreach (var kv in _map.MapVisualizer.ActiveTiles)
        {
            UnityTile tile = kv.Value;
            if (tile == null || kv.Key.Z != zoom)
                continue;
            if (tile.VectorDataState != TilePropertyState.Loaded)
                return; // wait until the current view is complete first

            unchecked { signature = signature * 31 + kv.Key.GetHashCode(); }
            CollectNeighbourLevels(kv.Key, zoom);
        }

        if (zoom == _lastPassZoom && signature == _lastPassSignature)
            return;
        _lastPassZoom = zoom;
        _lastPassSignature = signature;

        if (_requested.Count > RememberLimit)
            _requested.Clear();

        int sent = 0;
        for (int i = 0; i < _pending.Count && sent < MaxRequestsPerPass; i++)
        {
            CanonicalTileId id = _pending[i];
            if (!_requested.Add(id))
                continue;

            Request(id, tilesetId);
            sent++;
        }
    }

    private void CollectNeighbourLevels(UnwrappedTileId id, int zoom)
    {
        List<int> levels = TileZoomPolicy.PrefetchZooms(zoom);
        for (int i = 0; i < levels.Count; i++)
        {
            int target = levels[i];
            if (target > zoom)
            {
                // the four children one level down
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                        _pending.Add(new CanonicalTileId(target, id.X * 2 + dx, id.Y * 2 + dy));
            }
            else
            {
                // One level up the view covers more ground per tile, so take the parent AND its neighbours
                int px = id.X >> 1;
                int py = id.Y >> 1;
                int limit = 1 << target;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int nx = px + dx;
                        int ny = py + dy;
                        if (nx < 0 || ny < 0 || nx >= limit || ny >= limit)
                            continue;
                        _pending.Add(new CanonicalTileId(target, nx, ny));
                    }
                }
            }
        }
    }

    private void Request(CanonicalTileId id, string tilesetId)
    {
        RequestedCount++;
        VectorTile tile = new VectorTile();
        tile.Initialize(MapboxAccess.Instance, id, tilesetId, () => { CompletedCount++; });
    }

    private string TilesetId()
    {
        VectorLayer layer = _map.VectorData as VectorLayer;
        if (layer == null || layer.LayerProperty == null || layer.LayerProperty.sourceOptions == null)
            return null;
        return layer.LayerProperty.sourceOptions.Id;
    }
}
