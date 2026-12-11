using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GachaButtonScript : MonoBehaviour
{
    [SerializeField] GameObject _popUpHolder;
    [SerializeField] GameObject _gachaResultPopupPrefab;
    Animation _gachaRollAnimation;

    private int _pendingPullCount = 10;
    private int _currentGachaCost => _pendingPullCount == 1
        ? BabinikuGPS.Core.EconomyConfig.SinglePullCost
        : BabinikuGPS.Core.EconomyConfig.TenPullCost;

    public void Awake()
    {
        _gachaRollAnimation = GetComponent<Animation>();
    }

    public void RollGacha()
    {
        StartRoll(10);
    }

    public void RollSingleGacha()
    {
        StartRoll(1);
    }

    private void StartRoll(int pullCount)
    {
        if (_gachaRollAnimation.isPlaying)
            return;

        _pendingPullCount = pullCount;

        long currentPoint =GameManager.Instance.GetScore();

        if (currentPoint < _currentGachaCost)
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

        GameManager.Instance.SubtractScore(_currentGachaCost);

        List<CharacterSO> list = GachaManager.Instance.RollMultiCharacter(_pendingPullCount);

        GameObject gachaResultPopUpObject = Instantiate(_gachaResultPopupPrefab, _popUpHolder.transform);
        GachaResultPopupScript gachaResultPopupScript = gachaResultPopUpObject.GetComponent<GachaResultPopupScript>();

        gachaResultPopupScript.InitializeWithSO(list);

        GameManager.Instance.AddObtainedCharacters(list);

        GameManager.Instance.SaveProgress();

        DialRewind();
    }

}
