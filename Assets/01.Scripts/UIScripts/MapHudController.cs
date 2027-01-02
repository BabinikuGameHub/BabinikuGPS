using System;
using BabinikuGPS.Core;
using Mapbox.Examples;
using Mapbox.Unity.Location;
using Mapbox.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Manages runtime HUD clarity on [Panel] Map:
/// - Recall Last / Recall All & Help buttons in the top-right corner
/// - Live triangle metrics & projected (Area + P) x X preview before settlement
/// - AreaCalculateButton readiness cue + 4:00 AM reset countdown when settled
/// - Sliver triangle confirmation dialog + GPS permission / lock status banner
/// </summary>
public class MapHudController : MonoBehaviour
{
    public static long CalculatePreviewSettlementForDays(long triangleScore, int dailyDepthBonuses,
        int completedResetDays, EconomyConfig config)
        => EconomyCurve.ApplyFirstWeekBoost(triangleScore, dailyDepthBonuses, completedResetDays, config);

    private static readonly Color ButtonNeutralColor = new Color(0.86f, 0.89f, 0.93f, 0.96f);
    private static readonly Color ButtonReadyColor = new Color(1.00f, 0.85f, 0.28f, 1.00f);
    private static readonly Color ButtonSliverColor = new Color(1.00f, 0.62f, 0.44f, 1.00f);
    private static readonly Color ButtonSettledColor = new Color(0.68f, 0.84f, 0.82f, 0.94f);

    private MapPOIManager _poiManager;

    private Button _areaCalculateButton;
    private Image _areaCalculateImage;
    private TextMeshProUGUI _areaCalculateText;

    private GameObject _recallLastGo;
    private GameObject _recallAllGo;
    private GameObject _previewCardGo;
    private TextMeshProUGUI _previewTitleText;
    private TextMeshProUGUI _previewDetailText;
    private TextMeshProUGUI _previewWarningText;
    private GameObject _dailyObjectiveGo;
    private TextMeshProUGUI _dailyObjectiveText;

    private GameObject _envBannerGo;
    private Image _envBannerBg;
    private TextMeshProUGUI _envBannerText;

    private GameObject _gpsBannerGo;
    private TextMeshProUGUI _gpsBannerText;

    private GameObject _safetyBannerGo;
    private TextMeshProUGUI _safetyBannerText;
    private float _safetyBannerHideTime;

    private GameObject _sliverDialogGo;

    private bool _pulseResolveButton;
    private readonly GpsBannerState _gpsBannerState = new GpsBannerState();
    private GpsBannerStatus _lastGpsBannerStatus = GpsBannerStatus.Hidden;
    private string _lastGpsBannerText;
    private double _gpsMonitorStartTime = -1.0;
    private double _lastGpsEvalTime = -1.0;
    private float _nextGpsPollTime;
    private float _nextEnvRefreshTime;
    private float _nextCountdownRefreshTime;
    private float _nextObjectiveRefreshTime;

    public void Initialize(MapPOIManager poiManager)
    {
        _poiManager = poiManager;

        CacheExistingResolveButton();
        BuildHudIfNeeded();

        if (_poiManager != null)
        {
            _poiManager.PinsChanged -= RefreshHud;
            _poiManager.PinsChanged += RefreshHud;

            if (_poiManager.BiomeDetector != null)
            {
                _poiManager.BiomeDetector.BiomeChanged -= OnEnvironmentUpdated;
                _poiManager.BiomeDetector.BiomeChanged += OnEnvironmentUpdated;
            }

            if (_poiManager.SpotManager != null)
            {
                _poiManager.SpotManager.SpotsUpdated -= UpdateEnvBanner;
                _poiManager.SpotManager.SpotsUpdated += UpdateEnvBanner;
            }
        }

        RefreshHud();
        UpdateGpsBanner(force: true);
        UpdateEnvBanner();
    }

    private void OnDestroy()
    {
        if (_poiManager != null)
        {
            _poiManager.PinsChanged -= RefreshHud;
            if (_poiManager.BiomeDetector != null)
                _poiManager.BiomeDetector.BiomeChanged -= OnEnvironmentUpdated;
            if (_poiManager.SpotManager != null)
                _poiManager.SpotManager.SpotsUpdated -= UpdateEnvBanner;
        }

        if (_sliverDialogGo != null)
            Destroy(_sliverDialogGo);
    }

    private void OnEnable()
    {
        RefreshHud();
        UpdateGpsBanner(force: true);
        UpdateEnvBanner();
    }

    private void OnEnvironmentUpdated(MapBiomeType _)
    {
        UpdateEnvBanner();
    }

