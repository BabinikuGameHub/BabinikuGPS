using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GachaResultPopupScript : MonoBehaviour
{
    [SerializeField] GameObject _resultPrefab;
    [SerializeField] GameObject _resultGroup;
    private bool _isGuidedPull;


    // Start is called before the first frame update

    public void TurnOffPanel()
    {
        if (_isGuidedPull && GameManager.Instance != null)
        {
            BottomMenuScript bottomMenu = FindObjectOfType<BottomMenuScript>(true);
            if (bottomMenu != null)
            {
                bottomMenu.OnMapButtonClick();
                TutorialOverlayScript.ShowIfNeeded();
            }
        }
        Destroy(gameObject);
    }

    public void InitializeWithSO(List<CharacterSO> list)
        => InitializeWithSO(list, null, false);

    public void InitializeWithSO(List<CharacterSO> list, bool[] isNew, bool isGuidedPull)
    {
        _isGuidedPull = isGuidedPull;
        foreach (Transform child in _resultGroup.transform)
        {
            Destroy(child.gameObject);
        }

        for (int i = 0; i < list.Count; i++)
        {
            CharacterSO item = list[i];
            GameObject resultPrefab = Instantiate(_resultPrefab, _resultGroup.transform);
            Image resultImage = resultPrefab.GetComponent<Image>();
            if (resultImage != null)
                resultImage.sprite = item.CharacterSprite;

            ApplyPullCardBadges(resultPrefab, item);
            if (isNew != null && i < isNew.Length && isNew[i])
                AddNewTag(resultPrefab);
        }

    }

    private static void AddNewTag(GameObject cardGo)
    {
        GameObject badge = UiStyleHelper.CreatePanel("NewTag", cardGo.transform,
            new Color(0.16f, 0.65f, 0.34f, 0.98f), raycastTarget: false);
        RectTransform rt = badge.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.70f, 0.02f);
        rt.anchorMax = new Vector2(0.98f, 0.30f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        TextMeshProUGUI label = UiStyleHelper.CreateText("NewLabel", badge.transform, "NEW!", 14f,
            Color.white, TextAlignmentOptions.Center);
        RectTransform labelRt = label.rectTransform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = new Vector2(2f, 1f);
        labelRt.offsetMax = new Vector2(-2f, -1f);
    }

    private static void ApplyPullCardBadges(GameObject cardGo, CharacterSO item)
    {
        if (cardGo == null || item == null)
            return;

        if (item.Level >= 2)
        {
            Outline outline = cardGo.GetComponent<Outline>();
            if (outline == null)
                outline = cardGo.AddComponent<Outline>();

            outline.effectColor = item.Level >= 3
                ? new Color(1.00f, 0.80f, 0.14f, 1.0f)
                : new Color(0.36f, 0.62f, 1.00f, 0.96f);
            outline.effectDistance = item.Level >= 3 ? new Vector2(5f, -5f) : new Vector2(3.5f, -3.5f);
        }

        Color pillColor = item.Level >= 3
            ? new Color(0.88f, 0.58f, 0.08f, 0.96f)
            : (item.Level == 2
                ? new Color(0.32f, 0.44f, 0.88f, 0.95f)
                : new Color(0.18f, 0.22f, 0.30f, 0.88f));

        GameObject badge = UiStyleHelper.CreatePanel("PullLevelBadge", cardGo.transform, pillColor, raycastTarget: false);
        RectTransform badgeRt = badge.GetComponent<RectTransform>();
        badgeRt.anchorMin = new Vector2(0.03f, 0.74f);
        badgeRt.anchorMax = new Vector2(0.78f, 0.98f);
        badgeRt.offsetMin = Vector2.zero;
        badgeRt.offsetMax = Vector2.zero;

        string pinTag = item.Type == PinType.ADD ? "+P" : (item.Type == PinType.MULTIPLY ? "×X" : "-");
        string label = item.Level >= 3 ? $"LV.3 {pinTag}" : $"Lv.{item.Level} {pinTag}";
        TextMeshProUGUI txt = UiStyleHelper.CreateText("Label", badge.transform, label, 15f, Color.white, TextAlignmentOptions.Center);
        txt.enableAutoSizing = true;
        txt.fontSizeMin = 9f;
        txt.fontSizeMax = 16f;
        RectTransform txtRt = txt.rectTransform;
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(3f, 1f);
        txtRt.offsetMax = new Vector2(-3f, -1f);
    }
}
