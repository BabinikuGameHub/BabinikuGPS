using System;
using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Data;
using Mapbox.Unity.MeshGeneration.Enums;
using Mapbox.Unity.Utilities;
using Mapbox.Utils;
using Mapbox.VectorTile;
using Mapbox.VectorTile.Geometry;
using UnityEngine;

namespace Mapbox.Examples
{
    /// <summary>
    /// Scans loaded Mapbox vector tiles for transit stations (rail_station_label) and landmarks
    /// (poi_label), deduplicates into ~100m On-Air Spots, renders subtle pulsing ground beacons on
    /// SortingLayer "Map", and handles 35m snap checks for new pins.
    /// </summary>
    public class OnAirSpotManager : MonoBehaviour
    {
        public static OnAirSpotManager Instance { get; private set; }

        private const float ScanIntervalSeconds = 1.0f;

        private AbstractMap _map;
        private MapPOIManager _poiManager;
        private Transform _markersRoot;

        private Texture2D _beaconTexture;
        private Sprite _beaconSprite;
        private Material _beaconMaterial;

        private readonly List<OnAirSpotCandidate> _activeSpots = new List<OnAirSpotCandidate>();
        private readonly List<SpotMarkerVisual> _markers = new List<SpotMarkerVisual>();
        private List<OnAirSpotCandidate> _syntheticSpotsOverride;

        private float _nextScanTime;
        private long _lastTileSignature = -1;

        public IReadOnlyList<OnAirSpotCandidate> ActiveSpots => _activeSpots;
        public event Action SpotsUpdated;

        private struct SpotMarkerVisual
        {
            public GameObject Go;
            public TMPro.TextMeshPro Label;
            public SpriteRenderer Renderer;
            public OnAirSpotCandidate Spot;
            public float BaseScale;
            public bool IsAvailable;
        }

        public void Initialize(AbstractMap map, MapPOIManager poiManager)
        {
            Instance = this;
            Unsubscribe();

            _map = map;
            _poiManager = poiManager;

            if (_map != null)
            {
                _map.OnInitialized += HandleMapUpdated;
                _map.OnUpdated += HandleMapUpdated;
            }

            if (_poiManager != null)
                _poiManager.PinsChanged += RefreshSpotVisuals;

            if (GameManager.Instance != null)
                GameManager.Instance.ClaimedSpotsChanged += RefreshSpotVisuals;

            EnsureMarkerRoot();
            EnsureVisualResources();
            ScanTilesIfNeeded(force: true);
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
        }

        private void OnDestroy()
        {
            Unsubscribe();

            if (_markersRoot != null)
                Destroy(_markersRoot.gameObject);

            if (_beaconSprite != null)
                Destroy(_beaconSprite);
            if (_beaconTexture != null)
                Destroy(_beaconTexture);
            if (_beaconMaterial != null)
                Destroy(_beaconMaterial);

            if (Instance == this)
                Instance = null;
        }

        private void Unsubscribe()
        {
            if (_map != null)
            {
                _map.OnInitialized -= HandleMapUpdated;
                _map.OnUpdated -= HandleMapUpdated;
            }

            if (_poiManager != null)
                _poiManager.PinsChanged -= RefreshSpotVisuals;

            if (GameManager.Instance != null)
                GameManager.Instance.ClaimedSpotsChanged -= RefreshSpotVisuals;
        }

        private void Update()
        {
            // M7: spots and their beacons only exist at city scale. Below that there is nothing to show
            // and scanning world-sized tiles for POIs would be wasted work.
            MapCameraController zoomSource = MapCameraController.Instance;
            bool cityDetail = zoomSource == null || MapZoomLogic.ShowCityDetail(zoomSource.Zoom);
            if (_markersRoot != null && _markersRoot.gameObject.activeSelf != cityDetail)
                _markersRoot.gameObject.SetActive(cityDetail);
            if (!cityDetail)
                return;

            if (_syntheticSpotsOverride == null && Time.unscaledTime >= _nextScanTime)
            {
                _nextScanTime = Time.unscaledTime + ScanIntervalSeconds;
                ScanTilesIfNeeded(force: false);
            }

            if (_markers.Count > 0)
            {
                float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 2.6f);
                for (int i = 0; i < _markers.Count; i++)
                {
                    SpotMarkerVisual mv = _markers[i];
                    if (mv.Go == null)
                        continue;

                    float s = mv.IsAvailable ? mv.BaseScale * pulse : mv.BaseScale * 0.85f;
                    mv.Go.transform.localScale = new Vector3(s, s, s);
                }
                UpdateLabels();
            }
        }

