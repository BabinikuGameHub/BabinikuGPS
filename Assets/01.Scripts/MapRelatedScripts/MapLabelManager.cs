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
    /// General map label layer (M7 / ROADMAP 7.8), independent of gameplay. Reads place_label, country_label,
    /// water_label/marine_label, poi_label, rail_station_label and road_label from the loaded Mapbox
    /// Streets v7 tiles, adds the On-Air Spots (bonus colour), and shows the most important names that fit:
    /// zoom rules, rank filters, screen-space declutter and a cap per view come from BabinikuGPS.Core.MapLabelLogic.
    /// Labels are pooled TextMeshPro 3D texts of constant screen size that fade in and out.
    /// </summary>
    public class MapLabelManager : MonoBehaviour
    {
        public static MapLabelManager Instance { get; private set; }

        private const float TileCheckSeconds = 0.5f;
        private const float DeclutterSeconds = 0.25f;
        private const float SameSpotMeters = 150f;
        private const float OffscreenMarginPx = 60f;
        private const int PoolExtra = 20;
        // Label pixel sizes in MapLabelLogic are for a 1400 px tall screen; scale with the real height
        private const float ReferenceScreenHeight = 1100f;

        private static readonly Color OutlineColor = new Color32(30, 40, 55, 255);

        private struct Candidate
        {
            public string Key;
            public string Text;
            public double Lat;
            public double Lon;
            public MapLabelKind Kind;
            public int ScaleRank;
            public int LocalRank;
            public string RoadClass;
            public bool StationSpot;
            public bool FromSpot;
            public Vector3 World;
        }

        private sealed class Slot
        {
            public TMPro.TextMeshPro Text;
            public Transform Transform;
            public string Key;
            public MapLabelKind Kind;
            public Vector3 World;
            public Color BaseColor;
            public Color Outline;
            public float Fade;
            public bool Wanted;
            public float LastAlpha = -1f;
        }

        private AbstractMap _map;
        private MapCameraController _cameraController;

        private readonly List<Candidate> _candidates = new List<Candidate>(512);
        private readonly HashSet<string> _seen = new HashSet<string>();
        // Place-type names (city, district, dong, country, water) only exist in coarse tiles. Keep what was seen so they
        // survive zooming in, where the finer tiles no longer carry them.
        private readonly Dictionary<string, Candidate> _placeCache = new Dictionary<string, Candidate>();
        private const int PlaceCacheLimit = 4000;
        private long _lastTileSignature = long.MinValue;
        private float _nextTileCheck;
        private bool _candidatesDirty = true;
        private bool _worldDirty = true;

        private readonly List<Slot> _pool = new List<Slot>();
        private readonly Dictionary<string, Slot> _activeByKey = new Dictionary<string, Slot>();
        private readonly List<Slot> _releaseScratch = new List<Slot>();
        private readonly List<LabelRect> _rects = new List<LabelRect>(256);
        private readonly Dictionary<string, int> _bestByText = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _candidateIndexByKey = new Dictionary<string, int>();
        private float _nextDeclutter;
        private float _lastDeclutterZoom = float.NaN;
        private TMPro.TMP_FontAsset _font;
        private Shader _overlayShader;
        private int _poiLayer = -1;

        /// <summary>Diagnostics: candidates per kind after the last tile scan, and labels currently wanted.</summary>
        public int CandidateCount => _candidates.Count;
        public int ActiveLabelCount { get; private set; }
        /// <summary>Diagnostics: duration of the last candidate rebuild and declutter pass, in milliseconds.</summary>
        public float LastRebuildMs { get; private set; }
        public float LastDeclutterMs { get; private set; }
        public readonly Dictionary<MapLabelKind, int> CandidatesByKind = new Dictionary<MapLabelKind, int>();

        public void Initialize(AbstractMap map)
        {
            Instance = this;
            Unhook();

            _map = map;
            _cameraController = MapCameraController.Instance != null
                ? MapCameraController.Instance
                : FindObjectOfType<MapCameraController>();
            _poiLayer = LayerMask.NameToLayer("POI");

            if (_map != null)
            {
                _map.OnInitialized += OnMapUpdated;
                _map.OnUpdated += OnMapUpdated;
            }

            if (OnAirSpotManager.Instance != null)
                OnAirSpotManager.Instance.SpotsUpdated += OnSpotsUpdated;

            _candidatesDirty = true;
            _worldDirty = true;
        }

        private void OnDestroy()
        {
            Unhook();
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].Text != null)
                    Destroy(_pool[i].Text.gameObject);
            }
            if (Instance == this)
                Instance = null;
        }

        private void Unhook()
        {
            if (_map != null)
            {
                _map.OnInitialized -= OnMapUpdated;
                _map.OnUpdated -= OnMapUpdated;
            }
            if (OnAirSpotManager.Instance != null)
                OnAirSpotManager.Instance.SpotsUpdated -= OnSpotsUpdated;
        }

        private void OnMapUpdated()
        {
            _worldDirty = true;
        }

        private void OnSpotsUpdated()
        {
            _candidatesDirty = true;
        }

        // ---------------------------------------------------------------------------------------
        // Frame loop: cheap per-frame work (fade + billboard of the few active labels); the heavy
        // work (scan, declutter) runs on timers.
        // ---------------------------------------------------------------------------------------

        private void LateUpdate()
        {
            if (_map == null || _cameraController == null)
                return;

            Camera cam = _cameraController._referenceCamera;
            if (cam == null || !cam.gameObject.activeInHierarchy)
                return;

            float zoom = _cameraController.Zoom;

            if (Time.unscaledTime >= _nextTileCheck)
            {
                _nextTileCheck = Time.unscaledTime + TileCheckSeconds;
                CheckTileSet();
            }

            if (_candidatesDirty)
                RebuildCandidates();
            if (_worldDirty)
                RecomputeWorldPositions();

            if (Time.unscaledTime >= _nextDeclutter || float.IsNaN(_lastDeclutterZoom) || Mathf.Abs(zoom - _lastDeclutterZoom) >= 0.2f)
            {
                _nextDeclutter = Time.unscaledTime + DeclutterSeconds;
                _lastDeclutterZoom = zoom;
                long d0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Declutter(cam, zoom);
                LastDeclutterMs = (System.Diagnostics.Stopwatch.GetTimestamp() - d0) * 1000f / System.Diagnostics.Stopwatch.Frequency;
            }

            AnimateSlots(cam);
        }

        private void CheckTileSet()
        {
            if (_map.MapVisualizer == null || _map.MapVisualizer.ActiveTiles == null)
                return;

            long signature = ComputeLoadedTileSignature(_map.MapVisualizer.ActiveTiles);
            if (signature == _lastTileSignature)
                return;

            _lastTileSignature = signature;
            _candidatesDirty = true;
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

        // ---------------------------------------------------------------------------------------
        // Candidates from vector tiles
        // ---------------------------------------------------------------------------------------

        private void RebuildCandidates()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            RebuildCandidatesCore();
            LastRebuildMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency;
        }

        private void RebuildCandidatesCore()
        {
            _candidatesDirty = false;
            _candidates.Clear();
            _seen.Clear();

            if (_map.MapVisualizer == null || _map.MapVisualizer.ActiveTiles == null)
                return;

            foreach (var tileEntry in _map.MapVisualizer.ActiveTiles)
            {
                if (_map.IsTileHeld(tileEntry.Key))
                    continue; // old-zoom tile held on screen during a zoom switch

                UnityTile tile = tileEntry.Value;
                if (tile == null ||
                    tile.VectorDataState != TilePropertyState.Loaded ||
                    tile.VectorData == null ||
                    tile.VectorData.Data == null ||
                    tile.Rect.Size.x <= 0.0 || tile.Rect.Size.y <= 0.0)
                {
                    continue;
                }

                try
                {
                    ExtractPlaces(tile);
                    ExtractSimple(tile, "country_label", MapLabelKind.Country);
                    ExtractSimple(tile, "water_label", MapLabelKind.Water);
                    ExtractSimple(tile, "marine_label", MapLabelKind.Water);
                    ExtractSimple(tile, "poi_label", MapLabelKind.Landmark);
                    ExtractSimple(tile, "airport_label", MapLabelKind.Landmark);
                    ExtractSimple(tile, "rail_station_label", MapLabelKind.Station);
                    ExtractSimple(tile, "road_label", MapLabelKind.Road);
                }
                catch (Exception)
                {
                    // A tile can be recycled while we read it; the next signature change rebuilds.
                }
            }

            MergePlaceCache();
            AddSpots();
            RemoveDuplicatesOfSpots();
            CountByKind();

            _candidateIndexByKey.Clear();
            for (int i = 0; i < _candidates.Count; i++)
                _candidateIndexByKey[_candidates[i].Key] = i;

            _worldDirty = true;
        }

        private void ExtractPlaces(UnityTile tile)
        {
            VectorTileLayer layer = tile.VectorData.Data.GetLayer("place_label");
            if (layer == null)
                return;
            ExtractFromLayer(tile, layer, MapLabelKind.City /* replaced per feature */, true);
        }

        private void ExtractSimple(UnityTile tile, string layerName, MapLabelKind kind)
        {
            VectorTileLayer layer = tile.VectorData.Data.GetLayer(layerName);
            if (layer == null)
                return;
            ExtractFromLayer(tile, layer, kind, false);
        }

        private void ExtractFromLayer(UnityTile tile, VectorTileLayer layer, MapLabelKind defaultKind, bool isPlaceLayer)
        {
            float extent = Math.Max(1f, (float)layer.Extent);
            int count = layer.FeatureCount();

            for (int i = 0; i < count; i++)
            {
                VectorTileFeature fe = layer.GetFeature(i);
                if (fe == null)
                    continue;

                Dictionary<string, object> props = fe.GetProperties();
                string text = MapLabelLogic.CleanName(
                    GetString(props, "name_ko"), GetString(props, "name"), GetString(props, "name_en"));
                if (text.Length == 0)
                    continue;

                MapLabelKind kind = defaultKind;
                string roadClass = null;

                if (isPlaceLayer)
                {
                    kind = MapLabelLogic.KindForPlaceType(GetString(props, "type"));
                }
                else if (defaultKind == MapLabelKind.Station)
                {
                    if (GetString(props, "maki") == "entrance")
                        kind = MapLabelKind.StationExit;
                }
                else if (defaultKind == MapLabelKind.Road)
                {
                    roadClass = GetString(props, "class");
                    if (!MapLabelLogic.IsMajorRoadClass(roadClass) && roadClass != "street" && roadClass != "street_limited")
                        continue;
                }

                List<List<Point2d<float>>> geom = fe.Geometry<float>(0);
                if (geom == null || geom.Count == 0 || geom[0] == null || geom[0].Count == 0)
                    continue;

                // Points use their only vertex; road lines use the middle vertex.
                Point2d<float> pt = geom[0][geom[0].Count / 2];
                double mercX = tile.Rect.Center.x + (pt.X / extent - 0.5) * tile.Rect.Size.x;
                double mercY = tile.Rect.Center.y + ((extent - pt.Y) / extent - 0.5) * tile.Rect.Size.y;
                Vector2d latLon = Conversions.MetersToLatLon(new Vector2d(mercX, mercY));
                if (double.IsNaN(latLon.x) || double.IsInfinity(latLon.x) || double.IsNaN(latLon.y) || double.IsInfinity(latLon.y))
                    continue;

                // The same feature is cut into neighbouring tiles; keep one per ~11 m.
                string dedupe = kind + "|" + text + "|" + Math.Round(latLon.x, 4) + "|" + Math.Round(latLon.y, 4);
                if (!_seen.Add(dedupe))
                    continue;

                _candidates.Add(new Candidate
                {
                    Key = dedupe,
                    Text = text,
                    Lat = latLon.x,
                    Lon = latLon.y,
                    Kind = kind,
                    ScaleRank = GetInt(props, "scalerank"),
                    LocalRank = GetInt(props, "localrank"),
                    RoadClass = roadClass
                });
            }
        }

        private static bool IsCachedKind(MapLabelKind kind)
        {
            return kind == MapLabelKind.Country || kind == MapLabelKind.City || kind == MapLabelKind.District ||
                   kind == MapLabelKind.Neighborhood || kind == MapLabelKind.Water;
        }

        private void MergePlaceCache()
        {
            if (_placeCache.Count > PlaceCacheLimit)
                _placeCache.Clear();

            // Remember this scan's place names...
            for (int i = 0; i < _candidates.Count; i++)
            {
                Candidate c = _candidates[i];
                if (IsCachedKind(c.Kind))
                    _placeCache[c.Key] = c;
            }

            // ...and bring back the ones the current tiles no longer carry (same name nearby counts as present)
            foreach (KeyValuePair<string, Candidate> kv in _placeCache)
            {
                if (_seen.Contains(kv.Key))
                    continue;
                _seen.Add(kv.Key);
                _candidates.Add(kv.Value);
            }
        }

        private void AddSpots()
        {
            OnAirSpotManager spots = OnAirSpotManager.Instance;
            if (spots == null)
                return;

            IReadOnlyList<OnAirSpotCandidate> list = spots.ActiveSpots;
            for (int i = 0; i < list.Count; i++)
            {
                OnAirSpotCandidate spot = list[i];
                string text = MapLabelLogic.CleanName(spot.Name, null, null);
                if (text.Length == 0)
                    continue;

                _candidates.Add(new Candidate
                {
                    Key = "spot|" + spot.SpotId,
                    Text = text,
                    Lat = spot.Latitude,
                    Lon = spot.Longitude,
                    // Station exits ("... 2번 출구") are spots too, but they would flood the map: they keep the
                    // bonus colour and use the exit rules (lowest priority, close zoom only).
                    Kind = IsExitName(text) ? MapLabelKind.StationExit : MapLabelKind.Spot,
                    StationSpot = spot.Category == OnAirSpotCategory.Station,
                    FromSpot = true
                });
            }
        }

        private static bool IsExitName(string text)
        {
            return text.IndexOf("출구", StringComparison.Ordinal) >= 0
                || text.IndexOf(" Exit", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The same place must not appear twice: a plain landmark/station that is already a spot is dropped.
        private void RemoveDuplicatesOfSpots()
        {
            int write = 0;
            for (int read = 0; read < _candidates.Count; read++)
            {
                Candidate c = _candidates[read];
                bool plainPlace = !c.FromSpot &&
                    (c.Kind == MapLabelKind.Landmark || c.Kind == MapLabelKind.Station || c.Kind == MapLabelKind.StationExit);
                if (plainPlace && IsDuplicateOfSpot(c))
                    continue;
                _candidates[write++] = c;
            }
            _candidates.RemoveRange(write, _candidates.Count - write);
        }

        private bool IsDuplicateOfSpot(Candidate plain)
        {
            for (int i = 0; i < _candidates.Count; i++)
            {
                Candidate other = _candidates[i];
                if (!other.FromSpot)
                    continue;
                if (MapLabelLogic.IsSamePlace(plain.Text, plain.Lat, plain.Lon, other.Text, other.Lat, other.Lon, SameSpotMeters))
                    return true;
            }
            return false;
        }

        private void CountByKind()
        {
            CandidatesByKind.Clear();
            for (int i = 0; i < _candidates.Count; i++)
            {
                MapLabelKind k = _candidates[i].Kind;
                CandidatesByKind.TryGetValue(k, out int n);
                CandidatesByKind[k] = n + 1;
            }
        }

        private static string GetString(Dictionary<string, object> props, string key)
        {
            if (props != null && props.TryGetValue(key, out object v) && v != null)
                return v.ToString();
            return null;
        }

        private static int GetInt(Dictionary<string, object> props, string key)
        {
            string s = GetString(props, key);
            if (!string.IsNullOrEmpty(s) && double.TryParse(s, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double d))
                return (int)d;
            return 0;
        }

        private void RecomputeWorldPositions()
        {
            _worldDirty = false;
            for (int i = 0; i < _candidates.Count; i++)
            {
                Candidate c = _candidates[i];
                c.World = _map.GeoToWorldPosition(new Vector2d(c.Lat, c.Lon), false);
                _candidates[i] = c;
            }

            // Active slots follow their candidate to the new world position.
            foreach (KeyValuePair<string, Slot> kv in _activeByKey)
            {
                if (_candidateIndexByKey.TryGetValue(kv.Key, out int idx))
                    kv.Value.World = _candidates[idx].World;
            }
            _nextDeclutter = 0f;
        }

        // ---------------------------------------------------------------------------------------
        // Declutter: pick what fits, then hand labels to the pool
        // ---------------------------------------------------------------------------------------

        private void Declutter(Camera cam, float zoom)
        {
            _rects.Clear();
            _bestByText.Clear();

            float w = cam.pixelWidth;
            float h = cam.pixelHeight;
            float pixelScale = Mathf.Max(0.5f, h / ReferenceScreenHeight);

            for (int i = 0; i < _candidates.Count; i++)
            {
                Candidate c = _candidates[i];
                if (!MapLabelLogic.IsKindVisible(c.Kind, zoom) || !MapLabelLogic.PassesRankFilter(c.Kind, c.ScaleRank, zoom))
                    continue;
                if (c.Kind == MapLabelKind.Road && !MapLabelLogic.RoadClassVisible(c.RoadClass, zoom))
                    continue;

                Vector3 sp = cam.WorldToScreenPoint(c.World);
                if (sp.z <= 0f)
                    continue;
                if (!MapLabelLogic.IsInSafeScreenRect(sp.x, sp.y, w, h, 0.24f, 0.13f, OffscreenMarginPx))
                    continue;

                float px = MapLabelLogic.PixelHeight(c.Kind) * pixelScale;
                float offset = LiftsAbovePoint(c.Kind) ? px * 0.9f : 0f;
                float width = MapLabelLogic.EstimateWidthEm(c.Text) * px;
                int priority = MapLabelLogic.Priority(c.Kind, c.ScaleRank, c.LocalRank);

                // One label per name for places, water and streets: keep the one nearest the screen centre.
                if (c.Kind != MapLabelKind.Spot && c.Kind != MapLabelKind.Landmark &&
                    c.Kind != MapLabelKind.Station && c.Kind != MapLabelKind.StationExit)
                {
                    string textKey = c.Kind + "|" + c.Text;
                    float dist2 = (sp.x - w * 0.5f) * (sp.x - w * 0.5f) + (sp.y - h * 0.5f) * (sp.y - h * 0.5f);
                    if (_bestByText.TryGetValue(textKey, out int prev))
                    {
                        // prev stores the rect index; compare by recomputing from stored rect centre
                        LabelRect pr = _rects[prev];
                        float prevDist2 = (pr.X - w * 0.5f) * (pr.X - w * 0.5f) + (pr.Y - h * 0.5f) * (pr.Y - h * 0.5f);
                        if (dist2 >= prevDist2)
                            continue;
                        _rects[prev] = new LabelRect(c.Key, priority, sp.x, sp.y + offset, width, px * 1.25f);
                        continue;
                    }
                    _bestByText[textKey] = _rects.Count;
                }

                _rects.Add(new LabelRect(c.Key, priority, sp.x, sp.y + offset, width, px * 1.25f));
            }

            List<string> accepted = MapLabelLogic.Declutter(_rects, MapLabelLogic.DefaultMaxLabels, MapLabelLogic.DefaultPadding * pixelScale);
            ActiveLabelCount = accepted.Count;
            ApplyAccepted(accepted);
        }

        private static bool LiftsAbovePoint(MapLabelKind kind)
        {
            return kind == MapLabelKind.Spot || kind == MapLabelKind.Landmark ||
                   kind == MapLabelKind.Station || kind == MapLabelKind.StationExit;
        }

        private void ApplyAccepted(List<string> accepted)
        {
            foreach (KeyValuePair<string, Slot> kv in _activeByKey)
                kv.Value.Wanted = false;

            for (int i = 0; i < accepted.Count; i++)
            {
                string key = accepted[i];
                if (_activeByKey.TryGetValue(key, out Slot existing))
                {
                    existing.Wanted = true;
                    continue;
                }

                if (!_candidateIndexByKey.TryGetValue(key, out int idx))
                    continue;

                Slot slot = AcquireSlot();
                if (slot == null)
                    continue;

                Candidate c = _candidates[idx];
                slot.Key = key;
                slot.Kind = c.Kind;
                slot.World = c.World;
                slot.BaseColor = ColorFor(c);
                // Street names are dark text with a light outline so they read on yellow roads and green parks
                slot.Outline = c.Kind == MapLabelKind.Road && !c.FromSpot ? new Color(0.97f, 0.98f, 0.95f) : OutlineColor;
                slot.Fade = 0f;
                slot.Wanted = true;
                slot.LastAlpha = -1f;
                slot.Text.text = c.Text;
                slot.Text.gameObject.SetActive(true);
                SetSorting(slot.Text, c.Kind);
                _activeByKey[key] = slot;
            }
        }

        private Slot AcquireSlot()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].Key == null)
                    return _pool[i];
            }

            if (_pool.Count >= MapLabelLogic.DefaultMaxLabels + PoolExtra)
                return null;

            Slot slot = CreateSlot();
            _pool.Add(slot);
            return slot;
        }

        private Slot CreateSlot()
        {
            GameObject go = new GameObject("MapLabel");
            go.transform.SetParent(transform, false);
            if (_poiLayer >= 0)
                go.layer = _poiLayer; // hidden from Cafe/Gacha cameras (see GameManager)

            TMPro.TextMeshPro text = go.AddComponent<TMPro.TextMeshPro>();
            if (_font == null)
                _font = UiStyleHelper.GetKoreanFont();
            if (_font != null)
                text.font = _font;
            text.fontSize = 10f; // em height is 1 world unit at scale 1; scale is set per pixel size
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.overflowMode = TMPro.TextOverflowModes.Overflow;
            text.outlineWidth = 0.22f;
            text.outlineColor = OutlineColor;
            text.color = Color.clear;

            // Like SpriteOnTop: 3D buildings must not hide names. TMP's overlay SDF shader uses ZTest Always. The
            // shader is referenced through a tiny material in Resources so it is always included in builds.
            if (_overlayShader == null)
            {
                Material overlay = Resources.Load<Material>("MapLabelOverlay");
                _overlayShader = overlay != null ? overlay.shader : Shader.Find("TextMeshPro/Distance Field Overlay");
            }
            if (_overlayShader != null)
            {
                Material instance = text.fontMaterial; // per-label instance, keeps the font atlas
                instance.shader = _overlayShader;
            }
            go.SetActive(false);

            return new Slot { Text = text, Transform = go.transform };
        }

        private static void SetSorting(TMPro.TextMeshPro text, MapLabelKind kind)
        {
            MeshRenderer mr = text.GetComponent<MeshRenderer>();
            if (mr == null)
                return;
            // Map layer sits below the POI layer (pins and the player marker) in draw order.
            if (SortingLayer.IsValid(SortingLayer.NameToID("Map")))
            {
                mr.sortingLayerName = "Map";
                mr.sortingOrder = kind == MapLabelKind.Spot ? 32 : 30;
            }
        }

        private static Color ColorFor(Candidate c)
        {
            if (c.FromSpot)
            {
                // Bonus colour: matches the beacon (stations cyan, shops/landmarks gold)
                return c.StationSpot ? new Color(0.35f, 0.95f, 1f) : new Color(1f, 0.84f, 0.28f);
            }

            switch (c.Kind)
            {
                case MapLabelKind.Country: return new Color(0.96f, 0.96f, 0.99f);
                case MapLabelKind.City: return new Color(1f, 1f, 1f);
                case MapLabelKind.District: return new Color(0.92f, 0.96f, 1f);
                case MapLabelKind.Neighborhood: return new Color(0.94f, 0.97f, 0.90f);
                case MapLabelKind.Water: return new Color(0.50f, 0.80f, 1f);
                case MapLabelKind.Landmark: return new Color(1f, 1f, 1f);
                case MapLabelKind.Station: return new Color(0.55f, 0.95f, 1f);
                case MapLabelKind.StationExit: return new Color(0.70f, 0.92f, 0.95f);
                case MapLabelKind.Road: return new Color(0.16f, 0.27f, 0.34f);
                case MapLabelKind.Spot:
                    // Bonus colour: matches the beacon (stations cyan, shops/landmarks gold)
                    return c.StationSpot ? new Color(0.35f, 0.95f, 1f) : new Color(1f, 0.84f, 0.28f);
                default: return Color.white;
            }
        }

        // ---------------------------------------------------------------------------------------
        // Per frame: constant screen size, billboard, fade. No allocations here.
        // ---------------------------------------------------------------------------------------

        private void AnimateSlots(Camera cam)
        {
            if (_activeByKey.Count == 0)
                return;

            float dt = Time.unscaledDeltaTime;
            float tanHalf = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float screenH = Mathf.Max(1f, cam.pixelHeight);
            float pixelScale = Mathf.Max(0.5f, screenH / ReferenceScreenHeight);
            Transform camT = cam.transform;
            Vector3 camPos = camT.position;
            Vector3 camFwd = camT.forward;
            Vector3 camUp = camT.up;
            Quaternion camRot = camT.rotation;

            _releaseScratch.Clear();
            foreach (KeyValuePair<string, Slot> kv in _activeByKey)
            {
                Slot s = kv.Value;
                s.Fade = MapLabelLogic.NextFade(s.Fade, s.Wanted, dt);
                if (!s.Wanted && s.Fade <= 0f)
                {
                    _releaseScratch.Add(s);
                    continue;
                }

                float depth = Mathf.Max(1f, Vector3.Dot(s.World - camPos, camFwd));
                float worldPerPixel = 2f * depth * tanHalf / screenH;
                float px = MapLabelLogic.PixelHeight(s.Kind) * pixelScale;
                float scale = px * worldPerPixel;

                // At world scale the billboard is hundreds of units tall; lift it so its lower edge stays above the
                // ground (the plane is tilted toward the camera, so up.y shrinks as the camera looks straight down).
                float lift = scale * 0.6f * Mathf.Abs(camUp.y);
                Vector3 pos = new Vector3(s.World.x, 2f + lift, s.World.z);
                if (LiftsAbovePoint(s.Kind))
                    pos += camUp * (px * 0.9f * worldPerPixel);

                s.Transform.SetPositionAndRotation(pos, camRot);
                s.Transform.localScale = new Vector3(scale, scale, scale);

                if (!Mathf.Approximately(s.Fade, s.LastAlpha))
                {
                    s.LastAlpha = s.Fade;
                    Color col = s.BaseColor;
                    col.a = s.Fade;
                    s.Text.color = col;
                    Color outline = s.Outline;
                    outline.a = s.Fade;
                    s.Text.outlineColor = outline;
                }
            }

            for (int i = 0; i < _releaseScratch.Count; i++)
            {
                Slot s = _releaseScratch[i];
                _activeByKey.Remove(s.Key);
                s.Key = null;
                s.Text.gameObject.SetActive(false);
            }
        }
    }
}
