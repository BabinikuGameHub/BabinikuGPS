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

    [Header("Smoothing")]
    [SerializeField] float _smoothTime = 0.45f;
    // 이 속도(m/s) 이상으로 좌우 이동할 때만 스프라이트 방향 전환
    [SerializeField] float _flipSpeedThreshold = 0.3f;

    bool _isInitialized;
    bool _hasFix;

    Vector2d _filteredMeters;      // 필터링된 목표 위치
    Vector2d _displayMeters;       // 화면에 보이는 위치
    Vector2 _velocity;             // _displayMeters - _filteredMeters 오프셋의 SmoothDamp 속도

    Vector2d _lastAcceptedMeters;
    float _lastAcceptedTime;
    int _rejectedCount;

    bool _initialFlipX;
    Vector3 _lastWorldPosition;
    bool _hasWorldPosition;

    public bool HasFix => _hasFix;
    public Vector2d FilteredLocation => Conversions.MetersToLatLon(_filteredMeters);
    public Vector2d DisplayMeters => _displayMeters;

    ILocationProvider _locationProvider;

    private void Awake()
    {
        Instance = this;

        if (_sprite == null)
            _sprite = GetComponentInChildren<SpriteRenderer>();
        if (_sprite != null)
            _initialFlipX = _sprite.flipX;
    }

    private void Start()
    {
        if (_map == null)
            _map = LocationProviderFactory.Instance.mapManager;

        _map.OnInitialized += () => _isInitialized = true;

        _locationProvider = LocationProviderFactory.Instance.DefaultLocationProvider;
        _locationProvider.OnLocationUpdated += OnLocationUpdated;
    }

    private void OnDestroy()
    {
        if (_locationProvider != null)
            _locationProvider.OnLocationUpdated -= OnLocationUpdated;
    }

    void OnLocationUpdated(Location location)
    {
        if (!location.IsLocationUpdated) return;

        Vector2d fixMeters = Conversions.LatLonToMeters(location.LatitudeLongitude);
        float now = Time.realtimeSinceStartup;

        if (!_hasFix)
        {
            _filteredMeters = fixMeters;
            _displayMeters = fixMeters;
            _velocity = Vector2.zero;
            AcceptFix(fixMeters, now);
            _hasFix = true;
            return;
        }

        // 속도 게이트: 실내/건물 사이에서 튀는 픽스 폐기
        float elapsed = Mathf.Max(now - _lastAcceptedTime, 0.1f);
        double groundDistance = GroundDistanceMeters(_lastAcceptedMeters, fixMeters, location.LatitudeLongitude.x);
        bool tooFast = groundDistance / elapsed > _maxSpeedMetersPerSecond;
        bool rejectedTooLong = _rejectedCount >= _maxRejectedFixes || now - _lastAcceptedTime > _maxRejectSeconds;

        if (tooFast && !rejectedTooLong)
        {
            _rejectedCount++;
            return;
        }

        // 정확도가 나쁜 픽스일수록 적게 반영하는 저역통과 필터
        double blend = Mathf.Clamp01(_referenceAccuracy / Mathf.Max(location.Accuracy, 1f)) * _maxBlend;
        if (tooFast)
        {
            // 오래 폐기된 끝에 받아들이는 경우는 실제로 멀리 이동한 것이므로 바로 따라간다
            blend = 1.0;
        }

        _filteredMeters = new Vector2d(
            _filteredMeters.x + (fixMeters.x - _filteredMeters.x) * blend,
            _filteredMeters.y + (fixMeters.y - _filteredMeters.y) * blend);

        AcceptFix(fixMeters, now);
    }

    void AcceptFix(Vector2d fixMeters, float time)
    {
        _lastAcceptedMeters = fixMeters;
        _lastAcceptedTime = time;
        _rejectedCount = 0;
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

    // 메르카토르 미터 거리를 실제 지표 거리로 환산
    static double GroundDistanceMeters(Vector2d a, Vector2d b, double latitude)
    {
        double dx = b.x - a.x;
        double dy = b.y - a.y;
        return System.Math.Sqrt(dx * dx + dy * dy) * System.Math.Cos(latitude * Mathf.Deg2Rad);
    }
}
