using BabinikuGPS.Core;
using UnityEngine;
using Mapbox.Utils;
using Mapbox.Unity.Map;
using Mapbox.Unity.Utilities;
using System.Collections.Generic;
using Mapbox.Unity.Location;
using System.Linq;
using System.Collections;
using System;
using TMPro;
using UnityEngine.Events;
using static UnityEngine.GUILayout;

namespace Mapbox.Examples
{
    [Serializable]
    public class POICharacterData
    {
        public string SOID;
        public string Name;
        public string locationString;
        public bool isDebug = false;
        public DateTime TimeStamp;
        public int BiomeType;
        public string ClaimedSpotId;
        public string ClaimedSpotName;
        public int ClaimedSpotCategory;

        public CharacterSO GetCharacterSO()
        {
            if (!string.IsNullOrEmpty(SOID))
            {
                CharacterSO byId = GachaManager.Instance.GetSObyID(SOID);
                if (byId != null) return byId;
            }
            return GachaManager.Instance.GetSOByName(Name);
        }

    }

    public class MapPOIManager : MonoBehaviour
    {
        public static long CalculateSettlementScore(long triangleScore, int dailyDepthBonuses,
            int completedResetDays, EconomyConfig config)
            => EconomyCurve.ApplyFirstWeekBoost(triangleScore, dailyDepthBonuses, completedResetDays, config);

        public static MapPOIManager Instance;

        public bool isDebug;
        
        private bool _poiDebug;
        public bool PoiDebug
        {
            get
            {
                return _poiDebug;
            }
            set
            {
                _poiDebug = value;

                if(_poiDebug == false)
                {
                    _debugText.SetActive(false);
                }
                else
                {
                    _debugText.SetActive(true);
                }
            }
        }

        [SerializeField]
        AbstractMap _map;

        [SerializeField]
        [Geocode]
        List<Vector2d> _locations;

        List<POICharacterData> _locationDatas;

        [SerializeField]
        float _spawnScale = 1f;

        [SerializeField]
        GameObject _poiHolderObject;
        [SerializeField]
        GameObject _markerPrefab;

        List<GameObject> _spawnedObjects;

        Coroutine _settlementRoutine;
        TriangleOverlayController _triangleOverlay;
        TerritoryHistoryRenderer _territoryRenderer;
        MapLabelManager _labelManager;
        MapHudController _hudController;
        MapBiomeDetector _biomeDetector;
        OnAirSpotManager _spotManager;
        bool _sliverWarningAcknowledged;

        public event Action PinsChanged;

        public int PinCount => _locations != null ? _locations.Count : 0;
        public IReadOnlyList<Vector2d> PinLocations => _locations;
        public IReadOnlyList<POICharacterData> PinDatas => _locationDatas;
        public AbstractMap Map => _map;
        public MapBiomeDetector BiomeDetector => _biomeDetector;
        public OnAirSpotManager SpotManager => _spotManager;
        public bool HasResolvedToday => GameManager.Instance != null && GameManager.Instance.GetResolveNum() <= 0 && !isDebug;
        public bool CanRecallPins => PinCount > 0 && !HasResolvedToday;
        public bool IsReadyToResolve => PinCount >= 3 && !HasResolvedToday;

        //Score Calculation Variables
        double _areaScore;
        double _areaPlus = 0;
        double _multiplier = 1;

        private int _remainingPin;

        public int RemainingPin
        {
            get
            {
                return _remainingPin;
            }
            set
            {
                _remainingPin = value;
                OnPinUpdate?.Invoke();
            }
        }

        [SerializeField]private int _maxPin;

        public int MaxPin
        {
            get
            {
                return _maxPin;
            }
            set
            {
                _maxPin = value;
                OnPinUpdate?.Invoke();
            }
        }


        const int INITIALMAXPIN = 3;

        public UnityEvent OnPinUpdate;

        [Header("Debug Related")]
        public bool IsDebug = false;
        [SerializeField] public TextMeshProUGUI _currentCoordinate;
        [SerializeField] private GameObject _mapCharacterObject;
        [SerializeField] private GameObject _debugText;


        private void Awake()
        {
            Instance = this;

            _locations = new();
            _locationDatas ??= new();
            _spawnedObjects = new();
        }

        private void OnEnable()
        {
            if (MaxPin == 0)
            {
                MaxPin = 3;
                RemainingPin = 3;
                OnPinUpdate.Invoke();
            }
        }

        private void OnDestroy()
        {
            // ReferenceEquals: the map may already be destroyed during teardown; its C# events still hold us.
            if (ReferenceEquals(_map, null))
                return;
            _map.OnInitialized -= RefreshPOIPositions;
            _map.OnUpdated -= RefreshPOIPositions;
        }

