using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class TopNotchScript : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _currentTimeText;
    [SerializeField] private TextMeshProUGUI _currentDateText;

    private int _lastMinute = -1;

    // 표시가 분 단위이므로 분이 바뀔 때만 문자열을 만든다 (매 프레임 할당 방지)
    void Update()
    {
        System.DateTime now = System.DateTime.Now;
        int minute = now.Hour * 60 + now.Minute;
        if (minute == _lastMinute) return;

        _lastMinute = minute;
        UpdateTime(now);
        UpdateDate(now);
    }

    void UpdateTime(System.DateTime now)
    {
        _currentTimeText.text = now.ToString("t");
    }

    void UpdateDate(System.DateTime now)
    {
        _currentDateText.text = now.ToString("d");
    }
}
