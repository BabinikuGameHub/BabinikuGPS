using System;
using System.Collections.Generic;
using Mapbox.Map;
using Mapbox.Unity.Utilities;
using Mapbox.Utils;
using UnityEngine;

namespace Mapbox.Unity.Map.TileProviders
{
	public class QuadTreeTileProvider : AbstractTileProvider
	{
		private static readonly int HIT_POINTS_COUNT = 4;

		private Plane _groundPlane;
		private bool _shouldUpdate;
		[SerializeField] private CameraBoundsTileProviderOptions _cbtpOptions;

		private Vector2dBounds _viewPortWebMercBounds;

		#region Tile decision and raycasting fields
		private HashSet<UnwrappedTileId> _tiles;
		private HashSet<CanonicalTileId> _canonicalTiles;

		private Ray _ray00;
		private Ray _ray01;
		private Ray _ray10;
		private Ray _ray11;
		private Vector3[] _hitPnt = new Vector3[HIT_POINTS_COUNT];
		private Vector2d[] _hitPntGeoPos = new Vector2d[HIT_POINTS_COUNT];
		private bool _isFirstLoad;
		#endregion

		/// <summary>BabinikuGPS (M7): tiles requested by the last extent update.</summary>
		public int LastTileCount { get; private set; }
		public int LastTileZoom { get; private set; }

		public override void OnInitialized()
		{
			_tiles = new HashSet<UnwrappedTileId>();
			_canonicalTiles = new HashSet<CanonicalTileId>();
			if (Options != null)
			{
				_cbtpOptions = (CameraBoundsTileProviderOptions)_options;
			}
			else
			{
				_cbtpOptions = new CameraBoundsTileProviderOptions();
			}

			if (_cbtpOptions.camera == null)
			{
				_cbtpOptions.camera = Camera.main;
			}
			_cbtpOptions.camera.transform.hasChanged = false;
			_groundPlane = new Plane(Vector3.up, 0);
			_shouldUpdate = true;
			_currentExtent.activeTiles = new HashSet<UnwrappedTileId>();
		}

		public override void UpdateTileExtent()
		{
			if (!_shouldUpdate)
			{
				return;
			}

			//update viewport in case it was changed by switching zoom level
			_viewPortWebMercBounds = getcurrentViewPortWebMerc();
			_currentExtent.activeTiles = GetWithWebMerc(_viewPortWebMercBounds, _map.AbsoluteZoom);

			// BabinikuGPS (M7): expose how many tiles the view asked for, so low-zoom checks can assert the
			// 7x7 window below keeps requests bounded (<= 49 tiles) even at world scale.
			LastTileCount = _currentExtent.activeTiles.Count;
			LastTileZoom = _map.AbsoluteZoom;

			OnExtentChanged();
		}

		public HashSet<UnwrappedTileId> GetWithWebMerc(Vector2dBounds bounds, int zoom)
		{
			_tiles.Clear();
			_canonicalTiles.Clear();

			if (bounds.IsEmpty()) { return _tiles; }

			//stay within WebMerc bounds
			Vector2d swWebMerc = new Vector2d(Math.Max(bounds.SouthWest.x, -Utils.Constants.WebMercMax), Math.Max(bounds.SouthWest.y, -Utils.Constants.WebMercMax));
			Vector2d neWebMerc = new Vector2d(Math.Min(bounds.NorthEast.x, Utils.Constants.WebMercMax), Math.Min(bounds.NorthEast.y, Utils.Constants.WebMercMax));

			UnwrappedTileId swTile = WebMercatorToTileId(swWebMerc, zoom);
			UnwrappedTileId neTile = WebMercatorToTileId(neWebMerc, zoom);

			// BabinikuGPS: this 7x7 window around the view centre is what bounds the request count (<= 49 tiles)
			// at every zoom. At zoom 2 the whole world is only 4x4 tiles, so it is never the limiting factor there.
			int midX = (swTile.X + neTile.X) / 2;
			int midY = (neTile.Y + swTile.Y) / 2;
			int minX = Math.Max(swTile.X, midX - 3);
			int maxX = Math.Min(neTile.X, midX + 3);
			int minY = Math.Max(neTile.Y, midY - 3);
			int maxY = Math.Min(swTile.Y, midY + 3);

			for (int x = minX; x <= maxX; x++)
			{
				for (int y = minY; y <= maxY; y++)
				{
					UnwrappedTileId uwtid = new UnwrappedTileId(zoom, x, y);
					//hack: currently too many tiles are created at lower zoom levels
					//investigate formulas, this worked before
					if (!_canonicalTiles.Contains(uwtid.Canonical))
					{
						_tiles.Add(uwtid);
						_canonicalTiles.Add(uwtid.Canonical);
					}
				}
			}

			return _tiles;
		}