        void Start()
        {
            // 맵이 실제로 움직였을 때만 POI 위치 갱신
            _map.OnInitialized += RefreshPOIPositions;
            _map.OnUpdated += RefreshPOIPositions;

            if (_locationDatas != null && _locationDatas.Count != 0 && _spawnedObjects.Count == 0)
                SetLocations(_locationDatas);

            PoiDebug = false;
            EnsureUiAndOverlayControllers();
            NotifyPinsChanged();
        }

        private void EnsureUiAndOverlayControllers()
        {
            if (_biomeDetector == null)
            {
                _biomeDetector = gameObject.GetComponent<MapBiomeDetector>();
                if (_biomeDetector == null)
                    _biomeDetector = gameObject.AddComponent<MapBiomeDetector>();
                _biomeDetector.Initialize(_map);
            }

            if (_spotManager == null)
            {
                _spotManager = gameObject.GetComponent<OnAirSpotManager>();
                if (_spotManager == null)
                    _spotManager = gameObject.AddComponent<OnAirSpotManager>();
                _spotManager.Initialize(_map, this);
            }

            if (_triangleOverlay == null)
            {
                _triangleOverlay = gameObject.GetComponent<TriangleOverlayController>();
                if (_triangleOverlay == null)
                    _triangleOverlay = gameObject.AddComponent<TriangleOverlayController>();
                _triangleOverlay.Initialize(this, _map);
            }

            if (_labelManager == null)
            {
                _labelManager = gameObject.GetComponent<MapLabelManager>();
                if (_labelManager == null)
                    _labelManager = gameObject.AddComponent<MapLabelManager>();
                _labelManager.Initialize(_map);
            }

            if (_territoryRenderer == null)
            {
                _territoryRenderer = gameObject.GetComponent<TerritoryHistoryRenderer>();
                if (_territoryRenderer == null)
                    _territoryRenderer = gameObject.AddComponent<TerritoryHistoryRenderer>();
                _territoryRenderer.Initialize(_map);
            }

            if (_hudController == null && GameManager.Instance != null && GameManager.Instance.MapPanel != null)
            {
                GameObject mapPanel = GameManager.Instance.MapPanel;
                _hudController = mapPanel.GetComponent<MapHudController>();
                if (_hudController == null)
                    _hudController = mapPanel.AddComponent<MapHudController>();
                _hudController.Initialize(this);
            }
        }

        private void NotifyPinsChanged()
        {
            PinsChanged?.Invoke();
        }

        private void SyncRemainingPinCount()
        {
            if (_maxPin <= 0)
                _maxPin = INITIALMAXPIN;

            int nonDebugCount = _locationDatas != null ? _locationDatas.Count(x => !x.isDebug) : 0;
            RemainingPin = Mathf.Clamp(_maxPin - nonDebugCount, 0, _maxPin);
        }

        public int GetDeployedCount(CharacterSO characterSO)
        {
            if (characterSO == null || _locationDatas == null) return 0;
            return _locationDatas.Count(x =>
                !x.isDebug &&
                (!string.IsNullOrEmpty(x.SOID)
                    ? x.SOID == characterSO.uniqueID
                    : (characterSO.Level == 1 && x.Name == characterSO.CharacterName)));
        }

        public List<string> GetLocationStrings()
        {
            return _locationDatas.Select(x => x.locationString).ToList();
        }

        public List<POICharacterData> GetPOIDatas()
        {
            return _locationDatas.Where(x => !x.isDebug).ToList();
        }