        // Landmark names: billboarded toward the active camera, kept a roughly constant size on screen.
        private void UpdateLabels()
        {
            Camera cam = GameManager.ActiveCamera;
            if (cam == null)
                return;

            for (int i = 0; i < _markers.Count; i++)
            {
                TMPro.TextMeshPro label = _markers[i].Label;
                if (label == null)
                    continue;

                Transform t = label.transform;
                t.rotation = cam.transform.rotation;
                float dist = Vector3.Distance(cam.transform.position, t.position);
                float size = Mathf.Clamp(dist * 0.045f, 1f, 500f);
                t.localScale = new Vector3(size, size, size);
            }
        }

        public void SetSyntheticSpotsForTesting(IEnumerable<OnAirSpotCandidate> spots)
        {
            if (spots == null)
            {
                _syntheticSpotsOverride = null;
                _lastTileSignature = -1;
                ScanTilesIfNeeded(force: true);
                return;
            }

            _syntheticSpotsOverride = OnAirSpotLogic.DeduplicateCandidates(spots);
            _activeSpots.Clear();
            _activeSpots.AddRange(_syntheticSpotsOverride);
            RebuildMarkers();
            SpotsUpdated?.Invoke();
        }

        public bool TryFindSnapSpotForNewPin(
            double lat,
            double lon,
            out OnAirSpotCandidate matchedSpot,
            out double distanceMeters)
        {
            return TryQuerySpots(
                lat,
                lon,
                OnAirSpotLogic.DefaultSnapRadiusMeters,
                out matchedSpot,
                out distanceMeters);
        }

        public bool TryGetNearestAvailableSpot(
            double lat,
            double lon,
            double maxDistanceMeters,
            out OnAirSpotCandidate matchedSpot,
            out double distanceMeters)
        {
            return TryQuerySpots(lat, lon, maxDistanceMeters, out matchedSpot, out distanceMeters);
        }

        private bool TryQuerySpots(
            double lat,
            double lon,
            double maxDistanceMeters,
            out OnAirSpotCandidate matchedSpot,
            out double distanceMeters)
        {
            HashSet<string> claimedToday = GameManager.Instance != null
                ? GameManager.Instance.CopyClaimedSpotIdsToday()
                : null;
            HashSet<string> reservedPins = BuildReservedSpotIdSet();

            return OnAirSpotLogic.TryFindSnapSpot(
                lat,
                lon,
                _activeSpots,
                claimedToday,
                reservedPins,
                maxDistanceMeters,
                out matchedSpot,
                out distanceMeters);
        }

        private HashSet<string> BuildReservedSpotIdSet()
        {
            HashSet<string> reserved = new HashSet<string>();
            if (_poiManager == null || _poiManager.PinDatas == null)
                return reserved;

            IReadOnlyList<POICharacterData> datas = _poiManager.PinDatas;
            for (int i = 0; i < datas.Count; i++)
            {
                POICharacterData data = datas[i];
                if (data != null && !data.isDebug && !string.IsNullOrEmpty(data.ClaimedSpotId))
                    reserved.Add(data.ClaimedSpotId);
            }

            return reserved;
        }

        private void HandleMapUpdated()
        {
            ScanTilesIfNeeded(force: false);
            RepositionMarkers();
        }

