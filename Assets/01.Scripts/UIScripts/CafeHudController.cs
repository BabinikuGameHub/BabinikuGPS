using System.Collections.Generic;
using BabinikuGPS.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime HUD for [Panel] Cafe:
/// - Top idle bonus tip jar card (rate/hr, pending accumulation up to 12h, Claim >= 10 P, Mute toggle)
/// - Floating Korean speech bubbles anchored to tapped Cafe characters
/// </summary>
public class CafeHudController : MonoBehaviour
{
    public static CafeHudController Instance { get; private set; }

    private Camera _cafeCamera;
    private RectTransform _panelRect;

    private GameObject _tipCardGo;
    private TextMeshProUGUI _rateText;
    private TextMeshProUGUI _pendingText;
    private Button _claimButton;
    private Image _claimButtonImage;
    private TextMeshProUGUI _claimButtonLabel;
    private Button _muteButton;
    private TextMeshProUGUI _muteButtonLabel;
    private Button _notifMuteButton;
    private TextMeshProUGUI _notifMuteButtonLabel;
    private Button _telemetryButton;
    private TextMeshProUGUI _telemetryButtonLabel;

    private float _nextRefreshTime;

    private readonly List<ActiveBubble> _bubbles = new List<ActiveBubble>();

    private struct ActiveBubble
    {
        public GameObject Go;
        public RectTransform Rect;
        public Transform Target;
        public CanvasGroup Group;
        public float SpawnTime;
        public float Duration;
    }

    public void Initialize(Camera cafeCamera)
    {
        Instance = this;
        _cafeCamera = cafeCamera != null ? cafeCamera : (GameManager.Instance != null ? GameManager.Instance.CafeCamera : null);
        _panelRect = GetComponent<RectTransform>();

        BuildHudIfNeeded();
        SubscribeEvents();
        RefreshTipJar();
        RefreshMuteButton();
        RefreshNotifMuteButton();
        RefreshTelemetryButton();
    }

    private void Awake()
    {
        if (Instance == null)
            Instance = this;
    }

    private void OnEnable()
    {
        Instance = this;
        SubscribeEvents();
        RefreshTipJar();
        RefreshMuteButton();
        RefreshNotifMuteButton();
        RefreshTelemetryButton();
    }

    private void OnDisable()
    {
        ClearAllBubbles();
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
        ClearAllBubbles();
        if (Instance == this)
            Instance = null;
    }

