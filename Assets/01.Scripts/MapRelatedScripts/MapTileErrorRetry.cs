using BabinikuGPS.Core;
using Mapbox.Unity.Map;
using UnityEngine;

/// <summary>
/// Re-requests map tiles whose download failed, once a second at most, following <see cref="TileRetryPolicy"/>.
/// Added to the map at runtime; it only ticks while the Map panel is active.
/// </summary>
public class MapTileErrorRetry : MonoBehaviour
{
    private readonly TileRetryPolicy _policy = new TileRetryPolicy();
    private AbstractMap _map;
    private float _nextCheck;

    public static void Attach(AbstractMap map)
    {
        if (!map.TryGetComponent(out MapTileErrorRetry retry))
            retry = map.gameObject.AddComponent<MapTileErrorRetry>();
        retry._map = map;
    }

    private void Update()
    {
        if (_map == null || Time.unscaledTime < _nextCheck)
            return;
        _nextCheck = Time.unscaledTime + 1f;

        bool online = Application.internetReachability != NetworkReachability.NotReachable;
        if (_policy.ShouldRetry(Time.unscaledTimeAsDouble, _map.HasErroredTiles, online))
            _map.RetryErroredTiles();
    }
}
