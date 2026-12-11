using BabinikuGPS.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 3-step Korean onboarding & lifetime records modal, automatically shown on fresh saves
/// and re-openable via the Help ('?') button in the Map HUD.
/// </summary>
public class TutorialOverlayScript : MonoBehaviour
{
    private static readonly string[] StepTitles =
    {
        "1/3 - 걸어서 핀 3개 찍기",
        "2/3 - P핀과 X핀 조합하기",
        "3/3 - 하루 1회 결산 & 카페"
    };

    private static readonly string[] StepBodies =
    {
        "\uc2e4\uc81c\ub85c \uc774\ub3d9\ud558\uba74 \uc9c0\ub3c4\uc5d0\uc11c \uce90\ub9ad\ud130 \ud540 3\uac1c\ub97c \ub193\uc544\ubcf4\uc138\uc694.\n(\ud540 \uc0ac\uc774\ub294 \ucd5c\uc18c 5m \uc774\uc0c1 \ub5a8\uc5b4\uc838\uc57c \ud569\ub2c8\ub2e4.)\n\n\ubc30\uce58\ud55c \uce90\ub9ad\ud130\ub294 \uc624\ub298 \ud558\ub8e8\ub9cc \ucd9c\uccb5\ud558\uba70,\n\uc0c8\ubcbd 4\uc2dc\uac00 \ub418\uba74 \uc790\ub3d9\uc73c\ub85c \ub2e4\uc2dc \ub3cc\uc544\uc635\ub2c8\ub2e4.",        "\uc810\uc218\ub294 (\uace1\uc120 \uc801\uc6a9 \uae30\ubcf8 \uc810\uc218 + P \ubcf4\ub108\uc2a4) \u00d7 X \ubc30\uc728\ub85c \uacc4\uc0b0\ub429\ub2c8\ub2e4.\n\uccab 7\uc77c \ub3d9\uc548\uc740 \uac77\uae30 \uc815\uc0b0\uacfc \uad00\ub828 \ubcf4\ub108\uc2a4\uac00 2\ubc30 \uc801\uc6a9\ub429\ub2c8\ub2e4.\n\nP \ud540: \uae30\ubcf8 \uc810\uc218\uc5d0 \uace0\uc815 P \ubcf4\ub108\uc2a4\ub97c \ub354\ud569\ub2c8\ub2e4.\nX \ud540: \uc804\uccb4 \ubc30\uc728\uc744 \uc62c\ub824\uc90d\ub2c8\ub2e4.\n\n\uc815\uc0b0 \ud6c4\uc5d0\ub294 [\ub9c8\uc9c0\ub9c9 \uc810\uc218 / \uc804\uccb4 \uc810\uc218]\ub85c \uc790\uc720\ub86d\uac8c \uc870\uc815\ud560 \uc218 \uc788\uc5b4\uc694.",        "\ud540 3\uac1c\uac00 \ubaa8\uc774\uba74 \uc624\ub978\ucabd \uc544\ub798 [\uc810\uc218 \uacc4\uc0b0] \ubc84\ud2bc\uc73c\ub85c \ud3ec\uc778\ud2b8\ub97c \ubc1b\uc73c\uc138\uc694.\n(\uc815\uc0b0\uc740 \ud558\ub8e8 1\ud68c, \ub9e4\uc77c \uc0c8\ubcbd 4\uc2dc\uc5d0 \ucd08\uae30\ud654\ub429\ub2c8\ub2e4.)\n\n1\ud68c \ubf51\uae30\ub294 1,000 \ud3ec\uc778\ud2b8\uc785\ub2c8\ub2e4. \uce90\ub9ad\ud130\ub97c \ubaa8\uc73c\uace0,\n\uce74\ud398 \uba54\ub274\uc5d0\uc11c \uce90\ub9ad\ud130\ub4e4\uacfc \uc990\uac81\uac8c \ub300\ud654\ud574 \ubcf4\uc138\uc694."
    };

