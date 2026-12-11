using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public enum MapBiomeType
    {
        Unknown = 0,
        Nature = 1,
        Waterfront = 2,
        Urban = 3
    }

    public readonly struct GeoPoint2D
    {
        public readonly double X;
        public readonly double Y;

        public GeoPoint2D(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Pure C# biome definitions, character biome affinities, 2D polygon/segment geometry checks,
    /// and Pass-0 favored biome bonus calculations.
    /// </summary>
    public static class MapBiomeLogic
    {
        public const double WaterfrontBufferMeters = 45.0;
        public const double NatureBufferMeters = 20.0;
        public const double UrbanBufferMeters = 25.0;

        public static MapBiomeType GetFavoredBiome(string characterName)
        {
            string baseName = CharacterPromotionLogic.NormalizeCharacterBaseName(characterName);
            if (string.IsNullOrEmpty(baseName))
                return MapBiomeType.Unknown;

            string key = baseName.ToLowerInvariant();
            switch (key)
            {
                case "호시아":
                case "hoshia":
                case "다밍":
                case "daming":
                    return MapBiomeType.Nature;

                case "쿠미르":
                case "kumir":
                case "사루코":
                case "saruko":
                case "에이하브":
                case "ahab":
                    return MapBiomeType.Waterfront;

                case "레모미":
                case "lemomi":
                case "소루카":
                case "soruka":
                    return MapBiomeType.Urban;

                default:
                    return MapBiomeType.Unknown;
            }
        }

        public static string GetBiomeDisplayName(MapBiomeType biome)
        {
            switch (biome)
            {
                case MapBiomeType.Nature:
                    return "공원/자연";
                case MapBiomeType.Waterfront:
                    return "물가/수변";
                case MapBiomeType.Urban:
                    return "도심/거리";
                default:
                    return "일반 지형";
            }
        }

        public static string GetBiomeShortTag(MapBiomeType biome)
        {
            switch (biome)
            {
                case MapBiomeType.Nature:
                    return "자연";
                case MapBiomeType.Waterfront:
                    return "수변";
                case MapBiomeType.Urban:
                    return "도심";
                default:
                    return "일반";
            }
        }

        public static MapBiomeType ResolveDominantBiome(bool hitWaterfront, bool hitNature, bool hitUrban)
        {
            if (hitWaterfront)
                return MapBiomeType.Waterfront;
            if (hitNature)
                return MapBiomeType.Nature;
            if (hitUrban)
                return MapBiomeType.Urban;
            return MapBiomeType.Unknown;
        }

        public static MapBiomeType ClassifyVectorFeature(string layerName, string featureClassOrType)
        {
            if (string.IsNullOrEmpty(layerName))
                return MapBiomeType.Unknown;

            string layer = layerName.Trim().ToLowerInvariant();
            string cls = string.IsNullOrEmpty(featureClassOrType)
                ? string.Empty
                : featureClassOrType.Trim().ToLowerInvariant();

            if (layer == "water" || layer == "waterway")
                return MapBiomeType.Waterfront;

            if (layer == "landuse" || layer == "landuse_overlay")
            {
                if (cls == "park" ||
                    cls == "wood" ||
                    cls == "forest" ||
                    cls == "grass" ||
                    cls == "meadow" ||
                    cls == "garden" ||
                    cls == "national_park" ||
                    cls == "recreation_ground" ||
                    cls == "village_green" ||
                    cls == "cemetery" ||
                    cls == "pitch" ||
                    cls == "scrub" ||
                    cls == "wetland" ||
                    cls == "greenspace" ||
                    cls == "agriculture")
                {
                    return MapBiomeType.Nature;
                }

                if (cls == "water" || cls == "wetland_noveg")
                    return MapBiomeType.Waterfront;

                if (cls == "commercial" ||
                    cls == "industrial" ||
                    cls == "residential" ||
                    cls == "retail" ||
                    cls == "hospital" ||
                    cls == "school" ||
                    cls == "university" ||
                    cls == "parking" ||
                    cls == "railway")
                {
                    return MapBiomeType.Urban;
                }
            }

            if (layer == "building" || layer == "road" || layer == "structure")
                return MapBiomeType.Urban;

            return MapBiomeType.Unknown;
        }

        public static bool IsBiomeMatch(string characterName, MapBiomeType pinBiome)
        {
            if (pinBiome == MapBiomeType.Unknown)
                return false;
            return GetFavoredBiome(characterName) == pinBiome;
        }

        public static double GetAdditiveBiomeBonusP(int level)
            => GetAdditiveBiomeBonusP(level, EconomyConfig.Default);

        public static double GetAdditiveBiomeBonusP(int level, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            switch (level)
            {
                case 1: return config.biomeBonusPLevel1;
                case 2: return config.biomeBonusPLevel2;
                case 3: return config.biomeBonusPLevel3;
                default:
                    return 0.0;
            }
        }

        public static double GetAdditiveBiomeBonusX(int level)
            => GetAdditiveBiomeBonusX(level, EconomyConfig.Default);

        public static double GetAdditiveBiomeBonusX(int level, EconomyConfig config)
        {
            config = config ?? EconomyConfig.Default;
            switch (level)
            {
                case 1: return config.biomeBonusXLevel1;
                case 2: return config.biomeBonusXLevel2;
                case 3: return config.biomeBonusXLevel3;
                default:
                    return 0.0;
            }
        }

        public static bool TryCreateBiomeBonusStep(
            string characterName,
            int level,
            bool isAdditivePinType,
            MapBiomeType pinBiome,
            out PinAbilityStep step,
            out double bonusP,
            out double bonusX)
        {
            bonusP = 0.0;
            bonusX = 0.0;
            step = default;

            if (!IsBiomeMatch(characterName, pinBiome))
                return false;

            if (isAdditivePinType)
            {
                double addP = GetAdditiveBiomeBonusP(level);
                if (addP <= 0.0)
                    return false;

                bonusP = addP;
                step = new PinAbilityStep(p => p + addP, null, false);
                return true;
            }

            double addX = GetAdditiveBiomeBonusX(level);
            if (addX <= 0.0)
                return false;

            bonusX = addX;
            step = new PinAbilityStep(null, x => x + addX, false);
            return true;
        }

        public static bool IsPointInPolygon(double px, double py, IReadOnlyList<GeoPoint2D> ring)
        {
            if (ring == null || ring.Count < 3)
                return false;

            bool inside = false;
            int count = ring.Count;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                double xi = ring[i].X;
                double yi = ring[i].Y;
                double xj = ring[j].X;
                double yj = ring[j].Y;

                bool intersect = ((yi > py) != (yj > py)) &&
                                 (px < (xj - xi) * (py - yi) / ((yj - yi) == 0.0 ? 1e-12 : (yj - yi)) + xi);
                if (intersect)
                    inside = !inside;
            }

            return inside;
        }

        public static double DistancePointToSegment(
            double px,
            double py,
            double ax,
            double ay,
            double bx,
            double by)
        {
            double abx = bx - ax;
            double aby = by - ay;
            double lenSq = abx * abx + aby * aby;
            if (lenSq <= 1e-12)
            {
                double dx = px - ax;
                double dy = py - ay;
                return Math.Sqrt(dx * dx + dy * dy);
            }

            double t = ((px - ax) * abx + (py - ay) * aby) / lenSq;
            t = Math.Max(0.0, Math.Min(1.0, t));
            double projX = ax + t * abx;
            double projY = ay + t * aby;
            double pdx = px - projX;
            double pdy = py - projY;
            return Math.Sqrt(pdx * pdx + pdy * pdy);
        }

        public static double MinDistanceToPolyline(
            double px,
            double py,
            IReadOnlyList<GeoPoint2D> points,
            bool closedLoop = false)
        {
            if (points == null || points.Count == 0)
                return double.PositiveInfinity;

            if (points.Count == 1)
            {
                double dx = px - points[0].X;
                double dy = py - points[0].Y;
                return Math.Sqrt(dx * dx + dy * dy);
            }

            double best = double.PositiveInfinity;
            for (int i = 0; i < points.Count - 1; i++)
            {
                double d = DistancePointToSegment(
                    px, py,
                    points[i].X, points[i].Y,
                    points[i + 1].X, points[i + 1].Y);
                if (d < best)
                    best = d;
            }

            if (closedLoop)
            {
                int last = points.Count - 1;
                double d = DistancePointToSegment(
                    px, py,
                    points[last].X, points[last].Y,
                    points[0].X, points[0].Y);
                if (d < best)
                    best = d;
            }

            return best;
        }
    }
}
