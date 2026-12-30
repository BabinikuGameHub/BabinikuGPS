using BabinikuGPS.Core;
using Mapbox.Unity.Location;
using Mapbox.Unity.Map;
using Mapbox.Unity.Utilities;
using Mapbox.Utils;
using UnityEngine;

// GPS 원본 좌표를 필터링해서 플레이어 캐릭터를 부드럽게 이동시킨다.
// (ImmediatePositionWithLocationProvider 대체)
// 상태는 위경도/메르카토르 미터로 들고 있고 매 프레임 월드 좌표로 변환하므로,
// 맵이 재중심(UpdateMap)되어 월드 좌표가 바뀌어도 캐릭터가 미끄러지지 않는다
public class PlayerLocationFollower : MonoBehaviour
{
    public static PlayerLocationFollower Instance;

    [SerializeField] AbstractMap _map;
    [SerializeField] SpriteRenderer _sprite;

    [Header("Filter")]
    // 이 정확도(m)일 때 필터 계수가 최대. 정확도가 나쁠수록 새 픽스를 적게 반영
    [SerializeField] float _referenceAccuracy = 20f;
    [SerializeField] float _maxBlend = 0.5f;
    // 직전 픽스 대비 이 속도를 넘는 이동은 노이즈로 보고 폐기
    [SerializeField] float _maxSpeedMetersPerSecond = 15f;
    // 연속으로 이만큼 폐기되거나 이 시간 동안 채택이 없으면 실제 이동으로 보고 받아들임
    [SerializeField] int _maxRejectedFixes = 5;
    [SerializeField] float _maxRejectSeconds = 10f;
    [SerializeField] float _jitterDeadbandMeters = 1.5f;

    [Header("Smoothing")]
    [SerializeField] float _smoothTime = 0.45f;
    // 이 속도(m/s) 이상으로 좌우 이동할 때만 스프라이트 방향 전환
    [SerializeField] float _flipSpeedThreshold = 0.3f;

    bool _isInitialized;
    bool _hasFix;

    GpsPositionFilter _filter;
    Vector2d _filteredMeters;      // 필터링된 목표 위치
    Vector2d _displayMeters;       // 화면에 보이는 위치
    Vector2 _velocity;             // _displayMeters - _filteredMeters 오프셋의 SmoothDamp 속도

    bool _initialFlipX;
    Vector3 _lastWorldPosition;
    bool _hasWorldPosition;

    public bool HasFix => _hasFix;
    public Vector2d FilteredLocation => Conversions.MetersToLatLon(_filteredMeters);
    public Vector2d DisplayMeters => _displayMeters;
    public double LastFixAgeSeconds => _hasFix && _filter != null
        ? Time.realtimeSinceStartupAsDouble - _filter.LastAcceptedTime
        : double.PositiveInfinity;
    public float LastFixAccuracyMeters => _hasFix && _filter != null
        ? _filter.LastAcceptedAccuracyMeters
        : 0f;

    ILocationProvider _locationProvider;

    private void Awake()
    {
        Instance = this;
        EnsureFilter();

        if (_sprite == null)
            _sprite = GetComponentInChildren<SpriteRenderer>();
        if (_sprite != null)
            _initialFlipX = _sprite.flipX;
    }

    private void Start()
    {
        if (_map == null)
            _map = LocationProviderFactory.Instance.mapManager;

        _map.OnInitialized += HandleMapInitialized;

        _locationProvider = LocationProviderFactory.Instance.DefaultLocationProvider;
        _locationProvider.OnLocationUpdated += OnLocationUpdated;

        // Seed from CurrentLocation if the provider already emitted its initial cached fix during OnEnable.
        ProcessLocation(_locationProvider.CurrentLocation, allowStaleInitialFix: true);
    }

    private void HandleMapInitialized() => _isInitialized = true;

    private void OnDestroy()
    {
        if (!ReferenceEquals(_map, null))
            _map.OnInitialized -= HandleMapInitialized;
        if (_locationProvider != null)
            _locationProvider.OnLocationUpdated -= OnLocationUpdated;
    }

