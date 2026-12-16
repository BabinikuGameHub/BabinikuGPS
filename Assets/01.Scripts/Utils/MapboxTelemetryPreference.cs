using System;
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
        SetEnabled(enabled, MapboxAccess.Instance.SetLocationCollectionState);
    }

    /// <summary>Persists the choice first, then applies it to the SDK; an SDK failure never undoes or escapes the saved choice.</summary>
    public static void SetEnabled(bool enabled, Action<bool> applyToSdk)
    {
        PlayerPrefs.SetInt(Constants.Path.SHOULD_COLLECT_LOCATION_KEY, TelemetryPreferenceLogic.ToStored(enabled));
        PlayerPrefs.Save();
        try
        {
            applyToSdk?.Invoke(enabled);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"Mapbox telemetry state change failed ({ex.GetType().Name}): {ex.Message}");
        }
    }
}