    private void Update()
    {
        if (_pulseResolveButton && _areaCalculateButton != null)
        {
            float scale = 1f + 0.032f * Mathf.Sin(Time.time * 3.4f);
            _areaCalculateButton.transform.localScale = new Vector3(scale, scale, 1f);
        }
        else if (_areaCalculateButton != null && _areaCalculateButton.transform.localScale != Vector3.one)
        {
            _areaCalculateButton.transform.localScale = Vector3.one;
        }

        if (Time.unscaledTime >= _nextGpsPollTime)
        {
            _nextGpsPollTime = Time.unscaledTime + 0.5f;
            UpdateGpsBanner(force: false);
        }

        if (Time.unscaledTime >= _nextEnvRefreshTime)
        {
            _nextEnvRefreshTime = Time.unscaledTime + 1.0f;
            UpdateEnvBanner();
        }

        if (Time.unscaledTime >= _nextObjectiveRefreshTime)
        {
            _nextObjectiveRefreshTime = Time.unscaledTime + 30f;
            UpdateDailyObjectiveBanner();
        }

        if (_poiManager != null && _poiManager.HasResolvedToday && Time.unscaledTime >= _nextCountdownRefreshTime)
        {
            _nextCountdownRefreshTime = Time.unscaledTime + 15f;
            RefreshHud();
        }

        if (_safetyBannerGo != null && _safetyBannerGo.activeSelf && Time.unscaledTime >= _safetyBannerHideTime)
        {
            _safetyBannerGo.SetActive(false);
        }
    }

    private void CacheExistingResolveButton()
    {
        Transform btnTr = transform.Find("AreaCalculateButton");
        if (btnTr == null)
            return;

        _areaCalculateButton = btnTr.GetComponent<Button>();
        _areaCalculateImage = btnTr.GetComponent<Image>();
        _areaCalculateText = btnTr.GetComponentInChildren<TextMeshProUGUI>(true);
        if (_areaCalculateText != null)
        {
            UiStyleHelper.ApplyKoreanFont(_areaCalculateText);
            _areaCalculateText.enableAutoSizing = true;
            _areaCalculateText.fontSizeMin = 18f;
            _areaCalculateText.fontSizeMax = 30f;
            _areaCalculateText.margin = new Vector4(10f, 4f, 10f, 4f);
        }
    }

    private void BuildHudIfNeeded()
    {
        if (_previewCardGo != null)
            return;

        // Top-right action cluster (anchored to top-right so top-left AreaCalculateButton stays clear)
        GameObject actionRow = new GameObject("MapActionCluster", typeof(RectTransform));
        actionRow.transform.SetParent(transform, false);
        RectTransform actionRt = actionRow.GetComponent<RectTransform>();
        actionRt.anchorMin = new Vector2(1f, 1f);
        actionRt.anchorMax = new Vector2(1f, 1f);
        actionRt.pivot = new Vector2(1f, 1f);
        actionRt.anchoredPosition = new Vector2(-10f, -8f);
        actionRt.sizeDelta = new Vector2(540f, 88f);

        HorizontalLayoutGroup hlg = actionRow.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleRight;
        hlg.spacing = 8f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        Button recallAllBtn = UiStyleHelper.CreateButton(
            "RecallAllButton",
            actionRow.transform,
            "전체 회수",
            new Color(0.86f, 0.34f, 0.30f, 0.94f),
            Color.white,
            23f,
            OnRecallAllClicked,
            out _);
        LayoutElement recallAllLe = recallAllBtn.gameObject.AddComponent<LayoutElement>();
        recallAllLe.preferredWidth = 158f;
        recallAllLe.preferredHeight = 76f;
        _recallAllGo = recallAllBtn.gameObject;

        Button recallLastBtn = UiStyleHelper.CreateButton(
            "RecallLastButton",
            actionRow.transform,
            "마지막 회수",
            new Color(0.18f, 0.44f, 0.58f, 0.94f),
            Color.white,
            23f,
            OnRecallLastClicked,
            out _);
        LayoutElement recallLastLe = recallLastBtn.gameObject.AddComponent<LayoutElement>();
        recallLastLe.preferredWidth = 178f;
        recallLastLe.preferredHeight = 76f;
        _recallLastGo = recallLastBtn.gameObject;

        Button helpBtn = UiStyleHelper.CreateButton(
            "HelpButton",
            actionRow.transform,
            "?",
            new Color(0.16f, 0.22f, 0.32f, 0.90f),
            Color.white,
            30f,
            TutorialOverlayScript.ShowManual,
            out _);
        LayoutElement helpLe = helpBtn.gameObject.AddComponent<LayoutElement>();
        helpLe.preferredWidth = 76f;
        helpLe.preferredHeight = 76f;

        // Vertical stack below the top bar for preview card & GPS warning banner (prevents overlaps)
        GameObject stackGo = new GameObject("MapTopStack", typeof(RectTransform));
        stackGo.transform.SetParent(transform, false);
        RectTransform stackRt = stackGo.GetComponent<RectTransform>();
        stackRt.anchorMin = new Vector2(0.03f, 1f);
        stackRt.anchorMax = new Vector2(0.97f, 1f);
        stackRt.pivot = new Vector2(0.5f, 1f);
        stackRt.anchoredPosition = new Vector2(0f, -108f);
        stackRt.sizeDelta = new Vector2(0f, 320f);

        VerticalLayoutGroup stackVlg = stackGo.AddComponent<VerticalLayoutGroup>();
        stackVlg.childAlignment = TextAnchor.UpperCenter;
        stackVlg.spacing = 8f;
        stackVlg.childControlWidth = true;
        stackVlg.childControlHeight = false;
        stackVlg.childForceExpandWidth = true;
        stackVlg.childForceExpandHeight = false;

        // Environment & On-Air Spot status strip
        _envBannerGo = UiStyleHelper.CreatePanel(
            "EnvironmentBanner",
            stackGo.transform,
            new Color(0.10f, 0.16f, 0.24f, 0.84f),
            raycastTarget: false);
        _envBannerBg = _envBannerGo.GetComponent<Image>();
        RectTransform envRt = _envBannerGo.GetComponent<RectTransform>();
        envRt.sizeDelta = new Vector2(0f, 44f);

        _envBannerText = UiStyleHelper.CreateText(
            "EnvironmentText",
            _envBannerGo.transform,
            "현재 지형: 확인 중...",
            19f,
            new Color(0.88f, 0.96f, 0.98f, 1f),
            TextAlignmentOptions.Center);
        _envBannerText.enableAutoSizing = true;
        _envBannerText.fontSizeMin = 13f;
        _envBannerText.fontSizeMax = 21f;
        RectTransform envTxtRt = _envBannerText.rectTransform;
        envTxtRt.anchorMin = Vector2.zero;
        envTxtRt.anchorMax = Vector2.one;
        envTxtRt.offsetMin = new Vector2(14f, 4f);
        envTxtRt.offsetMax = new Vector2(-14f, -4f);

        _dailyObjectiveGo = UiStyleHelper.CreatePanel(
            "DailyObjectiveBanner", stackGo.transform,
            new Color(0.20f, 0.25f, 0.18f, 0.90f), raycastTarget: false);
        _dailyObjectiveGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 42f);
        _dailyObjectiveText = UiStyleHelper.CreateText(
            "DailyObjectiveText", _dailyObjectiveGo.transform, string.Empty, 19f,
            new Color(0.95f, 0.94f, 0.80f, 1f), TextAlignmentOptions.Center);
        _dailyObjectiveText.enableAutoSizing = true;
        _dailyObjectiveText.fontSizeMin = 13f;
        _dailyObjectiveText.fontSizeMax = 20f;
        RectTransform objectiveTextRt = _dailyObjectiveText.rectTransform;
        objectiveTextRt.anchorMin = Vector2.zero;
        objectiveTextRt.anchorMax = Vector2.one;
        objectiveTextRt.offsetMin = new Vector2(12f, 3f);
        objectiveTextRt.offsetMax = new Vector2(-12f, -3f);