		public UnwrappedTileId WebMercatorToTileId(Vector2d webMerc, int zoom)
		{
			var tileCount = Math.Pow(2, zoom);

			var dblX = webMerc.x / Utils.Constants.WebMercMax;
			var dblY = webMerc.y / Utils.Constants.WebMercMax;

			int x = (int)Math.Floor((1 + dblX) / 2 * tileCount);
			int y = (int)Math.Floor((1 - dblY) / 2 * tileCount);
			return new UnwrappedTileId(zoom, x, y);
		}
		private Vector2dBounds getcurrentViewPortWebMerc(bool useGroundPlane = true)
		{
			Vector3 camPos = _cbtpOptions.camera.transform.position;
			Vector3 camGround = new Vector3(camPos.x, 0f, camPos.z);

			if (useGroundPlane)
			{
				float maxHorizonDist = Mathf.Max(camPos.y * 2.8f, 160f);
				// rays from camera to groundplane: lower left and upper right
				_ray00 = _cbtpOptions.camera.ViewportPointToRay(new Vector3(0, 0));
				_ray01 = _cbtpOptions.camera.ViewportPointToRay(new Vector3(0, 1));
				_ray10 = _cbtpOptions.camera.ViewportPointToRay(new Vector3(1, 0));
				_ray11 = _cbtpOptions.camera.ViewportPointToRay(new Vector3(1, 1));
				_hitPnt[0] = GetClampedGroundPoint(_ray00, camGround, maxHorizonDist);
				_hitPnt[1] = GetClampedGroundPoint(_ray01, camGround, maxHorizonDist);
				_hitPnt[2] = GetClampedGroundPoint(_ray10, camGround, maxHorizonDist);
				_hitPnt[3] = GetClampedGroundPoint(_ray11, camGround, maxHorizonDist);
			}

			// Seed from the ground point beneath the camera so steep tilt never omits nearby tiles
			Vector2d camGeo = _map.WorldToGeoPosition(camGround);
			double minLat = camGeo.x;
			double minLong = camGeo.y;
			double maxLat = camGeo.x;
			double maxLong = camGeo.y;

			for (int pointIndex = 0; pointIndex < HIT_POINTS_COUNT; ++pointIndex)
			{
				_hitPntGeoPos[pointIndex] = _map.WorldToGeoPosition(_hitPnt[pointIndex]);
			}

			for (int i = 0; i < HIT_POINTS_COUNT; i++)
			{
				if (minLat > _hitPntGeoPos[i].x)
				{
					minLat = _hitPntGeoPos[i].x;
				}

				if (minLong > _hitPntGeoPos[i].y)
				{
					minLong = _hitPntGeoPos[i].y;
				}

				if (maxLat < _hitPntGeoPos[i].x)
				{
					maxLat = _hitPntGeoPos[i].x;
				}

				if (maxLong < _hitPntGeoPos[i].y)
				{
					maxLong = _hitPntGeoPos[i].y;
				}
			}

			Vector2d hitPntSWGeoPos = new Vector2d(minLat, minLong);
			Vector2d hitPntNEGeoPos = new Vector2d(maxLat, maxLong);
			Vector2dBounds tileBounds = new Vector2dBounds(Conversions.LatLonToMeters(hitPntSWGeoPos), Conversions.LatLonToMeters(hitPntNEGeoPos));         // Bounds debugging.
#if UNITY_EDITOR
			Debug.DrawLine(_cbtpOptions.camera.transform.position, _map.GeoToWorldPosition(hitPntSWGeoPos), Color.blue);
			Debug.DrawLine(_cbtpOptions.camera.transform.position, _map.GeoToWorldPosition(hitPntNEGeoPos), Color.red);
#endif
			return tileBounds;
		}
		private Vector3 GetClampedGroundPoint(Ray ray, Vector3 camGround, float maxDist)
		{
			float distance;
			if (_groundPlane.Raycast(ray, out distance) && distance > 0f && distance <= maxDist)
			{
				return ray.GetPoint(distance);
			}

			Vector3 flatDir = new Vector3(ray.direction.x, 0f, ray.direction.z);
			if (flatDir.sqrMagnitude < 1e-6f)
			{
				return camGround;
			}
			return camGround + flatDir.normalized * maxDist;
		}

		public override void UpdateTileProvider()
		{
			if (_cbtpOptions != null && _cbtpOptions.camera != null && _cbtpOptions.camera.transform.hasChanged)
			{
				UpdateTileExtent();
				_cbtpOptions.camera.transform.hasChanged = false;
			}
		}

		public override bool Cleanup(UnwrappedTileId tile)
		{
			return (!_currentExtent.activeTiles.Contains(tile));
		}
	}
}
