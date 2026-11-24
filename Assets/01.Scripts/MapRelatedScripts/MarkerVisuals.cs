using System.Collections;
using UnityEngine;

// 맵 위 캐릭터 연출: 접지 그림자, 보빙, 스폰 팝 + 먼지
// 빌보드된 스프라이트 자식(Sprite)을 기준으로 동작한다
public class MarkerVisuals : MonoBehaviour
{
    [SerializeField] SpriteRenderer _spriteRenderer;

    [Header("Shadow")]
    [SerializeField] bool _useShadow = true;
    [SerializeField] Color _shadowColor = new Color(0f, 0f, 0f, 0.3f);
    // 스프라이트 폭 대비 그림자 크기
    [SerializeField] Vector2 _shadowSize = new Vector2(0.6f, 0.18f);

    [Header("Bobbing")]
    [SerializeField] bool _useBobbing = true;
    // 스프라이트 높이 대비 진폭 (100px 스프라이트 기준 약 2~3px)
    [SerializeField] float _bobAmplitude = 0.025f;
    [SerializeField] float _bobSpeed = 2.2f;

    [Header("Spawn")]
    [SerializeField] float _popDuration = 0.45f;
    [SerializeField] int _dustCount = 6;
    [SerializeField] Color _dustColor = new Color(0.85f, 0.8f, 0.7f, 0.7f);

    static Sprite _softCircle;

    Transform _spriteTransform;
    Vector3 _spriteBaseLocalPosition;
    Vector3 _spriteBaseLocalScale;
    Transform _shadowRoot;
    float _phase;
    Coroutine _popRoutine;

    private void Awake()
    {
        if (_spriteRenderer == null)
            _spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        _spriteTransform = _spriteRenderer.transform;
        _spriteBaseLocalPosition = _spriteTransform.localPosition;
        _spriteBaseLocalScale = _spriteTransform.localScale;

        // 같은 박자로 움직이면 기계적으로 보이므로 캐릭터마다 위상을 다르게
        _phase = Random.Range(0f, Mathf.PI * 2f);
    }

    private void Start()
    {
        // 스프라이트는 Instantiate 직후 InitializeFromPOIData에서 정해지므로 크기 계산은 Start에서
        if (_useShadow)
            CreateShadow();
    }

    private void LateUpdate()
    {
        if (!_useBobbing || _popRoutine != null) return;

        Camera cam = GameManager.ActiveCamera;
        if (cam == null) return;

        _spriteTransform.localPosition = _spriteBaseLocalPosition + BobOffset(cam);
    }

    // 화면 위쪽(카메라 up) 방향으로만 움직여서 그림자는 제자리에 남는다
    Vector3 BobOffset(Camera cam)
    {
        float bob = (Mathf.Sin(Time.time * _bobSpeed + _phase) * 0.5f + 0.5f) * _bobAmplitude * SpriteLocalHeight();
        Vector3 up = transform.InverseTransformDirection(cam.transform.up);
        return up * bob;
    }

    float SpriteLocalHeight()
    {
        if (_spriteRenderer.sprite == null) return 0f;
        return _spriteRenderer.sprite.bounds.size.y * _spriteBaseLocalScale.y;
    }

    void CreateShadow()
    {
        if (_spriteRenderer.sprite == null) return;

        // 스프라이트와 같은 자세의 형제 오브젝트를 만들어 발밑에 타원을 둔다 (빌보드 평면 기준)
        GameObject root = new GameObject("Shadow");
        _shadowRoot = root.transform;
        _shadowRoot.SetParent(transform, false);
        _shadowRoot.localPosition = _spriteBaseLocalPosition;
        _shadowRoot.localRotation = _spriteTransform.localRotation;
        _shadowRoot.localScale = _spriteBaseLocalScale;
        root.AddComponent<BillboardScript>();

        Bounds bounds = _spriteRenderer.sprite.bounds;
        GameObject ellipse = new GameObject("Ellipse");
        ellipse.transform.SetParent(_shadowRoot, false);
        ellipse.transform.localPosition = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.04f, 0.01f);
        ellipse.transform.localScale = SizeFor(bounds.size.x * _shadowSize.x, bounds.size.x * _shadowSize.y);

