using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class ConversionsLocaleTests
    {
        private CultureInfo _savedCulture;

        [SetUp]
        public void SetUp() => _savedCulture = Thread.CurrentThread.CurrentCulture;

        [TearDown]
        public void TearDown() => Thread.CurrentThread.CurrentCulture = _savedCulture;

        [Test]
        public void LatLonToString_RoundTripsUnderCommaDecimalCulture()
        {
            Type conversions = RuntimeType("Mapbox.Unity.Utilities.Conversions");
            Type vector2d = RuntimeType("Mapbox.Utils.Vector2d");
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");

            object original = Activator.CreateInstance(vector2d, new object[] { 37.5, 127.25 });
            string text = (string)conversions.GetMethod("LatLonToString").Invoke(null, new[] { original });
            object parsed = conversions.GetMethod("StringToLatLon").Invoke(null, new object[] { text });

            Assert.AreEqual("37.5,127.25", text);
            Assert.AreEqual(37.5, (double)vector2d.GetField("x").GetValue(parsed));
            Assert.AreEqual(127.25, (double)vector2d.GetField("y").GetValue(parsed));
        }

        private static Type RuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + typeName);
            return type;
        }
    }
}
