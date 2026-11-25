using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class MapLayerLodTests
    {
        [TestCase(18, true)]
        [TestCase(15, true)]
        [TestCase(14, false)]
        [TestCase(9, false)]
        [TestCase(2, false)]
        public void Buildings_OnlyFromZoom15(int tileZoom, bool expected)
        {
            Assert.AreEqual(expected, MapLayerLod.IsActive(MapLayerLod.Buildings, tileZoom));
        }

        [TestCase(MapLayerLod.MinorRoads)]
        [TestCase(MapLayerLod.Walkways)]
        [TestCase(MapLayerLod.RoadCasingsMinor)]
        public void MinorStreetLayers_OnlyFromZoom13(string layer)
        {
            Assert.IsTrue(MapLayerLod.IsActive(layer, 13));
            Assert.IsTrue(MapLayerLod.IsActive(layer, 17));
            Assert.IsFalse(MapLayerLod.IsActive(layer, 12));
            Assert.IsFalse(MapLayerLod.IsActive(layer, 5));
        }

        [TestCase(MapLayerLod.MajorRoads)]
        [TestCase(MapLayerLod.RoadCasingsMajor)]
        public void MajorRoadLayers_OnlyFromZoom9(string layer)
        {
            Assert.IsTrue(MapLayerLod.IsActive(layer, 9));
            Assert.IsTrue(MapLayerLod.IsActive(layer, 12));
            Assert.IsFalse(MapLayerLod.IsActive(layer, 8));
            Assert.IsFalse(MapLayerLod.IsActive(layer, 2));
        }

        [TestCase(MapLayerLod.Water)]
        [TestCase(MapLayerLod.Waterways)]
        [TestCase(MapLayerLod.Parks)]
        public void WaterAndLand_AlwaysActive(string layer)
        {
            for (int z = 0; z <= 22; z++)
                Assert.IsTrue(MapLayerLod.IsActive(layer, z), $"{layer} at {z}");
        }

        [Test]
        public void LineWidthScale_IsOneAtCityZoomAndGrowsWhenZoomedOut()
        {
            Assert.AreEqual(1f, MapLayerLod.LineWidthScale(18), 1e-6f);
            Assert.AreEqual(1f, MapLayerLod.LineWidthScale(15), 1e-6f);
            Assert.AreEqual(2f, MapLayerLod.LineWidthScale(13), 1e-4f);
            Assert.Greater(MapLayerLod.LineWidthScale(9), MapLayerLod.LineWidthScale(13));
            Assert.AreEqual(MapLayerLod.MaxLineWidthScale, MapLayerLod.LineWidthScale(2), 1e-6f);
            Assert.AreEqual(MapLayerLod.MaxLineWidthScale, MapLayerLod.LineWidthScale(-4), 1e-6f);
        }

        [Test]
        public void UnknownLayers_StayActive()
        {
            Assert.IsTrue(MapLayerLod.IsActive("SomethingNew", 2));
            Assert.IsTrue(MapLayerLod.IsActive(null, 2));
        }

        [Test]
        public void ActiveLayerCount_ShrinksAsZoomDrops()
        {
            int Count(int z)
            {
                int n = 0;
                foreach (string name in MapLayerLod.AllLayerNames)
                    if (MapLayerLod.IsActive(name, z)) n++;
                return n;
            }

            Assert.AreEqual(MapLayerLod.AllLayerNames.Count, Count(16));
            Assert.Less(Count(14), Count(16));
            Assert.Less(Count(10), Count(14));
            Assert.Less(Count(5), Count(10));
            Assert.AreEqual(3, Count(2)); // Water, Waterways, Parks
        }
    }
}