        private void ScanTilesIfNeeded(bool force)
        {
            if (_syntheticSpotsOverride != null)
            {
                if (force)
                    RebuildMarkers();
                return;
            }

            if (_map == null || _map.MapVisualizer == null || _map.MapVisualizer.ActiveTiles == null)
                return;

            long signature = ComputeLoadedTileSignature(_map.MapVisualizer.ActiveTiles);
            if (!force && signature == _lastTileSignature)
                return;

            _lastTileSignature = signature;

            List<OnAirSpotCandidate> raw = new List<OnAirSpotCandidate>();
            foreach (UnityTile tile in _map.MapVisualizer.ActiveTiles.Values)
            {
                if (tile == null ||
                    tile.VectorDataState != TilePropertyState.Loaded ||
                    tile.VectorData == null ||
                    tile.VectorData.Data == null)
                {
                    continue;
                }

                if (tile.Rect.Size.x <= 0.0 || tile.Rect.Size.y <= 0.0)
                    continue;

                try
                {
                    ExtractSpotsFromLayer(tile, "rail_station_label", OnAirSpotCategory.Station, raw);
                    ExtractSpotsFromLayer(tile, "poi_label", OnAirSpotCategory.Landmark, raw);
                }
                catch (Exception)
                {
                    // Ignore transient tile recycle races.
                }
            }

            List<OnAirSpotCandidate> deduped = OnAirSpotLogic.DeduplicateCandidates(raw);
            _activeSpots.Clear();
            _activeSpots.AddRange(deduped);

            RebuildMarkers();
            SpotsUpdated?.Invoke();
        }

        private static long ComputeLoadedTileSignature(Dictionary<Mapbox.Map.UnwrappedTileId, UnityTile> tiles)
        {
            unchecked
            {
                long sig = 17;
                foreach (KeyValuePair<Mapbox.Map.UnwrappedTileId, UnityTile> kv in tiles)
                {
                    UnityTile tile = kv.Value;
                    if (tile == null || tile.VectorDataState != TilePropertyState.Loaded)
                        continue;

                    sig = sig * 31 + kv.Key.GetHashCode();
                }

                return sig;
            }
        }

        private static void ExtractSpotsFromLayer(
            UnityTile tile,
            string layerName,
            OnAirSpotCategory category,
            List<OnAirSpotCandidate> output)
        {
            Mapbox.VectorTile.VectorTile vt = tile.VectorData.Data;
            VectorTileLayer layer = vt.GetLayer(layerName);
            if (layer == null)
                return;

            float extent = Math.Max(1f, (float)layer.Extent);
            int count = layer.FeatureCount();

            for (int i = 0; i < count; i++)
            {
                VectorTileFeature fe = layer.GetFeature(i);
                if (fe == null)
                    continue;

                List<List<Point2d<float>>> geom = fe.Geometry<float>(0);
                if (geom == null || geom.Count == 0 || geom[0] == null || geom[0].Count == 0)
                    continue;

                Dictionary<string, object> props = fe.GetProperties();
                string labelName = ExtractSpotName(props);
                if (string.IsNullOrWhiteSpace(labelName))
                    continue;

                Point2d<float> pt = geom[0][0];
                double mercX = tile.Rect.Center.x + (pt.X / extent - 0.5) * tile.Rect.Size.x;
                double mercY = tile.Rect.Center.y + ((extent - pt.Y) / extent - 0.5) * tile.Rect.Size.y;
                Vector2d latLon = Conversions.MetersToLatLon(new Vector2d(mercX, mercY));

                if (double.IsNaN(latLon.x) || double.IsInfinity(latLon.x) ||
                    double.IsNaN(latLon.y) || double.IsInfinity(latLon.y))
                {
                    continue;
                }

                string spotId = OnAirSpotLogic.BuildSpotId(category, labelName, latLon.x, latLon.y);
                output.Add(new OnAirSpotCandidate(spotId, labelName, latLon.x, latLon.y, category));
            }
        }

