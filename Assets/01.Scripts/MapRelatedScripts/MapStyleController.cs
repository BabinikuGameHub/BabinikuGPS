using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Filters;
using Mapbox.Unity.MeshGeneration.Modifiers;
using UnityEngine;
using UnityEngine.Rendering;

// Pure-vector Pokémon GO style setup for Mapbox AbstractMap:
// disables raster imagery and terrain-rgb fetches, styles water/parks/roads/buildings
// with flat pastel unlit materials, adds an infinite horizon ground plane + linear fog,
// and draws a ground-level GPS radar pulse ring around the player.
[DefaultExecutionOrder(-50)]
public class MapStyleController : MonoBehaviour
{
    [SerializeField] AbstractMap _map;
    [SerializeField] Camera _mapCamera;
    [SerializeField] Material _templateUnlitMaterial;

    [Header("Palette (Pokemon GO Style)")]
    [SerializeField] Color _skyHorizonColor = new Color(0.79f, 0.92f, 0.99f, 1f);
    [SerializeField] Color _groundColor = new Color(0.78f, 0.92f, 0.69f, 1f);
    [SerializeField] Color _parkColor = new Color(0.55f, 0.85f, 0.52f, 1f);
    [SerializeField] Color _waterColor = new Color(0.35f, 0.76f, 0.95f, 1f);
    [SerializeField] Color _roadOutlineColor = new Color(0.47f, 0.72f, 0.64f, 1f);
    [SerializeField] Color _majorRoadColor = new Color(0.99f, 0.96f, 0.80f, 1f);
    [SerializeField] Color _minorRoadColor = new Color(0.96f, 0.97f, 0.93f, 1f);
    [SerializeField] Color _walkwayColor = new Color(0.87f, 0.91f, 0.78f, 1f);
    [SerializeField] Color _buildingRoofColor = new Color(0.93f, 0.92f, 0.88f, 1f);
    [SerializeField] Color _buildingSideColor = new Color(0.79f, 0.78f, 0.75f, 1f);
    [SerializeField] Color _radarRingColor = new Color(0.88f, 0.98f, 1.0f, 1f);

    [Header("Vector Dimensions")]
    [SerializeField] float _roadCasingWidth = 5.2f;
    [SerializeField] float _majorRoadWidth = 4.0f;
    [SerializeField] float _minorRoadWidth = 3.4f;
    [SerializeField] float _walkwayWidth = 1.5f;
    [SerializeField] float _waterwayWidth = 3.0f;
    [SerializeField] float _minBuildingHeight = 4f;
    [SerializeField] float _maxBuildingHeight = 32f;
    [SerializeField] float _buildingHeightScale = 0.75f;

    [Header("Horizon Fog")]
    [SerializeField] float _fogStartMultiplier = 1.55f;
    [SerializeField] float _fogEndMultiplier = 3.15f;
    [SerializeField] float _minFogStart = 140f;
    [SerializeField] float _minFogEnd = 300f;

    [Header("Player Radar Pulse")]
    [SerializeField] bool _enableRadarPulse = true;
    [SerializeField] float _pulseMaxRadius = 26f;
    [SerializeField] float _pulseDuration = 2.4f;
    [SerializeField] float _pulseBaseThickness = 0.45f;

    const int RadarSegments = 48;

    readonly List<Material> _runtimeMaterials = new();

    Material _groundMat;
    Material _parkMat;
    Material _waterMat;
    Material _roadOutlineMat;
    Material _majorRoadMat;
    Material _minorRoadMat;
    Material _walkwayMat;
    Material _buildingRoofMat;
    Material _buildingSideMat;
    Material _radarMat;

    Transform _horizonGround;
    Mesh _horizonMesh;
    GameObject _horizonGroundGo;

    Transform _radarRing;
    GameObject _radarRingGo;
    MeshRenderer _radarRenderer;
    Mesh _radarMesh;
    Vector3[] _radarVertices;
    Vector3[] _radarNormals;
    int[] _radarTriangles;

