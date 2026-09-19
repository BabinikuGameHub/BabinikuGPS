using System;

namespace MapSystem
{
    [Serializable]
    public struct MapVector2d
    {
        public double x; // Latitude
        public double y; // Longitude

        public MapVector2d(double latitude, double longitude)
        {
            x = latitude;
            y = longitude;
        }

        public override string ToString()
        {
            return $"{x},{y}";
        }
    }
}
