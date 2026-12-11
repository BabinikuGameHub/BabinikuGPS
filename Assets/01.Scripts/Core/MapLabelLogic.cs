using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public enum MapLabelKind
    {
        Country,
        City,
        District,      // 구 / town
        Neighborhood,  // 동 / village / suburb / neighbourhood
        Water,
        Landmark,      // poi_label (parks, palaces, museums...)
        Station,       // rail_station_label
        StationExit,   // rail_station_label with maki=entrance
        Road,
        Spot           // On-Air Spot (bonus place); always wins over plain landmarks
    }

    /// <summary>A label's screen rectangle (centre based, in pixels) plus its priority, for declutter.</summary>
    public readonly struct LabelRect
    {
        public readonly string Key;
        public readonly int Priority;
        public readonly float X;
        public readonly float Y;
        public readonly float Width;
        public readonly float Height;

        public LabelRect(string key, int priority, float x, float y, float width, float height)
        {
            Key = key;
            Priority = priority;
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// Pure rules for the M7 general map label layer: which names are shown at which zoom, how they are
    /// ranked, and how overlapping screen rectangles are thinned out. MapLabelManager is the thin Unity adapter.
    /// </summary>
    public static class MapLabelLogic
    {
        public const int DefaultMaxLabels = 25;
        public const float DefaultPadding = 6f;

        // ---- naming ------------------------------------------------------------------------

        /// <summary>Korean name first, then the local name, then English. Drops a trailing " (English name)".</summary>
        public static string CleanName(string nameKo, string name, string nameEn)
        {
            string picked = FirstNonBlank(nameKo, name, nameEn);
            if (picked.Length == 0)
                return string.Empty;

            int paren = picked.IndexOf(" (", StringComparison.Ordinal);
            if (paren > 0)
                picked = picked.Substring(0, paren).Trim();
            return picked;
        }

        private static string FirstNonBlank(string a, string b, string c)
        {
            if (!string.IsNullOrWhiteSpace(a)) return a.Trim();
            if (!string.IsNullOrWhiteSpace(b)) return b.Trim();
            if (!string.IsNullOrWhiteSpace(c)) return c.Trim();
            return string.Empty;
        }

        // ---- kinds -------------------------------------------------------------------------

        public static MapLabelKind KindForPlaceType(string type)
        {
            switch (type)
            {
                case "city":
                    return MapLabelKind.City;
                case "town":
                    return MapLabelKind.District;
                default:
                    return MapLabelKind.Neighborhood;
            }
        }

        public static bool IsMajorRoadClass(string roadClass)
        {
            switch (roadClass)
            {
                case "motorway":
                case "motorway_link":
                case "trunk":
                case "trunk_link":
                case "primary":
                case "primary_link":
                case "secondary":
                case "secondary_link":
                case "tertiary":
                case "tertiary_link":
                    return true;
                default:
                    return false;
            }
        }

        // ---- visibility by zoom --------------------------------------------------------------

        public static bool IsKindVisible(MapLabelKind kind, float zoom)
        {
            switch (kind)
            {
                case MapLabelKind.Country:
                    return zoom <= 6.5f;
                case MapLabelKind.City:
                    return zoom <= 12.5f;
                case MapLabelKind.District:
                    return zoom >= 8f && zoom <= 14.5f;
                case MapLabelKind.Neighborhood:
                    return zoom >= 10.5f;
                case MapLabelKind.Water:
                    return zoom >= 3f && zoom <= 17f;
                case MapLabelKind.Landmark:
                    return zoom >= 11f;
                case MapLabelKind.Station:
                    return zoom >= 12f;
                case MapLabelKind.StationExit:
                    return zoom >= 17f;
                case MapLabelKind.Road:
                    return zoom >= 15f;
                case MapLabelKind.Spot:
                    return zoom >= 13f;
                default:
                    return false;
            }
        }

        /// <summary>Roads: major roads from zoom 15, ordinary streets from 16.5, never service roads or paths.</summary>
        public static bool RoadClassVisible(string roadClass, float zoom)
        {
            if (IsMajorRoadClass(roadClass))
                return zoom >= 15f;
            if (roadClass == "street" || roadClass == "street_limited")
                return zoom >= 16.5f;
            return false;
        }

        /// <summary>Drops low-importance cities when zoomed out and low-importance landmarks until close up.</summary>
        public static bool PassesRankFilter(MapLabelKind kind, int scaleRank, float zoom)
        {
            switch (kind)
            {
                case MapLabelKind.City:
                {
                    int rank = scaleRank <= 0 ? 7 : scaleRank;
                    return rank <= MaxCityScaleRank(zoom);
                }
                case MapLabelKind.Landmark:
                {
                    int rank = scaleRank <= 0 ? 4 : scaleRank;
                    return rank <= MaxPoiScaleRank(zoom);
                }
                default:
                    return true;
            }
        }

        private static int MaxCityScaleRank(float zoom)
        {
            if (zoom <= 4.5f) return 2;
            if (zoom <= 6f) return 4;
            if (zoom <= 8f) return 7;
            if (zoom <= 9.5f) return 8;
            return 99;
        }

        private static int MaxPoiScaleRank(float zoom)
        {
            if (zoom < 11f) return 0;
            if (zoom < 12f) return 1;
            if (zoom < 13f) return 2;
            if (zoom < 14f) return 3;
            if (zoom < 15.5f) return 4;
            return 99;
        }

        // ---- priority and sizing -------------------------------------------------------------

        /// <summary>Higher wins. On-Air Spots always beat plain landmarks; names of places beat streets.</summary>
        public static int Priority(MapLabelKind kind, int scaleRank, int localRank)
        {
            int local = Math.Max(0, Math.Min(localRank, 9));
            switch (kind)
            {
                case MapLabelKind.Country:
                    return 1000;
                case MapLabelKind.City:
                    return 900 - 20 * (scaleRank <= 0 ? 7 : scaleRank);
                case MapLabelKind.District:
                    return 700 - local;
                case MapLabelKind.Spot:
                    return 650;
                case MapLabelKind.Water:
                    return 600;
                case MapLabelKind.Neighborhood:
                    return 500 - 2 * local;
                case MapLabelKind.Landmark:
                    return 400 - 30 * (scaleRank <= 0 ? 4 : scaleRank) - local;
                case MapLabelKind.Station:
                    return 380 - local;
                case MapLabelKind.StationExit:
                    return 200 - local;
                case MapLabelKind.Road:
                    return 150 - local;
                default:
                    return 0;
            }
        }

        /// <summary>Text height in screen pixels (constant on screen; place names bigger than streets).</summary>
        public static float PixelHeight(MapLabelKind kind)
        {
            switch (kind)
            {
                case MapLabelKind.Country: return 34f;
                case MapLabelKind.City: return 30f;
                case MapLabelKind.District: return 27f;
                case MapLabelKind.Neighborhood: return 22f;
                case MapLabelKind.Water: return 22f;
                case MapLabelKind.Spot: return 22f;
                case MapLabelKind.Landmark: return 20f;
                case MapLabelKind.Station: return 20f;
                case MapLabelKind.StationExit: return 17f;
                case MapLabelKind.Road: return 16f;
                default: return 20f;
            }
        }

        /// <summary>Rough text width in em: CJK/Hangul glyphs are full width, Latin about 0.55 em, spaces 0.3 em.</summary>
        public static float EstimateWidthEm(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0f;

            float width = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ' ')
                    width += 0.3f;
                else if (IsWide(c))
                    width += 1f;
                else
                    width += 0.55f;
            }
            return width;
        }

        private static bool IsWide(char c)
        {
            return (c >= '가' && c <= '힣')   // Hangul syllables
                || (c >= 'ᄀ' && c <= 'ᇿ')   // Hangul Jamo
                || (c >= '぀' && c <= 'ヿ')   // Kana
                || (c >= '一' && c <= '鿿')   // CJK ideographs
                || (c >= '＀' && c <= '￯');  // full-width forms
        }

        // ---- fading --------------------------------------------------------------------------

        public static float NextFade(float current, bool visible, float deltaTime, float fadeSeconds = 0.25f)
        {
            float step = fadeSeconds <= 0f ? 1f : deltaTime / fadeSeconds;
            float next = visible ? current + step : current - step;
            return Math.Max(0f, Math.Min(1f, next));
        }

        // ---- declutter -----------------------------------------------------------------------

        /// <summary>
        /// Greedy screen-space declutter: highest priority first (ties by key), a label is dropped when its
        /// padded rectangle overlaps one already accepted, and at most <paramref name="maxCount"/> survive.
        /// Returns the accepted keys in priority order.
        /// </summary>
        public static List<string> Declutter(IReadOnlyList<LabelRect> labels, int maxCount, float padding)
        {
            List<string> accepted = new List<string>();
            if (labels == null || labels.Count == 0 || maxCount <= 0)
                return accepted;

            List<LabelRect> ordered = new List<LabelRect>(labels);
            ordered.Sort((a, b) =>
            {
                int byPriority = b.Priority.CompareTo(a.Priority);
                return byPriority != 0 ? byPriority : string.CompareOrdinal(a.Key, b.Key);
            });

            List<LabelRect> kept = new List<LabelRect>(Math.Min(maxCount, ordered.Count));
            for (int i = 0; i < ordered.Count && kept.Count < maxCount; i++)
            {
                LabelRect candidate = ordered[i];
                bool overlaps = false;
                for (int j = 0; j < kept.Count; j++)
                {
                    if (Overlaps(candidate, kept[j], padding))
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (overlaps)
                    continue;

                kept.Add(candidate);
                accepted.Add(candidate.Key);
            }

            return accepted;
        }

        private static bool Overlaps(LabelRect a, LabelRect b, float padding)
        {
            float dx = Math.Abs(a.X - b.X);
            float dy = Math.Abs(a.Y - b.Y);
            return dx < (a.Width + b.Width) * 0.5f + padding
                && dy < (a.Height + b.Height) * 0.5f + padding;
        }

        // ---- duplicates ----------------------------------------------------------------------

        /// <summary>Same cleaned name within <paramref name="maxMeters"/>: the same place seen twice (e.g. a spot and its landmark).</summary>
        public static bool IsSamePlace(
            string nameA, double latA, double lonA,
            string nameB, double latB, double lonB,
            double maxMeters)
        {
            if (!string.Equals(nameA, nameB, StringComparison.Ordinal))
                return false;
            return GeoTriangleMath.HaversineMeters(latA, lonA, latB, lonB) <= maxMeters;
        }

        /// <summary>
        /// Excludes labels that project behind the top HUD or bottom navigation bar, or outside the horizontal margin.
        /// Screen coordinates follow Unity's bottom-left origin.
        /// </summary>
        public static bool IsInSafeScreenRect(
            float screenX, float screenY, float screenWidth, float screenHeight,
            float topHudFraction, float bottomHudFraction, float sideMarginPx)
        {
            if (screenWidth <= 0f || screenHeight <= 0f)
                return false;
            if (screenX < -sideMarginPx || screenX > screenWidth + sideMarginPx)
                return false;
            float minY = screenHeight * Math.Max(0f, bottomHudFraction);
            float maxY = screenHeight * (1f - Math.Max(0f, topHudFraction));
            return screenY >= minY && screenY <= maxY;
        }
    }
}
