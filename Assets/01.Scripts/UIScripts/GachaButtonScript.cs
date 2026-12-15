using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GachaButtonScript : MonoBehaviour
{
    [SerializeField] GameObject _popUpHolder;
    [SerializeField] GameObject _gachaResultPopupPrefab;
    Animation _gachaRollAnimation;

    private int _pendingPullCount = 10;
    private bool _isGuidedPull;
    private int _currentGachaCost => _pendingPullCount == 1
        ? BabinikuGPS.Core.EconomyConfig.Default.singlePullCost
        : BabinikuGPS.Core.EconomyConfig.Default.tenPullCost;

    public void Awake()
    {
        _gachaRollAnimation = GetComponent<Animation>();
        BuildSinglePullButton();
    }

    private void OnEnable() => ApplyLayout();

    private void OnRectTransformDimensionsChange() => ApplyLayout();

    // 아래에서부터 확률 안내 → 배너 → 1회 뽑기 → ON AIR → 다이얼 순서로 겹치지 않게 놓는다.
    // 세로가 넉넉하면 씬의 배치를 그대로 쓰고, 짧은 화면(Fold 펼침)에서는 위로 밀고 다이얼을 줄인다.
    private void ApplyLayout()
    {
        Transform panel = transform.parent;
        if (panel == null)
            return;
        RectTransform button = panel.Find("SinglePullButton") as RectTransform;
        RectTransform banner = panel.Find("Banner") as RectTransform;
        RectTransform onAir = transform.Find("OnAir") as RectTransform;
        RectTransform dial = transform.Find("DialAndBackground") as RectTransform;
        float height = ((RectTransform)panel).rect.height;
        if (button == null || banner == null || onAir == null || dial == null || height <= 0f)
            return;

        const float gap = 8f;
        const float dialMaxSize = 600f;

        float artHeight = GachaOddsBannerScript.GetArtHeight(banner);
        float bannerCenter = Mathf.Max(banner.anchorMin.y * height,
            GachaOddsBannerScript.HeightBelowArt + artHeight * 0.5f);
        float artTop = bannerCenter + artHeight * 0.5f;

        float onAirCenter = Mathf.Max(onAir.anchorMin.y * height,
            artTop + gap + button.sizeDelta.y + gap + onAir.sizeDelta.y * 0.5f);
        float onAirTop = onAirCenter + onAir.sizeDelta.y * 0.5f;
        float buttonCenter = (artTop + onAirCenter - onAir.sizeDelta.y * 0.5f) * 0.5f;

        float dialSize = Mathf.Clamp(height - onAirTop - gap * 2f, 0f, dialMaxSize);
        float dialCenter = Mathf.Max(onAirTop + gap + dialSize * 0.5f,
            Mathf.Min(dial.anchorMin.y * height, height - gap - dialSize * 0.5f));

        SetCenterY(banner, bannerCenter, height);
        SetCenterY(button, buttonCenter, height);
        SetCenterY(onAir, onAirCenter, height);
        dial.sizeDelta = new Vector2(dialSize, dialSize);
        SetCenterY(dial, dialCenter, height);
    }

    private static void SetCenterY(RectTransform rt, float centerFromBottom, float parentHeight)
        => rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, centerFromBottom - rt.anchorMin.y * parentHeight);

    private void BuildSinglePullButton()
    {
        Transform parent = GameManager.Instance != null && GameManager.Instance.GachaPanel != null
            ? GameManager.Instance.GachaPanel.transform : transform.parent;
        if (parent == null || parent.Find("SinglePullButton") != null)
            return;

        GameObject buttonGo = new GameObject("SinglePullButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonGo.transform.SetParent(parent, false);
        RectTransform rt = buttonGo.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(360f, 82f);

        Image image = buttonGo.GetComponent<Image>();
        image.color = new Color(0.12f, 0.37f, 0.55f, 0.98f);
        image.raycastTarget = true;
        Button button = buttonGo.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(RollSingleGacha);

        TextMeshProUGUI label = UiStyleHelper.CreateText("Label", buttonGo.transform,
            $"1회 뽑기 · {BabinikuGPS.Core.EconomyConfig.Default.singlePullCost:N0} P", 27f, Color.white, TextAlignmentOptions.Center);
        label.enableAutoSizing = true;
        label.fontSizeMin = 19f;
        label.fontSizeMax = 28f;
        label.raycastTarget = false;
        RectTransform labelRt = label.rectTransform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = new Vector2(8f, 4f);
        labelRt.offsetMax = new Vector2(-8f, -4f);
    }

    // 최신 버전 저장 파일(읽기 전용) 상태에서는 뽑기를 시작하지 않고 안내만 띄운다
    private static bool BlockedByNewerSave()
    {
        if (GameManager.Instance == null || !GameManager.Instance.IsSaveWriteBlocked)
            return false;
        GameManager.Instance.PopupMessage(GameManager.NewerSaveMessage);
        return true;
    }

    public void RollGacha()
    {
        if (BlockedByNewerSave())
            return;
        if (GameManager.Instance != null && !GameManager.Instance.FreeGuidedPullUsed)
        {
            RollFreeGuidedGacha();
            return;
        }
        StartRoll(10);
    }

    public void RollSingleGacha()
    {
        if (BlockedByNewerSave())
            return;
        if (GameManager.Instance != null && !GameManager.Instance.FreeGuidedPullUsed)
        {
            RollFreeGuidedGacha();
            return;
        }
        StartRoll(1, false);
    }

    public void RollFreeGuidedGacha()
    {
        if (GameManager.Instance == null || GameManager.Instance.FreeGuidedPullUsed || _gachaRollAnimation.isPlaying)
            return;
        StartRoll(10, true);
    }

    private void StartRoll(int pullCount)
        => StartRoll(pullCount, false);

    private void StartRoll(int pullCount, bool guided)
    {
        if (_gachaRollAnimation.isPlaying)
            return;

        _pendingPullCount = pullCount;
        _isGuidedPull = guided;

        if (GameManager.Instance != null && !GameManager.Instance.FreeGuidedPullUsed)
        {
            _pendingPullCount = 10;
            _isGuidedPull = true;
        }

        long currentPoint =GameManager.Instance.GetScore();

        if (!_isGuidedPull && currentPoint < _currentGachaCost)
        {
            GameManager.Instance.PopupMessage("포인트가 부족합니다!");
            return;
        }

        DialAnimation();


    }

    private void DialAnimation()
    {
        _gachaRollAnimation.Play("GachaDialRotation");

    }


    private void DialRewind()
    {
        _gachaRollAnimation.Play("GachaDialRewind");

    }

    private void ResolveGacha()
    {

        if (!_isGuidedPull)
            GameManager.Instance.SubtractScore(_currentGachaCost);

        int rolledPityCounter = GameManager.Instance.PityCounter;
        List<CharacterSO> list = _isGuidedPull
            ? GachaManager.Instance.RollGuidedTenPull(out rolledPityCounter)
            : GachaManager.Instance.RollMultiCharacter(_pendingPullCount);
        bool[] isNew = BuildNewPullFlags(list);

        if (_isGuidedPull)
        {
            if (!GameManager.Instance.CompleteFreeGuidedPull(list, rolledPityCounter)) return;
        }
        else
        {
            GameManager.Instance.AddObtainedCharacters(list);
            GameManager.Instance.SaveProgress();
        }

        GameObject gachaResultPopUpObject = Instantiate(_gachaResultPopupPrefab, _popUpHolder.transform);
        GachaResultPopupScript gachaResultPopupScript = gachaResultPopUpObject.GetComponent<GachaResultPopupScript>();

        gachaResultPopupScript.InitializeWithSO(list, isNew, _isGuidedPull);
        GachaOddsBannerScript odds = FindObjectOfType<GachaOddsBannerScript>(true);
        odds?.RefreshText();

        DialRewind();
    }

    private static bool[] BuildNewPullFlags(List<CharacterSO> pulls)
    {
        bool[] result = new bool[pulls.Count];
        var owned = GameManager.Instance.GetCurrentCharacterDict();
        var seenNew = new System.Collections.Generic.HashSet<CharacterSO>();
        for (int i = 0; i < pulls.Count; i++)
            result[i] = pulls[i] != null &&
                (!owned.TryGetValue(pulls[i], out int count) || count <= 0) && seenNew.Add(pulls[i]);
        return result;
    }

}
