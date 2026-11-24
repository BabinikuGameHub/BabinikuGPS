using System.Collections;
using BabinikuGPS.Core;
using UnityEngine;
using UnityEngine.Animations;

public class CafeFieldCharacter : MonoBehaviour
{
    [SerializeField] private RotationConstraint visualConstraint;

    private CharacterSO _characterSO;
    private Vector3 _baseScale = Vector3.one;
    private bool _hasBaseScale;
    private Coroutine _hopRoutine;

    public CharacterSO CharacterSO => _characterSO;

    private void Awake()
    {
        CacheBaseScaleIfNeeded();
    }

    public void Init(Transform lookAt = null, CharacterSO characterSO = null)
    {
        CacheBaseScaleIfNeeded();
        if (characterSO != null)
            _characterSO = characterSO;
    }

    public void TriggerTapReaction()
    {
        CacheBaseScaleIfNeeded();

        if (_hopRoutine != null)
            StopCoroutine(_hopRoutine);
        _hopRoutine = StartCoroutine(PlayHopRoutine());

        AudioManager.Instance?.PlaySoftTap();
        CafeHudController.Instance?.ShowSpeechBubble(transform, GetGreetingLine());
    }

    private void CacheBaseScaleIfNeeded()
    {
        if (!_hasBaseScale)
        {
            _baseScale = transform.localScale;
            _hasBaseScale = true;
        }
    }

    private IEnumerator PlayHopRoutine()
    {
        const float duration = 0.28f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float squash = Mathf.Sin(t * Mathf.PI);
            float scaleY = 1f + squash * 0.22f;
            float scaleXZ = 1f - squash * 0.08f;

            transform.localScale = new Vector3(
                _baseScale.x * scaleXZ,
                _baseScale.y * scaleY,
                _baseScale.z * scaleXZ);
            yield return null;
        }

        transform.localScale = _baseScale;
        _hopRoutine = null;
    }

    private string GetGreetingLine()
    {
        string rawName = _characterSO != null ? _characterSO.CharacterName : name;
        string baseName = CharacterPromotionLogic.NormalizeCharacterBaseName(rawName).ToLowerInvariant();

        switch (baseName)
        {
            case "에이하브":
            case "ahab":
                return "항해 준비 끝! 오늘 물가는 어때요?";
            case "다밍":
            case "daming":
                return "풀내음 나는 공원 산책, 최고죠!";
            case "호시아":
            case "hoshia":
                return "방송 켜졌어요! 산책하러 가볼까요?";
            case "쿠미르":
            case "kumir":
                return "강가 바람이 시원하네요~";
            case "레모미":
            case "lemomi":
                return "도심 핫플레이스 접수 중!";
            case "사루코":
            case "saruko":
                return "물가에서 만나면 점수 쑥쑥!";
            case "소루카":
            case "soruka":
                return "시내 한복판에서도 반짝반짝!";
            default:
                return "오늘도 화이팅! 카페에서 쉬어가세요~";
        }
    }
}
