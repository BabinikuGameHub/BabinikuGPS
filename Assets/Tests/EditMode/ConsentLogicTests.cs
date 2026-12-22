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
        public void ConsentCopyNamesLocationAndMapboxAndGatesFirebaseOnBuildFlag()
        {
            string withoutFirebase = ConsentLogic.BuildBodyText(false);
            StringAssert.Contains("위치", withoutFirebase);
            StringAssert.Contains("기기", withoutFirebase);
            StringAssert.Contains("Mapbox", withoutFirebase);
            StringAssert.Contains("지도 개선 데이터 전송", withoutFirebase);
            StringAssert.DoesNotContain("Firebase", withoutFirebase);

            string withFirebase = ConsentLogic.BuildBodyText(true);
            StringAssert.Contains("Firebase", withFirebase);
            StringAssert.Contains("위치 정보는 포함되지 않", withFirebase);

            string body = ConsentLogic.BodyText;
#if BABINIKU_FIREBASE
            Assert.IsTrue(ConsentLogic.FirebaseIncludedInBuild);
            StringAssert.Contains("Firebase", body);
#else
            Assert.IsFalse(ConsentLogic.FirebaseIncludedInBuild);
            StringAssert.DoesNotContain("Firebase", body);
#endif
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

        private const string StoredKey = "MAPBOX_SHOULD_COLLECT_LOCATION";

        [Test]
        public void MapboxTelemetryPreference_ThrowingSdkPersistsRealKeyAndDoesNotEscape()
        {
            bool had = UnityEngine.PlayerPrefs.HasKey(StoredKey);
            int old = UnityEngine.PlayerPrefs.GetInt(StoredKey, 1);
            try
            {
                Type pref = SquadHarness.RuntimeType("MapboxTelemetryPreference");
                var setEnabled = pref.GetMethod("SetEnabled", new[] { typeof(bool), typeof(Action<bool>) });
                Assert.IsNotNull(setEnabled, "SetEnabled(bool, Action<bool>) overload");
                var isEnabled = pref.GetProperty("IsEnabled");
                Action<bool> throwing = _ => throw new InvalidOperationException("simulated API 31/34 AAR failure");

                UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("InvalidOperationException"));
                Assert.DoesNotThrow(() => setEnabled.Invoke(null, new object[] { false, throwing }));
                Assert.IsFalse((bool)isEnabled.GetValue(null));
                Assert.AreEqual(0, UnityEngine.PlayerPrefs.GetInt(StoredKey));

                UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("InvalidOperationException"));
                Assert.DoesNotThrow(() => setEnabled.Invoke(null, new object[] { true, throwing }));
                Assert.IsTrue((bool)isEnabled.GetValue(null));
                Assert.AreEqual(1, UnityEngine.PlayerPrefs.GetInt(StoredKey));
            }
            finally
            {
                if (had) UnityEngine.PlayerPrefs.SetInt(StoredKey, old); else UnityEngine.PlayerPrefs.DeleteKey(StoredKey);
                UnityEngine.PlayerPrefs.Save();
            }
        }

        [Test]
        public void CafeHudController_TelemetryClickRefreshesLabelWhenSdkThrows()
        {
            bool had = UnityEngine.PlayerPrefs.HasKey(StoredKey);
            int old = UnityEngine.PlayerPrefs.GetInt(StoredKey, 1);
            var go = new UnityEngine.GameObject("CafeHudTest", typeof(UnityEngine.RectTransform));
            try
            {
                UnityEngine.PlayerPrefs.DeleteKey(StoredKey);
                Type hudType = SquadHarness.RuntimeType("CafeHudController");
                var hud = go.AddComponent(hudType);
                const System.Reflection.BindingFlags priv = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                hudType.GetMethod("BuildHudIfNeeded", priv).Invoke(hud, null);
                var toggle = hudType.GetMethod("ToggleTelemetry", new[] { typeof(Action<bool>) });
                Assert.IsNotNull(toggle, "ToggleTelemetry(Action<bool>)");
                var label = (TMPro.TextMeshProUGUI)hudType.GetField("_telemetryButtonLabel", priv).GetValue(hud);
                Action<bool> throwing = _ => throw new InvalidOperationException("simulated API 31/34 AAR failure");

                foreach (string expected in new[] { "지도 개선 데이터 전송 OFF", "지도 개선 데이터 전송 ON", "지도 개선 데이터 전송 OFF" })
                {
                    UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("InvalidOperationException"));
                    Assert.DoesNotThrow(() => toggle.Invoke(hud, new object[] { throwing }));
                    Assert.AreEqual(expected, label.text);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                if (had) UnityEngine.PlayerPrefs.SetInt(StoredKey, old); else UnityEngine.PlayerPrefs.DeleteKey(StoredKey);
                UnityEngine.PlayerPrefs.Save();
            }
        }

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
