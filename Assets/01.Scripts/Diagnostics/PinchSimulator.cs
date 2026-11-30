#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Text;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Enums;
using UnityEngine;

/// <summary>
/// Editor/dev-only: replays a pinch (render zoom moving frame by frame) and measures how the map copes: tile-zoom switches,
/// time until the view is fully built, longest frame, and how long the screen had no vector tiles at all (bare ground).
/// Used to compare the zoom-performance measures before and after (see MapZoomTuning). Result goes to Result / the console.
/// </summary>
public class PinchSimulator : MonoBehaviour
{
    public string Result { get; private set; }
    public string MatrixResult { get; private set; }
    public bool MatrixRunning { get; private set; }

    /// <summary>
    /// Runs the same pinch for several MapZoomTuning configurations back to back, entirely inside this component
    /// (no UnityMCP calls in between, which would add their own frame hitches). Read MatrixResult when MatrixRunning is false.
    /// </summary>
    public void RunMatrix(float from, float to, float seconds, string[] names, bool[][] configs, int repeats, double[] budgets = null)
    {
        MatrixRunning = true;
        MatrixResult = null;
        StartCoroutine(MatrixRoutine(from, to, seconds, names, configs, repeats, budgets));
    }

    private IEnumerator MatrixRoutine(float from, float to, float seconds, string[] names, bool[][] configs, int repeats, double[] budgets)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < configs.Length; i++)
        {
            for (int r = 0; r < repeats; r++)
            {
                MapZoomTuning.Debounce = configs[i][0];
                MapZoomTuning.HoldOldTiles = configs[i][1];
                MapZoomTuning.UseTimeBudget = configs[i][2];
                MapZoomTuning.Prefetch = configs[i][3];
                if (budgets != null) MapZoomTuning.BudgetMilliseconds = budgets[i];

                // go back to the start zoom and let everything settle
                MapCameraController.Instance.SetRenderZoom(from);
                float guard = Time.realtimeSinceStartup;
                yield return null;
                while (Time.realtimeSinceStartup - guard < 40f)
                {
                    AbstractMap m = FindObjectOfType<AbstractMap>();
                    if (m != null && ZoomSettled(m, MapCameraController.Instance) && Time.realtimeSinceStartup - guard > 1.5f)
                        break;
                    yield return null;
                }
                for (int k = 0; k < 30; k++) yield return null;

                Run(from, to, seconds);
                while (Running) yield return null;
                sb.AppendLine($"{names[i]} (run {r + 1}): {Result}" + (string.IsNullOrEmpty(Hitches) ? "" : " | hitches " + Hitches));
            }
        }
        MatrixResult = sb.ToString();
        MatrixRunning = false;
    }
    public bool Running { get; private set; }

    private float _from, _to, _duration;
    private float _t;
    private bool _gesturing;
    private float _startRealtime;
    private int _frames;
    private float _frameMax;
    private float _gapSeconds;
    private float _frameTime;
    private int _heldMax;
    private int _reportsAtStart;
    private int _loadedMax;
    private float _settledSince = -1f;
    private readonly StringBuilder _hitches = new StringBuilder();
    private AbstractMap _map;
    private int _warmupFrames;
    public string Hitches { get { return _hitches.ToString(); } }

    public void Run(float fromZoom, float toZoom, float seconds)
    {
        _from = fromZoom;
        _to = toZoom;
        _duration = Mathf.Max(0.05f, seconds);
        _t = 0f;
        _gesturing = true;
        Running = true;
        _frames = 0;
        _frameMax = 0f;
        _gapSeconds = 0f;
        _frameTime = 0f;
        _heldMax = 0;
        _loadedMax = 0;
        _settledSince = -1f;
        _hitches.Clear();
        _map = FindObjectOfType<AbstractMap>();
        _warmupFrames = 4; // the frames right after Run include UnityMCP's in-process compile; do not count them
        _startRealtime = Time.realtimeSinceStartup;
        _reportsAtStart = ZoomTimingProbe.Instance != null ? ZoomTimingProbe.Instance.Reports.Count : 0;
        Result = null;
        MapCameraController.Instance.SetRenderZoom(_from);
    }

    private void Update()
    {
        if (!Running)
            return;

        MapCameraController cc = MapCameraController.Instance;
        float dt = Time.unscaledDeltaTime;
        bool counted = _warmupFrames <= 0;
        if (!counted) _warmupFrames--;
        if (counted)
        {
            _frames++;
            if (dt * 1000f > _frameMax) _frameMax = dt * 1000f;
            _frameTime += dt;
        }
        if (counted && dt > 0.1f) _hitches.Append($"[{Time.realtimeSinceStartup - _startRealtime:F2}s {dt * 1000f:F0}ms zoom={cc.Zoom:F1} tile={cc.TileZoom}] ");

        if (_gesturing)
        {
            _t += 1f / 60f; // a real pinch moves per frame at 60 fps; do not let a slow frame skip the gesture ahead
            float k = Mathf.Clamp01(_t / _duration);
            cc.SetRenderZoom(Mathf.Lerp(_from, _to, k)); // every frame = continuous finger input
            if (k >= 1f)
                _gesturing = false;
        }

        AbstractMap map = _map;
        int loadedTiles = 0;
        if (map != null && map.MapVisualizer != null)
        {
            foreach (var kv in map.MapVisualizer.ActiveTiles)
            {
                if (kv.Value != null && kv.Value.VectorDataState == TilePropertyState.Loaded)
                    loadedTiles++;
            }
            if (map.HeldTileCount > _heldMax) _heldMax = map.HeldTileCount;
        }
        if (loadedTiles > _loadedMax) _loadedMax = loadedTiles;
        if (loadedTiles == 0)
            _gapSeconds += dt;

        // done when the gesture ended, tile zoom matches the target and everything is built
        bool settled = !_gesturing && ZoomSettled(map, cc);
        if (settled)
        {
            if (_settledSince < 0f) _settledSince = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - _settledSince > 0.3f)
                Finish();
        }
        else
        {
            _settledSince = -1f;
        }

        if (Time.realtimeSinceStartup - _startRealtime > 60f)
            Finish();
    }

    private bool ZoomSettled(AbstractMap map, MapCameraController cc)
    {
        if (map == null || map.MapVisualizer == null || map.HeldTileCount > 0)
            return false;
        if (cc.TileZoom != TileZoomTarget(cc))
            return false;

        int count = 0;
        foreach (var kv in map.MapVisualizer.ActiveTiles)
        {
            count++;
            TilePropertyState s = kv.Value.VectorDataState;
            if (!(s == TilePropertyState.Loaded || s == TilePropertyState.Error || s == TilePropertyState.None || s == TilePropertyState.Cancelled))
                return false;
        }
        return count > 0;
    }

    private static int TileZoomTarget(MapCameraController cc)
    {
        return BabinikuGPS.Core.TileZoomPolicy.TargetTileZoom(cc.Zoom);
    }

    private void Finish()
    {
        Running = false;
        int reports = ZoomTimingProbe.Instance != null ? ZoomTimingProbe.Instance.Reports.Count - _reportsAtStart : 0;
        float total = Time.realtimeSinceStartup - _startRealtime;
        StringBuilder sb = new StringBuilder();
        sb.Append($"PINCH {_from:F1}->{_to:F1} over {_duration:F2}s | fullyBuilt after {total:F2}s | tileZoomSwitches={reports} | ");
        sb.Append($"frames={_frames} avg={(_frameTime * 1000f / Mathf.Max(1, _frames)):F1}ms max={_frameMax:F0}ms | ");
        sb.Append($"bare-ground time={_gapSeconds:F2}s | heldMax={_heldMax}");
        Result = sb.ToString();
        Debug.Log(Result);
    }
}
#endif
