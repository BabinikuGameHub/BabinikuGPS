using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DictCharacterScript : MonoBehaviour
{
    private Image _characterImage;
    private TextMeshProUGUI _levelBadgeText;
    private Image _levelBadgeBg;
    private TextMeshProUGUI _ownedBadgeText;
    private Image _ownedBadgeBg;

    [SerializeField] CharacterSO _characterSO;

    private void Awake()
    {
        _characterImage = GetComponent<Image>();
    }

    public void InitializeWithSO(CharacterSO characterSO)
    {
        _characterSO = characterSO;

        if (_characterImage == null)
            _characterImage = GetComponent<Image>();

        _characterImage.sprite = _characterSO.CharacterSprite;

        int owned = GameManager.Instance != null ? GameManager.Instance.GetOwnedCharacterCount(characterSO) : 0;
        bool isOwned = owned > 0;
        _characterImage.color = isOwned ? Color.white : new Color(0.16f, 0.17f, 0.24f, 0.88f);

        EnsureBadges();

        bool isAdd = characterSO.Type == PinType.ADD;
        _levelBadgeBg.color = isAdd
            ? new Color(0.84f, 0.44f, 0.16f, 0.92f)
            : new Color(0.14f, 0.54f, 0.78f, 0.92f);
        string tag = characterSO.Type == PinType.ADD ? "P" : (characterSO.Type == PinType.MULTIPLY ? "X" : "-");
        _levelBadgeText.text = $"Lv.{characterSO.Level} {tag}";

        _ownedBadgeBg.color = isOwned
            ? new Color(0.10f, 0.52f, 0.48f, 0.94f)
            : new Color(0.16f, 0.18f, 0.24f, 0.88f);
        _ownedBadgeText.text = isOwned ? $"×{owned}" : "미보유";
        _ownedBadgeText.color = isOwned ? Color.white : new Color(0.76f, 0.78f, 0.84f, 1f);
    }

    private void EnsureBadges()
    {
        if (_levelBadgeText != null)
            return;

        GameObject levelPill = UiStyleHelper.CreatePanel(
            "LevelBadge",
            transform,
            new Color(0.14f, 0.54f, 0.78f, 0.92f),
            raycastTarget: false);
        _levelBadgeBg = levelPill.GetComponent<Image>();
        RectTransform levelRt = levelPill.GetComponent<RectTransform>();
        levelRt.anchorMin = new Vector2(0.02f, 0.75f);
        levelRt.anchorMax = new Vector2(0.68f, 0.99f);
        levelRt.offsetMin = Vector2.zero;
        levelRt.offsetMax = Vector2.zero;

        _levelBadgeText = UiStyleHelper.CreateText(
            "LevelText",
            levelPill.transform,
            "",
            18f,
            Color.white,
            TextAlignmentOptions.Center);
        _levelBadgeText.enableAutoSizing = true;
        _levelBadgeText.fontSizeMin = 12f;
        _levelBadgeText.fontSizeMax = 22f;
        RectTransform levelTxtRt = _levelBadgeText.rectTransform;
        levelTxtRt.anchorMin = Vector2.zero;
        levelTxtRt.anchorMax = Vector2.one;
        levelTxtRt.offsetMin = new Vector2(4f, 1f);
        levelTxtRt.offsetMax = new Vector2(-4f, -1f);

        GameObject ownedPill = UiStyleHelper.CreatePanel(
            "OwnedBadge",
            transform,
            new Color(0.10f, 0.52f, 0.48f, 0.94f),
            raycastTarget: false);
        _ownedBadgeBg = ownedPill.GetComponent<Image>();
        RectTransform ownedRt = ownedPill.GetComponent<RectTransform>();
        ownedRt.anchorMin = new Vector2(0.28f, 0.01f);
        ownedRt.anchorMax = new Vector2(0.98f, 0.25f);
        ownedRt.offsetMin = Vector2.zero;
        ownedRt.offsetMax = Vector2.zero;

        _ownedBadgeText = UiStyleHelper.CreateText(
            "OwnedText",
            ownedPill.transform,
            "",
            18f,
            Color.white,
            TextAlignmentOptions.Center);
        _ownedBadgeText.enableAutoSizing = true;
        _ownedBadgeText.fontSizeMin = 12f;
        _ownedBadgeText.fontSizeMax = 22f;
        RectTransform ownedTxtRt = _ownedBadgeText.rectTransform;
        ownedTxtRt.anchorMin = Vector2.zero;
        ownedTxtRt.anchorMax = Vector2.one;
        ownedTxtRt.offsetMin = new Vector2(4f, 1f);
        ownedTxtRt.offsetMax = new Vector2(-4f, -1f);
    }

    public void OpenPanel()
    {
        DictPanelScript.Instance.TurnOnSpecific(_characterSO);
    }
}