        public void SetLocations(List<POICharacterData> locationdatas)
        {
            if (_spawnedObjects != null)
            {
                foreach (GameObject existing in _spawnedObjects)
                {
                    if (existing != null)
                        Destroy(existing);
                }
            }

            _locationDatas = new List<POICharacterData>();
            _locations = new List<Vector2d>();
            _spawnedObjects = new();
            _sliverWarningAcknowledged = false;

            if (locationdatas != null)
            {
                foreach (POICharacterData locationData in locationdatas)
                {
                    if (locationData == null || string.IsNullOrWhiteSpace(locationData.locationString))
                        continue;

                    Vector2d location;
                    try
                    {
                        location = Conversions.StringToLatLon(locationData.locationString);
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    if (double.IsNaN(location.x) || double.IsNaN(location.y)
                        || double.IsInfinity(location.x) || double.IsInfinity(location.y)
                        || location.x < -90d || location.x > 90d
                        || location.y < -180d || location.y > 180d)
                        continue;

                    _locationDatas.Add(locationData);
                    _locations.Add(location);
                }
            }

            for (int i = 0; i < _locationDatas.Count; i++)
            {
                POICharacterData locationData = _locationDatas[i];

                GameObject instance = Instantiate(_markerPrefab, _poiHolderObject.transform);
                CharPrefabScript charPrefabScript = instance.GetComponent<CharPrefabScript>();

                charPrefabScript.InitializeFromPOIData(locationData);

                instance.transform.localPosition = SafeGeoToWorld(_locations[i]);
                instance.transform.localScale = new Vector3(_spawnScale, _spawnScale, _spawnScale);
                _spawnedObjects.Add(instance);
            }

            if (_maxPin >= INITIALMAXPIN)
                SyncRemainingPinCount();

            NotifyPinsChanged();
        }

        private Vector3 SafeGeoToWorld(Vector2d latLon)
        {
            if (_map == null)
                return Vector3.zero;
            Vector3 world = _map.GeoToWorldPosition(latLon, true);
            if (float.IsNaN(world.x) || float.IsNaN(world.y) || float.IsNaN(world.z)
                || float.IsInfinity(world.x) || float.IsInfinity(world.y) || float.IsInfinity(world.z))
                return Vector3.zero;
            return world;
        }

        private void Update()
        {
            //Debug current location
            if (IsDebug && _currentCoordinate != null)
            {
                var currentLocation = LocationProviderFactory.Instance.DefaultLocationProvider.CurrentLocation;
                _currentCoordinate.text = Conversions.LatLonToString(currentLocation.LatitudeLongitude) + "\n"
                    + UnixTimestampUtils.From(currentLocation.TimestampDevice).ToLocalTime().ToString();
            }
        }

        void RefreshPOIPositions()
        {
            int count = _spawnedObjects.Count;
            for (int i = 0; i < count; i++)
            {
                _spawnedObjects[i].transform.position = SafeGeoToWorld(_locations[i]);
            }
        }


        public void ResetPOIs()
        {
            foreach(GameObject poi in _spawnedObjects)
            {
                if (poi != null)
                    Destroy(poi);
            }

            _spawnedObjects = new();
            _locationDatas = new();
            _locations = new();
            _sliverWarningAcknowledged = false;

            RemainingPin = _maxPin > 0 ? _maxPin : INITIALMAXPIN;
            NotifyPinsChanged();
        }

        public bool RecallLastPin()
        {
            if (HasResolvedToday)
            {
                GameManager.Instance.PopupMessage("이미 오늘 결산을 완료해 핀을 회수할 수 없습니다!");
                return false;
            }

            if (_locationDatas == null || _locationDatas.Count == 0)
                return false;

            int lastIndex = _locationDatas.Count - 1;
            if (lastIndex < _spawnedObjects.Count && _spawnedObjects[lastIndex] != null)
                Destroy(_spawnedObjects[lastIndex]);

            if (lastIndex < _spawnedObjects.Count)
                _spawnedObjects.RemoveAt(lastIndex);
            if (lastIndex < _locations.Count)
                _locations.RemoveAt(lastIndex);
            _locationDatas.RemoveAt(lastIndex);

            _sliverWarningAcknowledged = false;
            SyncRemainingPinCount();
            GameManager.Instance.SaveProgress();
            LocalNotificationManager.Instance?.RefreshSchedule();
            NotifyPinsChanged();
            return true;
        }

        public bool RecallAllPins()
        {
            if (HasResolvedToday)
            {
                GameManager.Instance.PopupMessage("이미 오늘 결산을 완료해 핀을 회수할 수 없습니다!");
                return false;
            }

            if (_locationDatas == null || _locationDatas.Count == 0)
                return false;

            foreach (GameObject poi in _spawnedObjects)
            {
                if (poi != null)
                    Destroy(poi);
            }

            _spawnedObjects = new();
            _locationDatas = new();
            _locations = new();
            _sliverWarningAcknowledged = false;

            SyncRemainingPinCount();
            GameManager.Instance.SaveProgress();
            LocalNotificationManager.Instance?.RefreshSchedule();
            NotifyPinsChanged();
            return true;
        }

        public bool TryGetTwoPinDistanceMeters(out double distanceMeters)
        {
            if (_locations != null && _locations.Count == 2)
            {
                distanceMeters = GeoAreaCalculator.Haversine(
                    _locations[0].x, _locations[0].y,
                    _locations[1].x, _locations[1].y);
                return true;
            }

            distanceMeters = 0.0;
            return false;
        }

        public bool TryGetTriangleMetrics(out TriangleMetrics metrics)
        {
            if (_locations != null && _locations.Count >= 3)
            {
                metrics = GeoTriangleMath.EvaluateTriangle(
                    _locations[0].x, _locations[0].y,
                    _locations[1].x, _locations[1].y,
                    _locations[2].x, _locations[2].y);
                return true;
            }

            metrics = default;
            return false;
        }

        public bool TryGetScorePreview(out TriangleMetrics metrics, out PinScoreBreakdown breakdown)
        {
            if (!TryGetTriangleMetrics(out metrics))
            {
                breakdown = default;
                return false;
            }

            breakdown = EvaluateCurrentPins(metrics.AreaSqM);
            return true;
        }

        public bool TryGetDepthPreview(out DailyDepthSettlementSummary summary)
        {
            return TryGetDepthPreview(out summary, includeTodayAsSettled: !HasResolvedToday);
        }

        public bool TryGetDepthPreview(out DailyDepthSettlementSummary summary, bool includeTodayAsSettled)
        {
            if (!TryGetTriangleMetrics(out TriangleMetrics metrics))
            {
                summary = default;
                return false;
            }

            summary = EvaluateDepthForCurrentPins(metrics, includeTodayAsSettled);
            return true;
        }

        public DailyObjectiveEvaluation GetDailyObjectivePreview()
        {
            TriangleMetrics metrics = TryGetTriangleMetrics(out TriangleMetrics currentMetrics) ? currentMetrics : default;
            return DailyTriangleDepthLogic.EvaluateDailyObjective(
                DateTime.Now, BuildDailyTrianglePins(), metrics);
        }

        private DailyDepthSettlementSummary EvaluateDepthForCurrentPins(TriangleMetrics metrics, bool includeTodayAsSettled)
        {
            IReadOnlyList<string> settledDates = GameManager.Instance != null && GameManager.Instance.TerritoryHistory != null
                ? GameManager.Instance.TerritoryHistory.GetSettledGameDayDates()
                : Array.Empty<string>();
            return DailyTriangleDepthLogic.EvaluateSettlementDepth(
                DateTime.Now, BuildDailyTrianglePins(), metrics, settledDates, includeTodayAsSettled);
        }

        private DailyTrianglePin[] BuildDailyTrianglePins()
        {
            if (_locationDatas == null || _locationDatas.Count == 0)
                return Array.Empty<DailyTrianglePin>();

            List<DailyTrianglePin> pins = new(_locationDatas.Count);
            for (int i = 0; i < _locationDatas.Count; i++)
            {
                POICharacterData data = _locationDatas[i];
                if (data == null || data.isDebug)
                    continue;
                pins.Add(new DailyTrianglePin((MapBiomeType)data.BiomeType, (OnAirSpotCategory)data.ClaimedSpotCategory));
            }
            return pins.ToArray();
        }

        public const string GpsNotReadyMessage = "현재 위치를 확인할 수 없습니다. 위치 권한과 GPS를 확인한 뒤 다시 시도해 주세요.";
        public const string GpsWaitingMessage = "현재 위치를 확인하는 중입니다. 잠시 후 다시 시도해 주세요.";
        public const string ApproximateInUseMessage = "대략적인 위치를 사용 중입니다. 핀을 꽂으려면 설정에서 정확한 위치를 허용해 주세요.";
        public const string ApproximateWaitingMessage = "대략적인 위치를 확인하는 중입니다. 핀을 꽂으려면 설정에서 정확한 위치를 허용해 주세요.";

        // Without a real fix the provider reports (0, 0), so a pin would land at Null Island and be saved there.
        internal static bool TryGetPinLocation(out Vector2d location)
        {
            return TryGetPinLocation(out location, out _);
        }

        internal static bool TryGetPinLocation(out Vector2d location, out string refusalMessage)
        {
            location = default;
            refusalMessage = GpsNotReadyMessage;

            LocationProviderFactory factory = LocationProviderFactory.Instance;
            ILocationProvider provider = factory != null ? factory.DefaultLocationProvider : null;
            if (provider == null)
                return false;

            if (provider is DeviceLocationProviderAndroidNative nativeProvider)
            {
                LocationPrecisionMode mode = nativeProvider.ReadLivePermissions().Mode;
                if (mode == LocationPrecisionMode.Denied)
                {
                    refusalMessage = GpsNotReadyMessage;
                    return false;
                }

                if (mode == LocationPrecisionMode.Approximate)
                {
                    if (!nativeProvider.CurrentLocation.IsLocationServiceEnabled
                        && (nativeProvider.WaitReason == NativeLocationWaitReason.ServiceOff
                            || nativeProvider.WaitReason == NativeLocationWaitReason.PermissionDenied
                            || !nativeProvider.CurrentLocation.IsLocationServiceInitializing))
                    {
                        refusalMessage = GpsNotReadyMessage;
                        return false;
                    }

                    refusalMessage = nativeProvider.IsUsableCoarseAtNow()
                        ? ApproximateInUseMessage
                        : ApproximateWaitingMessage;
                    return false;
                }

                if (!nativeProvider.CurrentLocation.IsLocationServiceEnabled)
                {
                    refusalMessage = nativeProvider.CurrentLocation.IsLocationServiceInitializing
                        && (nativeProvider.WaitReason == NativeLocationWaitReason.WaitingForBinding
                            || nativeProvider.WaitReason == NativeLocationWaitReason.WaitingForFix)
                        ? GpsWaitingMessage
                        : GpsNotReadyMessage;
                    return false;
                }

                if (nativeProvider.CurrentBindingEpochNanos <= 0L || !nativeProvider.IsPinQualifiedAtNow())
                {
                    refusalMessage = GpsWaitingMessage;
                    return false;
                }

                PlayerLocationFollower nativeFollower = PlayerLocationFollower.Instance;
                if (nativeFollower == null
                    || !nativeFollower.IsPinReadyFor(
                        nativeProvider.CurrentBindingEpochNanos,
                        nativeProvider.CurrentLocation.AndroidFixElapsedRealtimeNanos))
                {
                    refusalMessage = GpsWaitingMessage;
                    return false;
                }

                location = nativeFollower.FilteredLocation;
                if (!GpsFixLogic.IsValidCoordinate(location.x, location.y))
                {
                    refusalMessage = GpsWaitingMessage;
                    return false;
                }

                refusalMessage = string.Empty;
                return true;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!provider.CurrentLocation.IsLocationServiceEnabled)
            {
                refusalMessage = GpsNotReadyMessage;
                return false;
            }
            bool hasFine = UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.FineLocationPermission);
            bool hasCoarse = UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.CoarseLocationPermission);
            LocationPrecisionMode fallbackMode = LocationPermissionFlow.GetPrecisionMode(hasFine, hasCoarse);
            if (fallbackMode == LocationPrecisionMode.Denied)
            {
                refusalMessage = GpsNotReadyMessage;
                return false;
            }
            if (fallbackMode == LocationPrecisionMode.Approximate)
            {
                refusalMessage = GpsFixLogic.IsValidCoordinate(
                    provider.CurrentLocation.LatitudeLongitude.x,
                    provider.CurrentLocation.LatitudeLongitude.y)
                    ? ApproximateInUseMessage
                    : ApproximateWaitingMessage;
                return false;
            }
#endif

