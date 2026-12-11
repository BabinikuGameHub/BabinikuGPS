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

    private void BuildSinglePullButton()
    {
        Transform parent = GameManager.Instance != null && GameManager.Instance.GachaPanel != null
            ? GameManager.Instance.GachaPanel.transform : transform.parent;
        if (parent == null || parent.Find("SinglePullButton") != null)
            return;

        GameObject buttonGo = new GameObject("SinglePullButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonGo.transform.SetParent(parent, false);
        RectTransform rt = buttonGo.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.09f);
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

    public void RollGacha()
    {
        if (GameManager.Instance != null && !GameManager.Instance.FreeGuidedPullUsed)
        {
            RollFreeGuidedGacha();
            return;
        }
        StartRoll(10);
    }

    public void RollSingleGacha()
    {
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
