using BabinikuGPS.Core;
using Mapbox.Unity.Location;
using Mapbox.Unity.Map;
using Mapbox.Unity.Utilities;
using Mapbox.Utils;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

// Pokémon GO 스타일 3D 틸트 + 플레이어 중심 360° 오빗 + 줌 카메라 컨트롤러
public class MapCameraController : MonoBehaviour
{
    public static MapCameraController Instance;

    [SerializeField]
    [Range(1, 20)]
    public float _panSpeed = 1.0f;

    [SerializeField]
    float _zoomSpeed = 0.25f;

    [SerializeField]
    public Camera _referenceCamera;

    [SerializeField]
    AbstractMap _mapManager;

    [SerializeField]
    GameObject _playerCharacter;

    [SerializeField]
    bool _useDegreeMethod;

    [SerializeField]
    GameObject _debugReticle;

    // 기준 줌(_referenceZoom)일 때의 카메라 높이/거리. 줌 1단계 = 거리 2배
    [SerializeField]
    float _baseHeight = 100f;

    [Header("Zoom")]
    [SerializeField] float _defaultZoom = 17f;
    [SerializeField] float _minZoom = MapZoomLogic.MinZoom;   // M7: whole-world view
    [SerializeField] float _maxZoom = MapZoomLogic.MaxZoom;

    // 렌더 줌과 타일 줌 차이가 이 값을 넘을 때만 타일 줌 변경 (0.5 초과로 둬서 경계에서 매 프레임 재구축 방지).
    // 같은 타일 줌 안에서의 시야 변화는 QuadTreeTileProvider가 카메라 이동을 감지해 알아서 타일 범위를 갱신한다
    [SerializeField] float _tileZoomThreshold = 0.6f;

    [Header("Follow")]
    // 플레이어 캐릭터(PlayerLocationFollower의 스무딩)보다 크게 둬서 카메라가 살짝 뒤따라오게
    [SerializeField] float _followSmoothTime = 0.6f;

    [Header("Perspective & Orbit")]
    [SerializeField] float _cameraFov = 55f;
    [SerializeField] float _baseDistance = 115f;
    [SerializeField] float _closePitch = 42f;
    [SerializeField] float _farPitch = 62f;
    [SerializeField] float _settlementPitch = 72f;
    [SerializeField] float _lookAheadRatio = 0.16f;
    [SerializeField] float _orbitDegreesPerScreenWidth = 220f;
    [SerializeField] float _orbitSmoothTime = 0.08f;

    // 맵 월드 스케일의 기준 줌. 맵 초기화 시 AbstractMap.InitialZoom으로 덮어씀
    int _referenceZoom = 17;

    float _renderZoom = 17f;   // 연속값. 카메라 거리를 결정
    int _tileZoom = 17;        // 정수. 맵 타일 해상도를 결정

    float _defaultFarClip;
    float _defaultNearClip = 0.3f;
    MapStyleController _styleController;
    bool _isFlying;
    bool _isResetSmoothing;

    PlayerLocationFollower _playerFollower;
    // 추종 중 카메라 피벗 위치(메르카토르 미터). 맵 재중심에 영향받지 않도록 위경도 공간에서 보간
    Vector2d _cameraMeters;
    Vector2 _cameraFollowVelocity;
    bool _hasCameraMeters;

    float _targetYaw;
    float _currentYaw;
    float _yawVelocity;
    float _currentPitch = 48f;
    float _pitchVelocity;
    float _currentLookAhead = 0.16f;
    float _lookAheadVelocity;
    float _zoomSmoothVelocity;

    public float Zoom => _renderZoom;

    // M7 zoom performance: tile zoom is switched centrally so it can be debounced, timed and held over
    public int TileZoom => _tileZoom;
    public float SecondsSinceZoomInput => Time.unscaledTime - _lastZoomInputTime;
    public event System.Action<int, int> TileZoomSwitching; // raised just before the map is rebuilt (timing starts here)
    public event System.Action<int, int> TileZoomSwitched;
    float _lastZoomInputTime = -10f;

    // M7: world-scale overlays scale with how far the camera is from the ground
    public float CameraDistance => DistanceForZoom(_renderZoom);
    public float ReferenceDistance => DistanceForZoom(_defaultZoom);

    public UnityEvent OnZoomChange;

    // true = 플레이어 추종, false = 수동 조작(디버그/연출)
    public UnityEvent<bool> OnFollowModeChanged = new();