    private int _pageIndex;
    private GameObject _root;
    private TextMeshProUGUI _titleText;
    private TextMeshProUGUI _bodyText;
    private TextMeshProUGUI _recordsText;
    private Button _prevButton;
    private Button _nextButton;
    private TextMeshProUGUI _nextButtonLabel;

    public static void ShowIfNeeded()
    {
        if (GameManager.Instance == null || GameManager.Instance.HasCompletedTutorial)
            return;

        ShowModal(markCompleteOnClose: true);
    }

    public static void ShowManual()
    {
        ShowModal(markCompleteOnClose: true);
    }

    private static void ShowModal(bool markCompleteOnClose)
    {
        TutorialOverlayScript existing = FindObjectOfType<TutorialOverlayScript>(true);
        if (existing != null)
        {
            existing.Open(markCompleteOnClose);
            return;
        }

        Transform host = ResolveModalParent();
        if (host == null)
            return;

        GameObject go = new GameObject("TutorialOverlay", typeof(RectTransform));
        go.transform.SetParent(host, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        TutorialOverlayScript modal = go.AddComponent<TutorialOverlayScript>();
        modal.BuildUi();
        modal.Open(markCompleteOnClose);
    }

    private static Transform ResolveModalParent()
    {
        if (GameManager.Instance != null && GameManager.Instance.CommonPanel != null)
            return GameManager.Instance.CommonPanel.transform;

        Canvas anyCanvas = FindObjectOfType<Canvas>();
        return anyCanvas != null ? anyCanvas.transform : null;
    }

    private bool _markCompleteOnClose;

    private void BuildUi()
    {
        _root = gameObject;

        Image backdrop = _root.AddComponent<Image>();
        backdrop.color = new Color(0.04f, 0.06f, 0.11f, 0.78f);
        backdrop.raycastTarget = true;

        GameObject card = UiStyleHelper.CreatePanel(
            "TutorialCard",
            _root.transform,
            new Color(0.98f, 0.96f, 0.90f, 0.99f),
            raycastTarget: true);
        RectTransform cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.05f, 0.23f);
        cardRt.anchorMax = new Vector2(0.95f, 0.77f);
        cardRt.offsetMin = Vector2.zero;
        cardRt.offsetMax = Vector2.zero;

        Outline cardOutline = card.AddComponent<Outline>();
        cardOutline.effectColor = new Color(0.20f, 0.27f, 0.36f, 0.85f);
        cardOutline.effectDistance = new Vector2(4f, -4f);

        _titleText = UiStyleHelper.CreateText(
            "Title",
            card.transform,
            "",
            36f,
            new Color(0.14f, 0.20f, 0.30f, 1f),
            TextAlignmentOptions.Center);
        _titleText.enableAutoSizing = true;
        _titleText.fontSizeMin = 24f;
        _titleText.fontSizeMax = 38f;
        RectTransform titleRt = _titleText.rectTransform;
        titleRt.anchorMin = new Vector2(0.06f, 0.82f);
        titleRt.anchorMax = new Vector2(0.94f, 0.95f);
        titleRt.offsetMin = Vector2.zero;
        titleRt.offsetMax = Vector2.zero;

        _bodyText = UiStyleHelper.CreateText(
            "Body",
            card.transform,
            "",
            28f,
            new Color(0.20f, 0.22f, 0.26f, 1f),
            TextAlignmentOptions.MidlineLeft);
        _bodyText.enableAutoSizing = true;
        _bodyText.fontSizeMin = 20f;
        _bodyText.fontSizeMax = 30f;
        RectTransform bodyRt = _bodyText.rectTransform;
        bodyRt.anchorMin = new Vector2(0.07f, 0.30f);
        bodyRt.anchorMax = new Vector2(0.93f, 0.80f);
        bodyRt.offsetMin = Vector2.zero;
        bodyRt.offsetMax = Vector2.zero;

        GameObject recordsBanner = UiStyleHelper.CreatePanel(
            "RecordsBanner",
            card.transform,
            new Color(0.90f, 0.93f, 0.96f, 1f),
            raycastTarget: false);
        RectTransform recBannerRt = recordsBanner.GetComponent<RectTransform>();
        recBannerRt.anchorMin = new Vector2(0.07f, 0.16f);
        recBannerRt.anchorMax = new Vector2(0.93f, 0.28f);
        recBannerRt.offsetMin = Vector2.zero;
        recBannerRt.offsetMax = Vector2.zero;

        _recordsText = UiStyleHelper.CreateText(
            "RecordsText",
            recordsBanner.transform,
            "",
            22f,
            new Color(0.16f, 0.32f, 0.42f, 1f),
            TextAlignmentOptions.Center);
        _recordsText.enableAutoSizing = true;
        _recordsText.fontSizeMin = 15f;
        _recordsText.fontSizeMax = 23f;
        RectTransform recTextRt = _recordsText.rectTransform;
        recTextRt.anchorMin = Vector2.zero;
        recTextRt.anchorMax = Vector2.one;
        recTextRt.offsetMin = new Vector2(12f, 4f);
        recTextRt.offsetMax = new Vector2(-12f, -4f);

        _prevButton = UiStyleHelper.CreateButton(
            "PrevButton",
            card.transform,
            "이전",
            new Color(0.84f, 0.86f, 0.90f, 1f),
            new Color(0.18f, 0.22f, 0.28f, 1f),
            26f,
            OnPrevClicked,
            out _);
        RectTransform prevRt = _prevButton.GetComponent<RectTransform>();
        prevRt.anchorMin = new Vector2(0.07f, 0.04f);
        prevRt.anchorMax = new Vector2(0.42f, 0.13f);
        prevRt.offsetMin = Vector2.zero;
        prevRt.offsetMax = Vector2.zero;

        _nextButton = UiStyleHelper.CreateButton(
            "NextButton",
            card.transform,
            "다음",
            new Color(0.22f, 0.62f, 0.72f, 1f),
            Color.white,
            26f,
            OnNextClicked,
            out _nextButtonLabel);
        RectTransform nextRt = _nextButton.GetComponent<RectTransform>();
        nextRt.anchorMin = new Vector2(0.46f, 0.04f);
        nextRt.anchorMax = new Vector2(0.93f, 0.13f);
        nextRt.offsetMin = Vector2.zero;
        nextRt.offsetMax = Vector2.zero;
    }