    private void SubscribeEvents()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.CharacterRosterChanged -= RefreshTipJar;
            GameManager.Instance.CharacterRosterChanged += RefreshTipJar;
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.MuteChanged -= OnMuteChanged;
            AudioManager.Instance.MuteChanged += OnMuteChanged;
        }

        if (LocalNotificationManager.Instance != null)
        {
            LocalNotificationManager.Instance.PreferencesChanged -= OnNotifPreferencesChanged;
            LocalNotificationManager.Instance.PreferencesChanged += OnNotifPreferencesChanged;
        }
    }

    private void UnsubscribeEvents()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.CharacterRosterChanged -= RefreshTipJar;

        if (AudioManager.Instance != null)
            AudioManager.Instance.MuteChanged -= OnMuteChanged;

        if (LocalNotificationManager.Instance != null)
            LocalNotificationManager.Instance.PreferencesChanged -= OnNotifPreferencesChanged;
    }

    private void Update()
    {
        bool dictOpen = DictPanelScript.Instance != null && DictPanelScript.Instance._panelOn;
        if (_tipCardGo != null && _tipCardGo.activeSelf == dictOpen)
            _tipCardGo.SetActive(!dictOpen);

        if (Time.unscaledTime >= _nextRefreshTime)
        {
            _nextRefreshTime = Time.unscaledTime + 5.0f;
            RefreshTipJar();
        }

        UpdateSpeechBubbles();
    }

    private void BuildHudIfNeeded()
    {
        if (_tipCardGo != null)
            return;

        _tipCardGo = UiStyleHelper.CreatePanel(
            "CafeTipJarCard",
            transform,
            new Color(0.11f, 0.14f, 0.22f, 0.88f),
            raycastTarget: true);
        RectTransform cardRt = _tipCardGo.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.03f, 1f);
        cardRt.anchorMax = new Vector2(0.97f, 1f);
        cardRt.pivot = new Vector2(0.5f, 1f);
        cardRt.anchoredPosition = new Vector2(0f, -12f);
        cardRt.sizeDelta = new Vector2(0f, 112f);

        HorizontalLayoutGroup hlg = _tipCardGo.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(16, 14, 12, 12);
        hlg.spacing = 10f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;

        // Left: rate + pending text column
        GameObject textCol = new GameObject("TipTextColumn", typeof(RectTransform));
        textCol.transform.SetParent(_tipCardGo.transform, false);
        LayoutElement colLe = textCol.AddComponent<LayoutElement>();
        colLe.flexibleWidth = 1f;

        VerticalLayoutGroup colVlg = textCol.AddComponent<VerticalLayoutGroup>();
        colVlg.spacing = 4f;
        colVlg.childAlignment = TextAnchor.MiddleLeft;
        colVlg.childControlWidth = true;
        colVlg.childControlHeight = true;
        colVlg.childForceExpandWidth = true;
        colVlg.childForceExpandHeight = false;

        _rateText = UiStyleHelper.CreateText(
            "TipRateText",
            textCol.transform,
            "카페 팁 박스 · 시간당 +0 P",
            22f,
            new Color(1.00f, 0.88f, 0.44f, 1f),
            TextAlignmentOptions.MidlineLeft);
        _rateText.enableAutoSizing = true;
        _rateText.fontSizeMin = 15f;
        _rateText.fontSizeMax = 24f;

        _pendingText = UiStyleHelper.CreateText(
            "TipPendingText",
            textCol.transform,
            "캐릭터를 영입하면 팁이 쌓입니다",
            18f,
            new Color(0.90f, 0.94f, 0.98f, 1f),
            TextAlignmentOptions.MidlineLeft);
        _pendingText.enableAutoSizing = true;
        _pendingText.fontSizeMin = 13f;
        _pendingText.fontSizeMax = 20f;

        // Claim button
        _claimButton = UiStyleHelper.CreateButton(
            "ClaimIdleButton",
            _tipCardGo.transform,
            "수령하기",
            new Color(0.35f, 0.38f, 0.45f, 0.90f),
            Color.white,
            21f,
            OnClaimClicked,
            out _claimButtonLabel);
        _claimButtonImage = _claimButton.GetComponent<Image>();
        _claimButtonLabel.enableAutoSizing = true;
        _claimButtonLabel.fontSizeMin = 14f;
        _claimButtonLabel.fontSizeMax = 22f;
        LayoutElement claimLe = _claimButton.gameObject.AddComponent<LayoutElement>();
        claimLe.minWidth = 165f;
        claimLe.preferredWidth = 185f;

        // Audio mute button
        _muteButton = UiStyleHelper.CreateButton(
            "MuteToggleButton",
            _tipCardGo.transform,
            "소리 ON",
            new Color(0.18f, 0.25f, 0.36f, 0.92f),
            Color.white,
            19f,
            OnMuteClicked,
            out _muteButtonLabel);
        _muteButtonLabel.enableAutoSizing = true;
        _muteButtonLabel.fontSizeMin = 13f;
        _muteButtonLabel.fontSizeMax = 20f;
        LayoutElement muteLe = _muteButton.gameObject.AddComponent<LayoutElement>();
        muteLe.minWidth = 115f;
        muteLe.preferredWidth = 124f;

        // Notification mute button
        _notifMuteButton = UiStyleHelper.CreateButton(
            "NotifToggleButton",
            _tipCardGo.transform,
            "알림 ON",
            new Color(0.18f, 0.25f, 0.36f, 0.92f),
            Color.white,
            19f,
            OnNotifMuteClicked,
            out _notifMuteButtonLabel);
        _notifMuteButtonLabel.enableAutoSizing = true;
        _notifMuteButtonLabel.fontSizeMin = 13f;
        _notifMuteButtonLabel.fontSizeMax = 20f;
        LayoutElement notifLe = _notifMuteButton.gameObject.AddComponent<LayoutElement>();
        notifLe.minWidth = 115f;
        notifLe.preferredWidth = 124f;

        // Mapbox telemetry opt-out (on by default)
        _telemetryButton = UiStyleHelper.CreateButton(
            "TelemetryToggleButton",
            _tipCardGo.transform,
            TelemetryPreferenceLogic.Label(true),
            new Color(0.18f, 0.25f, 0.36f, 0.92f),
            Color.white,
            17f,
            OnTelemetryClicked,
            out _telemetryButtonLabel);
        _telemetryButtonLabel.enableAutoSizing = true;
        _telemetryButtonLabel.fontSizeMin = 11f;
        _telemetryButtonLabel.fontSizeMax = 18f;
        LayoutElement telemetryLe = _telemetryButton.gameObject.AddComponent<LayoutElement>();
        telemetryLe.minWidth = 115f;
        telemetryLe.preferredWidth = 140f;
    }

    public void RefreshTipJar()
    {
        if (_tipCardGo == null || GameManager.Instance == null)
            return;

        CafeIdleStatus status = GameManager.Instance.GetCafeIdleStatus();

        if (status.HourlyRate <= 0)
        {
            _rateText.text = "카페 팁 박스 · 준비중";
            _pendingText.text = "뽑기로 캐릭터를 영입하면 시간당 포인트가 쌓여요";
            _claimButton.interactable = false;
            _claimButtonImage.color = new Color(0.35f, 0.38f, 0.45f, 0.90f);
            _claimButtonLabel.text = "대기중";
            _claimButtonLabel.color = new Color(0.82f, 0.85f, 0.90f, 1f);
            return;
        }

        _rateText.text = $"카페 팁 박스 · 시간당 +{status.HourlyRate:N0} P";
        if (status.IsCapped)
        {
            _pendingText.text = $"적립 완료: {status.PendingPoints:N0} P (가득 찼어요! 최대 12시간)";
        }
        else if (status.CanClaim)
        {
            _pendingText.text = $"적립중: {status.PendingPoints:N0} P (최대 12시간)";
        }
        else
        {
            _pendingText.text = $"적립중: {status.PendingPoints:N0} P (최소 10 P부터 수령 가능)";
        }

        _claimButton.interactable = status.CanClaim;
        if (status.CanClaim)
        {
            _claimButtonImage.color = new Color(0.95f, 0.72f, 0.18f, 1f);
            _claimButtonLabel.color = new Color(0.12f, 0.10f, 0.08f, 1f);
            _claimButtonLabel.text = $"+{status.PendingPoints:N0} P";
        }
        else
        {
            _claimButtonImage.color = new Color(0.35f, 0.38f, 0.45f, 0.90f);
            _claimButtonLabel.color = new Color(0.84f, 0.86f, 0.92f, 1f);
            _claimButtonLabel.text = "수령하기";
        }
    }

    public void RefreshMuteButton()
    {
        if (_muteButtonLabel == null)
            return;

        bool muted = AudioManager.Instance != null && AudioManager.Instance.IsMuted;
        _muteButtonLabel.text = muted ? "음소거" : "소리 ON";
    }

    public void RefreshNotifMuteButton()
    {
        if (_notifMuteButtonLabel == null)
            return;

        bool muted = LocalNotificationManager.Instance != null && LocalNotificationManager.Instance.IsMuted;
        _notifMuteButtonLabel.text = muted ? "알림 OFF" : "알림 ON";
    }

    public void RefreshTelemetryButton()
    {
        if (_telemetryButtonLabel == null)
            return;

        _telemetryButtonLabel.text = TelemetryPreferenceLogic.Label(MapboxTelemetryPreference.IsEnabled);
    }

    private void OnTelemetryClicked()
    {
        ToggleTelemetry(Mapbox.Unity.MapboxAccess.Instance.SetLocationCollectionState);
    }

    public void ToggleTelemetry(System.Action<bool> applyToSdk)
    {
        try
        {
            MapboxTelemetryPreference.SetEnabled(!MapboxTelemetryPreference.IsEnabled, applyToSdk);
        }
        finally
        {
            RefreshTelemetryButton();
            AudioManager.Instance?.PlaySoftTap();
        }
    }

    private void OnMuteChanged(bool _)
    {
        RefreshMuteButton();
    }

    private void OnNotifPreferencesChanged(NotificationPreferences _)
    {
        RefreshNotifMuteButton();
    }

    private void OnClaimClicked()
    {
        if (GameManager.Instance == null)
            return;

        int claimed = GameManager.Instance.ClaimCafeIdleBonus();
        if (claimed > 0)
        {
            AudioManager.Instance?.PlayCoinClaim();
            GameManager.Instance.PopupMessage($"카페 팁 박스 +{claimed:N0} P 수령!");
            RefreshTipJar();
        }
    }

    private void OnMuteClicked()
    {
        AudioManager audio = AudioManager.EnsureInstance();
        audio.ToggleMute();
        RefreshMuteButton();
        if (!audio.IsMuted)
            audio.PlaySoftTap();
    }

    private void OnNotifMuteClicked()
    {
        LocalNotificationManager notif = LocalNotificationManager.EnsureInstance();
        notif.ToggleMute();
        RefreshNotifMuteButton();
        AudioManager.Instance?.PlaySoftTap();
    }

    public void ShowSpeechBubble(Transform target, string line)
    {
        if (target == null || string.IsNullOrEmpty(line) || !gameObject.activeInHierarchy)
            return;

        if (DictPanelScript.Instance != null && DictPanelScript.Instance._panelOn)
            return;

        if (_panelRect == null)
            _panelRect = GetComponent<RectTransform>();

        for (int i = _bubbles.Count - 1; i >= 0; i--)
        {
            if (_bubbles[i].Target == target || _bubbles.Count >= 3)
            {
                if (_bubbles[i].Go != null)
                    Destroy(_bubbles[i].Go);
                _bubbles.RemoveAt(i);
            }
        }

        GameObject bubbleGo = UiStyleHelper.CreatePanel(
            "CafeSpeechBubble",
            transform,
            new Color(1.00f, 0.98f, 0.90f, 0.96f),
            raycastTarget: false);
        RectTransform rt = bubbleGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(360f, 72f);

        CanvasGroup group = bubbleGo.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        TextMeshProUGUI label = UiStyleHelper.CreateText(
            "BubbleText",
            bubbleGo.transform,
            line,
            20f,
            new Color(0.14f, 0.14f, 0.20f, 1f),
            TextAlignmentOptions.Center);
        label.enableAutoSizing = true;
        label.fontSizeMin = 14f;
        label.fontSizeMax = 21f;
        RectTransform txtRt = label.rectTransform;
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(14f, 8f);
        txtRt.offsetMax = new Vector2(-14f, -8f);

        ActiveBubble bubble = new ActiveBubble
        {
            Go = bubbleGo,
            Rect = rt,
            Target = target,
            Group = group,
            SpawnTime = Time.unscaledTime,
            Duration = 3.2f
        };

        PositionBubble(bubble);
        _bubbles.Add(bubble);
    }

    private void UpdateSpeechBubbles()
    {
        for (int i = _bubbles.Count - 1; i >= 0; i--)
        {
            ActiveBubble bubble = _bubbles[i];
            float age = Time.unscaledTime - bubble.SpawnTime;

            if (bubble.Go == null || bubble.Target == null || age >= bubble.Duration)
            {
                if (bubble.Go != null)
                    Destroy(bubble.Go);
                _bubbles.RemoveAt(i);
                continue;
            }

            if (bubble.Group != null)
            {
                float fadeStart = bubble.Duration - 0.4f;
                bubble.Group.alpha = age > fadeStart
                    ? Mathf.Clamp01(1f - (age - fadeStart) / 0.4f)
                    : 1f;
            }

            PositionBubble(bubble);
        }
    }

    private void PositionBubble(ActiveBubble bubble)
    {
        if (bubble.Rect == null || bubble.Target == null || _panelRect == null)
            return;

        Camera cam = _cafeCamera != null
            ? _cafeCamera
            : (GameManager.Instance != null ? GameManager.Instance.CafeCamera : Camera.main);
        if (cam == null)
            return;

        Vector3 worldAnchor = bubble.Target.position + Vector3.up * 1.6f;
        Vector3 screenPos = cam.WorldToScreenPoint(worldAnchor);
        if (screenPos.z < 0f)
        {
            bubble.Go.SetActive(false);
            return;
        }

        bubble.Go.SetActive(true);

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            _panelRect,
            screenPos,
            null,
            out Vector2 localPos))
        {
            Rect r = _panelRect.rect;
            float halfW = bubble.Rect.rect.width * 0.5f + 12f;
            float maxY = r.yMax - 140f - bubble.Rect.rect.height;
            float clampedX = Mathf.Clamp(localPos.x, r.xMin + halfW, r.xMax - halfW);
            float clampedY = Mathf.Clamp(localPos.y, r.yMin + 24f, Mathf.Max(r.yMin + 24f, maxY));
            bubble.Rect.anchoredPosition = new Vector2(clampedX, clampedY);
        }
    }

    private void ClearAllBubbles()
    {
        for (int i = 0; i < _bubbles.Count; i++)
        {
            if (_bubbles[i].Go != null)
                Destroy(_bubbles[i].Go);
        }
        _bubbles.Clear();
    }
}
