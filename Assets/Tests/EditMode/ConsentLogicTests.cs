using System;
using System.Linq;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class ConsentLogicTests
    {
        [Test]
        public void PrefKeyMatchesTheHandoff()
        {
            Assert.AreEqual("babiniku.consent.v1", ConsentLogic.PrefKey);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not a timestamp")]
        public void MissingOrUnreadableRecordMeansNoConsent(string stored)
        {
            Assert.IsFalse(ConsentLogic.HasConsented(stored));
        }

        [Test]
        public void RecordIsAnInvariantUtcTimestampThatRoundTrips()
        {
            DateTime now = new DateTime(2026, 12, 15, 3, 4, 5, DateTimeKind.Utc);
            string record = ConsentLogic.CreateRecord(now);
            Assert.IsTrue(record.EndsWith("Z"));
            Assert.IsTrue(ConsentLogic.HasConsented(record));
            Assert.IsTrue(ConsentLogic.TryParseRecord(record, out DateTime parsed));
            Assert.AreEqual(now, parsed);
            Assert.AreEqual(DateTimeKind.Utc, parsed.Kind);
        }

        [Test]
        public void RecordConvertsLocalTimeToUtc()
        {
            DateTime local = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Local);
            Assert.IsTrue(ConsentLogic.TryParseRecord(ConsentLogic.CreateRecord(local), out DateTime parsed));
            Assert.AreEqual(local.ToUniversalTime(), parsed);
        }

        [Test]
        public void RecordIsCultureIndependent()
        {
            var previous = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
                string record = ConsentLogic.CreateRecord(new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc));
                Assert.IsTrue(ConsentLogic.HasConsented(record));
                StringAssert.StartsWith("2026-12-15T", record);
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = previous; }
        }

        [Test]
        public void ConsentCopyNamesLocationMapboxAndFirebaseWithoutLocation()
        {
            string body = ConsentLogic.BodyText;
            StringAssert.Contains("위치", body);
            StringAssert.Contains("기기", body);
            StringAssert.Contains("Mapbox", body);
            StringAssert.Contains("지도 개선 데이터 전송", body);
            StringAssert.Contains("Firebase", body);
            StringAssert.Contains("위치 정보는 포함되지 않", body);
        }
    }

    public class TelemetryPreferenceLogicTests
    {
#if UNITY_ANDROID
        [Test]
        public void UninitializedAndroidTelemetryAcceptsOnOffOn()
        {
            var type = System.AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Mapbox.Unity.Telemetry.TelemetryAndroid")).First(t => t != null);
            var telemetry = Activator.CreateInstance(type);
            var set = type.GetMethod("SetLocationCollectionState");
            Assert.DoesNotThrow(() => { set.Invoke(telemetry, new object[] { true }); set.Invoke(telemetry, new object[] { false }); set.Invoke(telemetry, new object[] { true }); });
        }
#endif

        [Test]
        public void StoredPreferenceTogglesOnOffOn()
        {
            const string key = "babiniku.tests.telemetry.toggle";
            try
            {
                UnityEngine.PlayerPrefs.DeleteKey(key);
                foreach (bool expected in new[] { true, false, true })
                {
                    UnityEngine.PlayerPrefs.SetInt(key, TelemetryPreferenceLogic.ToStored(expected));
                    Assert.AreEqual(expected, TelemetryPreferenceLogic.Resolve(UnityEngine.PlayerPrefs.HasKey(key), UnityEngine.PlayerPrefs.GetInt(key)));
                }
            }
            finally { UnityEngine.PlayerPrefs.DeleteKey(key); }
        }

        [Test]
        public void DefaultsToOnWhenNothingIsStored()
        {
            Assert.IsTrue(TelemetryPreferenceLogic.Resolve(false, 0));
            Assert.IsTrue(TelemetryPreferenceLogic.Resolve(false, 1));
        }

        [Test]
        public void StoredValueWinsOnceSet()
        {
            Assert.IsFalse(TelemetryPreferenceLogic.Resolve(true, 0));
            Assert.IsTrue(TelemetryPreferenceLogic.Resolve(true, 1));
            Assert.IsTrue(TelemetryPreferenceLogic.Resolve(true, 7));
        }

        [Test]
        public void ToStoredMapsToMapboxIntegers()
        {
            Assert.AreEqual(1, TelemetryPreferenceLogic.ToStored(true));
            Assert.AreEqual(0, TelemetryPreferenceLogic.ToStored(false));
        }

        [Test]
        public void LabelUsesTheHandoffWording()
        {
            Assert.AreEqual("지도 개선 데이터 전송 ON", TelemetryPreferenceLogic.Label(true));
            Assert.AreEqual("지도 개선 데이터 전송 OFF", TelemetryPreferenceLogic.Label(false));
            Assert.AreEqual("지도 개선 데이터 전송", TelemetryPreferenceLogic.Title);
        }
    }
}