            if (!provider.CurrentLocation.IsLocationServiceEnabled)
            {
                refusalMessage = GpsNotReadyMessage;
                return false;
            }

            // 캐릭터가 서 있는 (필터링된) 위치에 핀을 꽂는다. 원본 GPS는 지터가 커서 캐릭터와 어긋남
            PlayerLocationFollower follower = PlayerLocationFollower.Instance;
            location = follower != null && follower.HasFix
                ? follower.FilteredLocation
                : provider.CurrentLocation.LatitudeLongitude;
            if (!GpsFixLogic.IsValidCoordinate(location.x, location.y))
            {
                refusalMessage = GpsWaitingMessage;
                return false;
            }

            refusalMessage = string.Empty;
            return true;
        }

        public void CreatePOI(CharacterSO characterSO)
        {
            if (!TryGetPinLocation(out Vector2d currentLocation, out string refusalMessage))
            {
                GameManager.Instance.PopupMessage(refusalMessage);
                return;
            }

            if (_remainingPin <= 0)
            {
                GameManager.Instance.PopupMessage("이미 사용할 수 있는 PIN을 전부 소모했습니다");
                return;
            }

            if (GameManager.Instance.GetAvailableCharacterCount(characterSO) <= 0)
            {
                GameManager.Instance.PopupMessage("사용 가능한 캐릭터가 없습니다");
                return;
            }

            if (_locationDatas != null && _locationDatas.Any(data =>
                data != null && data.GetCharacterSO() != null &&
                PinPickerLogic.IsSameBaseName(data.GetCharacterSO().CharacterName, characterSO.CharacterName)))
            {
                GameManager.Instance.PopupMessage("같은 캐릭터 계열은 핀 하나에만 배치할 수 있습니다.");
                return;
            }

            EnsureUiAndOverlayControllers();

            MovementSafetyResult safety = MovementSafetyTracker.EnsureInstance().EvaluateCurrentSafety();
            if (!safety.CanPlacePin)
            {
                if (_hudController != null)
                    _hudController.ShowSafetyNotice(safety.KoreanMessage);
                else
                    GameManager.Instance.PopupMessage(safety.KoreanMessage);
                return;
            }

            string claimedSpotId = string.Empty;
            string claimedSpotName = string.Empty;
            OnAirSpotCategory claimedSpotCat = OnAirSpotCategory.None;

            if (_spotManager != null &&
                _spotManager.TryFindSnapSpotForNewPin(
                    currentLocation.x,
                    currentLocation.y,
                    out OnAirSpotCandidate snappedSpot,
                    out _))
            {
                // The pin stays where the player stands. A spot within the snap radius only grants its
                // bonus (and is claimed for the day); moving the pin to it felt like a bug on the Fold.
                claimedSpotId = snappedSpot.SpotId;
                claimedSpotName = snappedSpot.Name;
                claimedSpotCat = snappedSpot.Category;
            }

            if (IsTooCloseToExistingPins(currentLocation))
            {
                GameManager.Instance.PopupMessage("이전 핀과 너무 가깝습니다! 이동 후 찍어주세요.");
                return;
            }

            MapBiomeType pinBiome = _biomeDetector != null
                ? _biomeDetector.DetectBiomeAt(currentLocation.x, currentLocation.y)
                : MapBiomeType.Unknown;

            GameObject newPOI = Instantiate(_markerPrefab, _poiHolderObject.transform);
            CharPrefabScript charPrefabScript = newPOI.GetComponent<CharPrefabScript>();

            string currLocString = Conversions.LatLonToString(currentLocation);
            DateTime createdTime = DateTime.Now;


            POICharacterData poidata = new POICharacterData
            {
                SOID = characterSO.uniqueID,
                Name = characterSO.CharacterName,
                locationString = currLocString,
                TimeStamp = createdTime,
                BiomeType = (int)pinBiome,
                ClaimedSpotId = claimedSpotId,
                ClaimedSpotName = claimedSpotName,
                ClaimedSpotCategory = (int)claimedSpotCat,
            };

            charPrefabScript.InitializeFromPOIData(poidata);

            newPOI.transform.position = _map.GeoToWorldPosition(currentLocation, true);
            newPOI.transform.localScale = new Vector3(_spawnScale, _spawnScale, _spawnScale);

            if (newPOI.TryGetComponent(out MarkerVisuals markerVisuals))
                markerVisuals.PlaySpawnEffect();

            _locationDatas.Add(poidata);

            _spawnedObjects.Add(newPOI);
            _locations.Add(currentLocation);
            _sliverWarningAcknowledged = false;

            SyncRemainingPinCount();

            GameManager.Instance.SaveProgress();
            LocalNotificationManager.Instance?.RefreshSchedule();
            NotifyPinsChanged();

            AudioManager.Instance?.PlayPinDrop();

            bool biomeMatched = MapBiomeLogic.IsBiomeMatch(characterSO.CharacterName, pinBiome);
            if (claimedSpotCat != OnAirSpotCategory.None && biomeMatched)
            {
                GameManager.Instance.PopupMessage(
                    $"스팟 [{claimedSpotName}] + {MapBiomeLogic.GetBiomeDisplayName(pinBiome)} 지형 보너스!");
            }
            else if (claimedSpotCat != OnAirSpotCategory.None)
            {
                GameManager.Instance.PopupMessage(
                    $"방송 스팟 [{claimedSpotName}] 보너스! (+{OnAirSpotLogic.GetBonusP(claimedSpotCat):N0} P)");
            }
            else if (biomeMatched)
            {
                GameManager.Instance.PopupMessage(
                    $"{MapBiomeLogic.GetBiomeDisplayName(pinBiome)} 지형 궁합 발동!");
            }
        }

