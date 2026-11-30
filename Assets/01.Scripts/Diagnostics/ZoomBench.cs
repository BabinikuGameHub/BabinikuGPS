#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Reflection;
using System.Text;
using Mapbox.Unity.Location;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Enums;
using Mapbox.Utils;
using UnityEngine;

/// <summary>
/// Editor/dev-only helper for zoom-performance measurements driven from UnityMCP:
/// teleport the mock GPS, switch the MapZoomTuning measures on/off, run a simulated pinch, read back the numbers.
/// </summary>
public static class ZoomBench
{
    private static PinchSimulator _sim;

    public static string Teleport(double lat, double lon, float zoom = 17f)
    {
        BindingFlags bf = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        AbstractLocationProvider prov = (AbstractLocationProvider)LocationProviderFactory.Instance.DefaultLocationProvider;
        prov.StopAllCoroutines();
        prov.enabled = false;

        PlayerLocationFollower follower = PlayerLocationFollower.Instance;
        follower.GetType().GetField("_hasFix", bf).SetValue(follower, false);

        Location loc = new Location
        {
            LatitudeLongitude = new Vector2d(lat, lon),
            Accuracy = 5f,
            IsLocationUpdated = true,
            IsLocationServiceEnabled = true,
            Timestamp = Time.realtimeSinceStartup
        };
        prov.GetType().GetMethod("SendLocation", bf).Invoke(prov, new object[] { loc });
        MapCameraController.Instance.ResetCameraPosition();
        MapCameraController.Instance.SetRenderZoom(zoom);
        return $"teleported to {lat},{lon} at zoom {zoom}";
    }

    public static string Config(bool debounce, bool hold, bool budget, bool prefetch)
    {
        MapZoomTuning.Debounce = debounce;
        MapZoomTuning.HoldOldTiles = hold;
        MapZoomTuning.UseTimeBudget = budget;
        MapZoomTuning.Prefetch = prefetch;
        return $"debounce={debounce} hold={hold} budget={budget} prefetch={prefetch}";
    }

    public static string Run(float from, float to, float seconds)
    {
        if (_sim == null)
            _sim = new GameObject("PinchSimulator").AddComponent<PinchSimulator>();
        _sim.Run(from, to, seconds);
        return "pinch started";
    }

    public static string RunMatrix(float from, float to, float seconds, int repeats)
    {
        if (_sim == null)
            _sim = new GameObject("PinchSimulator").AddComponent<PinchSimulator>();
        string[] names = { "A baseline", "B +debounce", "C +hold-over", "D +time budget" };
        bool[][] configs =
        {
            new[] { false, false, false, false },
            new[] { true, false, false, false },
            new[] { true, true, false, false },
            new[] { true, true, true, false }
        };
        _sim.RunMatrix(from, to, seconds, names, configs, repeats);
        return "matrix started";
    }

    public static string RunBudgets(float from, float to, float seconds, int repeats)
    {
        if (_sim == null)
            _sim = new GameObject("PinchSimulator").AddComponent<PinchSimulator>();
        string[] names = { "budget 4ms", "budget 6ms", "budget 10ms", "budget 16ms" };
        bool[][] configs =
        {
            new[] { true, true, true, false }, new[] { true, true, true, false },
            new[] { true, true, true, false }, new[] { true, true, true, false }
        };
        _sim.RunMatrix(from, to, seconds, names, configs, repeats, new[] { 4.0, 6.0, 10.0, 16.0 });
        return "budget matrix started";
    }

    public static string MatrixResult()
    {
        if (_sim == null) return "no simulator";
        return _sim.MatrixRunning ? "still running..." : (_sim.MatrixResult ?? "no result");
    }

    public static string Status()
    {
        AbstractMap map = Object.FindObjectOfType<AbstractMap>();
        int loaded = 0, total = 0;
        if (map != null && map.MapVisualizer != null)
        {
            foreach (var t in map.MapVisualizer.ActiveTiles.Values)
            {
                total++;
                if (t.VectorDataState == TilePropertyState.Loaded) loaded++;
            }
        }

        StringBuilder sb = new StringBuilder();
        sb.Append($"zoom={MapCameraController.Instance.Zoom:F1} tileZoom={MapCameraController.Instance.TileZoom} loaded={loaded}/{total} held={(map != null ? map.HeldTileCount : 0)}");
        if (_sim != null)
            sb.Append($" | sim running={_sim.Running} result={_sim.Result} hitches={_sim.Hitches}");
        Mapbox.Examples.MapLabelManager labels = Mapbox.Examples.MapLabelManager.Instance;
        if (labels != null)
            sb.Append($" | labels rebuild={labels.LastRebuildMs:F0}ms declutter={labels.LastDeclutterMs:F1}ms");
        return sb.ToString();
    }

    public static string Reports(int last = 6)
    {
        StringBuilder sb = new StringBuilder();
        var reports = ZoomTimingProbe.Instance != null ? ZoomTimingProbe.Instance.Reports : null;
        if (reports == null)
            return "no probe";
        for (int i = Mathf.Max(0, reports.Count - last); i < reports.Count; i++)
            sb.AppendLine(reports[i].ToString());
        return sb.ToString();
    }

    public static string Prefetch()
    {
        AbstractMap map = Object.FindObjectOfType<AbstractMap>();
        TilePrefetcher p = map != null ? map.GetComponent<TilePrefetcher>() : null;
        return p != null ? $"prefetch requested={p.RequestedCount} completed={p.CompletedCount}" : "no prefetcher";
    }
}
#endif