    void Awake()
    {
        ConfigurePureVectorMap();
        CreateHorizonGround();
        CreateRadarPulse();
        if (GetComponent<PlayerHereMarker>() == null)
            gameObject.AddComponent<PlayerHereMarker>();
    }

    void OnEnable()
    {
        if (_mapCamera != null)
        {
            _mapCamera.clearFlags = CameraClearFlags.SolidColor;
            _mapCamera.backgroundColor = _skyHorizonColor;
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = _skyHorizonColor;
        UpdateHorizonFog();
    }

    void OnDisable()
    {
        RenderSettings.fog = false;
    }

    void LateUpdate()
    {
        if (_horizonGround != null && _mapCamera != null)
        {
            Vector3 camPos = _mapCamera.transform.position;
            _horizonGround.position = new Vector3(camPos.x, -0.15f, camPos.z);

            // M7: the quad is +-12000 units; grow it with the camera so ground colour still fills the view at world scale
            MapCameraController cc = MapCameraController.Instance;
            float groundScale = cc != null ? Mathf.Max(1f, cc.CameraDistance / 3000f) : 1f;
            _horizonGround.localScale = new Vector3(groundScale, 1f, groundScale);
        }

        UpdateHorizonFog();
        UpdateRadarPulse();
    }

    void OnDestroy()
    {
        if (_horizonGroundGo != null)
            Destroy(_horizonGroundGo);
        if (_radarRingGo != null)
            Destroy(_radarRingGo);

        if (_horizonMesh != null)
            Destroy(_horizonMesh);
        if (_radarMesh != null)
            Destroy(_radarMesh);

        for (int i = 0; i < _runtimeMaterials.Count; i++)
        {
            if (_runtimeMaterials[i] != null)
                Destroy(_runtimeMaterials[i]);
        }
        _runtimeMaterials.Clear();
    }

    void ConfigurePureVectorMap()
    {
        if (_map == null)
            _map = GetComponent<AbstractMap>();

        if (_mapCamera == null)
        {
            MapCameraController mcc = GetComponent<MapCameraController>();
            if (mcc != null)
                _mapCamera = mcc._referenceCamera;
        }

        _groundMat = CreateUnlitMaterial("MapGround_Runtime", _groundColor, 1980, false);
        _parkMat = CreateUnlitMaterial("MapPark_Runtime", _parkColor, 1983, false);
        _waterMat = CreateUnlitMaterial("MapWater_Runtime", _waterColor, 1981, false);
        _roadOutlineMat = CreateUnlitMaterial("MapRoadOutline_Runtime", _roadOutlineColor, 1984, false);
        _majorRoadMat = CreateUnlitMaterial("MapMajorRoad_Runtime", _majorRoadColor, 1987, false);
        _minorRoadMat = CreateUnlitMaterial("MapMinorRoad_Runtime", _minorRoadColor, 1986, false);
        _walkwayMat = CreateUnlitMaterial("MapWalkway_Runtime", _walkwayColor, 1985, false);
        _buildingRoofMat = CreateUnlitMaterial("MapBuildingRoof_Runtime", _buildingRoofColor, 2000, true);
        _buildingSideMat = CreateUnlitMaterial("MapBuildingSide_Runtime", _buildingSideColor, 2000, true);
        _radarMat = CreateUnlitMaterial("MapRadarRing_Runtime", _radarRingColor, 2000, true);

        if (_map == null) return;

        _map.Options.scalingOptions.scalingType = MapScalingType.WorldScale;
        _map.Options.tileMaterial = _groundMat;

        if (_map.ImageLayer is ImageryLayer imageryLayer)
        {
            imageryLayer.LayerProperty.sourceType = ImagerySourceType.None;
            imageryLayer.LayerProperty.sourceOptions.isActive = false;
        }

        if (_map.Terrain is Mapbox.Unity.Map.TerrainLayer terrainLayer)
        {
            terrainLayer.LayerProperty.sourceType = ElevationSourceType.MapboxTerrain;
            terrainLayer.LayerProperty.elevationLayerType = ElevationLayerType.FlatTerrain;
            terrainLayer.LayerProperty.colliderOptions.addCollider = false;
        }

        if (_map.VectorData is VectorLayer vectorLayer)
        {
            VectorLayerProperties vp = vectorLayer.LayerProperty;
            vp.sourceType = VectorSourceType.MapboxStreetsWithBuildingIds;
            vp.useOptimizedStyle = false;
            vp.performanceOptions = new LayerPerformanceOptions
            {
                isEnabled = true,
                entityPerCoroutine = 30
            };

            if (vp.vectorSubLayers == null)
                vp.vectorSubLayers = new List<VectorSubLayerProperties>();
            else
                vp.vectorSubLayers.Clear();

            // Sublayer names come from MapLayerLod so the zoom LOD table and this list cannot drift apart.
            vp.vectorSubLayers.Add(CreatePolygonSubLayer(
                MapLayerLod.Water, "water", 0.08f, _waterMat, null, false));

            vp.vectorSubLayers.Add(CreateLineSubLayer(
                MapLayerLod.Waterways, "waterway", null, _waterwayWidth, 0.09f, _waterMat));

            vp.vectorSubLayers.Add(CreatePolygonSubLayer(
                MapLayerLod.Parks, "landuse", 0.14f, _parkMat,
                "park,grass,wood,forest,scrub,pitch,garden,playground", false));

            // Casings are split so major-road outlines can appear (zoom 9+) before minor streets (zoom 13+).
            vp.vectorSubLayers.Add(CreateLineSubLayer(
                MapLayerLod.RoadCasingsMajor, "road",
                "motorway,motorway_link,trunk,trunk_link,primary,primary_link,secondary,secondary_link,tertiary,tertiary_link",
                _roadCasingWidth, 0.20f, _roadOutlineMat));

            vp.vectorSubLayers.Add(CreateLineSubLayer(
                MapLayerLod.RoadCasingsMinor, "road",
                "street,street_limited",
                _roadCasingWidth, 0.20f, _roadOutlineMat));

            vp.vectorSubLayers.Add(CreateLineSubLayer(
                MapLayerLod.Walkways, "road",
                "pedestrian,path,footway,steps",
                _walkwayWidth, 0.22f, _walkwayMat));

            vp.vectorSubLayers.Add(CreateLineSubLayer(
                MapLayerLod.MinorRoads, "road",
                "street,street_limited,service",
                _minorRoadWidth, 0.25f, _minorRoadMat));

            vp.vectorSubLayers.Add(CreateLineSubLayer(
                MapLayerLod.MajorRoads, "road",
                "motorway,motorway_link,trunk,trunk_link,primary,primary_link,secondary,secondary_link,tertiary,tertiary_link",
                _majorRoadWidth, 0.29f, _majorRoadMat));

            vp.vectorSubLayers.Add(CreateBuildingSubLayer());

            ApplyLodForTileZoom(Mathf.RoundToInt(DefaultTileZoomForLod));
        }
    }

    // M7 layer LOD: Mapbox reads VectorSubLayerProperties.coreOptions.isActive when it builds a tile, so
    // switching layers off before the tile request means no meshes are generated for hidden layers.
    // Tiles already on screen keep their meshes; they are replaced when the tile zoom changes.
    public void ApplyLodForTileZoom(int tileZoom)
    {
        if (_map == null)
            _map = GetComponent<AbstractMap>();
        if (_map == null || !(_map.VectorData is VectorLayer vectorLayer))
            return;

        List<VectorSubLayerProperties> subLayers = vectorLayer.LayerProperty.vectorSubLayers;
        if (subLayers == null)
            return;

        float widthScale = MapLayerLod.LineWidthScale(tileZoom);
        for (int i = 0; i < subLayers.Count; i++)
        {
            VectorSubLayerProperties sub = subLayers[i];
            string name = sub.coreOptions.sublayerName;

            // Only write what actually changes (these are plain fields, so this is bookkeeping, not an event trigger)
            bool active = MapLayerLod.IsActive(name, tileZoom);
            if (sub.coreOptions.isActive != active)
                sub.coreOptions.isActive = active;

            if (sub.coreOptions.geometryType == VectorPrimitiveType.Line)
            {
                // Remember the authored width once, then scale it for this tile zoom
                if (!_baseLineWidths.TryGetValue(name, out float baseWidth))
                {
                    baseWidth = sub.lineGeometryOptions.Width;
                    _baseLineWidths[name] = baseWidth;
                }

                float width = baseWidth * widthScale;
                if (!Mathf.Approximately(sub.lineGeometryOptions.Width, width))
                    sub.lineGeometryOptions.Width = width;
            }
        }

        LastLodTileZoom = tileZoom;
    }

    public int LastLodTileZoom { get; private set; } = -1;

    readonly Dictionary<string, float> _baseLineWidths = new();

    const float DefaultTileZoomForLod = 17f;

    Material CreateUnlitMaterial(string matName, Color color, int renderQueue = 2000, bool zWrite = true)
    {
        Material mat;
        if (_templateUnlitMaterial != null)
        {
            mat = new Material(_templateUnlitMaterial);
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            mat = new Material(shader);
        }

        mat.name = matName;
        mat.color = color;
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_BaseMap"))
            mat.SetTexture("_BaseMap", null);
        if (mat.HasProperty("_ZWrite"))
            mat.SetFloat("_ZWrite", zWrite ? 1f : 0f);
        mat.mainTexture = null;
        mat.renderQueue = renderQueue;

        _runtimeMaterials.Add(mat);
        return mat;
    }

    static MaterialList[] CreateMaterialLists(Material topMat, Material sideMat)
    {
        Material side = sideMat != null ? sideMat : topMat;
        return new[]
        {
            new MaterialList { Materials = new[] { topMat } },
            new MaterialList { Materials = new[] { side } }
        };
    }

    static VectorSubLayerProperties CreateBaseSubLayer(
        string sublayerName,
        string layerName,
        VectorPrimitiveType geometryType,
        Material topMat,
        Material sideMat,
        bool uniqueBuildingIds)
    {
        VectorSubLayerProperties sub = new VectorSubLayerProperties
        {
            coreOptions = new CoreVectorLayerProperties
            {
                isActive = true,
                sublayerName = sublayerName,
                layerName = layerName,
                geometryType = geometryType,
                snapToTerrain = false,
                combineMeshes = true
            },
            colliderOptions = new ColliderOptions
            {
                colliderType = ColliderType.None
            },
            performanceOptions = new LayerPerformanceOptions
            {
                isEnabled = true,
                entityPerCoroutine = 30
            },
            honorBuildingIdSetting = uniqueBuildingIds,
            buildingsWithUniqueIds = uniqueBuildingIds,
            MeshModifiers = new List<MeshModifier>(),
            GoModifiers = new List<GameObjectModifier>()
        };

        sub.materialOptions.style = StyleTypes.Custom;
        sub.materialOptions.texturingType = UvMapType.Tiled;
        sub.materialOptions.materials = CreateMaterialLists(topMat, sideMat);
        sub.materialOptions.customStyleOptions = new CustomStyleBundle
        {
            texturingType = UvMapType.Tiled,
            materials = CreateMaterialLists(topMat, sideMat)
        };

        return sub;
    }

    static VectorSubLayerProperties CreatePolygonSubLayer(
        string sublayerName,
        string layerName,
        float height,
        Material mat,
        string classFilter,
        bool uniqueIds)
    {
        VectorSubLayerProperties sub = CreateBaseSubLayer(
            sublayerName, layerName, VectorPrimitiveType.Polygon, mat, mat, uniqueIds);

        sub.extrusionOptions.extrusionType = ExtrusionType.AbsoluteHeight;
        sub.extrusionOptions.extrusionGeometryType = ExtrusionGeometryType.RoofOnly;
        sub.extrusionOptions.maximumHeight = height;
        sub.extrusionOptions.extrusionScaleFactor = 1f;

        if (!string.IsNullOrEmpty(classFilter))
        {
            sub.filterOptions.combinerType = LayerFilterCombinerOperationType.Any;
            sub.filterOptions.filters.Add(new LayerFilter(LayerFilterOperationType.Contains)
            {
                Key = "class",
                PropertyValue = classFilter
            });
        }

        return sub;
    }

    static VectorSubLayerProperties CreateLineSubLayer(
        string sublayerName,
        string layerName,
        string classFilter,
        float width,
        float height,
        Material mat)
    {
        VectorSubLayerProperties sub = CreateBaseSubLayer(
            sublayerName, layerName, VectorPrimitiveType.Line, mat, mat, false);

        sub.lineGeometryOptions.Width = width;
        sub.lineGeometryOptions.JoinType = JoinType.Round;
        sub.lineGeometryOptions.CapType = JoinType.Round;

        sub.extrusionOptions.extrusionType = ExtrusionType.AbsoluteHeight;
        sub.extrusionOptions.extrusionGeometryType = ExtrusionGeometryType.RoofOnly;
        sub.extrusionOptions.maximumHeight = height;
        sub.extrusionOptions.extrusionScaleFactor = 1f;

        if (!string.IsNullOrEmpty(classFilter))
        {
            sub.filterOptions.combinerType = LayerFilterCombinerOperationType.Any;
            sub.filterOptions.filters.Add(new LayerFilter(LayerFilterOperationType.Contains)
            {
                Key = "class",
                PropertyValue = classFilter
            });
        }

        return sub;
    }

    VectorSubLayerProperties CreateBuildingSubLayer()
    {
        VectorSubLayerProperties sub = CreateBaseSubLayer(
            "Buildings", "building", VectorPrimitiveType.Polygon,
            _buildingRoofMat, _buildingSideMat, true);

        sub.extrusionOptions.extrusionType = ExtrusionType.RangeHeight;
        sub.extrusionOptions.extrusionGeometryType = ExtrusionGeometryType.RoofAndSide;
        sub.extrusionOptions.propertyName = "height";
        sub.extrusionOptions.minimumHeight = _minBuildingHeight;
        sub.extrusionOptions.maximumHeight = _maxBuildingHeight;
        sub.extrusionOptions.extrusionScaleFactor = _buildingHeightScale;

        return sub;
    }

    void CreateHorizonGround()
    {
        // AbstractMap initializes by clearing all of its own children, so parent overlays onto MapField instead.
        Transform overlayParent = transform.parent != null ? transform.parent : null;
        GameObject go = new GameObject("HorizonGround");
        go.transform.SetParent(overlayParent, false);
        go.transform.position = new Vector3(0f, -0.15f, 0f);
        _horizonGround = go.transform;
        _horizonGroundGo = go;

        _horizonMesh = new Mesh { name = "HorizonGroundQuad" };
        _horizonMesh.vertices = new[]
        {
            new Vector3(-12000f, 0f, -12000f),
            new Vector3(-12000f, 0f, 12000f),
            new Vector3(12000f, 0f, 12000f),
            new Vector3(12000f, 0f, -12000f)
        };
        _horizonMesh.normals = new[]
        {
            Vector3.up, Vector3.up, Vector3.up, Vector3.up
        };
        _horizonMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        _horizonMesh.RecalculateBounds();

        go.AddComponent<MeshFilter>().sharedMesh = _horizonMesh;

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = _groundMat;
        mr.sortingLayerName = "Default";
        mr.sortingOrder = -100;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void UpdateHorizonFog()
    {
        RenderSettings.fogColor = _skyHorizonColor;
        float dist = _mapCamera != null ? _mapCamera.transform.position.y * 1.4f : 120f;
        RenderSettings.fogStartDistance = Mathf.Max(_minFogStart, dist * _fogStartMultiplier);
        RenderSettings.fogEndDistance = Mathf.Max(_minFogEnd, dist * _fogEndMultiplier);
    }

    void CreateRadarPulse()
    {
        Transform overlayParent = transform.parent != null ? transform.parent : null;
        GameObject go = new GameObject("PlayerRadarRing");
        go.transform.SetParent(overlayParent, false);
        _radarRing = go.transform;
        _radarRingGo = go;

        _radarMesh = new Mesh { name = "PlayerRadarRingMesh" };
        _radarMesh.MarkDynamic();

        int vertCount = (RadarSegments + 1) * 2;
        _radarVertices = new Vector3[vertCount];
        _radarNormals = new Vector3[vertCount];
        _radarTriangles = new int[RadarSegments * 6];

        for (int i = 0; i < vertCount; i++)
            _radarNormals[i] = Vector3.up;

        for (int i = 0; i < RadarSegments; i++)
        {
            int a = i * 2;
            int b = a + 1;
            int c = a + 2;
            int d = a + 3;
            int tIdx = i * 6;

            _radarTriangles[tIdx] = a;
            _radarTriangles[tIdx + 1] = c;
            _radarTriangles[tIdx + 2] = b;

            _radarTriangles[tIdx + 3] = b;
            _radarTriangles[tIdx + 4] = c;
            _radarTriangles[tIdx + 5] = d;
        }

        _radarMesh.vertices = _radarVertices;
        _radarMesh.normals = _radarNormals;
        _radarMesh.triangles = _radarTriangles;

        go.AddComponent<MeshFilter>().sharedMesh = _radarMesh;

        _radarRenderer = go.AddComponent<MeshRenderer>();
        _radarRenderer.sharedMaterial = _radarMat;
        if (SortingLayer.IsValid(SortingLayer.NameToID("Map")))
        {
            _radarRenderer.sortingLayerName = "Map";
            _radarRenderer.sortingOrder = 5;
        }
        _radarRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _radarRenderer.receiveShadows = false;
    }

    void UpdateRadarPulse()
    {
        if (_radarRenderer == null) return;

        MapCameraController cc = MapCameraController.Instance;
        // M7: no radar pulse at world scale; below street level it scales so it keeps its screen size
        bool cityDetail = cc == null || MapZoomLogic.ShowCityDetail(cc.Zoom);
        float radarScale = cc != null ? MapZoomLogic.MarkerScale(cc.CameraDistance, cc.ReferenceDistance) : 1f;

        bool active = _enableRadarPulse
            && cityDetail
            && PlayerLocationFollower.Instance != null
            && PlayerLocationFollower.Instance.gameObject.activeInHierarchy;

        if (_radarRenderer.enabled != active)
            _radarRenderer.enabled = active;

        if (!active) return;

        Vector3 playerPos = PlayerLocationFollower.Instance.transform.position;
        _radarRing.position = new Vector3(playerPos.x, 0.34f, playerPos.z);

        float duration = Mathf.Max(_pulseDuration, 0.1f);
        float t = (Time.time % duration) / duration;
        float eased = 1f - (1f - t) * (1f - t);
        float radius = Mathf.Lerp(2.0f, _pulseMaxRadius, eased) * radarScale;
        float thickness = Mathf.Max(_pulseBaseThickness * (1f - t), 0.02f) * radarScale;

        float rInner = Mathf.Max(0.1f, radius - thickness * 0.5f);
        float rOuter = radius + thickness * 0.5f;

        for (int i = 0; i <= RadarSegments; i++)
        {
            float angle = (i / (float)RadarSegments) * Mathf.PI * 2f;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            int idx = i * 2;
            _radarVertices[idx] = new Vector3(cos * rInner, 0f, sin * rInner);
            _radarVertices[idx + 1] = new Vector3(cos * rOuter, 0f, sin * rOuter);
        }

        _radarMesh.vertices = _radarVertices;
        _radarMesh.RecalculateBounds();

        Color ringCol = Color.Lerp(_radarRingColor, _groundColor, t * t);
        _radarMat.color = ringCol;
        if (_radarMat.HasProperty("_BaseColor"))
            _radarMat.SetColor("_BaseColor", ringCol);
    }
}