    private void Open(bool markCompleteOnClose)
    {
        _markCompleteOnClose = markCompleteOnClose;
        _pageIndex = 0;
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        RefreshPage();
    }

    private void RefreshPage()
    {
        _titleText.text = StepTitles[_pageIndex];
        _bodyText.text = StepBodies[_pageIndex];

        _prevButton.interactable = _pageIndex > 0;
        bool isLast = _pageIndex >= StepTitles.Length - 1;
        _nextButtonLabel.text = isLast ? "확인 (닫기)" : "다음";

        if (_recordsText != null && _recordsText.transform.parent != null)
        {
            PlayerLifetimeRecords records = GameManager.Instance != null ? GameManager.Instance.LifetimeRecords : null;
            bool hasRecords = records != null && records.TotalTrianglesSettled > 0;
            _recordsText.transform.parent.gameObject.SetActive(hasRecords);
            if (hasRecords)
            {
                _recordsText.text =
                    $"누적 기록 · 결산 {records.TotalTrianglesSettled}회 · 최고 {records.BestSingleDayScore:N0}점 · 최대 {records.LargestTriangleAreaSqM:N0}m2";
            }
        }
    }

    private void OnPrevClicked()
    {
        if (_pageIndex > 0)
        {
            _pageIndex--;
            RefreshPage();
        }
    }

    private void OnNextClicked()
    {
        if (_pageIndex < StepTitles.Length - 1)
        {
            _pageIndex++;
            RefreshPage();
            return;
        }

        if (_markCompleteOnClose && GameManager.Instance != null)
            GameManager.Instance.MarkTutorialCompleted();

        gameObject.SetActive(false);
    }
}