        private static string ExtractSpotName(Dictionary<string, object> props)
        {
            if (props == null)
                return string.Empty;

            string[] keys = { "name_ko", "name", "name_en" };
            for (int i = 0; i < keys.Length; i++)
            {
                if (props.TryGetValue(keys[i], out object val) && val != null)
                {
                    string s = val.ToString().Trim();
                    if (!string.IsNullOrEmpty(s))
                        return s;
                }
            }

            return string.Empty;
        }

        private void EnsureMarkerRoot()
        {
            if (_markersRoot != null)
                return;

            Transform parent = _poiManager != null ? _poiManager.transform : transform;
            GameObject rootGo = new GameObject("OnAirSpotMarkers");
            rootGo.transform.SetParent(parent, false);
            _markersRoot = rootGo.transform;
        }

        private void EnsureVisualResources()
        {
            if (_beaconSprite == null)
            {
                const int size = 256; // beacons are drawn ~35m wide; 64px looked blurry on the Fold
                _beaconTexture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };

                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x - half) / half;
                        float ny = (y - half) / half;
                        float dist = Mathf.Sqrt(nx * nx + ny * ny);

                        float alpha = 0f;
                        if (dist <= 0.30f)
                        {
                            // Inner glow core
                            alpha = Mathf.SmoothStep(0.30f, 0.10f, dist) * 0.85f;
                        }
                        else if (dist >= 0.70f && dist <= 0.96f)
                        {
                            // Outer 35m snap perimeter ring
                            float ringCenter = Mathf.Abs(dist - 0.83f);
                            alpha = Mathf.Clamp01(1f - ringCenter / 0.13f);
                        }

