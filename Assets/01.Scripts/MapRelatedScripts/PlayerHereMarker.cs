using BabinikuGPS.Core;
using UnityEngine;

/// <summary>
/// "You are here" cue on the map: a billboarded "현재 위치" label above the player and, on a real
/// device, a flat heading wedge driven by the phone compass. M7 adds world-scale behaviour: the chibi
/// keeps a constant screen size, and below city zoom it is replaced by a single dot.
/// Lives under MapField, so it is only visible while the Map panel is active.
/// </summary>
public class PlayerHereMarker : MonoBehaviour
{
    private const float WedgeHalfAngleDeg = 28f;
    private const int WedgeSteps = 8;
    private const float DotScreenFraction = 0.014f; // dot diameter as a fraction of camera distance

    private TMPro.TextMeshPro _label;
    private Transform _wedge;
    private MeshRenderer _wedgeRenderer;
    private Material _wedgeMaterial;
    private Mesh _wedgeMesh;
    private float _heading;
    private bool _compassOn;

    private SpriteRenderer _dot;
    private Texture2D _dotTexture;
    private Sprite _dotSprite;

    private Transform _playerTransform;
    private Vector3 _playerBaseScale = Vector3.one;
    private Renderer[] _playerRenderers;
    private bool _playerShownAsCharacter = true;

    private void Start()
    {
        Transform parent = transform.parent;

        GameObject labelGo = new GameObject("PlayerHereLabel");
        labelGo.transform.SetParent(parent, false);
        _label = labelGo.AddComponent<TMPro.TextMeshPro>();
        TMPro.TMP_FontAsset font = UiStyleHelper.GetKoreanFont();
        if (font != null)
            _label.font = font;
        _label.text = "현재 위치";
        _label.fontSize = 3.2f;
        _label.alignment = TMPro.TextAlignmentOptions.Center;
        _label.enableWordWrapping = false;
        _label.color = new Color(1f, 0.93f, 0.45f, 1f);
        _label.outlineWidth = 0.35f;
        _label.outlineColor = new Color32(30, 40, 55, 255);
        MeshRenderer labelRenderer = _label.GetComponent<MeshRenderer>();
        ApplySorting(labelRenderer, "Map", 40);

        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            _wedgeMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            GameObject wedgeGo = new GameObject("PlayerHeadingWedge");
            wedgeGo.transform.SetParent(parent, false);
            _wedge = wedgeGo.transform;
            _wedgeMesh = BuildWedgeMesh();
            wedgeGo.AddComponent<MeshFilter>().sharedMesh = _wedgeMesh;
            _wedgeRenderer = wedgeGo.AddComponent<MeshRenderer>();
            _wedgeRenderer.sharedMaterial = _wedgeMaterial;
            _wedgeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _wedgeRenderer.receiveShadows = false;
            ApplySorting(_wedgeRenderer, "Map", 6);
            _wedgeRenderer.enabled = false;
        }

        CreateDot(parent);

