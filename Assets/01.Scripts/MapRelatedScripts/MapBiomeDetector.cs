using System;
using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Unity.Location;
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
    /// Reads loaded Mapbox Streets v7 vector tiles around a coordinate (without Mapbox's Y-flip bug)
    /// to classify the current MapBiomeType (Waterfront > Nature > Urban > Unknown).
    /// </summary>
    public class MapBiomeDetector : MonoBehaviour
    {
        public static MapBiomeDetector Instance { get; private set; }

        private static readonly string[] BiomeLayers =
        {
            "water",
            "waterway",
            "landuse_overlay",
            "landuse",
            "building",
            "road"
        };

        private const float PollIntervalSeconds = 0.75f;

        private AbstractMap _map;
        private float _nextPollTime;
        private readonly List<GeoPoint2D> _ringScratch = new List<GeoPoint2D>(128);

        public MapBiomeType CurrentPlayerBiome { get; private set; } = MapBiomeType.Unknown;
        public Vector2d CurrentQueryLocation { get; private set; }
        public bool HasQueryLocation { get; private set; }

        public event Action<MapBiomeType> BiomeChanged;

        public void Initialize(AbstractMap map)
        {
            Instance = this;
            if (_map != null)
            {
                _map.OnInitialized -= RefreshPlayerBiomeNow;
                _map.OnUpdated -= RefreshPlayerBiomeNow;
            }

            _map = map;
            if (_map != null)
            {
                _map.OnInitialized += RefreshPlayerBiomeNow;
                _map.OnUpdated += RefreshPlayerBiomeNow;
            }

            RefreshPlayerBiomeNow();
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
        }

        private void OnDestroy()
        {
            if (_map != null)
            {
                _map.OnInitialized -= RefreshPlayerBiomeNow;
                _map.OnUpdated -= RefreshPlayerBiomeNow;
            }

            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (_map == null)
                return;

            if (Time.unscaledTime >= _nextPollTime)
            {
                _nextPollTime = Time.unscaledTime + PollIntervalSeconds;
                RefreshPlayerBiomeNow();
            }
        }

        public static bool TryGetCurrentPlayerLatLon(out Vector2d latLon)
        {
            if (PlayerLocationFollower.Instance != null && PlayerLocationFollower.Instance.HasFix)
            {
                latLon = PlayerLocationFollower.Instance.FilteredLocation;
                if (IsFiniteLatLon(latLon))
                    return true;
            }

            if (LocationProviderFactory.Instance != null &&
                LocationProviderFactory.Instance.DefaultLocationProvider != null)
            {
                latLon = LocationProviderFactory.Instance.DefaultLocationProvider.CurrentLocation.LatitudeLongitude;
                if (IsFiniteLatLon(latLon) && (Math.Abs(latLon.x) > 1e-6 || Math.Abs(latLon.y) > 1e-6))
                    return true;
            }

            latLon = default;
            return false;
        }

        public void RefreshPlayerBiomeNow()
        {
            if (!TryGetCurrentPlayerLatLon(out Vector2d latLon))
                return;

            CurrentQueryLocation = latLon;
            HasQueryLocation = true;

            MapBiomeType detected = DetectBiomeAt(latLon.x, latLon.y);
            if (detected != CurrentPlayerBiome)
            {
                CurrentPlayerBiome = detected;
                BiomeChanged?.Invoke(detected);
            }
        }

        public MapBiomeType DetectBiomeAt(double lat, double lon)
        {
            if (_map == null || _map.MapVisualizer == null || _map.MapVisualizer.ActiveTiles == null)
                return MapBiomeType.Unknown;

            if (!IsFinite(lat) || !IsFinite(lon))
                return MapBiomeType.Unknown;

            Vector2d queryMerc = Conversions.LatLonToMeters(lat, lon);
            if (!IsFinite(queryMerc.x) || !IsFinite(queryMerc.y))
                return MapBiomeType.Unknown;

            double cosLat = Math.Max(0.1, Math.Cos(lat * Math.PI / 180.0));
            double maxSearchBufferMerc = 65.0 / cosLat;

            bool hitWaterfront = false;
            bool hitNature = false;
            bool hitUrban = false;

            foreach (var tileEntry in _map.MapVisualizer.ActiveTiles)
            {
                if (_map.IsTileHeld(tileEntry.Key))
                    continue; // old-zoom tile held on screen during a zoom switch

                UnityTile tile = tileEntry.Value;
                if (tile == null ||
                    tile.VectorDataState != TilePropertyState.Loaded ||
                    tile.VectorData == null ||
                    tile.VectorData.Data == null)
                {
                    continue;
                }

                double rectSizeX = Math.Abs(tile.Rect.Size.x);
                double rectSizeY = Math.Abs(tile.Rect.Size.y);
                if (rectSizeX <= 0.0 || rectSizeY <= 0.0)
                    continue;

                double tileMinX = Math.Min(tile.Rect.Min.x, tile.Rect.Max.x);
                double tileMaxX = Math.Max(tile.Rect.Min.x, tile.Rect.Max.x);
                double tileMinY = Math.Min(tile.Rect.Min.y, tile.Rect.Max.y);
                double tileMaxY = Math.Max(tile.Rect.Min.y, tile.Rect.Max.y);

                if (queryMerc.x < tileMinX - maxSearchBufferMerc ||
                    queryMerc.x > tileMaxX + maxSearchBufferMerc ||
                    queryMerc.y < tileMinY - maxSearchBufferMerc ||
                    queryMerc.y > tileMaxY + maxSearchBufferMerc)
                {
                    continue;
                }

                try
                {
                    ScanTileForBiomes(
                        tile,
                        queryMerc,
                        cosLat,
                        ref hitWaterfront,
                        ref hitNature,
                        ref hitUrban);
                }
                catch (Exception)
                {
                    // Ignore transient tile recycle/cancellation races cleanly.
                }

                if (hitWaterfront)
                    return MapBiomeType.Waterfront;
            }

            return MapBiomeLogic.ResolveDominantBiome(hitWaterfront, hitNature, hitUrban);
        }

        private void ScanTileForBiomes(
            UnityTile tile,
            Vector2d queryMerc,
            double cosLat,
            ref bool hitWaterfront,
            ref bool hitNature,
            ref bool hitUrban)
        {
            Mapbox.VectorTile.VectorTile vt = tile.VectorData.Data;
            for (int l = 0; l < BiomeLayers.Length; l++)
            {
                string layerName = BiomeLayers[l];
                VectorTileLayer layer = vt.GetLayer(layerName);
                if (layer == null)
                    continue;

                bool needsProperties = layerName == "landuse" || layerName == "landuse_overlay";
                float extent = Math.Max(1f, (float)layer.Extent);
                int featureCount = layer.FeatureCount();

                for (int f = 0; f < featureCount; f++)
                {
                    VectorTileFeature fe = layer.GetFeature(f);
                    if (fe == null)
                        continue;

                    string cls = null;
                    if (needsProperties)
                    {
                        Dictionary<string, object> props = fe.GetProperties();
                        if (props != null)
                        {
                            if (props.TryGetValue("class", out object clsObj) && clsObj != null)
                                cls = clsObj.ToString();
                            else if (props.TryGetValue("type", out object typeObj) && typeObj != null)
                                cls = typeObj.ToString();
                        }
                    }

                    MapBiomeType featureBiome = MapBiomeLogic.ClassifyVectorFeature(layerName, cls);
                    if (featureBiome == MapBiomeType.Unknown)
                        continue;

                    if (featureBiome == MapBiomeType.Nature && hitNature)
                        continue;
                    if (featureBiome == MapBiomeType.Urban && hitUrban)
                        continue;

                    List<List<Point2d<float>>> geom = fe.Geometry<float>(0);
                    if (geom == null || geom.Count == 0)
                        continue;

                    double bufferMeters = GetBufferMeters(featureBiome);
                    bool isPolygon = fe.GeometryType == GeomType.POLYGON;
                    bool isHit = EvaluateFeatureHit(
                        tile,
                        extent,
                        queryMerc,
                        cosLat,
                        geom,
                        isPolygon,
                        bufferMeters);

                    if (!isHit)
                        continue;

                    if (featureBiome == MapBiomeType.Waterfront)
                    {
                        hitWaterfront = true;
                        return;
                    }

                    if (featureBiome == MapBiomeType.Nature)
                        hitNature = true;
                    else if (featureBiome == MapBiomeType.Urban)
                        hitUrban = true;
                }
            }
        }

        private bool EvaluateFeatureHit(
            UnityTile tile,
            float extent,
            Vector2d queryMerc,
            double cosLat,
            List<List<Point2d<float>>> geom,
            bool isPolygon,
            double bufferMeters)
        {
            double rectCenterX = tile.Rect.Center.x;
            double rectCenterY = tile.Rect.Center.y;
            double rectSizeX = Math.Abs(tile.Rect.Size.x);
            double rectSizeY = Math.Abs(tile.Rect.Size.y);

            bool insidePolygonParity = false;
            bool nearBoundary = false;

            for (int r = 0; r < geom.Count; r++)
            {
                List<Point2d<float>> rawRing = geom[r];
                if (rawRing == null || rawRing.Count == 0)
                    continue;

                _ringScratch.Clear();
                double minX = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                double minY = double.PositiveInfinity;
                double maxY = double.NegativeInfinity;

                for (int p = 0; p < rawRing.Count; p++)
                {
                    Point2d<float> pt = rawRing[p];
                    double mercX = rectCenterX + (pt.X / extent - 0.5) * rectSizeX;
                    double mercY = rectCenterY + ((extent - pt.Y) / extent - 0.5) * rectSizeY;
                    double lx = (mercX - queryMerc.x) * cosLat;
                    double ly = (mercY - queryMerc.y) * cosLat;

                    _ringScratch.Add(new GeoPoint2D(lx, ly));
                    if (lx < minX) minX = lx;
                    if (lx > maxX) maxX = lx;
                    if (ly < minY) minY = ly;
                    if (ly > maxY) maxY = ly;
                }

                if (maxX < -bufferMeters || minX > bufferMeters || maxY < -bufferMeters || minY > bufferMeters)
                    continue;

                if (isPolygon && _ringScratch.Count >= 3)
                {
                    if (MapBiomeLogic.IsPointInPolygon(0.0, 0.0, _ringScratch))
                        insidePolygonParity = !insidePolygonParity;
                }

                if (!nearBoundary)
                {
                    double dist = MapBiomeLogic.MinDistanceToPolyline(0.0, 0.0, _ringScratch, closedLoop: isPolygon);
                    if (dist <= bufferMeters)
                        nearBoundary = true;
                }
            }

            return insidePolygonParity || nearBoundary;
        }

        private static double GetBufferMeters(MapBiomeType biome)
        {
            switch (biome)
            {
                case MapBiomeType.Waterfront:
                    return MapBiomeLogic.WaterfrontBufferMeters;
                case MapBiomeType.Nature:
                    return MapBiomeLogic.NatureBufferMeters;
                case MapBiomeType.Urban:
                    return MapBiomeLogic.UrbanBufferMeters;
                default:
                    return 0.0;
            }
        }

        private static bool IsFiniteLatLon(Vector2d latLon)
        {
            return IsFinite(latLon.x) && IsFinite(latLon.y);
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