    public bool IsFollowingPlayer => _isFollowingPlayer;

    private bool _isFollowingPlayer;
    private Vector3 _mousePositionPrevious;
    private bool _shouldDrag;
    private bool _isInitialized = false;
    private Plane _groundPlane = new Plane(Vector3.up, 0);
    private bool _dragStartedOnUI = false;

    Coroutine _cameraResetRoutine;

    ILocationProvider _locationProvider;
    Location _currentLocation;

    private void Awake()
    {
        Instance = this;

        if (_referenceCamera != null)
        {
            _defaultFarClip = _referenceCamera.farClipPlane;
            _defaultNearClip = _referenceCamera.nearClipPlane;
            _referenceCamera.fieldOfView = _cameraFov;
        }

        if (_mapManager != null && _mapManager.GetComponent<MapStyleController>() == null)
            _mapManager.gameObject.AddComponent<MapStyleController>();

        // M7 zoom performance helpers live on the map object
        if (_mapManager != null)
        {
            if (_mapManager.GetComponent<MapTileHoldManager>() == null)
                _mapManager.gameObject.AddComponent<MapTileHoldManager>();
            if (_mapManager.GetComponent<TilePrefetcher>() == null)
                _mapManager.gameObject.AddComponent<TilePrefetcher>();
            if (ZoomTimingProbe.Enabled && _mapManager.GetComponent<ZoomTimingProbe>() == null)
                _mapManager.gameObject.AddComponent<ZoomTimingProbe>();
        }
    }

    void Start()
    {
        if (null == _referenceCamera)
        {
            _referenceCamera = GetComponent<Camera>();
            if (null == _referenceCamera)
            {
                Debug.LogErrorFormat("{0}: reference camera not set", this.GetType().Name);
            }
            else
            {
                _defaultFarClip = _referenceCamera.farClipPlane;
                _referenceCamera.fieldOfView = _cameraFov;
            }
        }
        else
        {
            _referenceCamera.fieldOfView = _cameraFov;
        }

        _currentPitch = PitchForZoom(_renderZoom);
        _currentLookAhead = _lookAheadRatio;

        _mapManager.OnInitialized += HandleMapInitialized;

        _isFollowingPlayer = true;
        _playerFollower = _playerCharacter != null ? _playerCharacter.GetComponent<PlayerLocationFollower>() : null;
        _locationProvider = LocationProviderFactory.Instance.DefaultLocationProvider;
        _locationProvider.OnLocationUpdated += UpdateCurrentLocation;
    }

    private void OnEnable()
    {
        ResetCameraPosition();
    }

    private void HandleMapInitialized()
    {
        _isInitialized = true;
        _referenceZoom = _mapManager.InitialZoom;
        _tileZoom = _mapManager.AbsoluteZoom;
        ApplyCameraFollowTransform();
    }

    private void OnDestroy()
    {
        if (!ReferenceEquals(_mapManager, null))
            _mapManager.OnInitialized -= HandleMapInitialized;
        if (_locationProvider != null)
            _locationProvider.OnLocationUpdated -= UpdateCurrentLocation;
    }

    public void Update()
    {
        UpdateUIDragFlag();

        _currentYaw = Mathf.SmoothDampAngle(_currentYaw, _targetYaw, ref _yawVelocity, _orbitSmoothTime);

        if (_isFollowingPlayer && !_isFlying)
            FollowPlayer();

        // M7: tile zoom switches during a pinch wait for a pause (or a 2+ level drift), so a fast pinch rebuilds once
        if (_isInitialized && !_isFlying && !_isResetSmoothing && MapZoomTuning.Debounce &&
            TileZoomPolicy.ShouldSwitch(_renderZoom, _tileZoom, Time.unscaledTime - _lastZoomInputTime))
        {
            SwitchTileZoom(TileZoomPolicy.TargetTileZoom(_renderZoom));
        }
    }

