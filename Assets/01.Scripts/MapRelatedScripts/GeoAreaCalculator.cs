using System;
using BabinikuGPS.Core;

public class GeoAreaCalculator 
{
    private const double EarthRadius = GeoTriangleMath.EarthRadiusMeters;

    static double DegToRad(double degrees)
    {
        return degrees * Math.PI / 180.0;
    }

    static double RadToDegree(double rad)
    {
        return rad * 180.0 / Math.PI; 
    }

    public static double Haversine(double lat1, double lon1, double lat2, double lon2)
    {
        return GeoTriangleMath.HaversineMeters(lat1, lon1, lat2, lon2);
    }

    public static double SphericalTriangleArea(double a, double b, double c)
    {
        // Convert sides from meters to radians
        double aRad = a / EarthRadius;
        double bRad = b / EarthRadius;
        double cRad = c / EarthRadius;

        double alpha = Math.Acos(((Math.Cos(aRad) - (Math.Cos(bRad) * Math.Cos(cRad)))) / (Math.Sin(bRad) * Math.Sin(cRad)));
        double beta = Math.Acos(((Math.Cos(bRad) - (Math.Cos(aRad) * Math.Cos(cRad)))) / (Math.Sin(aRad) * Math.Sin(cRad)));
        double gamma = Math.Acos(((Math.Cos(cRad) - (Math.Cos(aRad) * Math.Cos(bRad)))) / (Math.Sin(aRad) * Math.Sin(bRad)));

        double sphericalExcess = alpha + beta + gamma - Math.PI;
        return sphericalExcess * (EarthRadius * EarthRadius);
    }

    public static double FlatTriangleArea(double a, double b, double c)
    {
        return GeoTriangleMath.FlatTriangleAreaSqM(a, b, c);
    }

    public static double CalculateArea(double lat1, double lon1, double lat2, double lon2, double lat3, double lon3)
    {
        double a = Haversine(lat1, lon1, lat2, lon2);
        double b = Haversine(lat2, lon2, lat3, lon3);
        double c = Haversine(lat3, lon3, lat1, lon1);
        return FlatTriangleArea(a, b, c);
    }
}
