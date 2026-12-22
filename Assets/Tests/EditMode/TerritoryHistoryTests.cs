using System.Collections.Generic;
using System.Diagnostics;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class TerritoryHistoryTests
    {
        [Test]
        public void Add_PreservesScoresAboveIntRange()
        {
            TerritoryHistory history = new TerritoryHistory();
            Assert.IsTrue(history.Add(37.5, 127, 37.5009, 127, 37.5, 127.0011, "2026-11-25", (long)int.MaxValue + 42));
            Assert.AreEqual((long)int.MaxValue + 42, history.Records[0].Score);
            Assert.AreEqual(5, TerritoryHistory.SaveVersion);
        }

        // ~100 m right triangle near Seoul (0.0009 deg lat ~ 100 m, 0.0011 deg lon ~ 100 m)
        private static void AddSeoulTriangle(TerritoryHistory history, string date = "2026-11-25", int score = 5000)
        {
            history.Add(37.5000, 127.0000, 37.5009, 127.0000, 37.5000, 127.0011, date, score);
        }

        [Test]
        public void Add_StoresCornersDateScoreAndArea()
        {
            TerritoryHistory history = new TerritoryHistory();
            AddSeoulTriangle(history);

            Assert.AreEqual(1, history.Count);
            TerritoryRecord r = history.Records[0];
            Assert.AreEqual(37.5009, r.Lat2, 1e-9);
            Assert.AreEqual(127.0011, r.Lon3, 1e-9);
            Assert.AreEqual("2026-11-25", r.SettledOn);
            Assert.AreEqual(5000, r.Score);
            Assert.AreEqual(5000.0, r.AreaSqM, 600.0); // ~100 m x 98 m / 2
        }

        [Test]
        public void Add_RejectsInvalidCoordinatesAndDegenerateTriangles()
        {
            TerritoryHistory history = new TerritoryHistory();
            Assert.IsFalse(history.Add(double.NaN, 127.0, 37.5, 127.1, 37.6, 127.0, "2026-11-25", 1));
            Assert.IsFalse(history.Add(91.0, 127.0, 37.5, 127.1, 37.6, 127.0, "2026-11-25", 1));
            Assert.IsFalse(history.Add(37.5, 200.0, 37.5, 127.1, 37.6, 127.0, "2026-11-25", 1));
            Assert.IsFalse(history.Add(37.5, 127.0, 37.5, 127.0, 37.5, 127.0, "2026-11-25", 1));
            Assert.AreEqual(0, history.Count);
        }

        [Test]
        public void Add_ClampsNegativeScoreAndDefaultsMissingDate()
        {
            TerritoryHistory history = new TerritoryHistory();
            history.Add(37.5000, 127.0000, 37.5009, 127.0000, 37.5000, 127.0011, null, -50);
            Assert.AreEqual(0, history.Records[0].Score);
            Assert.AreEqual(string.Empty, history.Records[0].SettledOn);
        }

        [Test]
        public void TotalArea_IdenticalOverlappingTriangles_CountOnce()
        {
            TerritoryHistory history = new TerritoryHistory();
            Assert.AreEqual(0.0, history.TotalAreaSqM, 1e-9);
            Assert.AreEqual(0.0, history.TotalAreaKm2, 1e-12);

            AddSeoulTriangle(history, "2026-11-24");
            AddSeoulTriangle(history, "2026-11-25");
            double single = history.Records[0].AreaSqM;
            Assert.AreEqual(single, history.TotalAreaSqM, single * 1e-3);
            Assert.AreEqual(history.TotalAreaSqM / 1_000_000.0, history.TotalAreaKm2, 1e-12);
        }

        [Test]
        public void TotalArea_DisjointTriangles_SumsAreas()
        {
            TerritoryHistory history = new TerritoryHistory();
            AddSeoulTriangle(history, "2026-11-24", 4000);
            history.Add(35.1000, 129.0000, 35.1100, 129.0000, 35.1000, 129.0150, "2026-11-25", 9000);

            double expectedSum = history.Records[0].AreaSqM + history.Records[1].AreaSqM;
            Assert.AreEqual(expectedSum, history.TotalAreaSqM, 1e-6);
        }

        [Test]
        public void TotalArea_PartialOverlapTriangles_SubtractsOverlap()
        {
            TerritoryHistory history = new TerritoryHistory();
            // Two triangles on [0,1]x[0,1] sharing base: x+y<=1 and y<=x; intersection is 1/2 of A, so union = 1.5 * |A|.
            Assert.IsTrue(history.Add(37.5000, 127.0000, 37.5010, 127.0000, 37.5000, 127.0010, "2026-11-24", 100));
            Assert.IsTrue(history.Add(37.5000, 127.0000, 37.5010, 127.0000, 37.5010, 127.0010, "2026-11-25", 100));

            double areaA = history.Records[0].AreaSqM;
            double areaB = history.Records[1].AreaSqM;
            double naiveSum = areaA + areaB;
            Assert.Less(history.TotalAreaSqM, naiveSum * 0.85);
            Assert.Greater(history.TotalAreaSqM, areaA * 1.35);
            Assert.AreEqual(areaA * 1.5, history.TotalAreaSqM, areaA * 0.02);
        }

        [Test]
        public void TotalArea_NestedTriangle_CountsOuterOnly()
        {
            TerritoryHistory history = new TerritoryHistory();
            Assert.IsTrue(history.Add(37.5000, 127.0000, 37.5020, 127.0000, 37.5000, 127.0020, "2026-11-24", 100));
            Assert.IsTrue(history.Add(37.5002, 127.0002, 37.5010, 127.0002, 37.5002, 127.0010, "2026-11-25", 100));

            double outerArea = history.Records[0].AreaSqM;
            Assert.AreEqual(outerArea, history.TotalAreaSqM, outerArea * 1e-3);
        }

        [Test]
        public void SaveRoundTrip_PreservesEveryRecord()
        {
            TerritoryHistory history = new TerritoryHistory();
            AddSeoulTriangle(history, "2026-11-24", 4000);
            history.Add(35.1000, 129.0000, 35.1100, 129.0000, 35.1000, 129.0150, "2026-11-25", 9000);

            List<TerritoryRecord> saved = history.ToSaveData();
            TerritoryHistory loaded = TerritoryHistory.FromSaveData(saved);

            Assert.AreEqual(2, loaded.Count);
            for (int i = 0; i < 2; i++)
            {
                Assert.AreEqual(history.Records[i].Lat1, loaded.Records[i].Lat1, 1e-12);
                Assert.AreEqual(history.Records[i].Lon3, loaded.Records[i].Lon3, 1e-12);
                Assert.AreEqual(history.Records[i].SettledOn, loaded.Records[i].SettledOn);
                Assert.AreEqual(history.Records[i].Score, loaded.Records[i].Score);
            }
            Assert.AreEqual(history.TotalAreaSqM, loaded.TotalAreaSqM, 1e-6);
        }

        [Test]
        public void ToSaveData_ReturnsACopy()
        {
            TerritoryHistory history = new TerritoryHistory();
            AddSeoulTriangle(history);
            List<TerritoryRecord> saved = history.ToSaveData();
            saved.Clear();
            Assert.AreEqual(1, history.Count);
        }

        [Test]
        public void Migration_OldSavesWithoutTerritoriesLoadAsEmptyHistory()
        {
            // v1-v4 saves have no "territories" field, so the loader hands us null.
            TerritoryHistory fromNull = TerritoryHistory.FromSaveData(null);
            Assert.IsNotNull(fromNull);
            Assert.AreEqual(0, fromNull.Count);
            Assert.AreEqual(0.0, fromNull.TotalAreaKm2, 1e-12);
        }

        [Test]
        public void Migration_DropsCorruptRecordsButKeepsGoodOnes()
        {
            List<TerritoryRecord> raw = new List<TerritoryRecord>
            {
                null,
                new TerritoryRecord { Lat1 = double.NaN, Lon1 = 0, Lat2 = 1, Lon2 = 1, Lat3 = 2, Lon3 = 2 },
                new TerritoryRecord
                {
                    Lat1 = 37.5000, Lon1 = 127.0000, Lat2 = 37.5009, Lon2 = 127.0000, Lat3 = 37.5000, Lon3 = 127.0011,
                    SettledOn = "2026-11-25", Score = 1234, AreaSqM = 0.0
                }
            };

            TerritoryHistory loaded = TerritoryHistory.FromSaveData(raw);
            Assert.AreEqual(1, loaded.Count);
            // Area is recomputed from the corners when a record has none stored.
            Assert.Greater(loaded.Records[0].AreaSqM, 1000.0);
        }

        [Test]
        public void Migration_DropsCorruptZeroCornerRecordEvenWithPositiveArea()
        {
            List<TerritoryRecord> raw = new List<TerritoryRecord>
            {
                new TerritoryRecord
                {
                    Lat1 = 0.0, Lon1 = 0.0, Lat2 = 0.0, Lon2 = 0.0, Lat3 = 0.0, Lon3 = 0.0,
                    SettledOn = "2026-11-25", Score = 100, AreaSqM = 5000.0
                }
            };

            TerritoryHistory loaded = TerritoryHistory.FromSaveData(raw);
            Assert.AreEqual(0, loaded.Count);
            Assert.AreEqual(0.0, loaded.TotalAreaSqM, 0.0);
        }

        [Test]
        public void TotalArea_DenseCluster300Triangles_WithinBudgetAndCached()
        {
            TerritoryHistory history = new TerritoryHistory();
            for (int i = 0; i < 300; i++)
            {
                double dLat = (i % 15) * 0.0002;
                double dLon = (i / 15) * 0.0002;
                Assert.IsTrue(history.Add(
                    37.5000 + dLat, 127.0000 + dLon,
                    37.5009 + dLat, 127.0000 + dLon,
                    37.5000 + dLat, 127.0011 + dLon,
                    "2026-12-14", 100));
            }

            Stopwatch sw = Stopwatch.StartNew();
            double total = history.TotalAreaSqM;
            sw.Stop();

            Assert.Greater(total, 0.0);
            Assert.Less(sw.ElapsedMilliseconds, 300, $"300-triangle cluster union took {sw.ElapsedMilliseconds} ms");

            Stopwatch swCached = Stopwatch.StartNew();
            double cached = history.TotalAreaSqM;
            swCached.Stop();

            Assert.AreEqual(total, cached, 0.0);
            Assert.Less(swCached.ElapsedMilliseconds, 5);
        }

        [Test]
        public void SaveVersion_IsFiveAndOlderVersionsNeedUpgrade()
        {
            Assert.AreEqual(5, TerritoryHistory.SaveVersion);
            Assert.IsTrue(TerritoryHistory.NeedsUpgrade(1));
            Assert.IsTrue(TerritoryHistory.NeedsUpgrade(4));
            Assert.IsFalse(TerritoryHistory.NeedsUpgrade(5));
        }

        [Test]
        public void Footprint_ComputesCentroidAndExtent()
        {
            TerritoryRecord r = new TerritoryRecord
            {
                Lat1 = 10.0, Lon1 = 20.0, Lat2 = 10.0, Lon2 = 22.0, Lat3 = 12.0, Lon3 = 20.0
            };
            TerritoryHistory.GetFootprint(r, out double cLat, out double cLon, out double extentDeg);
            Assert.AreEqual(10.0 + 2.0 / 3.0, cLat, 1e-9);
            Assert.AreEqual(20.0 + 2.0 / 3.0, cLon, 1e-9);
            Assert.AreEqual(2.0, extentDeg, 1e-9);
        }

        [Test]
        public void ShouldDrawAsDot_WhenFootprintIsTinyOnScreen()
        {
            Assert.IsTrue(TerritoryHistory.ShouldDrawAsDot(50.0, 5000.0, 0.02));
            Assert.IsFalse(TerritoryHistory.ShouldDrawAsDot(500.0, 2000.0, 0.02));
            Assert.IsFalse(TerritoryHistory.ShouldDrawAsDot(500.0, 0.0, 0.02));
        }

        [Test]
        public void FormatGameDayDate_AlignsToFourAmResetBoundary()
        {
            Assert.AreEqual("2026-11-25", TerritoryHistory.FormatGameDayDate(new System.DateTime(2026, 11, 25, 22, 0, 0)));
            Assert.AreEqual("2026-11-25", TerritoryHistory.FormatGameDayDate(new System.DateTime(2026, 11, 26, 3, 59, 0)));
            Assert.AreEqual("2026-11-26", TerritoryHistory.FormatGameDayDate(new System.DateTime(2026, 11, 26, 4, 0, 0)));
        }

        [Test]
        public void GetSettledGameDayDates_ExtractsDistinctValidDatesAndAlignsTimestamps()
        {
            TerritoryHistory history = new TerritoryHistory();
            AddSeoulTriangle(history, "2026-11-23");
            AddSeoulTriangle(history, "2026-11-23"); // duplicate
            AddSeoulTriangle(history, "2026-11-24");
            AddSeoulTriangle(history, "2026-11-25T02:30:00"); // pre-04:00 belongs to 2026-11-24
            AddSeoulTriangle(history, "2026-11-25T04:00:00"); // at 04:00 belongs to 2026-11-25
            AddSeoulTriangle(history, "");
            AddSeoulTriangle(history, "invalid-date");

            List<string> dates = history.GetSettledGameDayDates();
            CollectionAssert.AreEqual(new[] { "2026-11-23", "2026-11-24", "2026-11-25" }, dates);
        }

        [Test]
        public void ExtractSettledGameDayDates_HandlesNullEmptyAndNullElements()
        {
            CollectionAssert.IsEmpty(TerritoryHistory.ExtractSettledGameDayDates(null));
            CollectionAssert.IsEmpty(TerritoryHistory.ExtractSettledGameDayDates(new List<TerritoryRecord>()));

            List<TerritoryRecord> records = new List<TerritoryRecord>
            {
                null,
                new TerritoryRecord { SettledOn = null },
                new TerritoryRecord { SettledOn = "  " },
                new TerritoryRecord { SettledOn = " 2026-11-24 " },
                new TerritoryRecord { SettledOn = "2026-11-24" }
            };
            CollectionAssert.AreEqual(new[] { "2026-11-24" }, TerritoryHistory.ExtractSettledGameDayDates(records));
        }

        [Test]
        public void Add_NearCollinearSliverUnderOneSqM_IsRecordedForStreakAndRoundTrips()
        {
            // Three spaced pins (~50 m apart) slightly off a line: area is positive but well below 1 m^2.
            const double lat1 = 37.5000000, lon1 = 127.0000000;
            const double lat2 = 37.5000000, lon2 = 127.0005000;
            const double lat3 = 37.5000001, lon3 = 127.0002500;
            double area = GeoTriangleMath.EvaluateTriangle(lat1, lon1, lat2, lon2, lat3, lon3).AreaSqM;
            Assert.Greater(area, 0.0);
            Assert.Less(area, 1.0, "test fixture must be a sub-1 m^2 sliver");

            TerritoryHistory history = new TerritoryHistory();
            Assert.IsTrue(history.Add(lat1, lon1, lat2, lon2, lat3, lon3, "2026-12-22", 150),
                "confirmed sub-1 m^2 sliver that pays out must also be recorded in territory history");
            Assert.AreEqual(1, history.Count);
            CollectionAssert.AreEqual(new[] { "2026-12-22" }, history.GetSettledGameDayDates());

            TerritoryHistory loaded = TerritoryHistory.FromSaveData(history.ToSaveData());
            Assert.AreEqual(1, loaded.Count, "sub-1 m^2 sliver must survive save/load round-trip");
            CollectionAssert.AreEqual(new[] { "2026-12-22" }, loaded.GetSettledGameDayDates());
        }
    }
}
