using BabinikuGPS.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 가챠 화면의 픽업 배너 + 확률 안내. 표기 확률은 GachaOddsLogic 상수에서 가져온다.
// 안내 문구는 배너 그림을 가리지 않도록 그림 바로 아래에 둔다 (그림은 PreserveAspect로 RectTransform 가운데에 그려짐)
public class GachaOddsBannerScript : MonoBehaviour
{
    private const float TextGap = 12f;
    private const float TextHeight = 120f;
    private const float BottomMargin = 4f;

    // 배너 그림 아래에 필요한 높이 (여백 + 안내 문구 + 간격)
    public const float HeightBelowArt = BottomMargin + TextHeight + TextGap;

    [SerializeField] private TextMeshProUGUI _text;

    public static string BuildOddsText()
    {
        return "확률 안내\n" + GachaOddsLogic.BuildOddsDescription();
    }

    private void OnEnable()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.PityCounterChanged += HandlePityCounterChanged;
        if (_text == null)
            return;

        UiStyleHelper.ApplyKoreanFont(_text);
        RefreshText();
        LayoutOddsText();
    }

    private void OnDisable()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.PityCounterChanged -= HandlePityCounterChanged;
    }

    private void HandlePityCounterChanged(int _) => RefreshText();

    public void RefreshText()
    {
        if (_text == null) return;
        int pity = GameManager.Instance != null ? GameManager.Instance.PityCounter : 0;
        _text.text = BuildOddsText() + $"\nLv.3 확정까지 {Mathf.Max(0, GachaOddsLogic.Lv3Pity - pity)}회";
    }

    private void OnRectTransformDimensionsChange()
    {
        if (isActiveAndEnabled && _text != null)
            LayoutOddsText();
    }

    public static float GetArtHeight(RectTransform banner)
    {
        Image image = banner.GetComponent<Image>();
        float artHeight = banner.rect.height;
        if (image != null && image.sprite != null && image.sprite.rect.width > 0f)
            artHeight = Mathf.Min(artHeight, banner.rect.width * image.sprite.rect.height / image.sprite.rect.width);
        return artHeight;
    }

    private void LayoutOddsText()
    {
        RectTransform banner = (RectTransform)transform;
        float width = banner.rect.width;
        float artHeight = GetArtHeight(banner);

        RectTransform text = _text.rectTransform;
        text.anchorMin = new Vector2(0.5f, 0.5f);
        text.anchorMax = new Vector2(0.5f, 0.5f);
        text.pivot = new Vector2(0.5f, 1f);
        text.sizeDelta = new Vector2(width, TextHeight);
        text.anchoredPosition = new Vector2(0f, -artHeight * 0.5f - TextGap);
    }
}