                        _beaconTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }

                _beaconTexture.Apply(true, true);
                _beaconSprite = Sprite.Create(
                    _beaconTexture,
                    new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f),
                    size);
                _beaconSprite.hideFlags = HideFlags.HideAndDontSave;
            }

            if (_beaconMaterial == null)
            {
                Shader shader = Shader.Find("BabinikuGPS/SpriteOnTop");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    _beaconMaterial = new Material(shader)
                    {
                        hideFlags = HideFlags.HideAndDontSave
                    };
                }
            }
        }

        private void RebuildMarkers()
        {
            EnsureMarkerRoot();
            EnsureVisualResources();

            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i].Go != null)
                    Destroy(_markers[i].Go);
                if (_markers[i].Label != null)
                    Destroy(_markers[i].Label.gameObject);
            }
            _markers.Clear();

            for (int i = 0; i < _activeSpots.Count; i++)
            {
                OnAirSpotCandidate spot = _activeSpots[i];
                GameObject go = new GameObject($"SpotBeacon_{i}_{spot.Name}");
                go.transform.SetParent(_markersRoot, false);
                int mapWorldLayer = LayerMask.NameToLayer("POI");
                if (mapWorldLayer >= 0)
                    go.layer = mapWorldLayer; // hidden from Cafe/Gacha cameras (see GameManager)
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = _beaconSprite;
                if (_beaconMaterial != null)
                    sr.sharedMaterial = _beaconMaterial;

                if (SortingLayer.IsValid(SortingLayer.NameToID("Map")))
                {
                    sr.sortingLayerName = "Map";
                    sr.sortingOrder = 14;
                }

                TMPro.TextMeshPro label = CreateLabel(spot, mapWorldLayer);

                _markers.Add(new SpotMarkerVisual
                {
                    Go = go,
                    Label = label,
                    Renderer = sr,
                    Spot = spot,
                    BaseScale = 1f,
                    IsAvailable = true
                });
            }

            RepositionMarkers();
            RefreshSpotVisuals();
        }

        private TMPro.TextMeshPro CreateLabel(OnAirSpotCandidate spot, int layer)
        {
            if (string.IsNullOrEmpty(spot.Name))
                return null;

            GameObject labelGo = new GameObject($"SpotLabel_{spot.Name}");
            labelGo.transform.SetParent(_markersRoot, false);
            if (layer >= 0)
                labelGo.layer = layer;

            TMPro.TextMeshPro text = labelGo.AddComponent<TMPro.TextMeshPro>();
            TMPro.TMP_FontAsset font = UiStyleHelper.GetKoreanFont();
            if (font != null)
                text.font = font;
            text.text = spot.Name;
            text.fontSize = 3f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.overflowMode = TMPro.TextOverflowModes.Overflow;
            text.color = Color.white;
            text.outlineWidth = 0.3f;
            text.outlineColor = new Color32(30, 40, 55, 255);

            MeshRenderer mr = text.GetComponent<MeshRenderer>();
            if (mr != null && SortingLayer.IsValid(SortingLayer.NameToID("Map")))
            {
                mr.sortingLayerName = "Map";
                mr.sortingOrder = 30;
            }

            return text;
        }

        private void RepositionMarkers()
        {
            if (_map == null)
                return;

            for (int i = 0; i < _markers.Count; i++)
            {
                SpotMarkerVisual mv = _markers[i];
                if (mv.Go == null)
                    continue;

                Vector2d latLon = new Vector2d(mv.Spot.Latitude, mv.Spot.Longitude);
                if (!TrySafeGeoToWorld(latLon, out Vector3 worldCenter))
                {
                    mv.Go.SetActive(false);
                    continue;
                }

                Vector2d north35m = new Vector2d(mv.Spot.Latitude + 0.0003147, mv.Spot.Longitude);
                float diameter = 6f;
                if (TrySafeGeoToWorld(north35m, out Vector3 worldEdge))
                {
                    float radiusWorld = Vector3.Distance(
                        new Vector3(worldCenter.x, 0f, worldCenter.z),
                        new Vector3(worldEdge.x, 0f, worldEdge.z));
                    diameter = Mathf.Clamp(radiusWorld * 2f, 4f, 60f);
                }

                mv.BaseScale = diameter;
                mv.Go.SetActive(true);
                mv.Go.transform.position = new Vector3(worldCenter.x, 0.12f, worldCenter.z);
                mv.Go.transform.localScale = new Vector3(diameter, diameter, diameter);
                if (mv.Label != null)
                    mv.Label.transform.position = new Vector3(worldCenter.x, 1.5f, worldCenter.z);
                _markers[i] = mv;
            }
        }

        public void RefreshSpotVisuals()
        {
            HashSet<string> claimedToday = GameManager.Instance != null
                ? GameManager.Instance.CopyClaimedSpotIdsToday()
                : null;
            HashSet<string> reservedPins = BuildReservedSpotIdSet();

            for (int i = 0; i < _markers.Count; i++)
            {
                SpotMarkerVisual mv = _markers[i];
                if (mv.Renderer == null)
                    continue;

                bool claimed = claimedToday != null && claimedToday.Contains(mv.Spot.SpotId);
                bool reserved = reservedPins.Contains(mv.Spot.SpotId);
                bool available = !claimed && !reserved;
                mv.IsAvailable = available;

                if (!available)
                {
                    mv.Renderer.color = new Color(0.55f, 0.58f, 0.62f, 0.30f);
                }
                else if (mv.Spot.Category == OnAirSpotCategory.Station)
                {
                    mv.Renderer.color = new Color(0.25f, 0.92f, 1.00f, 0.88f);
                }
                else
                {
                    mv.Renderer.color = new Color(1.00f, 0.78f, 0.25f, 0.86f);
                }

                _markers[i] = mv;
            }
        }

        private bool TrySafeGeoToWorld(Vector2d latLon, out Vector3 worldPos)
        {
            worldPos = Vector3.zero;
            if (_map == null)
                return false;

            worldPos = _map.GeoToWorldPosition(latLon, true);
            if (float.IsNaN(worldPos.x) || float.IsNaN(worldPos.y) || float.IsNaN(worldPos.z) ||
                float.IsInfinity(worldPos.x) || float.IsInfinity(worldPos.y) || float.IsInfinity(worldPos.z))
            {
                return false;
            }

            return true;
        }
    }
}