    // The one place the map's tile zoom changes (everything is dropped and rebuilt at the new level).
    void SwitchTileZoom(int newTileZoom)
    {
        if (newTileZoom == _tileZoom)
            return;

        int previous = _tileZoom;

        // 새 타일이 도착할 때까지 지금 타일을 잔상으로 남겨둔다 (raster only; vector tiles use the hold-over below)
        if (MapTileTransition.Instance != null)
            MapTileTransition.Instance.CaptureGhosts();

        _tileZoom = newTileZoom;
        if (_mapManager.HeldTileCount > 0)
            _mapManager.ReleaseHeldTiles();
        if (MapZoomTuning.HoldOldTiles && TileZoomPolicy.ShouldHoldOldTiles(previous, newTileZoom))
            _mapManager.HoldOldTilesOnNextChange = true;

        TileZoomSwitching?.Invoke(previous, newTileZoom);
        RefreshTiles();
        TileZoomSwitched?.Invoke(previous, newTileZoom);
    }

    void UpdateUIDragFlag()
    {
        if (EventSystem.current == null)
        {
            _dragStartedOnUI = false;
            return;
        }

        if (Input.touchSupported && Input.touchCount > 0)
        {
            Touch t0 = Input.GetTouch(0);
            if (t0.phase == TouchPhase.Began && EventSystem.current.IsPointerOverGameObject(t0.fingerId))
                _dragStartedOnUI = true;
            else if (Input.touchCount == 1 && (t0.phase == TouchPhase.Ended || t0.phase == TouchPhase.Canceled))
                _dragStartedOnUI = false;
        }
        else
        {
            if (Input.GetMouseButtonDown(0) && EventSystem.current.IsPointerOverGameObject())
                _dragStartedOnUI = true;

            if (Input.GetMouseButtonUp(0) || !Input.GetMouseButton(0))
                _dragStartedOnUI = false;
        }
    }

    void FollowPlayer()
    {
        if (_isResetSmoothing)
        {
            float targetDefaultZoom = Mathf.Clamp(_defaultZoom, _minZoom, _maxZoom);
            float targetDefaultPitch = PitchForZoom(targetDefaultZoom);

            _renderZoom = Mathf.SmoothDamp(_renderZoom, targetDefaultZoom, ref _zoomSmoothVelocity, 0.35f);
            _currentPitch = Mathf.SmoothDamp(_currentPitch, targetDefaultPitch, ref _pitchVelocity, 0.35f);
            float targetDefaultLookAhead = LookAheadForZoom(targetDefaultZoom);
            _currentLookAhead = Mathf.SmoothDamp(_currentLookAhead, targetDefaultLookAhead, ref _lookAheadVelocity, 0.35f);

            if (Mathf.Abs(_renderZoom - targetDefaultZoom) < 0.01f
                && Mathf.Abs(_currentPitch - targetDefaultPitch) < 0.05f
                && Mathf.Abs(_currentLookAhead - targetDefaultLookAhead) < 0.002f)
            {
                _renderZoom = targetDefaultZoom;
                _currentPitch = targetDefaultPitch;
                _currentLookAhead = targetDefaultLookAhead;
                _zoomSmoothVelocity = 0f;
                _pitchVelocity = 0f;
                _lookAheadVelocity = 0f;
                _isResetSmoothing = false;
            }

            if (Mathf.Abs(_renderZoom - _tileZoom) >= _tileZoomThreshold)
            {
                SwitchTileZoom(Mathf.RoundToInt(_renderZoom));
            }

            OnZoomChange.Invoke();
        }
        else
        {
            float targetPitch = PitchForZoom(_renderZoom);
            _currentPitch = Mathf.SmoothDamp(_currentPitch, targetPitch, ref _pitchVelocity, 0.12f);
            _currentLookAhead = Mathf.SmoothDamp(_currentLookAhead, LookAheadForZoom(_renderZoom), ref _lookAheadVelocity, 0.12f);
        }

        Vector3 groundPivot = ResolveFollowPivotWorld();
        ApplyCameraTransform(groundPivot, DistanceForZoom(_renderZoom), _currentPitch, RenderYaw(), _currentLookAhead);
    }

    Vector3 ResolveFollowPivotWorld()
    {
        if (!_isInitialized || _playerFollower == null || !_playerFollower.HasFix)
            return _playerCharacter != null ? _playerCharacter.transform.position : Vector3.zero;

        Vector2d target = _playerFollower.DisplayMeters;
        if (!_hasCameraMeters)
        {
            _cameraMeters = target;
            _cameraFollowVelocity = Vector2.zero;
            _hasCameraMeters = true;
        }

        // 절대 좌표는 float 정밀도가 부족하므로 목표와의 오프셋만 float로 보간
        Vector2 offset = new Vector2((float)(_cameraMeters.x - target.x), (float)(_cameraMeters.y - target.y));
        offset = Vector2.SmoothDamp(offset, Vector2.zero, ref _cameraFollowVelocity, _followSmoothTime);
        if (offset.sqrMagnitude < 1e-6f)
        {
            offset = Vector2.zero;
            _cameraFollowVelocity = Vector2.zero;
        }
        _cameraMeters = new Vector2d(target.x + offset.x, target.y + offset.y);

        return _mapManager.GeoToWorldPosition(Conversions.MetersToLatLon(_cameraMeters), false);
    }

