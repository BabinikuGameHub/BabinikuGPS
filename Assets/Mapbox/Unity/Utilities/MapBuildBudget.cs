using System.Diagnostics;
using BabinikuGPS.Core;
using UnityEngine;

namespace Mapbox.Unity.Utilities
{
    /// <summary>
    /// BabinikuGPS: shared per-frame time budget for building vector map meshes. The SDK yielded every N entities per layer
    /// coroutine, so with many tiles and layers a frame could hold thousands of entities (long frames) while a single
    /// coroutine alone stayed slow. All layer coroutines now share one time budget per frame (FrameBudget.DefaultMilliseconds).
    /// </summary>
    public static class MapBuildBudget
    {
        private static int _frame = -1;
        private static readonly Stopwatch Timer = new Stopwatch();

        /// <summary>True when the shared frame budget is spent; the caller should yield until the next frame.</summary>
        public static bool ShouldYield()
        {
            int frame = Time.frameCount;
            if (frame != _frame)
            {
                _frame = frame;
                Timer.Restart();
                return false;
            }

            return FrameBudget.ShouldYield(Timer.Elapsed.TotalMilliseconds, MapZoomTuning.BudgetMilliseconds);
        }
    }
}
