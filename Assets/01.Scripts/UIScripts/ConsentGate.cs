using System;
using BabinikuGPS.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// First scene of the build. Until the player has accepted the Korean consent text it shows that text; the Map scene
/// (Mapbox telemetry, GPS permission) is only loaded afterwards. Acceptance is stored as a UTC timestamp in
/// PlayerPrefs "babiniku.consent.v1", separate from the save file.
/// </summary>
public class ConsentGate : MonoBehaviour
{
    public const string MainSceneName = "MainScene";
    private const float CardWidth = 960f;

    private void Start()
    {
        if (ConsentLogic.HasConsented(PlayerPrefs.GetString(ConsentLogic.PrefKey, string.Empty)))
        {
            LoadMain();
            return;
        }

        BuildUi();
    }

    private void Accept()
    {
        PlayerPrefs.SetString(ConsentLogic.PrefKey, ConsentLogic.CreateRecord(DateTime.UtcNow));
        PlayerPrefs.Save();
        LoadMain();
    }

    private static void Decline()
    {
        Application.Quit();
    }

    private static void LoadMain()
    {
        SceneManager.LoadScene(MainSceneName);
    }

    private void BuildUi()
    {
        GameObject canvasGo = new GameObject("ConsentCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        // Expand keeps the 1920 reference height on unfolded and landscape screens.
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        GameObject backdrop = UiStyleHelper.CreatePanel("Backdrop", canvasGo.transform, new Color(0.07f, 0.09f, 0.14f, 1f));
        Stretch(backdrop.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f);

        GameObject safeArea = new GameObject("SafeArea", typeof(RectTransform));
        safeArea.transform.SetParent(backdrop.transform, false);
        Stretch(safeArea.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f);
        // Added last: its OnEnable applies the insets, which Stretch would overwrite.
        safeArea.AddComponent<SafeAreaFitter>();

        // Fixed width, centred: Expand guarantees a canvas at least 1080 wide.
        GameObject card = UiStyleHelper.CreatePanel("Card", safeArea.transform, new Color(0.13f, 0.17f, 0.26f, 1f));
        RectTransform cardRect = card.GetComponent<RectTransform>();
        Stretch(cardRect, 0.5f, 0.08f, 0.5f, 0.92f);
        cardRect.sizeDelta = new Vector2(CardWidth, 0f);

        TextMeshProUGUI title = UiStyleHelper.CreateText(
            "Title", card.transform, ConsentLogic.Title, 46f, new Color(1f, 0.88f, 0.44f, 1f), TextAlignmentOptions.Center);
        title.enableAutoSizing = true;
        title.fontSizeMin = 30f;
        title.fontSizeMax = 46f;
        Stretch(title.rectTransform, 0.06f, 0.86f, 0.94f, 0.96f);

        BuildScrollingBody(card.transform);

        Button accept = UiStyleHelper.CreateButton(
            "AcceptButton", card.transform, ConsentLogic.AcceptLabel,
            new Color(0.95f, 0.72f, 0.18f, 1f), new Color(0.12f, 0.10f, 0.08f, 1f), 38f, Accept, out TextMeshProUGUI _);
        Stretch(accept.GetComponent<RectTransform>(), 0.07f, 0.12f, 0.93f, 0.22f);

        Button decline = UiStyleHelper.CreateButton(
            "DeclineButton", card.transform, "동의하지 않고 종료",
            new Color(0.25f, 0.30f, 0.40f, 0.95f), Color.white, 28f, Decline, out TextMeshProUGUI _);
        Stretch(decline.GetComponent<RectTransform>(), 0.07f, 0.03f, 0.93f, 0.10f);
    }

    private static void BuildScrollingBody(Transform card)
    {
        // The transparent image is the drag target for the ScrollRect.
        GameObject view = new GameObject("BodyScroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        view.transform.SetParent(card, false);
        view.GetComponent<Image>().color = Color.clear;
        RectTransform viewRect = view.GetComponent<RectTransform>();
        Stretch(viewRect, 0.07f, 0.26f, 0.93f, 0.85f);

        TextMeshProUGUI body = UiStyleHelper.CreateText(
            "Body", view.transform, ConsentLogic.BodyText, 32f, new Color(0.92f, 0.95f, 0.99f, 1f), TextAlignmentOptions.TopLeft);
        body.enableAutoSizing = false;
        RectTransform content = body.rectTransform;
        Stretch(content, 0f, 1f, 1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = view.GetComponent<ScrollRect>();
        scroll.viewport = viewRect;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
    }

    private static void Stretch(RectTransform rt, float minX, float minY, float maxX, float maxY)
    {
        rt.anchorMin = new Vector2(minX, minY);
        rt.anchorMax = new Vector2(maxX, maxY);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