    void ApplyCameraFollowTransform()
    {
        Vector3 pivot = ResolveFollowPivotWorld();
        ApplyCameraTransform(pivot, DistanceForZoom(_renderZoom), _currentPitch, RenderYaw(), _currentLookAhead);
    }

    float DistanceForZoom(float zoom)
    {
        float referenceBase = _baseDistance > 0f ? _baseDistance : _baseHeight;
        return referenceBase * Mathf.Pow(2f, _referenceZoom - zoom);
    }

    // M7: city tilt blends to a top-down view at world scale (rules live in BabinikuGPS.Core.MapZoomLogic)
    float PitchForZoom(float zoom)
    {
        return MapZoomLogic.PitchForZoom(Mathf.Clamp(zoom, _minZoom, _maxZoom), _closePitch, _farPitch);
    }

    // 줌아웃하면 요 회전이 북쪽 위로 풀린다. 사용자가 정한 yaw는 _currentYaw에 남아 줌인하면 복귀
    float RenderYaw()
    {
        return MapZoomLogic.EffectiveYaw(_currentYaw, _renderZoom);
    }

    // 월드 스케일에서는 플레이어를 화면 중앙에 둔다
    float LookAheadForZoom(float zoom)
    {
        return _lookAheadRatio * MapZoomLogic.OrbitFactor(zoom);
    }

    // 줌아웃할수록 핀치/스크롤 한 번에 더 많이 이동
    float ScaledZoomDelta(float delta)
    {
        return delta * MapZoomLogic.ZoomStepMultiplier(_renderZoom);
    }

    // 값이 실제로 바뀔 때만 SetPositionAndRotation 호출.
    // transform에 쓰기만 해도 hasChanged가 켜져서 QuadTreeTileProvider가 그 프레임에 타일 범위를 전부 다시 계산한다
    void ApplyCameraTransform(Vector3 groundPivot, float distance, float pitchDeg, float yawDeg, float lookAheadRatio)
    {
        if (_referenceCamera == null) return;

        Vector3 flatForward = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
        Vector3 focusPoint = new Vector3(groundPivot.x, 0f, groundPivot.z) + flatForward * (distance * lookAheadRatio);
        Quaternion rot = Quaternion.Euler(pitchDeg, yawDeg, 0f);
        Vector3 desiredPos = focusPoint - (rot * Vector3.forward) * distance;

        Transform cam = _referenceCamera.transform;
        if ((desiredPos - cam.position).sqrMagnitude > 1e-6f || Quaternion.Angle(rot, cam.rotation) > 0.03f)
        {
            cam.SetPositionAndRotation(desiredPos, rot);
        }

        // M7: at world scale the camera is millions of units away, so near/far grow with distance
        _referenceCamera.nearClipPlane = Mathf.Max(_defaultNearClip, MapZoomLogic.NearClipForDistance(distance));
        _referenceCamera.farClipPlane = Mathf.Max(_defaultFarClip, distance * 3.3f, 1200f);
    }

    private void LateUpdate()
    {
        if (!_isInitialized || _isFlying) { return; }

        if (!_dragStartedOnUI)
        {
            if (Input.touchSupported && Input.touchCount > 0)
            {
                HandleTouch();
            }
            else
            {
                HandleMouseAndKeyBoard();
            }
        }
    }

    // 렌더 줌 변경. 맵 월드 스케일은 줌과 무관하게 고정이므로 카메라 거리/틸트만 바꾸고,
    // 타일 해상도(타일 줌)가 맞지 않게 됐을 때만 맵을 갱신한다
    public void SetRenderZoom(float zoom, bool clampToUserRange = true)
    {
        _isResetSmoothing = false;
        _renderZoom = clampToUserRange ? Mathf.Clamp(zoom, _minZoom, _maxZoom) : zoom;
        _currentPitch = PitchForZoom(_renderZoom);
        ApplyCameraFollowTransform();

        _lastZoomInputTime = Time.unscaledTime;
        if (!MapZoomTuning.Debounce && Mathf.Abs(_renderZoom - _tileZoom) >= _tileZoomThreshold)
        {
            // old behaviour (debounce off): switch the moment the threshold is crossed
            SwitchTileZoom(Mathf.RoundToInt(_renderZoom));
        }

        OnZoomChange.Invoke();
    }

