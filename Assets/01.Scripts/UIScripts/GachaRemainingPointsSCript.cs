using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class GachaRemainingPointsSCript : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI _pointText;

    void OnEnable()
    {
        UpdatePoints();
        if (GameManager.Instance != null)
        {
            GameManager.Instance.ScoreUpdate.RemoveListener(UpdatePoints);
            GameManager.Instance.ScoreUpdate.AddListener(UpdatePoints);
        }
    }

    private void OnDisable()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.ScoreUpdate.RemoveListener(UpdatePoints);
    }

    // Update is called once per frame
    void UpdatePoints()
    {
        if (GameManager.Instance == null || _pointText == null)
            return;

        long points = GameManager.Instance.GetScore();
        _pointText.text = points.ToString("N0");
    }
}