    void OnLocationUpdated(Location location)
    {
        ProcessLocation(location, allowStaleInitialFix: !_hasFix);
    }

    void EnsureFilter()
    {
        GpsFilterConfig cfg = new GpsFilterConfig(
            referenceAccuracyMeters: _referenceAccuracy,
            maxBlend: _maxBlend,
            maxSpeedMetersPerSecond: _maxSpeedMetersPerSecond,
            maxRejectedFixes: _maxRejectedFixes,
            maxRejectSeconds: _maxRejectSeconds,
            jitterDeadbandMeters: _jitterDeadbandMeters,
            degradedAccuracyRatio: 3f,
            goodAccuracyThresholdMeters: 30f,
            maxAcceptableAccuracyForJumpMeters: 100f);

        if (_filter == null)
            _filter = new GpsPositionFilter(cfg);
        else
            _filter.UpdateConfig(cfg);
    }

    void ProcessLocation(Location location, bool allowStaleInitialFix)
    {
        EnsureFilter();
        if (!_hasFix && _filter.HasFix)
            _filter.Reset();

        if (!location.IsLocationUpdated && !allowStaleInitialFix)
            return;

        if (!GpsFixLogic.IsValidCoordinate(location.LatitudeLongitude.x, location.LatitudeLongitude.y))
            return;

        Vector2d fixMeters = Conversions.LatLonToMeters(location.LatitudeLongitude);
        bool hadFix = _hasFix;

        if (!_filter.ProcessSample(
                location.LatitudeLongitude.x,
                location.LatitudeLongitude.y,
                fixMeters.x,
                fixMeters.y,
                location.Accuracy,
                Time.realtimeSinceStartupAsDouble))
        {
            return;
        }

        _filteredMeters = new Vector2d(_filter.FilteredX, _filter.FilteredY);
        if (!hadFix)
        {
            _displayMeters = _filteredMeters;
            _velocity = Vector2.zero;
            _hasFix = true;
        }
    }

    private void LateUpdate()
    {
        if (!_isInitialized || !_hasFix) return;

        float dt = Time.deltaTime;
        if (dt > 0f)
        {
            // 절대 좌표(1e7 단위)는 float 정밀도가 부족하므로 목표와의 오프셋만 float로 보간
            Vector2 offset = new Vector2((float)(_displayMeters.x - _filteredMeters.x), (float)(_displayMeters.y - _filteredMeters.y));
            Vector2 newOffset = Vector2.SmoothDamp(offset, Vector2.zero, ref _velocity, _smoothTime);
            _displayMeters = new Vector2d(_filteredMeters.x + newOffset.x, _filteredMeters.y + newOffset.y);
        }

        // 기존 ImmediatePositionWithLocationProvider와 동일하게 localPosition에 대입 (부모 GPSMap은 원점)
        Vector3 worldPosition = _map.GeoToWorldPosition(Conversions.MetersToLatLon(_displayMeters), false);
        if (dt > 0f && _hasWorldPosition)
        {
            Vector3 worldDelta = worldPosition - _lastWorldPosition;
            Camera cam = GameManager.ActiveCamera;
            float horizontalSpeed = cam != null
                ? Vector3.Dot(worldDelta, cam.transform.right) / dt
                : (worldDelta.x / dt);
            UpdateFacing(horizontalSpeed);
        }
        _lastWorldPosition = worldPosition;
        _hasWorldPosition = true;

        if ((transform.localPosition - worldPosition).sqrMagnitude > 1e-8f)
            transform.localPosition = worldPosition;
    }

    void UpdateFacing(float eastVelocityMercator)
    {
        if (_sprite == null) return;

        if (Mathf.Abs(eastVelocityMercator) > _flipSpeedThreshold)
            _sprite.flipX = _initialFlipX ^ (eastVelocityMercator < 0f);
    }
}
