using BabinikuGPS.Core;
using Mapbox.Examples;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CharacterPOIScript : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _numBadge;
    [SerializeField] private Image _spriteRenderer;
    private int count;
    private CharacterSO _characterSO;

    private Button _button;
    private TextMeshProUGUI _typeBadgeText;
    private Image _typeBadgeBg;
    private TextMeshProUGUI _abilityText;

    public void InitializeWSO(CharacterSO charSO, int Num)
    {
        InitializeWSO(charSO, Num, -1, 0);
    }

    public void InitializeWSO(CharacterSO charSO, int availableNum, int ownedNum, int deployedNum)
        => InitializeWSO(charSO, availableNum, ownedNum, deployedNum, deployedNum > 0);

    public void InitializeWSO(CharacterSO charSO, int availableNum, int ownedNum, int deployedNum, bool familyDeployed)
    {
        _characterSO = charSO;
        count = familyDeployed ? 0 : availableNum;
        _spriteRenderer.sprite = charSO.CharacterSprite;

        bool canUse = count > 0;
        _spriteRenderer.color = canUse ? Color.white : new Color(0.45f, 0.45f, 0.50f, 0.65f);

        if (_button == null)
            _button = GetComponent<Button>();
        if (_button != null)
            _button.interactable = canUse;

        if (_numBadge != null)
        {
            TMP_FontAsset koreanFont = UiStyleHelper.GetKoreanFont();
            if (koreanFont != null)
                _numBadge.font = koreanFont;

            if (canUse)
            {
                _numBadge.text = availableNum.ToString();
                _numBadge.color = Color.black;
            }
            else
            {
                _numBadge.text = familyDeployed ? "같은 계열 배치 중" : (deployedNum > 0 ? "배치중" : "0");
                _numBadge.color = new Color(0.75f, 0.20f, 0.18f, 1f);
            }
        }

        EnsureOverlayBadges();
        UpdateOverlayBadges(charSO, canUse);
    }

    private void EnsureOverlayBadges()
    {
        if (_typeBadgeText != null)
            return;

        // Top-left Level + PinType badge (leaves top-right x=0.7..1.0 clear for _numBadge)
        GameObject typePill = UiStyleHelper.CreatePanel(
            "TypeBadge",
            transform,
            new Color(0.18f, 0.52f, 0.72f, 0.92f),
            raycastTarget: false);
        _typeBadgeBg = typePill.GetComponent<Image>();
        RectTransform pillRt = typePill.GetComponent<RectTransform>();
        pillRt.anchorMin = new Vector2(0.02f, 0.76f);
        pillRt.anchorMax = new Vector2(0.66f, 0.98f);
        pillRt.offsetMin = Vector2.zero;
        pillRt.offsetMax = Vector2.zero;

        _typeBadgeText = UiStyleHelper.CreateText(
            "TypeText",
            typePill.transform,
            "",
            18f,
            Color.white,
            TextAlignmentOptions.Center);
        _typeBadgeText.enableAutoSizing = true;
        _typeBadgeText.fontSizeMin = 12f;
        _typeBadgeText.fontSizeMax = 20f;
        RectTransform typeTxtRt = _typeBadgeText.rectTransform;
        typeTxtRt.anchorMin = Vector2.zero;
        typeTxtRt.anchorMax = Vector2.one;
        typeTxtRt.offsetMin = new Vector2(4f, 2f);
        typeTxtRt.offsetMax = new Vector2(-4f, -2f);

        // Bottom ability summary strip
        GameObject abilityBar = UiStyleHelper.CreatePanel(
            "AbilityStrip",
            transform,
            new Color(0.08f, 0.11f, 0.17f, 0.84f),
            raycastTarget: false);
        RectTransform barRt = abilityBar.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0.02f, 0.02f);
        barRt.anchorMax = new Vector2(0.98f, 0.28f);
        barRt.offsetMin = Vector2.zero;
        barRt.offsetMax = Vector2.zero;

        _abilityText = UiStyleHelper.CreateText(
            "AbilityText",
            abilityBar.transform,
            "",
            14f,
            new Color(0.96f, 0.97f, 0.99f, 1f),
            TextAlignmentOptions.Center);
        _abilityText.enableAutoSizing = true;
        _abilityText.fontSizeMin = 10f;
        _abilityText.fontSizeMax = 16f;
        RectTransform abilTxtRt = _abilityText.rectTransform;
        abilTxtRt.anchorMin = Vector2.zero;
        abilTxtRt.anchorMax = Vector2.one;
        abilTxtRt.offsetMin = new Vector2(6f, 2f);
        abilTxtRt.offsetMax = new Vector2(-6f, -2f);
    }

    private void UpdateOverlayBadges(CharacterSO charSO, bool canUse)
    {
        bool isAdd = charSO.Type == PinType.ADD;
        MapBiomeType favored = MapBiomeLogic.GetFavoredBiome(charSO.CharacterName);
        MapBiomeType currentBiome = MapBiomeDetector.Instance != null
            ? MapBiomeDetector.Instance.CurrentPlayerBiome
            : MapBiomeType.Unknown;
        bool biomeMatch = canUse && favored != MapBiomeType.Unknown && favored == currentBiome;

        if (_typeBadgeBg != null)
        {
            if (!canUse)
                _typeBadgeBg.color = new Color(0.36f, 0.38f, 0.44f, 0.85f);
            else if (biomeMatch)
                _typeBadgeBg.color = new Color(0.14f, 0.62f, 0.34f, 0.96f);
            else
                _typeBadgeBg.color = isAdd
                    ? new Color(0.84f, 0.44f, 0.16f, 0.94f)
                    : new Color(0.14f, 0.54f, 0.78f, 0.94f);
        }

        if (_typeBadgeText != null)
        {
            string tag = charSO.Type == PinType.ADD ? "+P" : (charSO.Type == PinType.MULTIPLY ? "xX" : "-");
            if (biomeMatch)
            {
                _typeBadgeText.text = $"Lv.{charSO.Level} 지형+";
            }
            else if (favored != MapBiomeType.Unknown)
            {
                string biomeShort = MapBiomeLogic.GetBiomeShortTag(favored);
                _typeBadgeText.text = $"Lv.{charSO.Level} {tag}·{biomeShort}";
            }
            else
            {
                _typeBadgeText.text = $"Lv.{charSO.Level} {tag}";
            }
        }

        if (_abilityText != null)
            _abilityText.text = charSO.AbilityDescription ?? string.Empty;
    }

    public void ClickThisCharacter()
    {
        if (count <= 0)
            return;

        if ( MapPOIManager.Instance.PoiDebug == true)
        {
            MapPOIManager.Instance.CreatePOIDebug(_characterSO);
        }
        else
        {
            MapPOIManager.Instance.CreatePOI(_characterSO);
        }

        POIPanelScript parentScript = gameObject.GetComponentInParent<POIPanelScript>();
        parentScript.TurnOffPanel();
    }
}
