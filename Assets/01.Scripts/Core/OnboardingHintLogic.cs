namespace BabinikuGPS.Core
{
    public static class OnboardingHintLogic
    {
        public static bool ShouldShowFirstPinHint(bool freeGuidedPullUsed, int totalTrianglesSettled)
            => freeGuidedPullUsed && totalTrianglesSettled <= 0;

        public const string FirstPinHintTitleKo = "첫 핀을 놓아 보세요";
        public const string FirstPinHintBodyKo = "하단 가운데 배치 버튼을 눌러 현재 위치에 첫 핀을 놓으세요.";
    }
}
