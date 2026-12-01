using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class MapLabelLogicTests
    {
        // ---- naming -------------------------------------------------------------------------

        [Test]
        public void CleanName_PrefersKoreanThenNameThenEnglish()
        {
            Assert.AreEqual("서울", MapLabelLogic.CleanName("서울", "Seoul", "Seoul"));
            Assert.AreEqual("Seoul", MapLabelLogic.CleanName(null, "Seoul", "Seoul EN"));
            Assert.AreEqual("Seoul EN", MapLabelLogic.CleanName("", "  ", "Seoul EN"));
            Assert.AreEqual(string.Empty, MapLabelLogic.CleanName(null, null, null));
        }

        [Test]
        public void CleanName_DropsBilingualParenthesisSuffix()
        {
            Assert.AreEqual("한국은행 화폐박물관",
                MapLabelLogic.CleanName("한국은행 화폐박물관 (The Bank of Korea Money Museum)", null, null));
            Assert.AreEqual("시청역 2번 출구", MapLabelLogic.CleanName("시청역 2번 출구", null, null));
        }

        // ---- kinds ---------------------------------------------------------------------------

        [TestCase("city", MapLabelKind.City)]
        [TestCase("town", MapLabelKind.District)]
        [TestCase("village", MapLabelKind.Neighborhood)]
        [TestCase("suburb", MapLabelKind.Neighborhood)]
        [TestCase("neighbourhood", MapLabelKind.Neighborhood)]
        [TestCase("hamlet", MapLabelKind.Neighborhood)]
        [TestCase("", MapLabelKind.Neighborhood)]
        [TestCase(null, MapLabelKind.Neighborhood)]
        public void KindForPlaceType_MapsMapboxTypes(string type, MapLabelKind expected)
        {
            Assert.AreEqual(expected, MapLabelLogic.KindForPlaceType(type));
        }

        [TestCase("motorway", true)]
        [TestCase("trunk", true)]
        [TestCase("primary", true)]
        [TestCase("secondary", true)]
        [TestCase("tertiary", true)]
        [TestCase("tertiary_link", true)]
        [TestCase("street", false)]
        [TestCase("service", false)]
        [TestCase("path", false)]
        [TestCase(null, false)]
        public void IsMajorRoadClass_OnlyMajorRoads(string cls, bool expected)
        {
            Assert.AreEqual(expected, MapLabelLogic.IsMajorRoadClass(cls));
        }

        // ---- zoom visibility -------------------------------------------------------------------

        [Test]
        public void Country_OnlyAtWorldScale()
        {
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Country, 2f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Country, 6f));
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.Country, 9f));
        }

        [Test]
        public void Cities_FromWorldDownToDistrictScale()
        {
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.City, 3f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.City, 10f));
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.City, 15f));
        }

        [Test]
        public void Districts_AndNeighborhoods_TakeOverAsYouZoomIn()
        {
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.District, 5f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.District, 10f));
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.District, 16f));

            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.Neighborhood, 9f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Neighborhood, 13f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Neighborhood, 18f));
        }

        [Test]
        public void Water_SeasShowFromWorldScaleAndRiversStayVisibleUpClose()
        {
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.Water, 2f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Water, 4f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Water, 12f));
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.Water, 18f));
        }

        [Test]
        public void StreetLevelKinds_NeedCityZoom()
        {
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.Road, 14f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Road, 16f));
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.Spot, 12f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Spot, 13f));
            Assert.IsFalse(MapLabelLogic.IsKindVisible(MapLabelKind.StationExit, 15f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.StationExit, 17f));
            Assert.IsTrue(MapLabelLogic.IsKindVisible(MapLabelKind.Station, 12.5f));
        }

        [Test]
        public void RoadClassVisible_MajorFirstThenStreets()
        {
            Assert.IsFalse(MapLabelLogic.RoadClassVisible("primary", 14.5f));
            Assert.IsTrue(MapLabelLogic.RoadClassVisible("primary", 15f));
            Assert.IsFalse(MapLabelLogic.RoadClassVisible("street", 15.5f));
            Assert.IsTrue(MapLabelLogic.RoadClassVisible("street", 16.5f));
            Assert.IsFalse(MapLabelLogic.RoadClassVisible("service", 18f));
            Assert.IsFalse(MapLabelLogic.RoadClassVisible("path", 18f));
        }

        [Test]
        public void Names_AreVisibleAtEveryZoomLevel()
        {
            // Spec: some label kind must be showable at every zoom from world to street.
            for (float z = 2f; z <= 18.5f; z += 0.5f)
            {
                bool any = false;
                foreach (MapLabelKind kind in (MapLabelKind[])System.Enum.GetValues(typeof(MapLabelKind)))
                {
                    if (MapLabelLogic.IsKindVisible(kind, z)) { any = true; break; }
                }
                Assert.IsTrue(any, $"no label kind visible at zoom {z}");
            }
        }

        // ---- rank filters ----------------------------------------------------------------------

        [Test]
        public void CityRankFilter_ShowsOnlyBigCitiesWhenZoomedOut()
        {
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.City, 1, 3f));
            Assert.IsFalse(MapLabelLogic.PassesRankFilter(MapLabelKind.City, 6, 3f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.City, 6, 7f));
            Assert.IsFalse(MapLabelLogic.PassesRankFilter(MapLabelKind.City, 9, 7f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.City, 9, 10f));
            // Unknown rank (0) is treated as a mid-size city.
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.City, 0, 7f));
            Assert.IsFalse(MapLabelLogic.PassesRankFilter(MapLabelKind.City, 0, 3f));
        }

        [Test]
        public void LandmarkRankFilter_RelaxesAsYouZoomIn()
        {
            Assert.IsFalse(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 1, 9f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 1, 11.5f));
            Assert.IsFalse(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 3, 12f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 2, 12.5f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 3, 13f));
            Assert.IsFalse(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 4, 13.5f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 4, 14f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 4, 16.5f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Landmark, 9, 18f));
        }

        [Test]
        public void KindsWithoutRankFilter_AlwaysPass()
        {
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.District, 0, 10f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Road, 5, 17f));
            Assert.IsTrue(MapLabelLogic.PassesRankFilter(MapLabelKind.Spot, 0, 15f));
        }

        // ---- priority ----------------------------------------------------------------------------

        [Test]
        public void Priority_OrdersKindsSensibly()
        {
            int country = MapLabelLogic.Priority(MapLabelKind.Country, 0, 0);
            int city = MapLabelLogic.Priority(MapLabelKind.City, 1, 1);
            int district = MapLabelLogic.Priority(MapLabelKind.District, 0, 1);
            int spot = MapLabelLogic.Priority(MapLabelKind.Spot, 0, 0);
            int water = MapLabelLogic.Priority(MapLabelKind.Water, 0, 0);
            int hood = MapLabelLogic.Priority(MapLabelKind.Neighborhood, 0, 1);
            int landmark = MapLabelLogic.Priority(MapLabelKind.Landmark, 1, 1);
            int road = MapLabelLogic.Priority(MapLabelKind.Road, 0, 1);

            Assert.Greater(country, city);
            Assert.Greater(city, district);
            Assert.Greater(district, spot);
            Assert.Greater(spot, water);
            Assert.Greater(water, hood);
            Assert.Greater(hood, landmark);
            Assert.Greater(landmark, road);
        }

        [Test]
        public void Priority_SpotsAlwaysBeatPlainLandmarks()
        {
            int spot = MapLabelLogic.Priority(MapLabelKind.Spot, 0, 9);
            int bestLandmark = MapLabelLogic.Priority(MapLabelKind.Landmark, 1, 1);
            Assert.Greater(spot, bestLandmark);
        }

        [Test]
        public void Priority_LowerRankNumberWinsWithinAKind()
        {
            Assert.Greater(MapLabelLogic.Priority(MapLabelKind.City, 1, 1), MapLabelLogic.Priority(MapLabelKind.City, 6, 1));
            Assert.Greater(MapLabelLogic.Priority(MapLabelKind.Landmark, 2, 1), MapLabelLogic.Priority(MapLabelKind.Landmark, 4, 1));
            Assert.Greater(MapLabelLogic.Priority(MapLabelKind.Landmark, 3, 1), MapLabelLogic.Priority(MapLabelKind.Landmark, 3, 2));
            Assert.Greater(MapLabelLogic.Priority(MapLabelKind.Neighborhood, 0, 1), MapLabelLogic.Priority(MapLabelKind.Neighborhood, 0, 5));
        }

        // ---- sizing --------------------------------------------------------------------------------

        [Test]
        public void PixelHeight_PlaceNamesAreBiggerThanStreets()
        {
            Assert.Greater(MapLabelLogic.PixelHeight(MapLabelKind.Country), MapLabelLogic.PixelHeight(MapLabelKind.City));
            Assert.Greater(MapLabelLogic.PixelHeight(MapLabelKind.City), MapLabelLogic.PixelHeight(MapLabelKind.Neighborhood));
            Assert.Greater(MapLabelLogic.PixelHeight(MapLabelKind.Neighborhood), MapLabelLogic.PixelHeight(MapLabelKind.Road));
            Assert.Greater(MapLabelLogic.PixelHeight(MapLabelKind.Road), 10f);
        }

        [Test]
        public void EstimateWidthEm_CjkIsWiderThanLatin()
        {
            Assert.AreEqual(2.0f, MapLabelLogic.EstimateWidthEm("서울"), 1e-4f);
            Assert.AreEqual(3 * 0.55f, MapLabelLogic.EstimateWidthEm("abc"), 1e-4f);
            Assert.AreEqual(0f, MapLabelLogic.EstimateWidthEm(""), 1e-6f);
            Assert.AreEqual(0f, MapLabelLogic.EstimateWidthEm(null), 1e-6f);
            Assert.Greater(MapLabelLogic.EstimateWidthEm("남대문로1가"), MapLabelLogic.EstimateWidthEm("남대문로"));
        }

        // ---- fade ----------------------------------------------------------------------------------

        [Test]
        public void NextFade_MovesTowardTargetWithoutOvershoot()
        {
            Assert.AreEqual(0.4f, MapLabelLogic.NextFade(0f, true, 0.1f, 0.25f), 1e-4f);
            Assert.AreEqual(1f, MapLabelLogic.NextFade(0.9f, true, 0.5f, 0.25f), 1e-6f);
            Assert.AreEqual(0.6f, MapLabelLogic.NextFade(1f, false, 0.1f, 0.25f), 1e-4f);
            Assert.AreEqual(0f, MapLabelLogic.NextFade(0.1f, false, 1f, 0.25f), 1e-6f);
            Assert.AreEqual(0.5f, MapLabelLogic.NextFade(0.5f, true, 0f, 0.25f), 1e-6f);
        }

        // ---- declutter -------------------------------------------------------------------------------

        private static LabelRect Rect(string key, int priority, float x, float y, float w = 100f, float h = 20f)
        {
            return new LabelRect(key, priority, x, y, w, h);
        }

        [Test]
        public void Declutter_DropsLowerPriorityOverlaps()
        {
            List<LabelRect> input = new List<LabelRect>
            {
                Rect("low", 5, 30f, 5f),     // overlaps "high"
                Rect("high", 10, 0f, 0f),
                Rect("far", 1, 500f, 500f)
            };

            List<string> accepted = MapLabelLogic.Declutter(input, 25, 0f);

            CollectionAssert.AreEqual(new[] { "high", "far" }, accepted);
        }

        [Test]
        public void Declutter_RespectsCap()
        {
            List<LabelRect> input = new List<LabelRect>();
            for (int i = 0; i < 40; i++)
                input.Add(Rect("k" + i, 100 - i, i * 300f, 0f)); // all separate

            Assert.AreEqual(25, MapLabelLogic.Declutter(input, 25, 0f).Count);
            Assert.AreEqual(3, MapLabelLogic.Declutter(input, 3, 0f).Count);
            Assert.AreEqual(0, MapLabelLogic.Declutter(input, 0, 0f).Count);
        }

        [Test]
        public void Declutter_CapKeepsTheMostImportant()
        {
            List<LabelRect> input = new List<LabelRect>
            {
                Rect("c", 1, 0f, 0f),
                Rect("a", 9, 300f, 0f),
                Rect("b", 5, 600f, 0f)
            };
            CollectionAssert.AreEqual(new[] { "a", "b" }, MapLabelLogic.Declutter(input, 2, 0f));
        }

        [Test]
        public void Declutter_PaddingTreatsNearMissesAsOverlap()
        {
            // Two 100 wide boxes whose centres are 105 apart: gap of 5.
            List<LabelRect> input = new List<LabelRect>
            {
                Rect("first", 10, 0f, 0f),
                Rect("second", 5, 105f, 0f)
            };

            Assert.AreEqual(2, MapLabelLogic.Declutter(input, 25, 0f).Count);
            Assert.AreEqual(1, MapLabelLogic.Declutter(input, 25, 6f).Count);
        }

        [Test]
        public void Declutter_EqualPriorityIsDeterministicByKey()
        {
            List<LabelRect> a = new List<LabelRect> { Rect("b", 5, 0f, 0f), Rect("a", 5, 10f, 0f) };
            List<LabelRect> b = new List<LabelRect> { Rect("a", 5, 10f, 0f), Rect("b", 5, 0f, 0f) };

            CollectionAssert.AreEqual(new[] { "a" }, MapLabelLogic.Declutter(a, 25, 0f));
            CollectionAssert.AreEqual(new[] { "a" }, MapLabelLogic.Declutter(b, 25, 0f));
        }

        [Test]
        public void Declutter_EmptyAndNullInputs()
        {
            Assert.AreEqual(0, MapLabelLogic.Declutter(new List<LabelRect>(), 25, 0f).Count);
            Assert.AreEqual(0, MapLabelLogic.Declutter(null, 25, 0f).Count);
        }

        [Test]
        public void Declutter_SpotBeatsLandmarkOnSameSpot()
        {
            List<LabelRect> input = new List<LabelRect>
            {
                Rect("landmark", MapLabelLogic.Priority(MapLabelKind.Landmark, 1, 1), 0f, 0f),
                Rect("spot", MapLabelLogic.Priority(MapLabelKind.Spot, 0, 0), 20f, 0f)
            };
            CollectionAssert.AreEqual(new[] { "spot" }, MapLabelLogic.Declutter(input, 25, 0f));
        }

        // ---- duplicate places ---------------------------------------------------------------------------

        [Test]
        public void IsSamePlace_SameNameAndCloseMatches()
        {
            Assert.IsTrue(MapLabelLogic.IsSamePlace("서울도서관", 37.5663, 126.9779, "서울도서관", 37.5664, 126.9780, 150.0));
            Assert.IsFalse(MapLabelLogic.IsSamePlace("서울도서관", 37.5663, 126.9779, "서울도서관", 37.60, 126.9779, 150.0));
            Assert.IsFalse(MapLabelLogic.IsSamePlace("서울도서관", 37.5663, 126.9779, "시청역", 37.5663, 126.9779, 150.0));
        }

        [Test]
        public void ViewCap_DefaultIsAboutTwentyFive()
        {
            Assert.AreEqual(25, MapLabelLogic.DefaultMaxLabels);
        }

        [Test]
        public void SafeScreenRect_ExcludesTopAndBottomHudBands()
        {
            const float w = 1080f;
            const float h = 2520f;
            // Center of map viewport is visible
            Assert.IsTrue(MapLabelLogic.IsInSafeScreenRect(w * 0.5f, h * 0.5f, w, h, 0.24f, 0.13f, 60f));
            // Behind top HUD (e.g. country label at y = 0.85 * h) is excluded
            Assert.IsFalse(MapLabelLogic.IsInSafeScreenRect(w * 0.5f, h * 0.85f, w, h, 0.24f, 0.13f, 60f));
            // Behind bottom bar (y = 0.08 * h) is excluded
            Assert.IsFalse(MapLabelLogic.IsInSafeScreenRect(w * 0.5f, h * 0.08f, w, h, 0.24f, 0.13f, 60f));
            // Past horizontal margin is excluded
            Assert.IsFalse(MapLabelLogic.IsInSafeScreenRect(-80f, h * 0.5f, w, h, 0.24f, 0.13f, 60f));
            Assert.IsFalse(MapLabelLogic.IsInSafeScreenRect(w + 80f, h * 0.5f, w, h, 0.24f, 0.13f, 60f));
        }
    }
}
