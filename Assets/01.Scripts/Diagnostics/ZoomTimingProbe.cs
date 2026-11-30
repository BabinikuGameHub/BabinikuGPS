using System.Collections.Generic;
using System.IO;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Data;
using Mapbox.Unity.MeshGeneration.Enums;
using Mapbox.Unity.MeshGeneration.Factories;
using UnityEngine;

/// <summary>
/// Measures how long a tile-zoom switch takes: from the moment the switch is requested until every tile of the new zoom is
/// built, split into waiting for tile data (cache/network) and building meshes, plus frame times and request counts.
/// Active in the Editor and development builds only. Reports go to the console and to
/// persistentDataPath/zoom-timing.txt, so the same numbers can be read back from a device.
/// </summary>
public class ZoomTimingProbe : MonoBehaviour
{
    public sealed class Report
    {
        public int From;
        public int To;
        public int Tiles;
        public int HeldTiles;
        public bool TimedOut;
        public float TotalMs;
        public float DataWaitMs;
        public float MeshMs;
        public float AvgFrameMs;
        public float MaxFrameMs;
        public int Frames;
        public int DataRequests;
        public int CacheHits;

        public override string ToString()
        {
            return $"[ZoomProbe] z{From}->z{To} tiles={Tiles} total={TotalMs:F0}ms (data wait {DataWaitMs:F0}ms, mesh build {MeshMs:F0}ms) " +
                   $"frames={Frames} avgFrame={AvgFrameMs:F1}ms maxFrame={MaxFrameMs:F1}ms requests={DataRequests} held={HeldTiles}{(TimedOut ? " TIMEOUT" : string.Empty)}";
        }
    }

    public static ZoomTimingProbe Instance { get; private set; }
    public readonly List<Report> Reports = new List<Report>();

    private AbstractMap _map;
    private MapCameraController _camera;
    private bool _active;
    private int _from, _to, _requestsAtStart;
    private float _startTime, _firstData, _lastData;
    private float _frameSum, _frameMax;
    private int _frames;
    private int _dataEvents;

    public static bool Enabled
    {
        get { return Application.isEditor || Debug.isDebugBuild; }
    }

    private void Awake()
    {
        Instance = this;
        _map = GetComponent<AbstractMap>();
    }

    private void OnEnable()
    {
        VectorTileFactory.TileDataReceived += OnTileData;
    }

    private void OnDisable()
    {
        VectorTileFactory.TileDataReceived -= OnTileData;
        if (_camera != null)
            _camera.TileZoomSwitching -= OnSwitched;
    }

    private void Update()
    {
        if (_camera == null && MapCameraController.Instance != null)
        {
            _camera = MapCameraController.Instance;
            _camera.TileZoomSwitching += OnSwitched;
        }

        if (!_active)
            return;

        float dt = Time.unscaledDeltaTime * 1000f;
        _frameSum += dt;
        if (dt > _frameMax) _frameMax = dt;
        _frames++;

        if (NewTilesBuilt())
            Finish(false);
        else if (Time.realtimeSinceStartup - _startTime > 30f)
            Finish(true);
    }

    private void OnSwitched(int from, int to)
    {
        if (_active)
            Finish(false); // a newer switch supersedes the unfinished one

        _active = true;
        _from = from;
        _to = to;
        _startTime = Time.realtimeSinceStartup;
        _firstData = -1f;
        _lastData = -1f;
        _requestsAtStart = VectorTileFactory.DataRequestCount;
        _frameSum = 0f;
        _frameMax = 0f;
        _frames = 0;
        _dataEvents = 0;
    }

    private void OnTileData(UnityTile tile)
    {
        if (!_active || tile == null || tile.UnwrappedTileId.Z != _to)
            return;

        float now = Time.realtimeSinceStartup;
        if (_firstData < 0f) _firstData = now;
        _lastData = now;
        _dataEvents++;
    }

    private bool NewTilesBuilt()
    {
        if (_map == null || _map.MapVisualizer == null)
            return false;

        int count = 0;
        foreach (var kv in _map.MapVisualizer.ActiveTiles)
        {
            if (kv.Key.Z != _to || _map.IsTileHeld(kv.Key))
                continue;

            count++;
            TilePropertyState s = kv.Value.VectorDataState;
            if (!(s == TilePropertyState.Loaded || s == TilePropertyState.Error || s == TilePropertyState.None || s == TilePropertyState.Cancelled))
                return false;
        }
        return count > 0;
    }

    private void Finish(bool timedOut)
    {
        _active = false;
        float now = Time.realtimeSinceStartup;
        int tiles = 0;
        if (_map != null && _map.MapVisualizer != null)
        {
            foreach (var kv in _map.MapVisualizer.ActiveTiles)
                if (kv.Key.Z == _to) tiles++;
        }

        Report r = new Report
        {
            From = _from,
            To = _to,
            Tiles = tiles,
            HeldTiles = _map != null ? _map.HeldTileCount : 0,
            TimedOut = timedOut,
            TotalMs = (now - _startTime) * 1000f,
            DataWaitMs = _lastData >= 0f ? (_lastData - _startTime) * 1000f : 0f,
            Frames = _frames,
            AvgFrameMs = _frames > 0 ? _frameSum / _frames : 0f,
            MaxFrameMs = _frameMax,
            DataRequests = VectorTileFactory.DataRequestCount - _requestsAtStart
        };
        r.MeshMs = Mathf.Max(0f, r.TotalMs - r.DataWaitMs);
        Reports.Add(r);
        Debug.Log(r.ToString());

        try
        {
            File.AppendAllText(Path.Combine(Application.persistentDataPath, "zoom-timing.txt"), System.DateTime.Now.ToString("HH:mm:ss ") + r + "\n");
        }
        catch (System.Exception)
        {
            // diagnostics must never break the game
        }
    }
}
