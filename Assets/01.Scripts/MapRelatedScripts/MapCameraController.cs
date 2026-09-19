using Mapbox.Unity.Location;
using Mapbox.Unity.Map;
using Mapbox.Unity.Utilities;
using Mapbox.Utils;
using System;
using System.Collections;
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

    // InitialZoom 기준 카메라 높이. 줌 1단계 = 높이 2배
    [SerializeField]
    float _baseHeight = 100f;

    private float _zoom;

    public float Zoom
    {
        get
        {
            return _zoom;
        }
        set
        {
            _zoom = value;
            OnZoomChange.Invoke();
        }
    }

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
        };

        _isFollowingPlayer = true;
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
            _referenceCamera.transform.position = new Vector3(_playerCharacter.transform.position.x, _referenceCamera.transform.position.y, _playerCharacter.transform.position.z);
    }

    private void LateUpdate()
    {
        if (!_isInitialized) { return; }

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

    // 맵 월드 스케일은 줌과 무관하게 고정이므로 줌은 카메라 높이로 표현한다.
    // 타일 범위 계산(UpdateTileExtent)이 카메라 시야 기준이라 높이를 먼저 맞춘 뒤 UpdateMap 해야 한다
    public void UpdateMap(Vector2d latLon, float zoom)
    {
        ApplyCameraHeight(zoom);
        _mapManager.UpdateMap(latLon, zoom);
    }

    public void UpdateMap(float zoom)
    {
        UpdateMap(_mapManager.CenterLatitudeLongitude, zoom);
    }

    void ApplyCameraHeight(float zoom)
    {
        float differenceInZoom = zoom - _mapManager.InitialZoom;
        Vector3 previousPosition = _referenceCamera.transform.position;
        _referenceCamera.transform.position = new Vector3(previousPosition.x, _baseHeight * Mathf.Pow(2, -differenceInZoom), previousPosition.z);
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

                    // Find the difference in the distances between each frame.
                    zoomFactor = 0.01f * (touchDeltaMag - prevTouchDeltaMag);
                }
                ZoomMapUsingTouchOrMouse(zoomFactor);
                break;
            default:
                break;
        }
    }

    void ZoomMapUsingTouchOrMouse(float zoomFactor)
    {
        if (zoomFactor == 0)
            return;

        Zoom = Mathf.Max(0.0f, Mathf.Min(_mapManager.Zoom + zoomFactor * _zoomSpeed, 21.0f));

        float differenceInZoom = Zoom - _mapManager.Zoom;

        if (Math.Abs(differenceInZoom) > 0.0f)
        {
            UpdateMap(_mapManager.CenterLatitudeLongitude, Zoom);
        }

        OnZoomChange.Invoke();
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

            UpdateMap(latitudeLongitude, _mapManager.Zoom);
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

        _referenceCamera.transform.position = new Vector3(cameraPoint.x, _referenceCamera.transform.position.y, cameraPoint.z);
    }

    public void ResetCameraPosition()
    {
        SetFollowingPlayer(true);

        Zoom = 17f;

        if (_currentLocation.Provider != null)
        {
            UpdateMap(_currentLocation.LatitudeLongitude, Zoom);
        }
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

            if (_cameraResetRoutine != null)
            {
                StopCoroutine(_cameraResetRoutine);
            }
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

                        UpdateMap(newLatLong, _mapManager.Zoom);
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
                        UpdateMap(latitudeLongitude, _mapManager.Zoom);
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
