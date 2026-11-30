using BabinikuGPS.Core;
using TMPro;
using UnityEngine;

// 가챠 화면의 확률 안내 패널. 표기 확률은 GachaOddsLogic 상수에서 가져온다
public class GachaOddsBannerScript : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _text;

    public static string BuildOddsText()
    {
        return "확률 안내\n"
            + $"Lv.1 {GachaOddsLogic.Lv1RatePercent}% · Lv.2 {GachaOddsLogic.Lv2RatePercent}% · Lv.3 {GachaOddsLogic.Lv3RatePercent}%";
    }

    private void OnEnable()
    {
        if (_text == null)
            return;

        UiStyleHelper.ApplyKoreanFont(_text);
        _text.text = BuildOddsText();
    }
}
