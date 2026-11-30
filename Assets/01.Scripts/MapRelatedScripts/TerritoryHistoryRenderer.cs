using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Unity.Map;
using Mapbox.Utils;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws every past settled triangle (GameManager.TerritoryHistory) as one faded combined mesh.
/// Sits on SortingLayer "Map" below the live triangle fill (order 10) and on the POI layer so the
/// Cafe/Gacha cameras never see it. Triangles that are tiny on screen are drawn as dots instead.
/// </summary>
public class TerritoryHistoryRenderer : MonoBehaviour
{
    private const int FillSortingOrder = 8;
    private const int RenderQueue = 2988;
    private const float DotScreenFraction = 0.02f;   // below this share of camera distance a triangle becomes a dot
    private const float DotRadiusFraction = 0.006f;  // dot radius as a share of camera distance
    private const float OutlineFraction = 0.0016f;   // outline half width as a share of camera distance
    private const float RebuildDistanceRatio = 0.04f;

    private static readonly Color FillColor = new Color(0.22f, 0.70f, 0.82f, 0.16f);
    private static readonly Color OutlineColor = new Color(0.40f, 0.82f, 0.86f, 0.55f);
    private static readonly Color DotColor = new Color(0.98f, 0.82f, 0.36f, 0.85f);

    private AbstractMap _map;
    private MapCameraController _cameraController;

    private Mesh _mesh;
    private Material _material;
    private MeshRenderer _renderer;

    private readonly List<Vector3> _vertices = new List<Vector3>();
    private readonly List<Color> _colors = new List<Color>();
    private readonly List<int> _indices = new List<int>();

    private bool _dirty = true;
    private float _lastDistance = -1f;

    /// <summary>Last build stats, for diagnostics and tests.</summary>
    public int LastTriangleCount { get; private set; }
    public int LastDotCount { get; private set; }

    public void Initialize(AbstractMap map)
    {
        _map = map;
        _cameraController = MapCameraController.Instance != null
            ? MapCameraController.Instance
            : FindObjectOfType<MapCameraController>();

        EnsureRenderer();

        if (_map != null)
        {
            _map.OnInitialized -= MarkDirty;
            _map.OnUpdated -= MarkDirty;
            _map.OnInitialized += MarkDirty;
            _map.OnUpdated += MarkDirty;
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.TerritoryChanged -= MarkDirty;
            GameManager.Instance.TerritoryChanged += MarkDirty;
        }

        _dirty = true;
    }

    private void OnDestroy()
    {
        if (_map != null)
        {
            _map.OnInitialized -= MarkDirty;
            _map.OnUpdated -= MarkDirty;
        }
        if (GameManager.Instance != null)
            GameManager.Instance.TerritoryChanged -= MarkDirty;

        if (_mesh != null) Destroy(_mesh);
        if (_material != null) Destroy(_material);
    }

    private void MarkDirty()
    {
        _dirty = true;
    }

    private void LateUpdate()
    {
        if (_map == null || _renderer == null || GameManager.Instance == null)
            return;

        float distance = _cameraController != null ? _cameraController.CameraDistance : 115f;
        if (_lastDistance < 0f || Mathf.Abs(distance - _lastDistance) / _lastDistance > RebuildDistanceRatio)
            _dirty = true;

        if (!_dirty)
            return;

        Rebuild(distance);
        _lastDistance = distance;
        _dirty = false;
    }

    private void EnsureRenderer()
    {
        if (_renderer != null)
            return;

        Shader shader = Shader.Find("BabinikuGPS/SpriteOnTop");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        _material = new Material(shader) { name = "TerritoryHistoryMat_Runtime", renderQueue = RenderQueue };

        GameObject go = new GameObject("TerritoryHistory");
        go.transform.SetParent(transform, false);
        int mapWorldLayer = LayerMask.NameToLayer("POI");
        if (mapWorldLayer >= 0)
            go.layer = mapWorldLayer; // hidden from Cafe/Gacha cameras (see GameManager)

        _mesh = new Mesh { name = "TerritoryHistoryMesh", indexFormat = IndexFormat.UInt32 };
        _mesh.MarkDynamic();

        go.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = go.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        if (SortingLayer.IsValid(SortingLayer.NameToID("Map")))
        {
            _renderer.sortingLayerName = "Map";
            _renderer.sortingOrder = FillSortingOrder;
        }
    }