    // 현재 중심/타일 줌으로 타일 범위를 다시 계산
    public void RefreshTiles()
    {
        if (!_isInitialized) return;

        UpdateMap(_mapManager.CenterLatitudeLongitude, _tileZoom);
    }

    // 타일 범위 계산(UpdateTileExtent)이 카메라 시야 기준이므로 카메라 위치/각도가 확정된 뒤 호출해야 한다
    void UpdateMap(Vector2d latLon, int tileZoom)
    {
        // M7 layer LOD must be set before the new tiles are requested
        if (_styleController == null && _mapManager != null)
            _styleController = _mapManager.GetComponent<MapStyleController>();
        if (_styleController != null)
            _styleController.ApplyLodForTileZoom(tileZoom);

        _mapManager.UpdateMap(latLon, tileZoom);
    }

    // 결산 연출: 여러 지점이 한 화면에 들어오도록 카메라 이동.
    // 목표 줌을 한 번에 계산하고, 맵은 연출 시작 시 한 번만(재중심 + 최종 타일 줌) 갱신한 뒤 카메라만 보간한다.
    // 보간 중 새로 보이는 영역의 타일은 QuadTreeTileProvider가 카메라 이동을 감지해 로드한다
    public IEnumerator FlyToFit(Vector2d center, IReadOnlyList<Vector2d> points, float padding = 1.3f, float smoothTime = 0.6f)
    {
        SetFollowingPlayer(false);
        StopCameraResetRoutine();
        _isFlying = true;
        _isResetSmoothing = false;

        // 맵 중심이 바뀌면 월드 좌표가 이동하므로 시작 시점을 위경도로 기억해둔다
        Vector3 startFocus = GetCameraGroundFocus();
        Vector2d startGeo = _mapManager.WorldToGeoPosition(startFocus);

        // 월드 스케일은 줌/중심과 무관하게 고정이므로 현재 카메라 yaw 기준으로 핀들의 화면 폭/깊이 투영 범위를 계산
        Vector3 centerWorld = _mapManager.GeoToWorldPosition(center, false);
        Vector3 yawRight = Quaternion.Euler(0f, RenderYaw(), 0f) * Vector3.right;
        Vector3 yawForward = Quaternion.Euler(0f, RenderYaw(), 0f) * Vector3.forward;
        float halfWidth = 0f;
        float halfDepth = 0f;
        foreach (Vector2d point in points)
        {
            Vector3 offset = _mapManager.GeoToWorldPosition(point, false) - centerWorld;
            halfWidth = Mathf.Max(halfWidth, Mathf.Abs(Vector3.Dot(offset, yawRight)));
            halfDepth = Mathf.Max(halfDepth, Mathf.Abs(Vector3.Dot(offset, yawForward)));
        }

        float referenceBase = _baseDistance > 0f ? _baseDistance : _baseHeight;
        float halfFovRad = _referenceCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float targetZoom = MapZoomLogic.FitZoomForBounds(
            halfWidth, halfDepth, _referenceCamera.aspect, Mathf.Tan(halfFovRad),
            Mathf.Sin(_settlementPitch * Mathf.Deg2Rad), Mathf.Max(padding, 1.45f),
            referenceBase, _referenceZoom, _minZoom, _maxZoom);
        // 월드 스케일 연출이면 틸트 대신 탑다운으로
        float flyPitch = Mathf.Max(_settlementPitch, PitchForZoom(targetZoom));

        // 맵을 핀 중심으로 재중심하고 타일 줌을 최종 값으로. 재중심으로 바뀐 월드 좌표에 맞춰 시작 위치 복원
        _tileZoom = Mathf.RoundToInt(targetZoom);
        UpdateMap(center, _tileZoom);

        Vector3 targetWorld = _mapManager.GeoToWorldPosition(center, false);
        Vector3 currentPivot = _mapManager.GeoToWorldPosition(startGeo, false);

        Vector3 velocity = Vector3.zero;
        float zoomVelocity = 0f;
        float pitchVelocity = 0f;
        float lookAheadVelocity = 0f;
        float elapsed = 0f;
        float maxDuration = smoothTime * 5f;

        while (elapsed < maxDuration)
        {
            elapsed += Time.deltaTime;

            currentPivot = Vector3.SmoothDamp(currentPivot, targetWorld, ref velocity, smoothTime);
            _renderZoom = Mathf.SmoothDamp(_renderZoom, targetZoom, ref zoomVelocity, smoothTime);
            _currentPitch = Mathf.SmoothDamp(_currentPitch, flyPitch, ref pitchVelocity, smoothTime);
            _currentLookAhead = Mathf.SmoothDamp(_currentLookAhead, 0f, ref lookAheadVelocity, smoothTime);

            ApplyCameraTransform(currentPivot, DistanceForZoom(_renderZoom), _currentPitch, RenderYaw(), _currentLookAhead);
            OnZoomChange.Invoke();

            // SmoothDamp의 꼬리는 눈에 띄지 않으므로 충분히 가까우면 종료
            bool arrived = Mathf.Abs(_renderZoom - targetZoom) < 0.02f
                && Mathf.Abs(_currentPitch - flyPitch) < 0.1f
                && (currentPivot - targetWorld).sqrMagnitude < 0.25f;
            if (arrived) break;

            yield return null;
        }

        _renderZoom = targetZoom;
        _currentPitch = flyPitch;
        _currentLookAhead = 0f;
        ApplyCameraTransform(targetWorld, DistanceForZoom(_renderZoom), _currentPitch, RenderYaw(), _currentLookAhead);
        OnZoomChange.Invoke();

        _isFlying = false;
    }

