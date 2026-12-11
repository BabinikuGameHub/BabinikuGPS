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
        "실제로 이동하면서 지도에 캐릭터 핀 3개를 꽂아보세요.\n(핀 사이는 최소 5m 이상 떨어져야 합니다)\n\n" +
        "배치한 캐릭터는 사라지지 않고 오늘 하루만 출근하며,\n새벽 4시가 되면 자동으로 다시 돌아옵니다!",
        "점수는 (곡선 적용 기본 점수 + P 보너스) × X 배율로 계산됩니다.\n" +
        "첫 7일 동안은 걷기 결산 점수가 2배가 됩니다.\n\n" +
        "• P핀: 고정 P 보너스를 더해줍니다.\n" +
        "• X핀: 전체 배율(×X)을 올려줍니다.\n\n" +
        "결산 전에는 [마지막 회수 / 전체 회수]로 자유롭게 수정할 수 있어요.",
        "핀 3개가 모이면 왼쪽 위 [점수 결산] 버튼으로 포인트를 획득하세요.\n" +
        "(결산은 하루 1회, 매일 새벽 4시에 초기화됩니다)\n\n" +
        "1회 뽑기는 1,000 포인트입니다. 새 캐릭터를 모으고,\n카페 탭에서 캐릭터들과 느긋하게 놀 수 있습니다."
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
