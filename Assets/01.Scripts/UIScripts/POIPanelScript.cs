using System.Collections;
using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Examples;
using TMPro;
using UnityEngine;

public class POIPanelScript : PanelScript
{
    [SerializeField] private GameObject _characterHolder;
    [SerializeField] private GameObject _poiPrefab;
    [SerializeField] private GameObject _yellowFrameButton;

    private TextMeshProUGUI _emptyStateText;

    public override void TurnOnPanel()
    {
        gameObject.SetActive(true);
        _yellowFrameButton.SetActive(false);
        InitializeCharHolder();

        base.TurnOnPanel();
    }

    public override void TurnOffPanel()
    {
        gameObject.SetActive(false);
        _yellowFrameButton.SetActive(true);

        base.TurnOffPanel();
    }
    
    private void InitializeCharHolder()
    {
        ClearPanel();

        Dictionary<CharacterSO, int> charDict = GameManager.Instance.GetCurrentCharacterDict();
        Dictionary<string, CharacterSO> lookup = new();
        List<PinPickerEntry> entries = new();

        foreach (KeyValuePair<CharacterSO, int> pair in charDict)
        {
            CharacterSO charSO = pair.Key;
            if (charSO == null)
                continue;

            string key = !string.IsNullOrEmpty(charSO.uniqueID) ? charSO.uniqueID : charSO.name;
            lookup[key] = charSO;

            int deployed = MapPOIManager.Instance != null ? MapPOIManager.Instance.GetDeployedCount(charSO) : 0;
            entries.Add(new PinPickerEntry(key, charSO.CharacterName, charSO.Level, pair.Value, deployed));
        }

        List<PinPickerEntry> sorted = PinPickerLogic.BuildSortedOwnedList(entries);

        for (int i = 0; i < sorted.Count; i++)
        {
            PinPickerEntry entry = sorted[i];
            if (!lookup.TryGetValue(entry.Id, out CharacterSO charSO))
                continue;

            GameObject newPOI = Instantiate(_poiPrefab, _characterHolder.transform);
            CharacterPOIScript cpoiScript = newPOI.GetComponent<CharacterPOIScript>();
            cpoiScript.InitializeWSO(charSO, entry.AvailableCount, entry.OwnedCount,
                entry.DeployedCount, entry.IsFamilyDeployed);
        }

        UpdateEmptyState(sorted.Count == 0);
    }

    private void UpdateEmptyState(bool isEmpty)
    {
        if (!isEmpty)
        {
            if (_emptyStateText != null)
                _emptyStateText.gameObject.SetActive(false);
            return;
        }

        if (_emptyStateText == null)
        {
            _emptyStateText = UiStyleHelper.CreateText(
                "EmptyOwnedHint",
                transform,
                "배치할 수 있는 보유 캐릭터가 없습니다.\n가챠 탭에서 캐릭터를 먼저 뽑아보세요!",
                26f,
                new Color(0.22f, 0.24f, 0.30f, 1f),
                TextAlignmentOptions.Center);
            RectTransform rt = _emptyStateText.rectTransform;
            rt.anchorMin = new Vector2(0.08f, 0.15f);
            rt.anchorMax = new Vector2(0.92f, 0.85f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        _emptyStateText.gameObject.SetActive(true);
    }

    private void ClearPanel()
    {
        foreach (Transform child in _characterHolder.transform)
        {
            Destroy(child.gameObject);
        }
    }
}
