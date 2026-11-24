using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class MapBiomeLogicTests
    {
        [Test]
        public void GetFavoredBiome_CoversAllSevenCharactersIncludingLevelSuffixes()
        {
            Assert.AreEqual(MapBiomeType.Nature, MapBiomeLogic.GetFavoredBiome("호시아"));
            Assert.AreEqual(MapBiomeType.Nature, MapBiomeLogic.GetFavoredBiome("호시아 lv3"));
            Assert.AreEqual(MapBiomeType.Nature, MapBiomeLogic.GetFavoredBiome("다밍"));
            Assert.AreEqual(MapBiomeType.Nature, MapBiomeLogic.GetFavoredBiome("다밍 Lv.3"));
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.GetFavoredBiome("쿠미르"));
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.GetFavoredBiome("쿠미르 lv2"));
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.GetFavoredBiome("사루코"));
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.GetFavoredBiome("사루코 lv3"));
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.GetFavoredBiome("에이하브"));
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.GetFavoredBiome("에이하브 Lv.2"));
            Assert.AreEqual(MapBiomeType.Urban, MapBiomeLogic.GetFavoredBiome("레모미"));
            Assert.AreEqual(MapBiomeType.Urban, MapBiomeLogic.GetFavoredBiome("레모미 lv2"));
            Assert.AreEqual(MapBiomeType.Urban, MapBiomeLogic.GetFavoredBiome("소루카"));
            Assert.AreEqual(MapBiomeType.Urban, MapBiomeLogic.GetFavoredBiome("소루카 lv2"));
            Assert.AreEqual(MapBiomeType.Unknown, MapBiomeLogic.GetFavoredBiome("미정"));
        }

        [Test]
        public void ClassifyAndResolveBiome_PrioritizesWaterfrontOverNatureOverUrban()
        {
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.ClassifyVectorFeature("water", ""));
            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.ClassifyVectorFeature("waterway", "river"));
            Assert.AreEqual(MapBiomeType.Nature, MapBiomeLogic.ClassifyVectorFeature("landuse", "park"));
            Assert.AreEqual(MapBiomeType.Urban, MapBiomeLogic.ClassifyVectorFeature("building", ""));
            Assert.AreEqual(MapBiomeType.Urban, MapBiomeLogic.ClassifyVectorFeature("road", "primary"));

            Assert.AreEqual(MapBiomeType.Waterfront, MapBiomeLogic.ResolveDominantBiome(true, true, true));
            Assert.AreEqual(MapBiomeType.Nature, MapBiomeLogic.ResolveDominantBiome(false, true, true));
            Assert.AreEqual(MapBiomeType.Urban, MapBiomeLogic.ResolveDominantBiome(false, false, true));
            Assert.AreEqual(MapBiomeType.Unknown, MapBiomeLogic.ResolveDominantBiome(false, false, false));
        }

        [Test]
        public void GeometryHelpers_PointInPolygonAndDistanceToPolyline_AreAccurate()
        {
            List<GeoPoint2D> lShape = new List<GeoPoint2D>
            {
                new GeoPoint2D(0, 0),
                new GeoPoint2D(100, 0),
                new GeoPoint2D(100, 40),
                new GeoPoint2D(40, 40),
                new GeoPoint2D(40, 100),
                new GeoPoint2D(0, 100)
            };

            Assert.IsTrue(MapBiomeLogic.IsPointInPolygon(20, 80, lShape));
            Assert.IsFalse(MapBiomeLogic.IsPointInPolygon(80, 80, lShape));

            double dist = MapBiomeLogic.MinDistanceToPolyline(80, 50, lShape, closedLoop: true);
            Assert.AreEqual(10.0, dist, 1e-6);
        }

        [Test]
        public void TryCreateBiomeBonusStep_AppliesPass0AdditivePAndPass0AdditiveX()
        {
            Assert.IsTrue(MapBiomeLogic.TryCreateBiomeBonusStep(
                "다밍", 2, true, MapBiomeType.Nature,
                out PinAbilityStep damingStep, out double addP, out double addX));
            Assert.AreEqual(700.0, addP, 1e-6);
            Assert.AreEqual(0.0, addX, 1e-6);
            Assert.IsFalse(damingStep.IsMultiplicativeX);

            Assert.IsTrue(MapBiomeLogic.TryCreateBiomeBonusStep(
                "사루코", 3, false, MapBiomeType.Waterfront,
                out PinAbilityStep sarukoBiomeStep, out addP, out double sarukoAddX));
            Assert.AreEqual(0.0, addP, 1e-6);
            Assert.AreEqual(1.5, sarukoAddX, 1e-6);
            Assert.IsFalse(sarukoBiomeStep.IsMultiplicativeX);

            // Base 1000 + Daming biome 700 = 1700; X starts 1 + 1.5 (Pass 0) = 2.5; * 2.0 (Pass 1) = 5.0 -> 8500
            PinAbilityStep sarukoMainStep = new PinAbilityStep(null, x => x * 2.0, true);
            PinScoreBreakdown breakdown = PinScoringEngine.Evaluate(
                1000.0,
                new List<PinAbilityStep> { sarukoMainStep, damingStep, sarukoBiomeStep });

            Assert.AreEqual(700.0, breakdown.AreaBonusP, 1e-6);
            Assert.AreEqual(5.0, breakdown.MultiplierX, 1e-6);
            Assert.AreEqual(8500, breakdown.TotalScore);

            Assert.IsFalse(MapBiomeLogic.TryCreateBiomeBonusStep(
                "레모미", 3, false, MapBiomeType.Nature,
                out _, out _, out _));
        }
    }
}