        // Triangle / score preview card
        _previewCardGo = UiStyleHelper.CreatePanel(
            "TrianglePreviewCard",
            stackGo.transform,
            new Color(0.08f, 0.12f, 0.18f, 0.84f),
            raycastTarget: false);
        RectTransform previewRt = _previewCardGo.GetComponent<RectTransform>();
        previewRt.sizeDelta = new Vector2(0f, 118f);

        VerticalLayoutGroup cardVlg = _previewCardGo.AddComponent<VerticalLayoutGroup>();
        cardVlg.padding = new RectOffset(18, 18, 10, 10);
        cardVlg.spacing = 4f;
        cardVlg.childAlignment = TextAnchor.MiddleCenter;
        cardVlg.childControlWidth = true;
        cardVlg.childControlHeight = true;
        cardVlg.childForceExpandWidth = true;
        cardVlg.childForceExpandHeight = false;

        _previewTitleText = UiStyleHelper.CreateText(
            "PreviewTitle",
            _previewCardGo.transform,
            "",
            28f,
            new Color(1.00f, 0.88f, 0.42f, 1f),
            TextAlignmentOptions.Center);
        _previewTitleText.enableAutoSizing = true;
        _previewTitleText.fontSizeMin = 18f;
        _previewTitleText.fontSizeMax = 30f;

        _previewDetailText = UiStyleHelper.CreateText(
            "PreviewDetail",
            _previewCardGo.transform,
            "",
            21f,
            new Color(0.92f, 0.96f, 0.99f, 1f),
            TextAlignmentOptions.Center);
        _previewDetailText.enableAutoSizing = true;
        _previewDetailText.fontSizeMin = 14f;
        _previewDetailText.fontSizeMax = 22f;

        _previewWarningText = UiStyleHelper.CreateText(
            "PreviewWarning",
            _previewCardGo.transform,
            "",
            20f,
            new Color(1.00f, 0.62f, 0.46f, 1f),
            TextAlignmentOptions.Center);
        _previewWarningText.enableAutoSizing = true;
        _previewWarningText.fontSizeMin = 14f;
        _previewWarningText.fontSizeMax = 21f;