    void StopCameraResetRoutine()
    {
        if (_cameraResetRoutine != null)
        {
            StopCoroutine(_cameraResetRoutine);
            _cameraResetRoutine = null;
        }
    }

    void SetFollowingPlayer(bool isFollowing)
    {
        _isFollowingPlayer = isFollowing;
        if (_debugReticle != null)
        {
            bool showDebugReticle = !isFollowing
                && Mapbox.Examples.MapPOIManager.Instance != null
                && Mapbox.Examples.MapPOIManager.Instance.PoiDebug;
            _debugReticle.SetActive(showDebugReticle);
        }
        OnFollowModeChanged.Invoke(isFollowing);
    }

    void UpdateCurrentLocation(Location location)
    {
        _currentLocation = location;
    }

    void HandleMouseAndKeyBoard()
    {
        float scrollDelta = Input.GetAxis("Mouse ScrollWheel");
        ZoomMapUsingTouchOrMouse(scrollDelta);

        float xMove = Input.GetAxis("Horizontal");
        if (!Mathf.Approximately(xMove, 0f) && MapZoomLogic.IsOrbitAllowed(_renderZoom))
            _targetYaw += xMove * 90f * Time.deltaTime;

        float zMove = Input.GetAxis("Vertical");
        if (!Mathf.Approximately(zMove, 0f))
            SetRenderZoom(_renderZoom + ScaledZoomDelta(zMove * 1.5f * Time.deltaTime));

        if (Input.GetMouseButtonDown(0) && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
        {
            _shouldDrag = true;
            _mousePositionPrevious = Input.mousePosition;
        }
        else if (Input.GetMouseButton(0) && _shouldDrag)
        {
            float dx = Input.mousePosition.x - _mousePositionPrevious.x;
            if (!Mathf.Approximately(dx, 0f) && MapZoomLogic.IsOrbitAllowed(_renderZoom))
                _targetYaw += (dx / Mathf.Max(Screen.width, 1f)) * _orbitDegreesPerScreenWidth;
            _mousePositionPrevious = Input.mousePosition;
        }
        else
        {
            _shouldDrag = false;
        }
    }

    void HandleTouch()
    {
        float zoomFactor = 0.0f;
        switch (Input.touchCount)
        {
            case 1:
                {
                    Touch touch = Input.GetTouch(0);
                    if (touch.phase == TouchPhase.Moved && MapZoomLogic.IsOrbitAllowed(_renderZoom))
                    {
                        _targetYaw += (touch.deltaPosition.x / Mathf.Max(Screen.width, 1f)) * _orbitDegreesPerScreenWidth;
                    }
                }
                break;
            case 2:
                {
                    Touch touchZero = Input.GetTouch(0);
                    Touch touchOne = Input.GetTouch(1);

                    Vector2 touchZeroPrevPos = touchZero.position - touchZero.deltaPosition;
                    Vector2 touchOnePrevPos = touchOne.position - touchOne.deltaPosition;

                    float prevTouchDeltaMag = (touchZeroPrevPos - touchOnePrevPos).magnitude;
                    float touchDeltaMag = (touchZero.position - touchOne.position).magnitude;

                    // 손가락 간격 비율 = 화면 배율. 줌 1단계 = 2배이므로 log2
                    if (prevTouchDeltaMag > 0f && touchDeltaMag > 0f)
                        zoomFactor = Mathf.Log(touchDeltaMag / prevTouchDeltaMag, 2f);
                }
                if (!Mathf.Approximately(zoomFactor, 0f))
                    SetRenderZoom(_renderZoom + ScaledZoomDelta(zoomFactor));
                break;
            default:
                break;
        }
    }

    void ZoomMapUsingTouchOrMouse(float zoomFactor)
    {
        if (Mathf.Approximately(zoomFactor, 0f))
            return;

        SetRenderZoom(_renderZoom + ScaledZoomDelta(zoomFactor * _zoomSpeed));
    }

    public void SetCameraPosition(Vector3 cameraPoint)
    {
        SetFollowingPlayer(false);
        StopCameraResetRoutine();
        _isResetSmoothing = false;

        if (_referenceCamera != null)
            _referenceCamera.transform.position = new Vector3(cameraPoint.x, _referenceCamera.transform.position.y, cameraPoint.z);
    }

    public void ResetCameraPosition()
    {
        _isFlying = false;
        SetFollowingPlayer(true);

        if (!_isInitialized)
        {
            _renderZoom = Mathf.Clamp(_defaultZoom, _minZoom, _maxZoom);
            _tileZoom = Mathf.RoundToInt(_renderZoom);
            _currentPitch = PitchForZoom(_renderZoom);
            _currentLookAhead = LookAheadForZoom(_renderZoom);
            ApplyCameraFollowTransform();
            return;
        }

        // 맵 재중심 전에 현재 카메라가 바라보는 지면 좌표를 기억 → 플레이어 쪽으로 부드럽게 복귀
        CaptureCameraForGlide();

        _isResetSmoothing = true;
        _zoomSmoothVelocity = 0f;
        _pitchVelocity = 0f;
        _lookAheadVelocity = 0f;

        float targetDefaultZoom = Mathf.Clamp(_defaultZoom, _minZoom, _maxZoom);
        _tileZoom = Mathf.RoundToInt(targetDefaultZoom);

        if (_playerFollower != null && _playerFollower.HasFix)
        {
            UpdateMap(_playerFollower.FilteredLocation, _tileZoom);
        }
        else if (_currentLocation.Provider != null)
        {
            UpdateMap(_currentLocation.LatitudeLongitude, _tileZoom);
        }
        else
        {
            RefreshTiles();
        }
    }

    Vector3 GetCameraGroundFocus()
    {
        if (_referenceCamera == null)
            return Vector3.zero;

        Ray centerRay = _referenceCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        if (_groundPlane.Raycast(centerRay, out float hitDist) && hitDist > 0f && hitDist < 5000f)
            return centerRay.GetPoint(hitDist);

        Vector3 camPos = _referenceCamera.transform.position;
        return new Vector3(camPos.x, 0f, camPos.z);
    }

    void CaptureCameraForGlide()
    {
        _hasCameraMeters = false;
        _cameraFollowVelocity = Vector2.zero;

        if (!_isInitialized || _playerFollower == null || !_playerFollower.HasFix || _referenceCamera == null) return;

        Vector3 groundFocus = GetCameraGroundFocus();
        Vector3 playerPos = _playerCharacter != null ? _playerCharacter.transform.position : Vector3.zero;
        float dx = groundFocus.x - playerPos.x;
        float dz = groundFocus.z - playerPos.z;

        // 화면 밖만큼 멀면 지나가는 경로의 타일을 전부 로드하게 되므로 그냥 즉시 이동
        float visibleHalfExtent = DistanceForZoom(_renderZoom) * Mathf.Tan(_referenceCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.5f;
        if (dx * dx + dz * dz > visibleHalfExtent * visibleHalfExtent) return;

        _cameraMeters = Conversions.LatLonToMeters(_mapManager.WorldToGeoPosition(groundFocus));
        _hasCameraMeters = true;
    }
}