        private bool IsTooCloseToExistingPins(Vector2d candidateLocation)
        {
            foreach (Vector2d existingLoc in _locations)
            {
                if (GeoAreaCalculator.Haversine(
                    existingLoc.x, existingLoc.y,
                    candidateLocation.x, candidateLocation.y) < GeoTriangleMath.MinPinSpacingMeters)
                {
                    return true;
                }
            }
            return false;
        }


        public void CreatePOIDebug(CharacterSO characterSO)
        {
            if (_remainingPin <= 0)
            {
                GameManager.Instance.PopupMessage("이미 사용할 수 있는 PIN을 전부 소모했습니다");
                return;
            }

            //GameManager.Instance.UseCharacter(characterSO);

            Vector2d currentPlayerLocation = LocationProviderFactory.Instance.DefaultLocationProvider.CurrentLocation.LatitudeLongitude;
            Vector3 playerLocationLocal = _map.GeoToWorldPosition(currentPlayerLocation);

            Vector3 DebugPosition = new Vector3(playerLocationLocal.x -_mapCharacterObject.transform.position.x, 0, playerLocationLocal.z - _mapCharacterObject.transform.position.z);

            Vector2d currentLocation = _map.WorldToGeoPosition(DebugPosition);


            GameObject newPOI = Instantiate(_markerPrefab, _poiHolderObject.transform);
            CharPrefabScript charPrefabScript = newPOI.GetComponent<CharPrefabScript>();

            string currLocString = Conversions.LatLonToString(currentLocation);
            DateTime createdTime = DateTime.Now;


            POICharacterData poidata = new POICharacterData
            {
                SOID = characterSO.uniqueID,
                Name = characterSO.CharacterName,
                locationString = currLocString,
                TimeStamp = createdTime,
                isDebug = true,
            };

            charPrefabScript.InitializeFromPOIData(poidata);

            newPOI.transform.position = _map.GeoToWorldPosition(currentLocation, true);
            newPOI.transform.localScale = new Vector3(_spawnScale, _spawnScale, _spawnScale);

            if (newPOI.TryGetComponent(out MarkerVisuals markerVisuals))
                markerVisuals.PlaySpawnEffect();

            _locationDatas.Add(poidata);

            _spawnedObjects.Add(newPOI);
            _locations.Add(currentLocation);
            _sliverWarningAcknowledged = false;

            NotifyPinsChanged();
        }