        // GPS signal / permission banner
        _gpsBannerGo = UiStyleHelper.CreatePanel(
            "GpsStatusBanner",
            stackGo.transform,
            new Color(0.55f, 0.18f, 0.16f, 0.90f),
            raycastTarget: false);
        RectTransform gpsRt = _gpsBannerGo.GetComponent<RectTransform>();
        gpsRt.sizeDelta = new Vector2(0f, 52f);

        _gpsBannerText = UiStyleHelper.CreateText(
            "GpsStatusText",
            _gpsBannerGo.transform,
            "",
            22f,
            Color.white,
            TextAlignmentOptions.Center);
        _gpsBannerText.enableAutoSizing = true;
        _gpsBannerText.fontSizeMin = 14f;
        _gpsBannerText.fontSizeMax = 23f;
        RectTransform gpsTextRt = _gpsBannerText.rectTransform;
        gpsTextRt.anchorMin = Vector2.zero;
        gpsTextRt.anchorMax = Vector2.one;
        gpsTextRt.offsetMin = new Vector2(14f, 4f);
        gpsTextRt.offsetMax = new Vector2(-14f, -4f);

        // Transient movement / mock-location safety notice banner
        _safetyBannerGo = UiStyleHelper.CreatePanel(
            "SafetyNoticeBanner",
            stackGo.transform,
            new Color(0.68f, 0.22f, 0.16f, 0.94f),
            raycastTarget: false);
        RectTransform safetyRt = _safetyBannerGo.GetComponent<RectTransform>();
        safetyRt.sizeDelta = new Vector2(0f, 56f);

        _safetyBannerText = UiStyleHelper.CreateText(
            "SafetyNoticeText",
            _safetyBannerGo.transform,
            "",
            21f,
            Color.white,
            TextAlignmentOptions.Center);
        _safetyBannerText.enableAutoSizing = true;
        _safetyBannerText.fontSizeMin = 14f;
        _safetyBannerText.fontSizeMax = 22f;
        RectTransform safetyTextRt = _safetyBannerText.rectTransform;
        safetyTextRt.anchorMin = Vector2.zero;
        safetyTextRt.anchorMax = Vector2.one;
        safetyTextRt.offsetMin = new Vector2(14f, 4f);
        safetyTextRt.offsetMax = new Vector2(-14f, -4f);

