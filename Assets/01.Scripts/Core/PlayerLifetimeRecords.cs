using System;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// Tracks persistent lifetime triangle settlement stats across sessions.
    /// </summary>
    [Serializable]
    public class PlayerLifetimeRecords
    {
        public int TotalTrianglesSettled;
        public int BestSingleDayScore;
        public double LargestTriangleAreaSqM;
        public long TotalPointsEarned;

        public PlayerLifetimeRecords()
        {
        }

        public PlayerLifetimeRecords(
            int totalTrianglesSettled,
            int bestSingleDayScore,
            double largestTriangleAreaSqM,
            long totalPointsEarned)
        {
            TotalTrianglesSettled = Math.Max(0, totalTrianglesSettled);
            BestSingleDayScore = Math.Max(0, bestSingleDayScore);
            LargestTriangleAreaSqM = Math.Max(0.0, largestTriangleAreaSqM);
            TotalPointsEarned = Math.Max(0L, totalPointsEarned);
        }

        public void RecordSettlement(int totalScore, double areaSqM)
        {
            int safeScore = Math.Max(0, totalScore);
            double safeArea = double.IsNaN(areaSqM) || double.IsInfinity(areaSqM)
                ? 0.0
                : Math.Max(0.0, areaSqM);

            TotalTrianglesSettled++;
            TotalPointsEarned += safeScore;

            if (safeScore > BestSingleDayScore)
                BestSingleDayScore = safeScore;

            if (safeArea > LargestTriangleAreaSqM)
                LargestTriangleAreaSqM = safeArea;
        }
    }
}
