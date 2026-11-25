using UnityEngine;

/// <summary>
/// "You are here" cue on the map: a billboarded "현재 위치" label above the player and, on a real
/// device, a flat heading wedge driven by the phone compass. Lives under MapField, so it is only
/// visible while the Map panel is active.
/// </summary>
public class PlayerHereMarker : MonoBehaviour
{
    private const float WedgeHalfAngleDeg = 28f;
    private const int WedgeSteps = 8;

    private TMPro.TextMeshPro _label;
    private Transform _wedge;
    private MeshRenderer _wedgeRenderer;
    private Material _wedgeMaterial;
    private Mesh _wedgeMesh;
    private float _heading;
    private bool _compassOn;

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
        ApplySorting(labelRenderer, 40);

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
            ApplySorting(_wedgeRenderer, 6);
            _wedgeRenderer.enabled = false;
        }

        if (Application.isMobilePlatform)
        {
            Input.compass.enabled = true;
            _compassOn = true;
        }
    }

    private void OnDestroy()
    {
        if (_wedgeMesh != null) Destroy(_wedgeMesh);
        if (_wedgeMaterial != null) Destroy(_wedgeMaterial);
        if (_label != null) Destroy(_label.gameObject);
        if (_wedge != null) Destroy(_wedge.gameObject);
    }

    private void LateUpdate()
    {
        PlayerLocationFollower player = PlayerLocationFollower.Instance;
        Camera cam = GameManager.ActiveCamera;
        bool show = player != null && player.gameObject.activeInHierarchy && cam != null;

        if (_label != null)
            _label.gameObject.SetActive(show);
        if (!show)
        {
            if (_wedgeRenderer != null) _wedgeRenderer.enabled = false;
            return;
        }

        Vector3 p = player.transform.position;
        float dist = Vector3.Distance(cam.transform.position, p);
        float size = Mathf.Clamp(dist * 0.045f, 1f, 80f);

        if (_label != null)
        {
            Transform t = _label.transform;
            t.rotation = cam.transform.rotation;
            t.localScale = Vector3.one * size;
            // Float above the character sprite, along the camera's up axis.
            t.position = p + Vector3.up * 0.5f + cam.transform.up * size * 4.5f;
        }

        UpdateWedge(p, dist);
    }

    private void UpdateWedge(Vector3 playerPos, float camDistance)
    {
        if (_wedgeRenderer == null)
            return;

        bool hasHeading = _compassOn && Input.compass.enabled && Input.compass.headingAccuracy >= 0f;
        if (_wedgeRenderer.enabled != hasHeading)
            _wedgeRenderer.enabled = hasHeading;
        if (!hasHeading)
            return;

        _heading = Mathf.LerpAngle(_heading, Input.compass.trueHeading, 8f * Time.deltaTime);
        float scale = Mathf.Clamp(camDistance * 0.12f, 3f, 120f);
        _wedge.position = new Vector3(playerPos.x, 0.36f, playerPos.z);
        // World +Z is north and +X east on the Mapbox map, so a Y rotation equals the compass bearing.
        _wedge.rotation = Quaternion.Euler(0f, _heading, 0f);
        _wedge.localScale = Vector3.one * scale;
    }

    private static void ApplySorting(Renderer r, int order)
    {
        if (r == null)
            return;
        if (SortingLayer.IsValid(SortingLayer.NameToID("Map")))
        {
            r.sortingLayerName = "Map";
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
