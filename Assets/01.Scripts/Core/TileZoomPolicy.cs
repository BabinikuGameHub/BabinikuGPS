using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Pure rules for when the map switches its vector tile zoom (rebuilding every tile) while the camera zooms:
    /// debounce during a pinch, hold the old tiles until the new ones are built, which levels to prefetch.
    /// </summary>
    public static class TileZoomPolicy
    {
        /// <summary>Render zoom must be at least this far from the tile zoom before a switch is considered.</summary>
        public const float SwitchThreshold = 0.6f;

        /// <summary>This many levels away, switch right away even in the middle of a gesture.</summary>
        public const float ImmediateLevels = 2f;

        /// <summary>No zoom input for this long counts as "the gesture paused".</summary>
        public const float PauseSeconds = 0.2f;

        /// <summary>Held old tiles are dropped after this long even if the new ones are not finished.</summary>
        public const float MaxHoldSeconds = 2f;

        public static int TargetTileZoom(float renderZoom)
        {
            return (int)Math.Round(renderZoom);
        }

        /// <summary>
        /// While the player is still pinching, keep scaling the existing tiles (camera distance only). Switch when the gesture
        /// pauses, or at once if the view has moved two or more levels away from the tile zoom.
        /// </summary>
        public static bool ShouldSwitch(float renderZoom, int tileZoom, float secondsSinceLastZoomInput)
        {
            float distance = Math.Abs(renderZoom - tileZoom);
            if (distance < SwitchThreshold)
                return false;
            if (distance >= ImmediateLevels)
                return true;
            return secondsSinceLastZoomInput >= PauseSeconds;
        }

        /// <summary>Zoom levels worth fetching tile data for in advance (one above and one below the current one).</summary>
        public static List<int> PrefetchZooms(int tileZoom, int minZoom = 2, int maxZoom = 18)
        {
            List<int> zooms = new List<int>(2);
            if (tileZoom - 1 >= minZoom && tileZoom - 1 <= maxZoom)
                zooms.Add(tileZoom - 1);
            if (tileZoom + 1 >= minZoom && tileZoom + 1 <= maxZoom)
                zooms.Add(tileZoom + 1);
            return zooms;
        }

        /// <summary>
        /// Hold old tiles only when zooming in (coarse tiles sit cleanly under incoming detail).
        /// Zooming out drops close-zoom tiles at once so their roads/buildings never cover the far view.
        /// </summary>
        public static bool ShouldHoldOldTiles(int previousTileZoom, int newTileZoom)
        {
            return newTileZoom > previousTileZoom;
        }

        public static bool ShouldReleaseHeldTiles(bool allNewTilesBuilt, float heldSeconds)
        {
            return allNewTilesBuilt || heldSeconds >= MaxHoldSeconds;
        }
    }

    /// <summary>Per-frame time budget for building map meshes (replaces "N entities per coroutine").</summary>
    public static class FrameBudget
    {
        public const double DefaultMilliseconds = 8.0;

        public static bool ShouldYield(double elapsedMillisecondsThisFrame, double budgetMilliseconds)
        {
            return elapsedMillisecondsThisFrame >= budgetMilliseconds;
        }
    }
}
