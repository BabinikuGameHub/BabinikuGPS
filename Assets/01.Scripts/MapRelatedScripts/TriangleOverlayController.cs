using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Examples;
using Mapbox.Unity.Map;
using Mapbox.Utils;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Renders live connecting edges and a translucent fill polygon across placed map pins
/// on top of 3D pure-vector buildings while sorting underneath pin character sprites.
/// </summary>
public class TriangleOverlayController : MonoBehaviour
{
    private const float OverlayHeight = 0.45f;
    private const int FillRenderQueue = 2990;
    private const int EdgeRenderQueue = 2992;

    private static readonly Color InProgressLineColor = new Color(0.28f, 0.88f, 0.84f, 0.95f);
    private static readonly Color ReadyLineColor = new Color(1.00f, 0.85f, 0.30f, 0.96f);
    private static readonly Color ReadyFillColor = new Color(0.14f, 0.68f, 0.86f, 0.28f);
    private static readonly Color SliverLineColor = new Color(1.00f, 0.46f, 0.34f, 0.98f);
    private static readonly Color SliverFillColor = new Color(0.95f, 0.36f, 0.24f, 0.30f);
    private static readonly Color SettledLineColor = new Color(0.45f, 0.76f, 0.74f, 0.78f);
    private static readonly Color SettledFillColor = new Color(0.18f, 0.64f, 0.78f, 0.18f);

    private MapPOIManager _poiManager;
    private AbstractMap _map;
    private MapCameraController _cameraController;

    private LineRenderer _lineRenderer;
    private MeshFilter _fillFilter;
    private MeshRenderer _fillRenderer;
    private Mesh _fillMesh;

    private Material _lineMaterial;
    private Material _fillMaterial;

    private readonly Vector3[] _fillVertices = new Vector3[3];
    private readonly Vector3[] _linePoints = new Vector3[3];
    private bool _hasLastVertices;
    private bool _isSliver;

    public void Initialize(MapPOIManager poiManager, AbstractMap map)
    {
        _poiManager = poiManager;
        _map = map != null ? map : poiManager.Map;
        _cameraController = MapCameraController.Instance != null
            ? MapCameraController.Instance
            : FindObjectOfType<MapCameraController>();

        EnsureRenderers();
        HookEvents(subscribe: true);
        UpdateLineWidth();
        RefreshOverlay(forceGeometry: true);
    }

    private void OnDestroy()
    {
        HookEvents(subscribe: false);

        if (_fillMesh != null)
            Destroy(_fillMesh);
        if (_lineMaterial != null)
            Destroy(_lineMaterial);
        if (_fillMaterial != null)
            Destroy(_fillMaterial);
    }

