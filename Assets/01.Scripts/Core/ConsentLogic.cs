using System;
using System.Globalization;

namespace BabinikuGPS.Core
{
    /// <summary>First-launch consent record (PlayerPrefs "babiniku.consent.v1" holds the UTC acceptance time).</summary>
    public static class ConsentLogic
    {
        public const string PrefKey = "babiniku.consent.v1";

        public const string Title = "시작하기 전에 확인해 주세요";

        public const bool FirebaseIncludedInBuild =
#if BABINIKU_FIREBASE
            true;
#else
            false;
#endif

        public static string BuildBodyText(bool includeFirebase)
        {
            string text =
                "1. 위치 정보\n" +
                "걸은 경로와 핀 위치는 기기 안에서만 사용하며 저장됩니다. 개발자 서버로 보내지 않습니다.\n\n" +
                "2. 지도 개선 데이터 (Mapbox)\n" +
                "지도 제공사 Mapbox가 지도 품질 개선을 위해 위치와 기기 이용 정보를 수집할 수 있습니다. " +
                "카페 화면의 '지도 개선 데이터 전송' 설정에서 언제든 끌 수 있습니다.";

            if (includeFirebase)
            {
                text +=
                    "\n\n3. 오류·이용 통계 (Firebase)\n" +
                    "앱 오류(충돌)와 기능 이용 횟수 같은 통계를 Firebase로 보냅니다. 위치 정보는 포함되지 않습니다.";
            }

            return text;
        }

        public static string BodyText => BuildBodyText(FirebaseIncludedInBuild);

        public const string AcceptLabel = "동의하고 시작";

        public static string CreateRecord(DateTime now) =>
            now.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

        public static bool TryParseRecord(string stored, out DateTime utc)
        {
            utc = default;
            if (string.IsNullOrWhiteSpace(stored))
                return false;
            return DateTime.TryParse(stored, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc);
        }

        public static bool HasConsented(string stored) => TryParseRecord(stored, out _);
    }

    /// <summary>"지도 개선 데이터 전송" preference: on until the player turns it off.</summary>
    public static class TelemetryPreferenceLogic
    {
        public const string Title = "지도 개선 데이터 전송";

        public static bool Resolve(bool hasStoredValue, int storedValue) => !hasStoredValue || storedValue != 0;

        public static int ToStored(bool enabled) => enabled ? 1 : 0;

        public static string Label(bool enabled) => Title + (enabled ? " ON" : " OFF");
    }
}