    private bool TryToWorld(double lat, double lon, out Vector3 world)
    {
        world = _map.GeoToWorldPosition(new Vector2d(lat, lon), false);
        return !(float.IsNaN(world.x) || float.IsNaN(world.z) || float.IsInfinity(world.x) || float.IsInfinity(world.z));
    }

    private void Rebuild(float cameraDistance)
    {
        _vertices.Clear();
        _colors.Clear();
        _indices.Clear();

        TerritoryHistory history = GameManager.Instance.TerritoryHistory;
        int triangles = 0;
        int dots = 0;

        if (history != null)
        {
            const float y = 0.08f;
            float outlineHalf = cameraDistance * OutlineFraction;
            float dotRadius = cameraDistance * DotRadiusFraction;

            for (int i = 0; i < history.Count; i++)
            {
                TerritoryRecord r = history.Records[i];
                if (!TryToWorld(r.Lat1, r.Lon1, out Vector3 a) ||
                    !TryToWorld(r.Lat2, r.Lon2, out Vector3 b) ||
                    !TryToWorld(r.Lat3, r.Lon3, out Vector3 c))
                {
                    continue;
                }

                a.y = b.y = c.y = y;
                float extent = Mathf.Max(Vector3.Distance(a, b), Mathf.Max(Vector3.Distance(b, c), Vector3.Distance(c, a)));

                if (TerritoryHistory.ShouldDrawAsDot(extent, cameraDistance, DotScreenFraction))
                {
                    AddDot((a + b + c) / 3f, dotRadius);
                    dots++;
                }
                else
                {
                    AddTriangle(a, b, c, outlineHalf);
                    triangles++;
                }
            }
        }

        LastTriangleCount = triangles;
        LastDotCount = dots;

        _mesh.Clear();
        if (_vertices.Count == 0)
        {
            _renderer.enabled = false;
            return;
        }

        _renderer.enabled = true;
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_indices, 0);
        _mesh.RecalculateBounds();
    }

    private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, float outlineHalf)
    {
        int start = _vertices.Count;
        _vertices.Add(a);
        _vertices.Add(b);
        _vertices.Add(c);
        _colors.Add(FillColor);
        _colors.Add(FillColor);
        _colors.Add(FillColor);
        AddUpFacing(start, start + 1, start + 2);

        AddEdge(a, b, outlineHalf);
        AddEdge(b, c, outlineHalf);
        AddEdge(c, a, outlineHalf);
    }

    private void AddEdge(Vector3 p, Vector3 q, float halfWidth)
    {
        Vector3 dir = q - p;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-6f)
            return;

        Vector3 side = Vector3.Cross(Vector3.up, dir.normalized) * halfWidth;
        int s = _vertices.Count;
        _vertices.Add(p - side);
        _vertices.Add(p + side);
        _vertices.Add(q + side);
        _vertices.Add(q - side);
        for (int i = 0; i < 4; i++)
            _colors.Add(OutlineColor);
        AddUpFacing(s, s + 1, s + 2);
        AddUpFacing(s, s + 2, s + 3);
    }

    private void AddDot(Vector3 center, float radius)
    {
        const int segments = 10;
        int s = _vertices.Count;
        _vertices.Add(center);
        _colors.Add(DotColor);
        for (int i = 0; i < segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            _vertices.Add(center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            _colors.Add(DotColor);
        }
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            AddUpFacing(s, s + 1 + i, s + 1 + next);
        }
    }

    // Material is double sided (Cull Off), but keep winding consistent anyway.
    private void AddUpFacing(int i0, int i1, int i2)
    {
        Vector3 n = Vector3.Cross(_vertices[i1] - _vertices[i0], _vertices[i2] - _vertices[i0]);
        if (n.y >= 0f)
        {
            _indices.Add(i0); _indices.Add(i1); _indices.Add(i2);
        }
        else
        {
            _indices.Add(i0); _indices.Add(i2); _indices.Add(i1);
        }
    }
}
