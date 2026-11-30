using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Which vector sublayers are built at a given tile zoom (M7 layer LOD). Hidden layers are switched
    /// off before the tiles are requested so no meshes are generated for them.
    /// </summary>
    public static class MapLayerLod
    {
        public const string Water = "Water";
        public const string Waterways = "Waterways";
        public const string Parks = "Parks";
        public const string RoadCasingsMajor = "RoadCasingsMajor";
        public const string RoadCasingsMinor = "RoadCasingsMinor";
        public const string Walkways = "Walkways";
        public const string MinorRoads = "MinorRoads";
        public const string MajorRoads = "MajorRoads";
        public const string Buildings = "Buildings";

        public const int BuildingsMinZoom = 15;
        public const int MinorStreetsMinZoom = 13;
        public const int MajorRoadsMinZoom = 9;

        public static readonly IReadOnlyList<string> AllLayerNames = new[]
        {
            Water, Waterways, Parks,
            RoadCasingsMajor, RoadCasingsMinor,
            Walkways, MinorRoads, MajorRoads,
            Buildings
        };

        /// <summary>Lowest tile zoom at which the sublayer is built. Unknown names are always active.</summary>
        public static int MinTileZoom(string sublayerName)
        {
            switch (sublayerName)
            {
                case Buildings:
                    return BuildingsMinZoom;
                case MinorRoads:
                case Walkways:
                case RoadCasingsMinor:
                    return MinorStreetsMinZoom;
                case MajorRoads:
                case RoadCasingsMajor:
                    return MajorRoadsMinZoom;
                default:
                    return 0;
            }
        }

        public static bool IsActive(string sublayerName, int tileZoom)
        {
            return tileZoom >= MinTileZoom(sublayerName);
        }

        /// <summary>Roads are drawn thicker below this tile zoom so they stay visible as the view zooms out.</summary>
        public const int FullWidthTileZoom = 15;
        public const float MaxLineWidthScale = 16f;

        /// <summary>Multiplier for line sublayer widths: 1 at city zoom, x2 per two zoom levels out, capped.</summary>
        public static float LineWidthScale(int tileZoom)
        {
            if (tileZoom >= FullWidthTileZoom)
                return 1f;
            double scale = System.Math.Pow(2.0, 0.5 * (FullWidthTileZoom - tileZoom));
            return (float)System.Math.Min(scale, MaxLineWidthScale);
        }
    }
}
