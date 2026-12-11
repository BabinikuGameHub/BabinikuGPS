using BabinikuGPS.Core;
using Mapbox.Examples;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CharPrefabScript : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _spriteRenderer;

    private POICharacterData _poiData;

    private Vector3 _baseScale;

    private void Start()
    {
        _baseScale = transform.localScale;

        if (MapCameraController.Instance != null)
        {
            MapCameraController.Instance.OnZoomChange.AddListener(AdjustCharacterSize);
            AdjustCharacterSize();
        }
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
        MapCameraController cc = MapCameraController.Instance;
        if (cc == null) return;

        // 줌 아웃 시 화면 비율을 점진적으로 줄여 국가/세계 줌에서도 핀이 지도를 가리지 않도록
        float s = MapZoomLogic.PinScale(cc.CameraDistance, cc.ReferenceDistance);
        transform.localScale = _baseScale * s;
    }

}
