/// <summary>
/// Switches for the zoom-performance measures, so each one can be turned off at runtime to measure its effect
/// (all on in the shipped game; set them to false in a test to get the old behaviour).
/// </summary>
public static class MapZoomTuning
{
    /// <summary>Keep scaling the current tiles during a pinch; switch tile zoom when the gesture pauses.</summary>
    public static bool Debounce = true;

    /// <summary>Keep old-zoom vector tiles on screen until the new ones are built.</summary>
    public static bool HoldOldTiles = true;

    /// <summary>Build map meshes against a per-frame time budget instead of a fixed entity count.</summary>
    public static bool UseTimeBudget = true;

    /// <summary>Per-frame time budget for building map meshes, in milliseconds (see BabinikuGPS.Core.FrameBudget).</summary>
    public static double BudgetMilliseconds = BabinikuGPS.Core.FrameBudget.DefaultMilliseconds;

    /// <summary>
    /// Fetch tile data for the zoom levels above and below the current one. OFF by default: measured in the Editor it did not
    /// shorten the next zoom switch (data wait 248 ms with vs 262 ms without), and it costs 30-60 extra Mapbox tile requests
    /// per pass, which are billed API usage on a phone. The code stays for a future, better-targeted version.
    /// </summary>
    public static bool Prefetch = false;
}
