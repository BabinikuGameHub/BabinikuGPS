using System.Collections;
using System.Collections.Generic;
using BabinikuGPS.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ScorePopupScript : MonoBehaviour
{
    public const string ConfirmLabel = "확인";

    [SerializeField] private TextMeshProUGUI _scoreText;

    // 결산 모달에 표시되는 행 (라벨, 값). 검증에서도 읽을 수 있게 공개한다
    public readonly struct BreakdownRow
    {
        public readonly string Label;
        public readonly string Value;
        public BreakdownRow(string label, string value) { Label = label; Value = value; }
    }

    public static List<BreakdownRow> BuildBreakdownRows(PinScoreBreakdown breakdown, DailyDepthSettlementSummary depthSummary, long totalScore, bool firstWeekBoostActive = false)
    {
        List<SettlementPresentationRow> presentationRows = SettlementPresentationLogic.BuildRows(
            breakdown, depthSummary, totalScore, firstWeekBoostActive, EconomyConfig.Default.firstWeekMultiplier);
        List<BreakdownRow> rows = new List<BreakdownRow>(presentationRows.Count);
        foreach (SettlementPresentationRow row in presentationRows)
            rows.Add(new BreakdownRow(row.Label, row.Value));
        return rows;
    }
    public void PopupEvent(string text)
    {
        this.gameObject.SetActive(true);
        UiStyleHelper.ApplyKoreanFont(_scoreText);

        _scoreText.text = text;

        Destroy(this.gameObject, 3f);
    }

    // 결산 내역 모달. 자동으로 사라지지 않고 확인 버튼을 눌러야 닫힌다
    public GameObject PopupSettlementBreakdown(PinScoreBreakdown breakdown, DailyDepthSettlementSummary depthSummary,
        long totalScore, bool firstWeekBoostActive = false)
    {
        Transform host = transform.parent != null ? transform.parent : transform;
        GameObject modal = BuildModal(host, BuildBreakdownRows(breakdown, depthSummary, totalScore, firstWeekBoostActive));
        Destroy(this.gameObject);
        return modal;
    }
    private static GameObject BuildModal(Transform host, List<BreakdownRow> rows)
    {
        GameObject root = new GameObject("SettlementBreakdownModal", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(host, false);
        SetAnchors(root.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f);
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0.04f, 0.06f, 0.10f, 0.72f);
        dim.raycastTarget = true;

        GameObject card = UiStyleHelper.CreatePanel("Card", root.transform, new Color(0.98f, 0.96f, 0.91f, 0.99f), true);
        SetAnchors(card.GetComponent<RectTransform>(), 0.07f, 0.20f, 0.93f, 0.80f);

        TextMeshProUGUI title = UiStyleHelper.CreateText("Title", card.transform, "오늘의 결산", 40f,
            new Color(0.22f, 0.30f, 0.38f, 1f), TextAlignmentOptions.Center);
        SetAnchors(title.rectTransform, 0.06f, 0.88f, 0.94f, 0.98f);

        // 첫 주에는 행이 하나 늘어난다. 합계 행 아래쪽이 항상 확인 버튼(위쪽 0.13)보다 위에 남도록 행 높이를 줄인다
        const float top = 0.87f;
        const float bottom = 0.16f;
        const float totalGap = 0.015f;
        float rowHeight = Mathf.Min(0.095f, (top - bottom - totalGap) / Mathf.Max(1, rows.Count));
        for (int i = 0; i < rows.Count; i++)
        {
            bool isTotal = i == rows.Count - 1;
            float y1 = top - rowHeight * i - (isTotal ? totalGap : 0f);
            float y0 = y1 - rowHeight;

            Color color = isTotal ? new Color(0.76f, 0.24f, 0.18f, 1f) : new Color(0.18f, 0.20f, 0.24f, 1f);
            float size = isTotal ? 34f : 28f;

            TextMeshProUGUI label = UiStyleHelper.CreateText(isTotal ? "TotalLabel" : "Label_" + i, card.transform, rows[i].Label, size, color, TextAlignmentOptions.Left);
            SetAnchors(label.rectTransform, 0.08f, y0, 0.52f, y1);

            TextMeshProUGUI value = UiStyleHelper.CreateText(isTotal ? "TotalValue" : "Value_" + i, card.transform, rows[i].Value, size, color, TextAlignmentOptions.Right);
            value.enableAutoSizing = true;
            value.fontSizeMin = 16f;
            value.fontSizeMax = size;
            SetAnchors(value.rectTransform, 0.50f, y0, 0.92f, y1);
        }

        Button confirm = UiStyleHelper.CreateButton("ConfirmButton", card.transform, ConfirmLabel,
            new Color(0.22f, 0.56f, 0.70f, 1f), Color.white, 30f, () => Destroy(root), out _);
        SetAnchors(confirm.GetComponent<RectTransform>(), 0.25f, 0.03f, 0.75f, 0.13f);

        return root;
    }

    private static void SetAnchors(RectTransform rt, float xMin, float yMin, float xMax, float yMax)
    {
        rt.anchorMin = new Vector2(xMin, yMin);
        rt.anchorMax = new Vector2(xMax, yMax);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    public void PopupScoreEvent(long score)
    {
        this.gameObject.SetActive(true);
        UiStyleHelper.ApplyKoreanFont(_scoreText);

        _scoreText.text = $"{score:N0}점\n 획득!!";

        Destroy(this.gameObject, 3f);
    }
}
