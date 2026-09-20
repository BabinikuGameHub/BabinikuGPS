using Mapbox.Unity.Location;
using Mapbox.Unity.Map;
using Mapbox.Unity.Utilities;
using Mapbox.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

// Mapbox 예제(QuadTreeCameraMovement)에서 분리한 맵 카메라 조작 스크립트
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

    // 기준 줌(_referenceZoom)일 때의 카메라 높이. 줌 1단계 = 높이 2배
    [SerializeField]
    float _baseHeight = 100f;

    [Header("Zoom")]
    [SerializeField] float _defaultZoom = 17f;
    [SerializeField] float _minZoom = 14f;
    [SerializeField] float _maxZoom = 19f;

    // 렌더 줌과 타일 줌 차이가 이 값을 넘을 때만 타일 줌 변경 (0.5 초과로 둬서 경계에서 매 프레임 재구축 방지).
    // 같은 타일 줌 안에서의 시야 변화는 QuadTreeTileProvider가 카메라 이동을 감지해 알아서 타일 범위를 갱신한다
    [SerializeField] float _tileZoomThreshold = 0.6f;

    [Header("Follow")]
    // 플레이어 캐릭터(PlayerLocationFollower의 스무딩)보다 크게 둬서 카메라가 살짝 뒤따라오게
    [SerializeField] float _followSmoothTime = 0.6f;

    // 맵 월드 스케일의 기준 줌. 맵 초기화 시 AbstractMap.InitialZoom으로 덮어씀
    int _referenceZoom = 17;

    float _renderZoom = 17f;   // 연속값. 카메라 높이를 결정
    int _tileZoom = 17;        // 정수. 맵 타일 해상도를 결정

    float _defaultFarClip;
    bool _isFlying;

    PlayerLocationFollower _playerFollower;
    // 추종 중 카메라 위치(메르카토르 미터). 맵 재중심에 영향받지 않도록 위경도 공간에서 보간
    Vector2d _cameraMeters;
    Vector2 _cameraFollowVelocity;
    bool _hasCameraMeters;

    public float Zoom => _renderZoom;

    public UnityEvent OnZoomChange;

    // true = 플레이어 추종, false = 수동 조작(디버그 핀 모드)
    public UnityEvent<bool> OnFollowModeChanged = new();

    public bool IsFollowingPlayer => _isFollowingPlayer;

    private bool _isFollowingPlayer;
    private Vector3 _origin;
    private Vector3 _mousePosition;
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
            _defaultFarClip = _referenceCamera.farClipPlane;
    }

    void Start()
    {
        if (null == _referenceCamera)
        {
            _referenceCamera = GetComponent<Camera>();
            if (null == _referenceCamera) { Debug.LogErrorFormat("{0}: reference camera not set", this.GetType().Name); }
        }
        _mapManager.OnInitialized += () =>
        {
            _isInitialized = true;
            _referenceZoom = _mapManager.InitialZoom;
            _tileZoom = _mapManager.AbsoluteZoom;
            ApplyCameraHeight();
        };

        _isFollowingPlayer = true;
        _playerFollower = _playerCharacter.GetComponent<PlayerLocationFollower>();
        _locationProvider = LocationProviderFactory.Instance.DefaultLocationProvider;
        _locationProvider.OnLocationUpdated += UpdateCurrentLocation;
    }

    private void OnEnable()
    {
        ResetCameraPosition();
    }

    public void Update()
    {
        if (Input.GetMouseButtonDown(0) && EventSystem.current.IsPointerOverGameObject())
        {
            _dragStartedOnUI = true;
        }

        if (Input.GetMouseButtonUp(0))
        {
            _dragStartedOnUI = false;
        }

        if (_isFollowingPlayer)
            FollowPlayer();
    }

    void FollowPlayer()
    {
        if (!_isInitialized || _playerFollower == null || !_playerFollower.HasFix)
        {
            SetCameraGroundPosition(_playerCharacter.transform.position);
            return;
        }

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

        SetCameraGroundPosition(_mapManager.GeoToWorldPosition(Conversions.MetersToLatLon(_cameraMeters), false));
    }

    // 값이 실제로 바뀔 때만 대입. transform에 쓰기만 해도 hasChanged가 켜져서
    // QuadTreeTileProvider가 그 프레임에 타일 범위를 전부 다시 계산한다
    void SetCameraGroundPosition(Vector3 ground)
    {
        Vector3 current = _referenceCamera.transform.position;
        float dx = ground.x - current.x;
        float dz = ground.z - current.z;
        if (dx * dx + dz * dz < 1e-8f) return;

        _referenceCamera.transform.position = new Vector3(ground.x, current.y, ground.z);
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

    // 렌더 줌 변경. 맵 월드 스케일은 줌과 무관하게 고정이므로 카메라 높이만 바꾸고,
    // 타일 해상도(타일 줌)가 맞지 않게 됐을 때만 맵을 갱신한다
    public void SetRenderZoom(float zoom, bool clampToUserRange = true)
    {
        _renderZoom = clampToUserRange ? Mathf.Clamp(zoom, _minZoom, _maxZoom) : zoom;
        ApplyCameraHeight();

        if (Mathf.Abs(_renderZoom - _tileZoom) >= _tileZoomThreshold)
        {
            // 새 타일이 도착할 때까지 지금 타일을 잔상으로 남겨둔다
            if (MapTileTransition.Instance != null)
                MapTileTransition.Instance.CaptureGhosts();

            _tileZoom = Mathf.RoundToInt(_renderZoom);
            RefreshTiles();
        }

        OnZoomChange.Invoke();
    }

    // 현재 중심/타일 줌으로 타일 범위를 다시 계산
    public void RefreshTiles()
    {
        if (!_isInitialized) return;

        UpdateMap(_mapManager.CenterLatitudeLongitude, _tileZoom);
    }

    // 타일 범위 계산(UpdateTileExtent)이 카메라 시야 기준이므로 카메라 높이가 확정된 뒤 호출해야 한다
    void UpdateMap(Vector2d latLon, int tileZoom)
    {
        _mapManager.UpdateMap(latLon, tileZoom);
    }

    void ApplyCameraHeight()
    {
        float height = _baseHeight * Mathf.Pow(2f, _referenceZoom - _renderZoom);
        Vector3 previousPosition = _referenceCamera.transform.position;
        _referenceCamera.transform.position = new Vector3(previousPosition.x, height, previousPosition.z);

        // 결산 연출처럼 크게 줌아웃할 때 맵이 far plane에 잘리지 않도록
        if (_defaultFarClip > 0f)
            _referenceCamera.farClipPlane = Mathf.Max(_defaultFarClip, height * 1.5f);
    }

    // 결산 연출: 여러 지점이 한 화면에 들어오도록 카메라 이동.
    // 목표 줌을 한 번에 계산하고, 맵은 연출 시작 시 한 번만(재중심 + 최종 타일 줌) 갱신한 뒤 카메라만 보간한다.
    // 보간 중 새로 보이는 영역의 타일은 QuadTreeTileProvider가 카메라 이동을 감지해 로드한다
    public IEnumerator FlyToFit(Vector2d center, IReadOnlyList<Vector2d> points, float padding = 1.3f, float smoothTime = 0.6f)
    {
        SetFollowingPlayer(false);
        StopCameraResetRoutine();
        _isFlying = true;

        Transform cam = _referenceCamera.transform;

        // 맵 중심이 바뀌면 월드 좌표가 이동하므로 시작 시점을 위경도로 기억해둔다
        Vector2d startGeo = _mapManager.WorldToGeoPosition(new Vector3(cam.position.x, 0f, cam.position.z));
        float startZoom = _renderZoom;

        // 월드 스케일은 줌/중심과 무관하게 고정이므로 지금 맵 기준으로 범위를 재도 된다
        Vector3 centerWorld = _mapManager.GeoToWorldPosition(center, false);
        float halfWidth = 0f;
        float halfDepth = 0f;
        foreach (Vector2d point in points)
        {
            Vector3 p = _mapManager.GeoToWorldPosition(point, false);
            halfWidth = Mathf.Max(halfWidth, Mathf.Abs(p.x - centerWorld.x));
            halfDepth = Mathf.Max(halfDepth, Mathf.Abs(p.z - centerWorld.z));
        }

        float tanHalfFov = Mathf.Tan(_referenceCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float requiredHeight = Mathf.Max(halfDepth, halfWidth / _referenceCamera.aspect) * padding / tanHalfFov;
        float targetZoom = _referenceZoom - Mathf.Log(Mathf.Max(requiredHeight, 1f) / _baseHeight, 2f);
        targetZoom = Mathf.Clamp(targetZoom, 2f, _maxZoom);

        // 맵을 핀 중심으로 재중심하고 타일 줌을 최종 값으로. 재중심으로 바뀐 월드 좌표에 맞춰 시작 위치 복원
        _tileZoom = Mathf.RoundToInt(targetZoom);
        UpdateMap(center, _tileZoom);

        Vector3 targetWorld = _mapManager.GeoToWorldPosition(center, false);
        Vector3 startWorld = _mapManager.GeoToWorldPosition(startGeo, false);
        cam.position = new Vector3(startWorld.x, cam.position.y, startWorld.z);

        Vector3 velocity = Vector3.zero;
        float zoomVelocity = 0f;
        float elapsed = 0f;
        float maxDuration = smoothTime * 5f;

        while (elapsed < maxDuration)
        {
            elapsed += Time.deltaTime;

            Vector3 flat = new Vector3(cam.position.x, 0f, cam.position.z);
            flat = Vector3.SmoothDamp(flat, new Vector3(targetWorld.x, 0f, targetWorld.z), ref velocity, smoothTime);
            cam.position = new Vector3(flat.x, cam.position.y, flat.z);

            _renderZoom = Mathf.SmoothDamp(_renderZoom, targetZoom, ref zoomVelocity, smoothTime);
            ApplyCameraHeight();
            OnZoomChange.Invoke();

            // SmoothDamp의 꼬리는 눈에 띄지 않으므로 충분히 가까우면 종료
            bool arrived = Mathf.Abs(_renderZoom - targetZoom) < 0.02f
                && (flat - new Vector3(targetWorld.x, 0f, targetWorld.z)).sqrMagnitude < 0.25f;
            if (arrived) break;

            yield return null;
        }

        _renderZoom = targetZoom;
        cam.position = new Vector3(targetWorld.x, cam.position.y, targetWorld.z);
        ApplyCameraHeight();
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
        _debugReticle.SetActive(!isFollowing);
        OnFollowModeChanged.Invoke(isFollowing);
    }

    void UpdateCurrentLocation(Location location)
    {
        _currentLocation = location;
    }

    void HandleMouseAndKeyBoard()
    {
        // zoom
        float scrollDelta = 0.0f;
        scrollDelta = Input.GetAxis("Mouse ScrollWheel");
        ZoomMapUsingTouchOrMouse(scrollDelta);

        //pan keyboard
        float xMove = Input.GetAxis("Horizontal");
        float zMove = Input.GetAxis("Vertical");

        PanMapUsingKeyBoard(xMove, zMove);

        //pan mouse
        PanMapUsingTouchOrMouse();
    }

    void HandleTouch()
    {
        float zoomFactor = 0.0f;
        //pinch to zoom.
        switch (Input.touchCount)
        {
            case 1:
                {
                    PanMapUsingTouchOrMouse();
                }
                break;
            case 2:
                {
                    // Store both touches.
                    Touch touchZero = Input.GetTouch(0);
                    Touch touchOne = Input.GetTouch(1);

                    // Find the position in the previous frame of each touch.
                    Vector2 touchZeroPrevPos = touchZero.position - touchZero.deltaPosition;
                    Vector2 touchOnePrevPos = touchOne.position - touchOne.deltaPosition;

                    // Find the magnitude of the vector (the distance) between the touches in each frame.
                    float prevTouchDeltaMag = (touchZeroPrevPos - touchOnePrevPos).magnitude;
                    float touchDeltaMag = (touchZero.position - touchOne.position).magnitude;

                    // 손가락 간격 비율 = 화면 배율. 줌 1단계 = 2배이므로 log2
                    if (prevTouchDeltaMag > 0f && touchDeltaMag > 0f)
                        zoomFactor = Mathf.Log(touchDeltaMag / prevTouchDeltaMag, 2f);
                }
                if (!Mathf.Approximately(zoomFactor, 0f))
                    SetRenderZoom(_renderZoom + zoomFactor);
                break;
            default:
                break;
        }
    }

    void ZoomMapUsingTouchOrMouse(float zoomFactor)
    {
        if (Mathf.Approximately(zoomFactor, 0f))
            return;

        SetRenderZoom(_renderZoom + zoomFactor * _zoomSpeed);
    }

    void PanMapUsingKeyBoard(float xMove, float zMove)
    {
        if (Math.Abs(xMove) > 0.0f || Math.Abs(zMove) > 0.0f)
        {
            // Get the number of degrees in a tile at the current zoom level.
            // Divide it by the tile width in pixels ( 256 in our case)
            // to get degrees represented by each pixel.
            // Keyboard offset is in pixels, therefore multiply the factor with the offset to move the center.
            float factor = _panSpeed * (Conversions.GetTileScaleInDegrees((float)_mapManager.CenterLatitudeLongitude.x, _mapManager.AbsoluteZoom));

            var latitudeLongitude = new Vector2d(_mapManager.CenterLatitudeLongitude.x + zMove * factor * 2.0f, _mapManager.CenterLatitudeLongitude.y + xMove * factor * 4.0f);

            UpdateMap(latitudeLongitude, _tileZoom);
        }
    }

    void PanMapUsingTouchOrMouse()
    {
        if (_useDegreeMethod)
        {
            UseDegreeConversion();
        }
        else
        {
            UseMeterConversion();
        }
    }

    public void SetCameraPosition(Vector3 cameraPoint)
    {
        SetFollowingPlayer(false);
        StopCameraResetRoutine();

        _referenceCamera.transform.position = new Vector3(cameraPoint.x, _referenceCamera.transform.position.y, cameraPoint.z);
    }

    public void ResetCameraPosition()
    {
        _isFlying = false;
        SetFollowingPlayer(true);

        _renderZoom = Mathf.Clamp(_defaultZoom, _minZoom, _maxZoom);
        _tileZoom = Mathf.RoundToInt(_renderZoom);
        ApplyCameraHeight();
        OnZoomChange.Invoke();

        // 맵 재중심 전에 현재 카메라 위치를 기억 → 플레이어 쪽으로 부드럽게 복귀
        CaptureCameraForGlide();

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

    void CaptureCameraForGlide()
    {
        _hasCameraMeters = false;
        _cameraFollowVelocity = Vector2.zero;

        if (!_isInitialized || _playerFollower == null || !_playerFollower.HasFix) return;

        Vector3 camPos = _referenceCamera.transform.position;
        Vector3 playerPos = _playerCharacter.transform.position;
        float dx = camPos.x - playerPos.x;
        float dz = camPos.z - playerPos.z;

        // 화면 밖만큼 멀면 지나가는 경로의 타일을 전부 로드하게 되므로 그냥 즉시 이동
        float visibleHalfExtent = camPos.y * Mathf.Tan(_referenceCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        if (dx * dx + dz * dz > visibleHalfExtent * visibleHalfExtent) return;

        _cameraMeters = Conversions.LatLonToMeters(_mapManager.WorldToGeoPosition(new Vector3(camPos.x, 0f, camPos.z)));
        _hasCameraMeters = true;
    }

    IEnumerator ResetCameraCoroutine(float time)
    {
        yield return new WaitForSeconds(time);

        ResetCameraPosition();
    }

    void UseMeterConversion()
    {
        if (Input.GetMouseButtonUp(1))
        {
            var mousePosScreen = Input.mousePosition;
            //assign distance of camera to ground plane to z, otherwise ScreenToWorldPoint() will always return the position of the camera
            //http://answers.unity3d.com/answers/599100/view.html
            mousePosScreen.z = _referenceCamera.transform.localPosition.y;
            var pos = _referenceCamera.ScreenToWorldPoint(mousePosScreen);

            var latlongDelta = _mapManager.WorldToGeoPosition(pos);
            Debug.Log("Latitude: " + latlongDelta.x + " Longitude: " + latlongDelta.y);
        }

        if (Input.GetMouseButton(0) && !EventSystem.current.IsPointerOverGameObject())
        {
            SetFollowingPlayer(false);

            StopCameraResetRoutine();
            _cameraResetRoutine = StartCoroutine(ResetCameraCoroutine(5));

            var mousePosScreen = Input.mousePosition;
            //assign distance of camera to ground plane to z, otherwise ScreenToWorldPoint() will always return the position of the camera
            //http://answers.unity3d.com/answers/599100/view.html
            mousePosScreen.z = _referenceCamera.transform.localPosition.y;
            _mousePosition = _referenceCamera.ScreenToWorldPoint(mousePosScreen);

            if (_shouldDrag == false)
            {
                _shouldDrag = true;
                _origin = _referenceCamera.ScreenToWorldPoint(mousePosScreen);
            }
        }
        else
        {
            _shouldDrag = false;
        }

        if (_shouldDrag == true)
        {
            var changeFromPreviousPosition = _mousePositionPrevious - _mousePosition;
            if (Mathf.Abs(changeFromPreviousPosition.x) > 0.0f || Mathf.Abs(changeFromPreviousPosition.y) > 0.0f)
            {
                _mousePositionPrevious = _mousePosition;
                var offset = _origin - _mousePosition;

                if (Mathf.Abs(offset.x) > 0.0f || Mathf.Abs(offset.z) > 0.0f)
                {
                    if (null != _mapManager)
                    {
                        float factor = _panSpeed;

                        var latlongDelta = Conversions.MetersToLatLon(new Vector2d(offset.x * factor, offset.z * factor));
                        var newLatLong = _mapManager.CenterLatitudeLongitude + latlongDelta;

                        UpdateMap(newLatLong, _tileZoom);
                    }
                }
                _origin = _mousePosition;
            }
            else
            {
                if (EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }
                _mousePositionPrevious = _mousePosition;
                _origin = _mousePosition;
            }
        }
    }

    void UseDegreeConversion()
    {
        if (Input.GetMouseButton(0) && !EventSystem.current.IsPointerOverGameObject())
        {
            var mousePosScreen = Input.mousePosition;
            //assign distance of camera to ground plane to z, otherwise ScreenToWorldPoint() will always return the position of the camera
            //http://answers.unity3d.com/answers/599100/view.html
            mousePosScreen.z = _referenceCamera.transform.localPosition.y;
            _mousePosition = _referenceCamera.ScreenToWorldPoint(mousePosScreen);

            if (_shouldDrag == false)
            {
                _shouldDrag = true;
                _origin = _referenceCamera.ScreenToWorldPoint(mousePosScreen);
            }
        }
        else
        {
            _shouldDrag = false;
        }

        if (_shouldDrag == true)
        {
            var changeFromPreviousPosition = _mousePositionPrevious - _mousePosition;
            if (Mathf.Abs(changeFromPreviousPosition.x) > 0.0f || Mathf.Abs(changeFromPreviousPosition.y) > 0.0f)
            {
                _mousePositionPrevious = _mousePosition;
                var offset = _origin - _mousePosition;

                if (Mathf.Abs(offset.x) > 0.0f || Mathf.Abs(offset.z) > 0.0f)
                {
                    if (null != _mapManager)
                    {
                        // Get the number of degrees in a tile at the current zoom level.
                        // Divide it by the tile width in pixels ( 256 in our case)
                        // to get degrees represented by each pixel.
                        // Mouse offset is in pixels, therefore multiply the factor with the offset to move the center.
                        float factor = _panSpeed * Conversions.GetTileScaleInDegrees((float)_mapManager.CenterLatitudeLongitude.x, _mapManager.AbsoluteZoom) / _mapManager.UnityTileSize;

                        var latitudeLongitude = new Vector2d(_mapManager.CenterLatitudeLongitude.x + offset.z * factor, _mapManager.CenterLatitudeLongitude.y + offset.x * factor);
                        UpdateMap(latitudeLongitude, _tileZoom);
                    }
                }
                _origin = _mousePosition;
            }
            else
            {
                if (EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }
                _mousePositionPrevious = _mousePosition;
                _origin = _mousePosition;
            }
        }
    }

    private Vector3 getGroundPlaneHitPoint(Ray ray)
    {
        float distance;
        if (!_groundPlane.Raycast(ray, out distance)) { return Vector3.zero; }
        return ray.GetPoint(distance);
    }
}
