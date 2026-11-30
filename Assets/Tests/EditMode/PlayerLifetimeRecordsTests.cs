using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class PlayerLifetimeRecordsTests
    {
        [Test]
        public void RecordSettlement_UsesLongScoresAndSaturatesLifetimeTotal()
        {
            PlayerLifetimeRecords records = new PlayerLifetimeRecords(0, long.MaxValue - 2, 0, long.MaxValue - 2);
            records.RecordSettlement(7L, 1);
            Assert.AreEqual(long.MaxValue - 2, records.BestSingleDayScore);
            Assert.AreEqual(long.MaxValue, records.TotalPointsEarned);
            records.RecordSettlement(long.MaxValue, 1);
            Assert.AreEqual(long.MaxValue, records.BestSingleDayScore);
            records.RecordSettlement(-5L, 0);
            Assert.AreEqual(long.MaxValue, records.TotalPointsEarned);
        }

        [Test]
        public void RecordSettlement_TracksCountTotalsAndHighWaterMarks()
        {
            PlayerLifetimeRecords records = new PlayerLifetimeRecords();

            records.RecordSettlement(12000, 4500.5);
            Assert.AreEqual(1, records.TotalTrianglesSettled);
            Assert.AreEqual(12000, records.BestSingleDayScore);
            Assert.AreEqual(4500.5, records.LargestTriangleAreaSqM, 1e-6);
            Assert.AreEqual(12000L, records.TotalPointsEarned);

            records.RecordSettlement(8000, 9200.0);
            Assert.AreEqual(2, records.TotalTrianglesSettled);
            Assert.AreEqual(12000, records.BestSingleDayScore);
            Assert.AreEqual(9200.0, records.LargestTriangleAreaSqM, 1e-6);
            Assert.AreEqual(20000L, records.TotalPointsEarned);

            records.RecordSettlement(25000, 3100.0);
            Assert.AreEqual(3, records.TotalTrianglesSettled);
            Assert.AreEqual(25000, records.BestSingleDayScore);
            Assert.AreEqual(9200.0, records.LargestTriangleAreaSqM, 1e-6);
            Assert.AreEqual(45000L, records.TotalPointsEarned);
        }
    }
}