        _safetyBannerGo.SetActive(false);
    }

    public void RefreshHud()
    {
        if (_poiManager == null || _previewCardGo == null)
            return;

        UpdateDailyObjectiveBanner();

        int pinCount = _poiManager.PinCount;
        bool settled = _poiManager.HasResolvedToday;
        bool canRecall = _poiManager.CanRecallPins;

        if (_recallLastGo != null)
            _recallLastGo.SetActive(canRecall);
        if (_recallAllGo != null)
            _recallAllGo.SetActive(canRecall && pinCount >= 2);

        bool isSliver = false;

        if (settled)
        {
            _previewCardGo.SetActive(true);
            TimeSpan remaining = DailyResetSchedule.TimeUntilNextReset(DateTime.Now);
            int hours = (int)remaining.TotalHours;
            int mins = remaining.Minutes;
            _previewTitleText.text = $"오늘 결산 완료 · 초기화까지 {hours}시간 {mins}분";
            _previewTitleText.color = new Color(0.55f, 0.94f, 0.88f, 1f);

            PlayerLifetimeRecords records = GameManager.Instance != null ? GameManager.Instance.LifetimeRecords : null;
            if (records != null && records.BestSingleDayScore > 0)
            {
                string depthTag = _poiManager.TryGetDepthPreview(out DailyDepthSettlementSummary settledDepth)
                    ? BuildDepthBonusTag(settledDepth)
                    : string.Empty;
                _previewDetailText.text = $"최고 기록 {records.BestSingleDayScore:N0}점 · 최대 면적 {records.LargestTriangleAreaSqM:N0}m2{depthTag}";
                _previewDetailText.gameObject.SetActive(true);
            }
            else if (_poiManager.TryGetScorePreview(out TriangleMetrics settledMetrics, out PinScoreBreakdown settledBreakdown))
            {
                bool hasDepth = _poiManager.TryGetDepthPreview(
                    out DailyDepthSettlementSummary settledDepth, includeTodayAsSettled: true);
                string depthTag = hasDepth ? BuildDepthBonusTag(settledDepth) : string.Empty;
                int completedDays = GameManager.Instance != null
                    ? EconomyCurve.GetEffectiveCompletedResetDays(GameManager.Instance.CreationResetDay, DateTime.Now, EconomyConfig.Default)
                    : int.MaxValue;
                long settledTotal = CalculatePreviewSettlementForDays(
                    settledBreakdown.TotalScore, hasDepth ? settledDepth.TotalBonusPoints : 0, completedDays, EconomyConfig.Default);
                string boostTag = EconomyCurve.IsFirstWeekBoostActive(completedDays, EconomyConfig.Default)
                    ? $" · 첫 주 ×{EconomyConfig.Default.firstWeekMultiplier:0.##}" : string.Empty;
                _previewDetailText.text =
                    $"오늘 삼각형 {settledMetrics.AreaSqM:N0}m2 · 획득 {settledTotal:N0}점{boostTag}{depthTag}";
                _previewDetailText.gameObject.SetActive(true);
            }
            else
            {
                _previewDetailText.gameObject.SetActive(false);
            }

            _previewWarningText.gameObject.SetActive(false);
        }
        else if (pinCount <= 0)
        {
            bool showPlacePinHint = GameManager.Instance != null
                && OnboardingHintLogic.ShouldShowFirstPinHint(
                    GameManager.Instance.FreeGuidedPullUsed, GameManager.Instance.LifetimeRecords.TotalTrianglesSettled);
            _previewCardGo.SetActive(showPlacePinHint);
            if (showPlacePinHint)
            {
                _previewTitleText.text = OnboardingHintLogic.FirstPinHintTitleKo;
                _previewTitleText.color = new Color(1.00f, 0.88f, 0.42f, 1f);
                _previewDetailText.text = OnboardingHintLogic.FirstPinHintBodyKo;
                _previewDetailText.gameObject.SetActive(true);
                _previewWarningText.gameObject.SetActive(false);
            }
        }
        else if (pinCount == 1)
        {
            _previewCardGo.SetActive(true);
            _previewTitleText.text = "핀 1 / 3 배치됨";
            _previewTitleText.color = new Color(0.65f, 0.95f, 0.92f, 1f);
            _previewDetailText.text = "걸어서 이동한 뒤 핀을 2개 더 찍어 삼각형을 만드세요";
            _previewDetailText.gameObject.SetActive(true);
            _previewWarningText.gameObject.SetActive(false);
        }
        else if (pinCount == 2)
        {
            _previewCardGo.SetActive(true);
            _poiManager.TryGetTwoPinDistanceMeters(out double legMeters);
            _previewTitleText.text = $"핀 2 / 3 배치됨 · 변 길이 {legMeters:N0}m";
            _previewTitleText.color = new Color(0.65f, 0.95f, 0.92f, 1f);
            _previewDetailText.text = "1개 더 찍으면 오늘의 삼각형이 완성됩니다!";
            _previewDetailText.gameObject.SetActive(true);
            _previewWarningText.gameObject.SetActive(false);
        }
        else if (_poiManager.TryGetScorePreview(out TriangleMetrics metrics, out PinScoreBreakdown breakdown))
        {
            _previewCardGo.SetActive(true);
            isSliver = metrics.IsSliver;

            _previewTitleText.color = isSliver
                ? new Color(1.00f, 0.62f, 0.44f, 1f)
                : new Color(1.00f, 0.88f, 0.40f, 1f);

            _poiManager.GetCurrentPinBonusSummary(out int biomeMatchCount, out int spotCount, out _);
            string bonusTag = BuildBonusSummaryTag(biomeMatchCount, spotCount);
            DailyDepthSettlementSummary depth = default;
            if (_poiManager.TryGetDepthPreview(out depth))
            {
                bonusTag += BuildDepthBonusTag(depth);
            }

            _previewDetailText.text =
                $"넓이 {metrics.AreaSqM:N0}m2 (+{breakdown.AreaBonusRounded:N0}) x {breakdown.MultiplierX:0.##} · 변 {metrics.SideAB:0}/{metrics.SideBC:0}/{metrics.SideCA:0}m{bonusTag}";
            int completedDays = GameManager.Instance != null
                ? EconomyCurve.GetEffectiveCompletedResetDays(GameManager.Instance.CreationResetDay, DateTime.Now, EconomyConfig.Default)
                : int.MaxValue;
            long previewSettlement = CalculatePreviewSettlementForDays(
                breakdown.TotalScore, depth.TotalBonusPoints, completedDays, EconomyConfig.Default);
            string boostTag = EconomyCurve.IsFirstWeekBoostActive(completedDays, EconomyConfig.Default)
                ? $" · 첫 주 ×{EconomyConfig.Default.firstWeekMultiplier:0.##}" : string.Empty;
            _previewTitleText.text = $"예상 점수 {previewSettlement:N0}점{boostTag}";
            _previewDetailText.gameObject.SetActive(true);

            _previewWarningText.gameObject.SetActive(isSliver);
            if (isSliver)
            {
                _previewWarningText.text = metrics.SliverReason == SliverWarningReason.TooSmallArea
                    ? "[주의] 삼각형이 너무 작습니다! 핀을 회수해 넓게 찍어보세요"
                    : "[주의] 핀들이 일직선에 가깝습니다! 폭을 넓히면 점수가 커집니다";
            }
        }

        UpdateResolveButtonVisual(pinCount, settled, isSliver);
        UpdateEnvBanner();
    }

    private void UpdateDailyObjectiveBanner()
    {
        if (_dailyObjectiveGo == null || _dailyObjectiveText == null || _poiManager == null)
            return;
        DailyObjectiveEvaluation objective = _poiManager.GetDailyObjectivePreview();
        string prefix = objective.IsCompleted ? "달성! " : "오늘 목표: ";
        _dailyObjectiveText.text = $"{prefix}{objective.Objective.TitleKo} (+{objective.Objective.RewardPoints:N0}P)";
        _dailyObjectiveGo.GetComponent<Image>().color = objective.IsCompleted
            ? new Color(0.18f, 0.42f, 0.29f, 0.96f)
            : new Color(0.20f, 0.25f, 0.18f, 0.90f);
        _dailyObjectiveText.color = objective.IsCompleted
            ? new Color(0.74f, 1.00f, 0.78f, 1f)
            : new Color(0.95f, 0.94f, 0.80f, 1f);
    }

    private static string BuildDepthBonusTag(DailyDepthSettlementSummary summary)
    {
        if (summary.TotalBonusPoints <= 0)
            return $" [이번 주 {summary.WeeklyStreak.SettledDaysThisWeek}일]";
        return $" [모양+{summary.ShapeBonus.RewardPoints:N0} · 목표+{summary.DailyObjective.RewardPoints:N0} · 주간+{summary.WeeklyStreak.MilestoneRewardPoints:N0}]";
    }

    private static string BuildBonusSummaryTag(int biomeMatchCount, int spotCount)
    {
        if (biomeMatchCount > 0 && spotCount > 0)
            return $" [지형+{biomeMatchCount} · 스팟+{spotCount}]";
        if (biomeMatchCount > 0)
            return $" [지형+{biomeMatchCount}]";
        if (spotCount > 0)
            return $" [스팟+{spotCount}]";
        return string.Empty;
    }

    private void UpdateEnvBanner()
    {
        if (_envBannerGo == null || _envBannerText == null)
            return;

        MapBiomeType biome = MapBiomeDetector.Instance != null
            ? MapBiomeDetector.Instance.CurrentPlayerBiome
            : MapBiomeType.Unknown;

        string text = $"현재 지형: {MapBiomeLogic.GetBiomeDisplayName(biome)}";
        bool snapReady = false;

        if (MapBiomeDetector.TryGetCurrentPlayerLatLon(out Vector2d playerLoc) &&
            OnAirSpotManager.Instance != null &&
            OnAirSpotManager.Instance.TryGetNearestAvailableSpot(
                playerLoc.x,
                playerLoc.y,
                250.0,
                out OnAirSpotCandidate nearestSpot,
                out double spotDist))
        {
            if (spotDist <= OnAirSpotLogic.DefaultSnapRadiusMeters)
            {
                snapReady = true;
                text += $" · [{nearestSpot.Name}] 스냅 가능! (+{nearestSpot.BonusP:N0}P)";
            }
            else
            {
                text += $" · 가까운 스팟 [{nearestSpot.Name}] {spotDist:N0}m";
            }
        }

        // M7: lifetime claimed area (sum of every settled triangle). ASCII units: the pixel font has no square-metre glyphs.
        TerritoryHistory territory = GameManager.Instance != null ? GameManager.Instance.TerritoryHistory : null;
        if (territory != null && territory.Count > 0)
        {
            double km2 = territory.TotalAreaKm2;
            text += km2 >= 0.01
                ? $" · 누적 영토 {km2:N2}km2 ({territory.Count}곳)"
                : $" · 누적 영토 {territory.TotalAreaSqM:N0}m2 ({territory.Count}곳)";
        }

        _envBannerText.text = text;
        if (_envBannerBg != null)
        {
            _envBannerBg.color = snapReady
                ? new Color(0.10f, 0.42f, 0.50f, 0.92f)
                : new Color(0.10f, 0.16f, 0.24f, 0.84f);
        }
    }

    private void UpdateResolveButtonVisual(int pinCount, bool settled, bool isSliver)
    {
        if (_areaCalculateButton == null)
            return;

        _pulseResolveButton = !settled && pinCount >= 3 && !isSliver;

        if (_areaCalculateImage != null)
        {
            if (settled)
                _areaCalculateImage.color = ButtonSettledColor;
            else if (pinCount < 3)
                _areaCalculateImage.color = ButtonNeutralColor;
            else if (isSliver)
                _areaCalculateImage.color = ButtonSliverColor;
            else
                _areaCalculateImage.color = ButtonReadyColor;
        }

        if (_areaCalculateText != null)
        {
            if (settled)
                _areaCalculateText.text = "결산 완료";
            else if (pinCount < 3)
                _areaCalculateText.text = $"점수 결산 ({pinCount}/3)";
            else
                _areaCalculateText.text = "점수 결산!";
        }
    }

    private void UpdateGpsBanner(bool force)
    {
        if (_gpsBannerGo == null)
            return;

        double now = Time.unscaledTimeAsDouble;
        if (_gpsMonitorStartTime < 0.0)
        {
            _gpsMonitorStartTime = now;
            _lastGpsEvalTime = now;
        }

        double dt = Math.Max(0.0, now - _lastGpsEvalTime);
        _lastGpsEvalTime = now;

        PlayerLocationFollower follower = PlayerLocationFollower.Instance;
        ILocationProvider provider = LocationProviderFactory.Instance != null
            ? LocationProviderFactory.Instance.DefaultLocationProvider
            : null;
        DeviceLocationProviderAndroidNative nativeProvider = provider as DeviceLocationProviderAndroidNative;

        bool hasAnyFix = follower != null && follower.HasFix;
        double fixAgeSeconds = follower == null ? 0.0 : follower.LastFixAgeSeconds;
        float accuracyMeters = follower == null ? 0f : follower.LastFixAccuracyMeters;
        bool locationEnabled = HasLocationAccess(
            Application.isEditor, Input.location.isEnabledByUser, HasRuntimeLocationPermission());

        if (nativeProvider != null)
        {
            LocationPrecisionMode mode = nativeProvider.ReadLivePermissions().Mode;
            bool nativeServiceAvailable = nativeProvider.CurrentLocation.IsLocationServiceEnabled
                || (nativeProvider.WaitReason != NativeLocationWaitReason.PermissionDenied
                    && nativeProvider.WaitReason != NativeLocationWaitReason.ServiceOff);

            if (mode == LocationPrecisionMode.Denied || !locationEnabled || !nativeServiceAvailable)
            {
                locationEnabled = false;
            }
            else if (mode == LocationPrecisionMode.Approximate)
            {
                bool usableCoarse = nativeProvider.IsUsableCoarseAtNow();
                string approxText = usableCoarse
                    ? Mapbox.Examples.MapPOIManager.ApproximateInUseMessage
                    : Mapbox.Examples.MapPOIManager.ApproximateWaitingMessage;
                GpsBannerStatus approxStatus = GpsBannerStatus.SearchingForSignal;
                if (!force && approxStatus == _lastGpsBannerStatus && approxText == _lastGpsBannerText)
                    return;

                _lastGpsBannerStatus = approxStatus;
                _lastGpsBannerText = approxText;
                _gpsBannerGo.SetActive(true);
                _gpsBannerText.text = approxText;
                return;
            }
            else
            {
                locationEnabled = nativeServiceAvailable;

                bool isPinReady = nativeProvider.IsPinQualifiedAtNow()
                    && follower != null
                    && follower.IsPinReadyFor(
                        nativeProvider.CurrentBindingEpochNanos,
                        nativeProvider.CurrentLocation.AndroidFixElapsedRealtimeNanos);
                if (!isPinReady)
                {
                    hasAnyFix = false;
                    fixAgeSeconds = double.PositiveInfinity;
                    accuracyMeters = 0f;
                }
            }
        }

        GpsBannerStatus status = _gpsBannerState.Evaluate(
            locationEnabled,
            hasAnyFix,
            fixAgeSeconds,
            accuracyMeters,
            now - _gpsMonitorStartTime,
            dt,
            GpsBannerConfig.Default);

        string nextText = status == GpsBannerStatus.PermissionOrServiceDisabled
            ? "위치 서비스/권한이 꺼져 있습니다 (기기 설정에서 위치 허용 필요)"
            : "GPS 위치 신호를 찾는 중... (실외에서 더 정확해집니다)";

        if (!force && status == _lastGpsBannerStatus && nextText == _lastGpsBannerText)
            return;

        _lastGpsBannerStatus = status;
        _lastGpsBannerText = nextText;

        bool showBanner = status != GpsBannerStatus.Hidden;
        _gpsBannerGo.SetActive(showBanner);
        if (!showBanner)
            return;

        _gpsBannerText.text = nextText;
    }

    // isEnabledByUser is only the OS location switch; a denied app permission leaves it true.
    internal static bool HasLocationAccess(bool isEditor, bool serviceEnabled, bool hasPermission)
        => isEditor || (serviceEnabled && hasPermission);

    private static bool HasRuntimeLocationPermission()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.FineLocationPermission)
            || UnityEngine.Android.Permission.HasUserAuthorizedPermission(LocationPermissionFlow.CoarseLocationPermission);
