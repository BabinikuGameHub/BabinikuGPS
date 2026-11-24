using System.Collections.Generic;
using Mapbox.Map;
using Mapbox.Unity.Map;
using Mapbox.Unity.MeshGeneration.Data;
using Mapbox.Unity.MeshGeneration.Enums;
using Mapbox.Utils;
using UnityEngine;

// 타일 전환을 부드럽게.
// 1) 이미지가 도착하기 전 타일은 숨긴다 (Mapbox 기본 로딩 텍스처 = 검은 격자)
// 2) 타일 줌이 바뀔 때는 직전 줌의 타일을 복제해 아래에 깔아둬서,
//    새 타일이 도착할 때까지 지도가 비어 보이지 않게 한다
public class MapTileTransition : MonoBehaviour
{
    public static MapTileTransition Instance;

    [SerializeField] AbstractMap _map;

    // 새 타일이 다 도착하지 않아도 이 시간이 지나면 잔상 제거
    [SerializeField] float _ghostLifetime = 8f;
    // 잔상을 새 타일보다 아래에 둬서 z-fighting을 피한다
    [SerializeField] float _ghostDepthOffset = 2f;

    public int GhostCount => _ghosts.Count;

    Transform _ghostRoot;
    readonly List<GameObject> _ghosts = new();
    readonly List<Texture2D> _ghostTextures = new();
    float _ghostSpawnTime;
    Vector2d _ghostCenter;

    private void Awake()
    {
        Instance = this;

        if (_map == null)
            _map = GetComponent<AbstractMap>();
    }

    private void LateUpdate()
    {
        if (_map == null || _map.MapVisualizer == null) return;

        if (_map.ImageLayer == null || !_map.ImageLayer.IsLayerActive)
        {
            // 순수 벡터 모드에서는 지면 타일 쿼드(loadinggrid 검은 텍스처)를 끄고 HorizonGround가 일관된 잔디 바닥을 그린다
            foreach (KeyValuePair<UnwrappedTileId, UnityTile> pair in _map.MapVisualizer.ActiveTiles)
            {
                MeshRenderer mr = pair.Value.MeshRenderer;
                if (mr != null && mr.enabled)
                    mr.enabled = false;
            }
            if (_ghosts.Count > 0)
                ClearGhosts();
            return;
        }

        bool allLoaded = true;

        foreach (KeyValuePair<UnwrappedTileId, UnityTile> pair in _map.MapVisualizer.ActiveTiles)
        {
            UnityTile tile = pair.Value;
            MeshRenderer meshRenderer = tile.MeshRenderer;
            if (meshRenderer == null) continue;

            bool loaded = tile.RasterDataState == TilePropertyState.Loaded;
            if (meshRenderer.enabled != loaded)
                meshRenderer.enabled = loaded;

            if (!loaded) allLoaded = false;
        }

        if (_ghosts.Count == 0) return;

        // 새 타일이 모두 준비됐거나, 너무 오래 됐거나, 맵 중심이 바뀌어 잔상 위치가 틀어졌으면 제거
        bool centerMoved = !_map.CenterLatitudeLongitude.Equals(_ghostCenter);
        if (allLoaded || centerMoved || Time.time - _ghostSpawnTime > _ghostLifetime)
            ClearGhosts();
    }

    // 타일 줌을 바꾸기 직전에 호출. 지금 보이는 타일을 복제해둔다
    public void CaptureGhosts()
    {
        if (_map == null || _map.MapVisualizer == null || _map.ImageLayer == null || !_map.ImageLayer.IsLayerActive) return;

        ClearGhosts();

        if (_ghostRoot == null)
        {
            _ghostRoot = new GameObject("GhostTiles").transform;
            _ghostRoot.SetParent(_map.Root, false);
        }

        foreach (KeyValuePair<UnwrappedTileId, UnityTile> pair in _map.MapVisualizer.ActiveTiles)
        {
            UnityTile tile = pair.Value;
            if (tile.RasterDataState != TilePropertyState.Loaded) continue;

            MeshRenderer sourceRenderer = tile.MeshRenderer;
            MeshFilter sourceFilter = tile.MeshFilter;
            if (sourceRenderer == null || sourceFilter == null || sourceFilter.sharedMesh == null) continue;

            Texture2D copy = CopyTexture(tile.GetRasterData());
            if (copy == null) continue;

            GameObject ghost = new GameObject("GhostTile");
            ghost.transform.SetParent(_ghostRoot, false);
            ghost.transform.localPosition = tile.transform.localPosition + Vector3.down * _ghostDepthOffset;
            ghost.transform.localRotation = tile.transform.localRotation;
            ghost.transform.localScale = tile.transform.localScale;

            ghost.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;

            MeshRenderer ghostRenderer = ghost.AddComponent<MeshRenderer>();
            // 타일 머티리얼은 재활용되면서 텍스처가 덮어써지므로 복제본을 쓴다
            Material material = new Material(sourceRenderer.sharedMaterial);
            material.mainTexture = copy;
            ghostRenderer.sharedMaterial = material;
            ghostRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ghostRenderer.receiveShadows = false;

            _ghosts.Add(ghost);
            _ghostTextures.Add(copy);
        }

        _ghostSpawnTime = Time.time;
        _ghostCenter = _map.CenterLatitudeLongitude;
    }

    // UnityTile은 _rasterData 텍스처를 재사용하므로 참조가 아니라 복사본이 필요하다
    static Texture2D CopyTexture(Texture2D source)
    {
        if (source == null) return null;

        Texture2D copy = new Texture2D(source.width, source.height, source.format, source.mipmapCount > 1);
        copy.wrapMode = TextureWrapMode.Clamp;

        if (SystemInfo.copyTextureSupport != UnityEngine.Rendering.CopyTextureSupport.None)
        {
            Graphics.CopyTexture(source, copy);
            return copy;
        }

        Object.Destroy(copy);
        return null;
    }

    void ClearGhosts()
    {
        foreach (GameObject ghost in _ghosts)
        {
            if (ghost == null) continue;

            MeshRenderer ghostRenderer = ghost.GetComponent<MeshRenderer>();
            if (ghostRenderer != null)
                Destroy(ghostRenderer.sharedMaterial);

            Destroy(ghost);
        }
        _ghosts.Clear();

        foreach (Texture2D texture in _ghostTextures)
            Destroy(texture);
        _ghostTextures.Clear();
    }

    private void OnDestroy()
    {
        ClearGhosts();
    }
}
