using Mapbox.Examples;
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

public class CharPrefabScript : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _spriteRenderer;

    private POICharacterData _poiData;

    // 이 줌에서 크기 배율 1
    const float REFERENCE_ZOOM = 17f;

    private Vector3 _baseScale;

    private void Start()
    {
        _baseScale = transform.localScale;

        MapCameraController.Instance.OnZoomChange.AddListener(AdjustCharacterSize);
        AdjustCharacterSize();
    }

    private void OnDestroy()
    {
        // ResetPOIs로 파괴된 뒤에도 줌 이벤트가 파괴된 오브젝트를 호출하지 않도록
        if (MapCameraController.Instance != null)
            MapCameraController.Instance.OnZoomChange.RemoveListener(AdjustCharacterSize);
    }


    public void InitializeFromPOIData(POICharacterData POIData)
    {
        _poiData = POIData;

        CharacterSO characterSO = POIData.GetCharacterSO();

        if (characterSO == null)
        {
            return;
        }
        else
        {
            _spriteRenderer.sprite = characterSO.CharacterSprite;
        }

    }

    public void AdjustCharacterSize()
    {
        // 줌 1단계 = 카메라 높이 2배이므로 2^(17 - zoom)이면 화면상 크기가 일정. 극단 줌에서는 제한
        // M7: no upper cap any more, so pins keep their screen size all the way out to world scale
        float s = Mathf.Clamp(Mathf.Pow(2f, REFERENCE_ZOOM - MapCameraController.Instance.Zoom), 0.25f, 1_000_000f);
        transform.localScale = _baseScale * s;
    }

}