        if (Application.isMobilePlatform)
        {
            Input.compass.enabled = true;
            _compassOn = true;
        }
    }

    private void OnDestroy()
    {
        RestorePlayer();
        if (_wedgeMesh != null) Destroy(_wedgeMesh);
        if (_wedgeMaterial != null) Destroy(_wedgeMaterial);
        if (_dotSprite != null) Destroy(_dotSprite);
        if (_dotTexture != null) Destroy(_dotTexture);
        if (_label != null) Destroy(_label.gameObject);
        if (_wedge != null) Destroy(_wedge.gameObject);
        if (_dot != null) Destroy(_dot.gameObject);
    }

    private void OnDisable()
    {
        // Leaving the Map panel: put the chibi back so the next frame starts from a known state.
        RestorePlayer();
    }

    private void LateUpdate()
    {
        PlayerLocationFollower player = PlayerLocationFollower.Instance;
        Camera cam = GameManager.ActiveCamera;
        MapCameraController cc = MapCameraController.Instance;
        bool show = player != null && player.gameObject.activeInHierarchy && cam != null;

        if (_label != null)
            _label.gameObject.SetActive(show);
        if (!show)
        {
            if (_wedgeRenderer != null) _wedgeRenderer.enabled = false;
            if (_dot != null) _dot.enabled = false;
            return;
        }

        Vector3 p = player.transform.position;
        float dist = Vector3.Distance(cam.transform.position, p);
        float zoom = cc != null ? cc.Zoom : MapZoomLogic.MaxZoom;
        float size = Mathf.Clamp(dist * 0.045f, 1f, 5_000_000f);

        UpdatePlayerVisual(player, cc, zoom);

        if (_label != null)
        {
            Transform t = _label.transform;
            t.rotation = cam.transform.rotation;
            t.localScale = Vector3.one * size;
            // Float above the character (or the dot), along the camera's up axis.
            t.position = p + Vector3.up * 0.5f + cam.transform.up * size * 4.5f;
        }

        UpdateDot(p, cam, dist, zoom);
        UpdateWedge(p, dist, zoom);
    }

    // The chibi keeps its screen size between street and city zoom; below city zoom it is hidden in favour of the dot.
    private void UpdatePlayerVisual(PlayerLocationFollower player, MapCameraController cc, float zoom)
    {
        if (_playerTransform != player.transform)
        {
            RestorePlayer();
            _playerTransform = player.transform;
            _playerBaseScale = _playerTransform.localScale;
            _playerRenderers = player.GetComponentsInChildren<Renderer>(true);
        }

        float markerScale = cc != null ? MapZoomLogic.MarkerScale(cc.CameraDistance, cc.ReferenceDistance) : 1f;
        _playerTransform.localScale = _playerBaseScale * markerScale;

        bool asCharacter = MapZoomLogic.ShowPlayerAsCharacter(zoom);
        if (asCharacter != _playerShownAsCharacter)
        {
            _playerShownAsCharacter = asCharacter;
            SetPlayerRenderers(asCharacter);
        }
    }

    private void SetPlayerRenderers(bool enabled)
    {
        if (_playerRenderers == null)
            return;
        for (int i = 0; i < _playerRenderers.Length; i++)
        {
            if (_playerRenderers[i] != null)
                _playerRenderers[i].enabled = enabled;
        }
    }

    private void RestorePlayer()
    {
        if (_playerTransform != null)
            _playerTransform.localScale = _playerBaseScale;
        SetPlayerRenderers(true);
        _playerShownAsCharacter = true;
        _playerTransform = null;
        _playerRenderers = null;
    }

    private void CreateDot(Transform parent)
    {
        const int size = 64;
        _dotTexture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float alpha = Mathf.Clamp01((0.98f - d) / 0.06f);
                Color c = d > 0.72f ? Color.white : new Color(1f, 0.8f, 0.25f, 1f);
                c.a = alpha;
                _dotTexture.SetPixel(x, y, c);
            }
        }
        _dotTexture.Apply(true, true);
        _dotSprite = Sprite.Create(_dotTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        _dotSprite.hideFlags = HideFlags.HideAndDontSave;

        GameObject dotGo = new GameObject("PlayerDot");
        dotGo.transform.SetParent(parent, false);
        _dot = dotGo.AddComponent<SpriteRenderer>();
        _dot.sprite = _dotSprite;
        Shader onTop = Shader.Find("BabinikuGPS/SpriteOnTop");
        if (onTop != null)
            _dot.sharedMaterial = new Material(onTop) { hideFlags = HideFlags.HideAndDontSave };
        ApplySorting(_dot, "POI", 50);
        _dot.enabled = false;
    }

    private void UpdateDot(Vector3 playerPos, Camera cam, float camDistance, float zoom)
    {
        if (_dot == null)
            return;

        bool showDot = !MapZoomLogic.ShowPlayerAsCharacter(zoom);
        if (_dot.enabled != showDot)
            _dot.enabled = showDot;
        if (!showDot)
            return;

        Transform t = _dot.transform;
        t.position = new Vector3(playerPos.x, 0.5f, playerPos.z);
        t.rotation = cam.transform.rotation;
        t.localScale = Vector3.one * (camDistance * DotScreenFraction);
    }

    private void UpdateWedge(Vector3 playerPos, float camDistance, float zoom)
    {
        if (_wedgeRenderer == null)
            return;

        // The heading wedge only makes sense at city scale.
        bool hasHeading = _compassOn && Input.compass.enabled && Input.compass.headingAccuracy >= 0f
            && MapZoomLogic.ShowCityDetail(zoom);
        if (_wedgeRenderer.enabled != hasHeading)
            _wedgeRenderer.enabled = hasHeading;
        if (!hasHeading)
            return;

        _heading = Mathf.LerpAngle(_heading, Input.compass.trueHeading, 8f * Time.deltaTime);
        float scale = Mathf.Clamp(camDistance * 0.12f, 3f, 600f);
        _wedge.position = new Vector3(playerPos.x, 0.36f, playerPos.z);
        // World +Z is north and +X east on the Mapbox map, so a Y rotation equals the compass bearing.
        _wedge.rotation = Quaternion.Euler(0f, _heading, 0f);
        _wedge.localScale = Vector3.one * scale;
    }

    private static void ApplySorting(Renderer r, string layerName, int order)
    {
        if (r == null)
            return;
        if (SortingLayer.IsValid(SortingLayer.NameToID(layerName)))
        {
            r.sortingLayerName = layerName;
            r.sortingOrder = order;
        }
    }

    // Fan from the player outwards along +Z, fading to transparent at the far edge.
    private static Mesh BuildWedgeMesh()
    {
        int count = WedgeSteps + 1;
        Vector3[] verts = new Vector3[count + 1];
        Color[] cols = new Color[count + 1];
        int[] tris = new int[WedgeSteps * 3];

        verts[0] = Vector3.zero;
        cols[0] = new Color(1f, 0.93f, 0.45f, 0.85f);
        for (int i = 0; i < count; i++)
        {
            float a = Mathf.Lerp(-WedgeHalfAngleDeg, WedgeHalfAngleDeg, i / (float)WedgeSteps) * Mathf.Deg2Rad;
            verts[i + 1] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            cols[i + 1] = new Color(1f, 0.93f, 0.45f, 0f);
        }
        for (int i = 0; i < WedgeSteps; i++)
        {
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = i + 2;
        }

        Mesh m = new Mesh { name = "PlayerHeadingWedgeMesh" };
        m.vertices = verts;
        m.colors = cols;
        m.triangles = tris;
        m.RecalculateBounds();
        return m;
    }
}