        SpriteRenderer shadowRenderer = ellipse.AddComponent<SpriteRenderer>();
        shadowRenderer.sprite = SoftCircle;
        if (_spriteRenderer.sharedMaterial != null)
            shadowRenderer.sharedMaterial = _spriteRenderer.sharedMaterial;
        shadowRenderer.color = _shadowColor;
        shadowRenderer.sortingLayerID = _spriteRenderer.sortingLayerID;
        shadowRenderer.sortingOrder = _spriteRenderer.sortingOrder - 1;
    }

    // 새로 꽂은 핀에서만 호출 (로드 시에는 연출 없음)
    public void PlaySpawnEffect()
    {
        if (_popRoutine != null)
            StopCoroutine(_popRoutine);
        _popRoutine = StartCoroutine(PopRoutine());

        if (_spriteRenderer.sprite != null)
            StartCoroutine(DustRoutine());
    }

    IEnumerator PopRoutine()
    {
        float elapsed = 0f;
        while (elapsed < _popDuration)
        {
            float t = elapsed / _popDuration;

            // 빠르게 커지면서 늘어났다가(stretch) 찌그러지고(squash) 감쇠하며 안정
            float grow = Mathf.Clamp01(t * 4f);
            float wobble = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * 0.3f;
            _spriteTransform.localScale = Vector3.Scale(_spriteBaseLocalScale, new Vector3(grow * (1f - wobble), grow * (1f + wobble), 1f));

            elapsed += Time.deltaTime;
            yield return null;
        }

        _spriteTransform.localScale = _spriteBaseLocalScale;
        _popRoutine = null;
    }

    IEnumerator DustRoutine()
    {
        // 그림자가 아직 없으면(Start 전) 한 프레임 대기
        if (_shadowRoot == null)
            yield return null;

        Transform parent = _shadowRoot != null ? _shadowRoot : _spriteTransform;
        Bounds bounds = _spriteRenderer.sprite.bounds;
        Vector3 feet = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.04f, -0.01f);
        float puffSize = bounds.size.x * 0.18f;
        float spread = bounds.size.x * 0.55f;
        const float duration = 0.5f;

        SpriteRenderer[] puffs = new SpriteRenderer[_dustCount];
        Vector3[] directions = new Vector3[_dustCount];
        for (int i = 0; i < _dustCount; i++)
        {
            GameObject puff = new GameObject("Dust");
            puff.transform.SetParent(parent, false);
            puff.transform.localPosition = feet;

            SpriteRenderer puffRenderer = puff.AddComponent<SpriteRenderer>();
            puffRenderer.sprite = SoftCircle;
            if (_spriteRenderer.sharedMaterial != null)
                puffRenderer.sharedMaterial = _spriteRenderer.sharedMaterial;
            puffRenderer.color = _dustColor;
            puffRenderer.sortingLayerID = _spriteRenderer.sortingLayerID;
            puffRenderer.sortingOrder = _spriteRenderer.sortingOrder + 1;
            puffs[i] = puffRenderer;

            // 발밑에서 좌우로 퍼지고 살짝 떠오름
            float angle = Mathf.Lerp(-20f, 200f, (i + Random.value * 0.5f) / _dustCount) * Mathf.Deg2Rad;
            directions[i] = new Vector3(Mathf.Cos(angle), Mathf.Abs(Mathf.Sin(angle)) * 0.35f, 0f);
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            float t = elapsed / duration;
            float ease = 1f - (1f - t) * (1f - t);
            for (int i = 0; i < puffs.Length; i++)
            {
                Transform puffTransform = puffs[i].transform;
                puffTransform.localPosition = feet + directions[i] * spread * ease;
                float size = puffSize * Mathf.Lerp(0.6f, 1.3f, ease);
                puffTransform.localScale = SizeFor(size, size);

                Color c = _dustColor;
                c.a *= 1f - t;
                puffs[i].color = c;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        foreach (SpriteRenderer puff in puffs)
            Destroy(puff.gameObject);
    }

    // SoftCircle 스프라이트(1 x 1 유닛)를 원하는 로컬 크기로
    static Vector3 SizeFor(float width, float height)
    {
        return new Vector3(width, height, 1f);
    }

    // 가장자리가 부드러운 흰색 원. 런타임에 한 번만 생성해서 공유
    static Sprite SoftCircle
    {
        get
        {
            if (_softCircle != null) return _softCircle;

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[size * size];
            float radius = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - radius) / radius;
                    float dy = (y + 0.5f - radius) / radius;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - Mathf.SmoothStep(0.55f, 1f, d));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            _softCircle = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return _softCircle;
        }
    }
}
