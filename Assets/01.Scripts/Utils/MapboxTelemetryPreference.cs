using BabinikuGPS.Core;
using Mapbox.Unity;
using UnityEngine;

/// <summary>
/// Player-facing "지도 개선 데이터 전송" switch. Mapbox terms allow only an end-user opt-out, so the value is
/// stored under Mapbox's own PlayerPrefs key and applied through MapboxAccess; telemetry is on until switched off.
/// </summary>
public static class MapboxTelemetryPreference
{
    public static bool IsEnabled =>
        TelemetryPreferenceLogic.Resolve(
            PlayerPrefs.HasKey(Constants.Path.SHOULD_COLLECT_LOCATION_KEY),
            PlayerPrefs.GetInt(Constants.Path.SHOULD_COLLECT_LOCATION_KEY, 1));

    public static void SetEnabled(bool enabled)
    {
        MapboxAccess.Instance.SetLocationCollectionState(enabled);
    }
}
