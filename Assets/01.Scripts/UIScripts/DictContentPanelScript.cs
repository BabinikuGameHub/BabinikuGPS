using BabinikuGPS.Core;
using Mapbox.Examples;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DictContentPanelScript : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI _name;
    [SerializeField] TextMeshProUGUI _description;
    [SerializeField] TextMeshProUGUI _abilityDescription;
    [SerializeField] Image _icon;

    CharacterSO _currentCharacterSO;

    private GameObject _promotionFooterGo;
    private TextMeshProUGUI _promotionStatusText;
    private Button _promoteButton;
    private Image _promoteButtonImage;
    private TextMeshProUGUI _promoteButtonLabel;

    public void InitializeWSO(CharacterSO characterSO)
    {
        gameObject.SetActive(true);

        _currentCharacterSO = characterSO;

        int owned = GameManager.Instance != null ? GameManager.Instance.GetOwnedCharacterCount(characterSO) : 0;
        int deployed = MapPOIManager.Instance != null ? MapPOIManager.Instance.GetDeployedCount(characterSO) : 0;
        string pinTag = characterSO.Type == PinType.ADD ? "P핀" : (characterSO.Type == PinType.MULTIPLY ? "X핀" : "없음");

        string baseName = CharacterPromotionLogic.NormalizeCharacterBaseName(characterSO.CharacterName);
        if (string.IsNullOrEmpty(baseName))
            baseName = characterSO.CharacterName;

        MapBiomeType favored = MapBiomeLogic.GetFavoredBiome(characterSO.CharacterName);
        string biomeLine = favored != MapBiomeType.Unknown
            ? $"선호 지형: {MapBiomeLogic.GetBiomeDisplayName(favored)}"
            : "선호 지형: 없음";

        UiStyleHelper.ApplyKoreanFont(_name);
        UiStyleHelper.ApplyKoreanFont(_description);
        UiStyleHelper.ApplyKoreanFont(_abilityDescription);

        _name.text = $"{baseName} [Lv.{_currentCharacterSO.Level} {pinTag}]";
        string ownershipLine = owned > 0
            ? $"보유: {owned}명 (배치중 {deployed}명)"
            : "미보유 캐릭터";
        _description.text = $"{ownershipLine}\n{biomeLine}\n\n{_currentCharacterSO.CharacterDescription}";
        _abilityDescription.text = _currentCharacterSO.AbilityDescription;
        _icon.sprite = _currentCharacterSO.CharacterSprite;
        _icon.color = owned > 0 ? Color.white : new Color(0.22f, 0.22f, 0.28f, 0.9f);

        EnsurePromotionFooter();
        RefreshPromotionFooter(owned, deployed);
    }

    private void EnsurePromotionFooter()
    {
        if (_promotionFooterGo != null)
            return;

        if (_abilityDescription != null)
        {
            RectTransform abilRt = _abilityDescription.rectTransform;
            if (abilRt.anchorMin.y < 0.17f)
                abilRt.anchorMin = new Vector2(abilRt.anchorMin.x, 0.17f);
            _abilityDescription.enableAutoSizing = true;
            _abilityDescription.fontSizeMin = 16f;
            _abilityDescription.fontSizeMax = 28f;
        }

        if (_description != null)
        {
            _description.enableAutoSizing = true;
            _description.fontSizeMin = 16f;
            _description.fontSizeMax = 28f;
        }

        _promotionFooterGo = UiStyleHelper.CreatePanel(
            "PromotionFooter",
            transform,
            new Color(0.09f, 0.13f, 0.20f, 0.90f),
            raycastTarget: true);
        RectTransform footerRt = _promotionFooterGo.GetComponent<RectTransform>();
        footerRt.anchorMin = new Vector2(0.02f, 0.01f);
        footerRt.anchorMax = new Vector2(0.98f, 0.16f);
        footerRt.offsetMin = Vector2.zero;
        footerRt.offsetMax = Vector2.zero;

        HorizontalLayoutGroup hlg = _promotionFooterGo.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(14, 14, 8, 8);
        hlg.spacing = 12f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;

        _promotionStatusText = UiStyleHelper.CreateText(
            "PromotionStatusText",
            _promotionFooterGo.transform,
            "",
            21f,
            new Color(0.92f, 0.95f, 0.99f, 1f),
            TextAlignmentOptions.MidlineLeft);
        _promotionStatusText.enableAutoSizing = true;
        _promotionStatusText.fontSizeMin = 14f;
        _promotionStatusText.fontSizeMax = 25f;
        LayoutElement statusLe = _promotionStatusText.gameObject.AddComponent<LayoutElement>();
        statusLe.flexibleWidth = 1f;

        _promoteButton = UiStyleHelper.CreateButton(
            "PromoteButton",
            _promotionFooterGo.transform,
            "승급 (0/5)",
            new Color(0.36f, 0.39f, 0.46f, 0.90f),
            Color.white,
            22f,
            OnPromoteClicked,
            out _promoteButtonLabel);
        _promoteButtonImage = _promoteButton.GetComponent<Image>();
        _promoteButtonLabel.enableAutoSizing = true;
        _promoteButtonLabel.fontSizeMin = 14f;
        _promoteButtonLabel.fontSizeMax = 24f;
        LayoutElement btnLe = _promoteButton.gameObject.AddComponent<LayoutElement>();
        btnLe.minWidth = 220f;
        btnLe.preferredWidth = 265f;
    }

    private void RefreshPromotionFooter(int owned, int deployed)
    {
        if (_currentCharacterSO == null || _promotionFooterGo == null)
            return;

        CharacterSO nextSO = GachaManager.Instance != null
            ? GachaManager.Instance.FindNextLevelSO(_currentCharacterSO)
            : null;
        int available = CharacterPromotionLogic.GetAvailableForPromotion(owned, deployed);

        if (_currentCharacterSO.Level >= CharacterPromotionLogic.MaxLevel || nextSO == null)
        {
            _promotionStatusText.text = "최고 등급 달성! (Lv.3)";
            _promoteButton.interactable = false;
            _promoteButtonImage.color = new Color(0.20f, 0.44f, 0.40f, 0.92f);
            _promoteButtonLabel.text = "최대 레벨";
            _promoteButtonLabel.color = Color.white;
            return;
        }

        bool canPromote = CharacterPromotionLogic.CanPromote(
            _currentCharacterSO.Level,
            owned,
            deployed,
            hasNextLevelTarget: true);

        if (canPromote)
        {
            _promotionStatusText.text = $"중복 승급 가능! (여분 {available}/5명)";
            _promoteButtonImage.color = new Color(0.95f, 0.72f, 0.18f, 1f);
            _promoteButtonLabel.color = new Color(0.12f, 0.10f, 0.08f, 1f);
        }
        else if (owned >= CharacterPromotionLogic.CostPerPromotion)
        {
            _promotionStatusText.text = $"배치 중인 핀 회수 필요 ({available}/5 · 배치 {deployed})";
            _promoteButtonImage.color = new Color(0.36f, 0.39f, 0.46f, 0.90f);
            _promoteButtonLabel.color = new Color(0.84f, 0.87f, 0.92f, 1f);
        }
        else
        {
            _promotionStatusText.text = $"중복 5명 모아 승급 ({available}/5명)";
            _promoteButtonImage.color = new Color(0.36f, 0.39f, 0.46f, 0.90f);
            _promoteButtonLabel.color = new Color(0.84f, 0.87f, 0.92f, 1f);
        }

        _promoteButton.interactable = canPromote;
        _promoteButtonLabel.text = $"Lv.{_currentCharacterSO.Level + 1} 승급 ({available}/5)";
    }

    private void OnPromoteClicked()
    {
        if (_currentCharacterSO == null || GameManager.Instance == null)
            return;

        if (GameManager.Instance.TryPromoteCharacter(_currentCharacterSO, out CharacterSO nextLevelSO) && nextLevelSO != null)
        {
            AudioManager.Instance?.PlayPromoteChime();
            string baseName = CharacterPromotionLogic.NormalizeCharacterBaseName(nextLevelSO.CharacterName);
            if (string.IsNullOrEmpty(baseName))
                baseName = nextLevelSO.CharacterName;

            GameManager.Instance.PopupMessage($"{baseName} Lv.{nextLevelSO.Level} 승급 완료!");
            DictPanelScript.Instance?.RefreshList();
            InitializeWSO(nextLevelSO);
        }
        else
        {
            int owned = GameManager.Instance.GetOwnedCharacterCount(_currentCharacterSO);
            int deployed = MapPOIManager.Instance != null ? MapPOIManager.Instance.GetDeployedCount(_currentCharacterSO) : 0;
            RefreshPromotionFooter(owned, deployed);
        }
    }
}