    private void LateUpdate()
    {
        if (_poiManager == null || _map == null)
            return;

        int pinCount = _poiManager.PinCount;
        if (pinCount >= 2)
        {
            RefreshPositionsIfMoved();
        }

        if (pinCount >= 3 && !_poiManager.HasResolvedToday && _fillMaterial != null && _fillRenderer != null && _fillRenderer.enabled)
        {
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 2.8f);
            Color baseFill = _isSliver ? SliverFillColor : ReadyFillColor;
            ApplyMaterialColor(_fillMaterial, new Color(baseFill.r, baseFill.g, baseFill.b, baseFill.a * pulse));
        }
    }

    private void HookEvents(bool subscribe)
    {
        if (_poiManager != null)
        {
            _poiManager.PinsChanged -= OnPinsChanged;
            if (subscribe)
                _poiManager.PinsChanged += OnPinsChanged;
        }

        if (_map != null)
        {
            _map.OnInitialized -= OnMapUpdated;
            _map.OnUpdated -= OnMapUpdated;
            if (subscribe)
            {
                _map.OnInitialized += OnMapUpdated;
                _map.OnUpdated += OnMapUpdated;
            }
        }

        if (_cameraController != null && _cameraController.OnZoomChange != null)
        {
            _cameraController.OnZoomChange.RemoveListener(UpdateLineWidth);
            if (subscribe)
                _cameraController.OnZoomChange.AddListener(UpdateLineWidth);
        }
    }

    private void OnPinsChanged()
    {
        RefreshOverlay(forceGeometry: true);
    }

    private void OnMapUpdated()
    {
        RefreshOverlay(forceGeometry: true);
    }

    private void EnsureRenderers()
    {
        if (_lineRenderer != null && _fillRenderer != null)
            return;

        Shader shader = ResolveOverlayShader();

        _lineMaterial = new Material(shader)
        {
            name = "TriangleEdgeMat_Runtime",
            renderQueue = EdgeRenderQueue
        };
        _fillMaterial = new Material(shader)
        {
            name = "TriangleFillMat_Runtime",
            renderQueue = FillRenderQueue
        };

        int mapLayerId = SortingLayer.NameToID("Map");
        int poiLayerId = SortingLayer.NameToID("POI");
        bool hasMapLayer = SortingLayer.IsValid(mapLayerId);
        bool hasPoiLayer = SortingLayer.IsValid(poiLayerId);

        GameObject edgeGo = new GameObject("TriangleEdges");
        edgeGo.transform.SetParent(transform, false);
        int mapWorldLayer = LayerMask.NameToLayer("POI");
        if (mapWorldLayer >= 0)
            edgeGo.layer = mapWorldLayer; // hidden from Cafe/Gacha cameras (see GameManager)
        _lineRenderer = edgeGo.AddComponent<LineRenderer>();
        _lineRenderer.useWorldSpace = true;
        _lineRenderer.sharedMaterial = _lineMaterial;
        _lineRenderer.startColor = Color.white;
        _lineRenderer.endColor = Color.white;
        _lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _lineRenderer.receiveShadows = false;
        _lineRenderer.numCornerVertices = 4;
        _lineRenderer.numCapVertices = 4;
        _lineRenderer.alignment = LineAlignment.View;
        if (hasMapLayer)
        {
            _lineRenderer.sortingLayerID = mapLayerId;
            _lineRenderer.sortingOrder = 20;
        }
        else if (hasPoiLayer)
        {
            _lineRenderer.sortingLayerID = poiLayerId;
            _lineRenderer.sortingOrder = -40;
        }
        else
        {
            _lineRenderer.sortingOrder = 20;
        }
        _lineRenderer.enabled = false;

        GameObject fillGo = new GameObject("TriangleFill");
        fillGo.transform.SetParent(transform, false);
        if (mapWorldLayer >= 0)
            fillGo.layer = mapWorldLayer;
        _fillMesh = new Mesh { name = "TriangleFillMesh" };
        _fillMesh.MarkDynamic();
        _fillMesh.vertices = _fillVertices;
        _fillMesh.colors = new[] { Color.white, Color.white, Color.white };
        _fillMesh.triangles = new[] { 0, 1, 2 };
        _fillMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up };
        _fillMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up };

        _fillFilter = fillGo.AddComponent<MeshFilter>();
        _fillFilter.sharedMesh = _fillMesh;

        _fillRenderer = fillGo.AddComponent<MeshRenderer>();
        _fillRenderer.sharedMaterial = _fillMaterial;
        _fillRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _fillRenderer.receiveShadows = false;
        if (hasMapLayer)
        {
            _fillRenderer.sortingLayerID = mapLayerId;
            _fillRenderer.sortingOrder = 10;
        }
        else if (hasPoiLayer)
        {
            _fillRenderer.sortingLayerID = poiLayerId;
            _fillRenderer.sortingOrder = -50;
        }
        else
        {
            _fillRenderer.sortingOrder = 10;
        }
        _fillRenderer.enabled = false;
    }

    private Shader ResolveOverlayShader()
    {
        Shader found = Shader.Find("BabinikuGPS/SpriteOnTop");
        if (found != null)
            return found;

        CharPrefabScript anyMarker = FindObjectOfType<CharPrefabScript>(true);
        if (anyMarker != null)
        {
            SpriteRenderer sr = anyMarker.GetComponentInChildren<SpriteRenderer>(true);
            if (sr != null && sr.sharedMaterial != null && sr.sharedMaterial.shader != null)
                return sr.sharedMaterial.shader;
        }

        if (PlayerLocationFollower.Instance != null)
        {
            SpriteRenderer playerSr = PlayerLocationFollower.Instance.GetComponentInChildren<SpriteRenderer>(true);
            if (playerSr != null && playerSr.sharedMaterial != null && playerSr.sharedMaterial.shader != null)
                return playerSr.sharedMaterial.shader;
        }

        Shader fallback = Shader.Find("Sprites/Default");
        return fallback != null ? fallback : Shader.Find("Unlit/Color");
    }

    public void UpdateLineWidth()
    {
        if (_lineRenderer == null)
            return;

        float zoom = _cameraController != null ? _cameraController.Zoom : 17f;
        // M7: keep the line readable at world scale (was capped at 12 world units)
        float width = Mathf.Clamp(Mathf.Pow(2f, 17f - zoom) * 0.9f, 0.35f, 1_000_000f);
        _lineRenderer.startWidth = width;
        _lineRenderer.endWidth = width;
    }

    public void RefreshOverlay(bool forceGeometry = false)
    {
        if (_poiManager == null || _map == null || _lineRenderer == null || _fillRenderer == null)
            return;

        IReadOnlyList<Vector2d> locations = _poiManager.PinLocations;
        int count = locations != null ? locations.Count : 0;

        if (count < 2)
        {
            _lineRenderer.enabled = false;
            _fillRenderer.enabled = false;
            _hasLastVertices = false;
            return;
        }

        UpdateLineWidth();

        if (count == 2)
        {
            _lineRenderer.enabled = true;
            _lineRenderer.loop = false;
            _lineRenderer.positionCount = 2;
            ApplyMaterialColor(_lineMaterial, InProgressLineColor);
            _fillRenderer.enabled = false;
            _isSliver = false;
        }
        else
        {
            _isSliver = _poiManager.TryGetTriangleMetrics(out TriangleMetrics metrics) && metrics.IsSliver;
            bool settled = _poiManager.HasResolvedToday;

            Color lineCol = settled
                ? SettledLineColor
                : (_isSliver ? SliverLineColor : ReadyLineColor);
            Color fillCol = settled
                ? SettledFillColor
                : (_isSliver ? SliverFillColor : ReadyFillColor);

            _lineRenderer.enabled = true;
            _lineRenderer.loop = true;
            _lineRenderer.positionCount = 3;
            ApplyMaterialColor(_lineMaterial, lineCol);

            _fillRenderer.enabled = true;
            ApplyMaterialColor(_fillMaterial, fillCol);
        }

        if (forceGeometry)
            _hasLastVertices = false;

        RefreshPositionsIfMoved();
    }

    private void RefreshPositionsIfMoved()
    {
        IReadOnlyList<Vector2d> locations = _poiManager.PinLocations;
        int count = locations != null ? locations.Count : 0;
        if (count < 2)
            return;

        int vertexCount = Mathf.Min(count, 3);
        bool moved = !_hasLastVertices;

        for (int i = 0; i < vertexCount; i++)
        {
            Vector3 world = _map.GeoToWorldPosition(locations[i], true);
            if (!IsFinite(world))
                return;

            world.y = OverlayHeight;

            if (!moved && (_linePoints[i] - world).sqrMagnitude > 1e-4f)
                moved = true;

            _linePoints[i] = world;
            _fillVertices[i] = world;
        }

        if (!moved)
            return;

        _hasLastVertices = true;
        for (int i = 0; i < vertexCount; i++)
            _lineRenderer.SetPosition(i, _linePoints[i]);

        if (vertexCount == 3 && _fillRenderer.enabled)
        {
            _fillMesh.vertices = _fillVertices;
            _fillMesh.RecalculateBounds();
        }
    }

    private static bool IsFinite(Vector3 v)
    {
        return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
            && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    }

    private static void ApplyMaterialColor(Material mat, Color color)
    {
        if (mat == null)
            return;

        mat.color = color;
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
    }
}