        public void CalculateArea()
        {
            if (_settlementRoutine != null)
                StopCoroutine(_settlementRoutine);
            _settlementRoutine = StartCoroutine(SettlementCameraSequence());

            _areaScore = GeoAreaCalculator.CalculateArea(_locations[0].x, _locations[0].y, _locations[1].x, _locations[1].y, _locations[2].x, _locations[2].y);

        }

        public void CalculatePOIVariables()
        {
            List<string> POIName = _locationDatas.Select(x => x.Name).ToList();

            foreach(var poiName in POIName)
            {
                CharacterSO characterSO = GachaManager.Instance.GetSOByName(poiName);
            }
        }


        public static PinAbilityStep CreateAbilityStep(CharacterAbility ability, List<CharacterSO> otherCharacters)
        {
            return new PinAbilityStep(
                p =>
                {
                    ability.AddCharacterReferences(otherCharacters);
                    return ability.CalculatePValue(p);
                },
                x =>
                {
                    ability.AddCharacterReferences(otherCharacters);
                    return ability.CalculateXValue(x);
                },
                ability is SarukoCharacterAbility);
        }

        public PinScoreBreakdown EvaluateCurrentPins(double baseAreaSqM)
        {
            List<POICharacterData> validPinDatas = new();
            List<CharacterSO> charSOList = new();
            List<CharacterAbility> charAbilityList = new();

            foreach (POICharacterData charData in _locationDatas)
            {
                CharacterSO dataSO = charData.GetCharacterSO();
                if (dataSO == null || dataSO.CharacterPrefab == null) continue;

                CharacterAbility dataAbility = dataSO.CharacterPrefab.GetComponent<CharacterAbility>();
                if (dataAbility == null) continue;

                validPinDatas.Add(charData);
                charSOList.Add(dataSO);
                charAbilityList.Add(dataAbility);
            }

            List<PinAbilityStep> steps = new(charAbilityList.Count * 2);
            for (int i = 0; i < charAbilityList.Count; i++)
            {
                CharacterSO dataSO = charSOList[i];
                CharacterAbility ability = charAbilityList[i];
                POICharacterData pinData = validPinDatas[i];

                List<CharacterSO> referenceList = new(charSOList);
                referenceList.RemoveAt(i);
                steps.Add(CreateAbilityStep(ability, referenceList));

                if (!pinData.isDebug)
                {
                    MapBiomeType pinBiome = (MapBiomeType)pinData.BiomeType;
                    if (MapBiomeLogic.TryCreateBiomeBonusStep(
                        dataSO.CharacterName,
                        dataSO.Level,
                        dataSO.Type == PinType.ADD,
                        pinBiome,
                        out PinAbilityStep biomeStep,
                        out _,
                        out _))
                    {
                        steps.Add(biomeStep);
                    }

                    OnAirSpotCategory spotCat = (OnAirSpotCategory)pinData.ClaimedSpotCategory;
                    if (spotCat != OnAirSpotCategory.None && OnAirSpotLogic.GetBonusP(spotCat) > 0)
                    {
                        steps.Add(OnAirSpotLogic.CreateSpotBonusStep(spotCat));
                    }
                }
            }

            double longestLeg = 0;
            if (_locations != null && _locations.Count >= 3)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector2d a = _locations[i];
                    Vector2d b = _locations[(i + 1) % 3];
                    longestLeg = Math.Max(longestLeg, GeoTriangleMath.HaversineMeters(a.x, a.y, b.x, b.y));
                }
            }
            return PinScoringEngine.EvaluateEconomy(baseAreaSqM, longestLeg, steps, EconomyConfig.Default);
        }

        public void GetCurrentPinBonusSummary(out int biomeMatchCount, out int spotCount, out int spotBonusP)
        {
            biomeMatchCount = 0;
            spotCount = 0;
            spotBonusP = 0;

            if (_locationDatas == null)
                return;

            for (int i = 0; i < _locationDatas.Count; i++)
            {
                POICharacterData pinData = _locationDatas[i];
                if (pinData == null || pinData.isDebug)
                    continue;

                CharacterSO dataSO = pinData.GetCharacterSO();
                if (dataSO != null && MapBiomeLogic.IsBiomeMatch(dataSO.CharacterName, (MapBiomeType)pinData.BiomeType))
                    biomeMatchCount++;

                OnAirSpotCategory spotCat = (OnAirSpotCategory)pinData.ClaimedSpotCategory;
                int spotBonus = OnAirSpotLogic.GetBonusP(spotCat);
                if (spotBonus > 0)
                {
                    spotCount++;
                    spotBonusP += spotBonus;
                }
            }
        }

        public long CalculateCharacterAbility()
        {
            PinScoreBreakdown breakdown = EvaluateCurrentPins(_areaScore);
            _areaPlus = breakdown.AreaBonusP;
            _multiplier = breakdown.MultiplierX;
            return breakdown.TotalScore;
        }


        public void ResolvePoints()
        {
            ResolvePointsInternal(forceIgnoreSliverWarning: false);
        }

        public void ResolvePointsConfirmed()
        {
            ResolvePointsInternal(forceIgnoreSliverWarning: true);
        }

        private void ResolvePointsInternal(bool forceIgnoreSliverWarning)
        {
            if (_spawnedObjects.Count < 3)
            {
                GameManager.Instance.PopupMessage("PIN이 찍힌 곳이 3곳보다 적습니다!");
                return;
            }

            if (HasResolvedToday)
            {
                GameManager.Instance.PopupMessage("이미 오늘 하루치 결산을 했습니다!");
                return;
            }

            if (!forceIgnoreSliverWarning && TryGetTriangleMetrics(out TriangleMetrics metrics) && metrics.IsSliver)
            {
                EnsureUiAndOverlayControllers();
                if (_hudController != null)
                {
                    _hudController.ShowSliverConfirmDialog(metrics, ResolvePointsConfirmed);
                    return;
                }

                if (!_sliverWarningAcknowledged)
                {
                    _sliverWarningAcknowledged = true;
                    GameManager.Instance.PopupMessage("삼각형이 너무 좁습니다! 그대로 결산하려면 한 번 더 눌러주세요.");
                    return;
                }
            }

            bool hasResolvedTodayBeforeSettlement = HasResolvedToday;
            if (!isDebug && !GameManager.Instance.CalculateResolve())
            {
                GameManager.Instance.PopupMessage("이미 오늘 하루치 결산을 했습니다!");
                return;
            }

            CalculateArea();

            PinScoreBreakdown breakdown = EvaluateCurrentPins(_areaScore);
            DailyDepthSettlementSummary depthSummary = EvaluateDepthForCurrentPins(
                TryGetTriangleMetrics(out TriangleMetrics settledMetrics) ? settledMetrics : default,
                includeTodayAsSettled: !hasResolvedTodayBeforeSettlement);
            _areaPlus = breakdown.AreaBonusP;
            _multiplier = breakdown.MultiplierX;
            // M9 shape, daily objective, and weekly milestone rewards are additive to the settled pin score.
            int completedDays = EconomyCurve.GetEffectiveCompletedResetDays(
                GameManager.Instance.CreationResetDay, DateTime.Now, EconomyConfig.Default);
            bool firstWeekBoostActive = EconomyCurve.IsFirstWeekBoostActive(completedDays, EconomyConfig.Default);
            long totalScore = CalculateSettlementScore(
                breakdown.TotalScore,
                depthSummary.TotalBonusPoints,
                completedDays,
                EconomyConfig.Default);

            if (!_locationDatas.Any(x => x.isDebug))
            {
                GameManager.Instance.AddScore(totalScore);
                GameManager.Instance.RecordTriangleSettlement(totalScore, _areaScore);
                if (_locations != null && _locations.Count >= 3)
                {
                    GameManager.Instance.RecordTerritory(
                        _locations[0].x, _locations[0].y,
                        _locations[1].x, _locations[1].y,
                        _locations[2].x, _locations[2].y,
                        totalScore);
                }
                GameManager.Instance.MarkSpotsClaimedToday(
                    _locationDatas
                        .Where(x => !string.IsNullOrEmpty(x.ClaimedSpotId))
                        .Select(x => x.ClaimedSpotId));
            }

            _sliverWarningAcknowledged = false;
            AudioManager.Instance?.PlaySettlementChime();
            GameManager.Instance.PopupSettlementBreakdown(breakdown, depthSummary, totalScore, firstWeekBoostActive);

            GameManager.Instance.SaveProgress();
            LocalNotificationManager.Instance?.RefreshSchedule();
            NotifyPinsChanged();
        }

        // 결산 연출: 핀 전체가 보이게 한 번에 줌아웃 → 3초 후 플레이어로 복귀
        IEnumerator SettlementCameraSequence()
        {
            yield return MapCameraController.Instance.FlyToFit(GetCenterPosition(_locations), _locations);

            Debug.Log($"{_areaScore} 점 획득!");

            yield return new WaitForSeconds(3f);

            MapCameraController.Instance.ResetCameraPosition();
            _settlementRoutine = null;
        }

        Vector2d GetCenterPosition(List<Vector2d> locations)
        {
            double maxX = locations[0].x;
            double minX = locations[0].x;
            double minY = locations[0].y;
            double maxY = locations[0].y;

            foreach (Vector2d location in locations.Skip(1))
            {
                if (location.x > maxX) maxX = location.x;
                if (location.x < minX) minX = location.x;
                if (location.y > maxY) maxY = location.y;
                if (location.y < minY) minY = location.y;
            }

            double midX = (minX + maxX) / 2;
            double midY = (minY + maxY) / 2;

            return new Vector2d(midX, midY);
        }


    }
}