#else
        return true;
#endif
    }

    public void ShowSafetyNotice(string message, float durationSeconds = 3.5f)
    {
        if (string.IsNullOrEmpty(message))
            return;

        BuildHudIfNeeded();
        if (_safetyBannerGo == null || _safetyBannerText == null)
            return;

        _safetyBannerText.text = message;
        _safetyBannerGo.SetActive(true);
        _safetyBannerHideTime = Time.unscaledTime + Mathf.Max(0.5f, durationSeconds);
    }

    private void OnRecallLastClicked()
    {
        if (_poiManager != null)
            _poiManager.RecallLastPin();
    }

    private void OnRecallAllClicked()
    {
        if (_poiManager != null)
            _poiManager.RecallAllPins();
    }

    public void ShowSliverConfirmDialog(TriangleMetrics metrics, Action onConfirm)
    {
        if (_sliverDialogGo != null)
            Destroy(_sliverDialogGo);

        Transform host = GameManager.Instance != null && GameManager.Instance.CommonPanel != null
            ? GameManager.Instance.CommonPanel.transform
            : transform;

        _sliverDialogGo = new GameObject("SliverConfirmDialog", typeof(RectTransform));
        _sliverDialogGo.transform.SetParent(host, false);
        RectTransform rootRt = _sliverDialogGo.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        Image dim = _sliverDialogGo.AddComponent<Image>();
        dim.color = new Color(0.04f, 0.06f, 0.10f, 0.72f);
        dim.raycastTarget = true;

        GameObject card = UiStyleHelper.CreatePanel(
            "SliverCard",
            _sliverDialogGo.transform,
            new Color(0.98f, 0.96f, 0.91f, 0.99f),
            raycastTarget: true);
        RectTransform cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.08f, 0.30f);
        cardRt.anchorMax = new Vector2(0.92f, 0.70f);
        cardRt.offsetMin = Vector2.zero;
        cardRt.offsetMax = Vector2.zero;

        Outline outline = card.AddComponent<Outline>();
        outline.effectColor = new Color(0.82f, 0.36f, 0.26f, 0.95f);
        outline.effectDistance = new Vector2(4f, -4f);

        TextMeshProUGUI title = UiStyleHelper.CreateText(
            "Title",
            card.transform,
            "삼각형이 너무 좁습니다!",
            34f,
            new Color(0.76f, 0.24f, 0.18f, 1f),
            TextAlignmentOptions.Center);
        title.enableAutoSizing = true;
        title.fontSizeMin = 20f;
        title.fontSizeMax = 36f;
        RectTransform titleRt = title.rectTransform;
        titleRt.anchorMin = new Vector2(0.06f, 0.75f);
        titleRt.anchorMax = new Vector2(0.94f, 0.93f);
        titleRt.offsetMin = Vector2.zero;
        titleRt.offsetMax = Vector2.zero;

        string reasonLine = metrics.SliverReason == SliverWarningReason.TooSmallArea
            ? $"현재 넓이 {metrics.AreaSqM:0.#}m2 (권장 {GeoTriangleMath.DefaultMinAreaSqM:0}m2 이상)"
            : $"현재 삼각형 폭 약 {metrics.MinAltitudeMeters:0.#}m · 넓이 {metrics.AreaSqM:0.#}m2";

        TextMeshProUGUI body = UiStyleHelper.CreateText(
            "Body",
            card.transform,
            $"{reasonLine}\n\n점수 결산은 하루 1회만 가능합니다.\n먼저 핀을 회수해 더 넓게 찍으시겠어요?",
            25f,
            new Color(0.18f, 0.20f, 0.24f, 1f),
            TextAlignmentOptions.Center);
        body.enableAutoSizing = true;
        body.fontSizeMin = 17f;
        body.fontSizeMax = 26f;
        RectTransform bodyRt = body.rectTransform;
        bodyRt.anchorMin = new Vector2(0.07f, 0.26f);
        bodyRt.anchorMax = new Vector2(0.93f, 0.73f);
        bodyRt.offsetMin = Vector2.zero;
        bodyRt.offsetMax = Vector2.zero;

        Button cancelBtn = UiStyleHelper.CreateButton(
            "CancelButton",
            card.transform,
            "핀 수정하기",
            new Color(0.22f, 0.56f, 0.70f, 1f),
            Color.white,
            26f,
            CloseSliverDialog,
            out _);
        RectTransform cancelRt = cancelBtn.GetComponent<RectTransform>();
        cancelRt.anchorMin = new Vector2(0.06f, 0.06f);
        cancelRt.anchorMax = new Vector2(0.48f, 0.21f);
        cancelRt.offsetMin = Vector2.zero;
        cancelRt.offsetMax = Vector2.zero;

        Button confirmBtn = UiStyleHelper.CreateButton(
            "ConfirmButton",
            card.transform,
            "그대로 결산",
            new Color(0.84f, 0.36f, 0.28f, 1f),
            Color.white,
            26f,
            () =>
            {
                CloseSliverDialog();
                onConfirm?.Invoke();
            },
            out _);
        RectTransform confirmRt = confirmBtn.GetComponent<RectTransform>();
        confirmRt.anchorMin = new Vector2(0.52f, 0.06f);
        confirmRt.anchorMax = new Vector2(0.94f, 0.21f);
        confirmRt.offsetMin = Vector2.zero;
        confirmRt.offsetMax = Vector2.zero;
    }

    private void CloseSliverDialog()
    {
        if (_sliverDialogGo != null)
        {
            Destroy(_sliverDialogGo);
            _sliverDialogGo = null;
        }
    }
}
