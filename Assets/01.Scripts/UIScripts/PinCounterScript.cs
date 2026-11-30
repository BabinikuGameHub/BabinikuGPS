using Mapbox.Examples;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class PinCounterScript : MonoBehaviour
{
    int _remainingPins;
    int _maxPins;

    [SerializeField] TextMeshProUGUI _pinTextScript;

    // Start is called before the first frame update
    //private void Start()
    //{
    //    UpdatePinCount();
    //}

    void OnEnable()
    {
        UpdatePinCount();
        if (MapPOIManager.Instance != null)
        {
            MapPOIManager.Instance.OnPinUpdate.RemoveListener(UpdatePinCount);
            MapPOIManager.Instance.OnPinUpdate.AddListener(UpdatePinCount);
        }
    }

    private void OnDisable()
    {
        if (MapPOIManager.Instance != null)
            MapPOIManager.Instance.OnPinUpdate.RemoveListener(UpdatePinCount);
    }


    void UpdatePinCount()
    {
        if (MapPOIManager.Instance == null || _pinTextScript == null)
            return;

        _remainingPins = MapPOIManager.Instance.RemainingPin;
        _maxPins = MapPOIManager.Instance.MaxPin;

        if (_maxPins < 3)
            return;

        _pinTextScript.text = $"{_remainingPins}/{_maxPins}";
    }
}
