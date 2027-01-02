using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabinikuGPS.Tests.PlayMode
{
    [TestFixture]
    public class BackgroundWalkResumeTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const long NanosPerSec = NativeLocationConstants.NanosPerSecond;
        private const double BaseLat = 37.5;
        private const double BaseLon = 127.0;

        private readonly List<Object> _created = new List<Object>();
        private readonly List<Action> _restore = new List<Action>();

        private long _nowNanos;
        private FakeAndroidAdapter _adapter;
        private Component _provider;
        private Component _follower;
        private Component _factory;
        private object _latLonDefault;

        [SetUp]
        public void SetUp()
        {
            BackUpSaveFiles();
            _nowNanos = 500L * NanosPerSec;

            _adapter = new FakeAndroidAdapter(() => _nowNanos);

            Type factoryType = RuntimeType("Mapbox.Unity.Location.LocationProviderFactory");
            GameObject factoryGo = NewGo("TestLocationFactory");
            factoryGo.SetActive(false);
            _factory = factoryGo.AddComponent(factoryType);
            SetStatic(factoryType, "_instance", _factory);
            _restore.Add(() => SetStatic(factoryType, "_instance", null));

            Type providerType = RuntimeType("Mapbox.Unity.Location.DeviceLocationProviderAndroidNative");
            GameObject providerGo = NewGo("TestNativeProvider");
            providerGo.SetActive(false);
            _provider = providerGo.AddComponent(providerType);
            Set(_factory, "_defaultLocationProvider", _provider);
            Set(_provider, "_adapter", _adapter);
            Set(_provider, "_elapsedNanosProvider", (ElapsedRealtimeNanosProvider)(() => _nowNanos));

            Type followerType = RuntimeType("PlayerLocationFollower");
            GameObject followerGo = NewGo("TestFollower");
            followerGo.SetActive(false);
            _follower = followerGo.AddComponent(followerType);
            SetStatic(followerType, "Instance", _follower);
            _restore.Add(() => SetStatic(followerType, "Instance", null));
            Set(_follower, "_locationProvider", _provider);
            Call(_follower, "EnsureFilter");

            _latLonDefault = Activator.CreateInstance(RuntimeType("Mapbox.Utils.Vector2d"));
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _restore.Count - 1; i >= 0; i--)
                _restore[i]();
            _restore.Clear();
            for (int i = _created.Count - 1; i >= 0; i--)
                if (_created[i] != null)
                    Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        [Test]
        public void ColdStart_Weak50mFix_DisplaysCharacterAndBlocksPins_ThenStationary8mUnlocks()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);
            _adapter.DeliverFix(isGps: false, BaseLat, BaseLon, 50f, _nowNanos - 2 * NanosPerSec);

            TickAndFeed();

            Assert.IsTrue((bool)GetProp(_follower, "HasFix"), "weak 50m fix should still provide display position");
            Assert.IsFalse((bool)GetProp(_follower, "HasSettledPreciseFix"), "weak 50m fix must not settle Precise filter");
            Assert.IsFalse(TryGetPin(out _, out string refusal1));
            Assert.AreEqual("현재 위치를 확인하는 중입니다. 잠시 후 다시 시도해 주세요.", refusal1);

            // Stationary accurate fix (< 1.5 m away) must arrive because minDistance = 0!
            _nowNanos += NanosPerSec;
            Assert.AreEqual(0f, _adapter.LastRequestedMinDistance, 1e-6f);
            _adapter.DeliverFix(isGps: true, BaseLat + 0.000005, BaseLon, 8f, _nowNanos);

            TickAndFeed();

            Assert.IsTrue((bool)GetProp(_follower, "HasSettledPreciseFix"));
            Assert.IsTrue(TryGetPin(out object pinLoc, out _));
            Assert.AreEqual(BaseLat + 0.000005, (double)pinLoc.GetType().GetField("x").GetValue(pinLoc), 1e-6);
        }

        [Test]
        public void ResumeAfter200sWalk_ActiveProvider_SnapsToB300mEast_AndRefusesEarlyTap()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);
            _provider.gameObject.SetActive(true);
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 12f, _nowNanos);
            TickAndFeed();
            Assert.IsTrue(TryGetPin(out _, out _));

            // Pause & advance injected Android clock by 200 s while Unity barely advances
            Call(_provider, "OnApplicationPause", true);
            Assert.AreEqual(0, _adapter.ActiveListenerCount, "pause must unregister all listeners");
            Assert.IsFalse(_adapter.SensorsActive, "pause must stop sensors");

            _nowNanos += 200L * NanosPerSec;
            Call(_provider, "OnApplicationPause", false);

            // Early tap before any new fix -> refused with waiting copy
            Assert.IsFalse(TryGetPin(out _, out string earlyRefusal));
            Assert.AreEqual("현재 위치를 확인하는 중입니다. 잠시 후 다시 시도해 주세요.", earlyRefusal);

            // Deliver cached A (pre-epoch) -> still cannot pin
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 12f, _nowNanos - 200L * NanosPerSec);
            TickAndFeed();
            Assert.IsTrue(_adapter.SensorsActive, "sensors must restart after resume");
            Assert.GreaterOrEqual(_adapter.SensorStartCount, 2, "sensors must be started again on resume");
            Assert.IsFalse(TryGetPin(out _, out _));

            // Deliver B (300 m east at 37.5° lat, 12 m accuracy, stationary speed)
            double dLon = 300.0 / (111320.0 * Math.Cos(BaseLat * Math.PI / 180.0));
            double lonB = BaseLon + dLon;
            _nowNanos += NanosPerSec;
            _adapter.DeliverFix(isGps: true, BaseLat, lonB, 12f, _nowNanos);
            TickAndFeed();

            Assert.IsTrue(TryGetPin(out object pinLoc, out _));
            double pinLat = (double)pinLoc.GetType().GetField("x").GetValue(pinLoc);
            double pinLon = (double)pinLoc.GetType().GetField("y").GetValue(pinLoc);
            double err = GeoTriangleMath.HaversineMeters(BaseLat, lonB, pinLat, pinLon);
            Assert.LessOrEqual(err, 1.0, "first qualifying fix after 200s walk must snap within 1 m");
        }

        [Test]
        public void RepeatedRejectedOutlierFix_DoesNotDefeatFilter()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 12f, _nowNanos);
            TickAndFeed();

            // 200 m jump with only 3 s elapsed -> too fast (> 15 m/s) -> rejected once
            double dLon200m = 200.0 / (111320.0 * Math.Cos(BaseLat * Math.PI / 180.0));
            _nowNanos += 3L * NanosPerSec;
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon + dLon200m, 12f, _nowNanos);

            for (int i = 0; i < 8; i++)
            {
                TickAndFeed();
            }

            object filter = Get(_follower, "_filter");
            Assert.AreEqual(1, (int)GetProp(filter, "RejectedCount"), "repeated polls of one rejected fix must be processed once");
            object filtered = GetProp(_follower, "FilteredLocation");
            Assert.AreEqual(BaseLon, (double)filtered.GetType().GetField("y").GetValue(filtered), 1e-6);
        }

        [Test]
        public void RepeatedDegraded150mFix_DoesNotDefeatFilter()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 12f, _nowNanos);
            TickAndFeed();

            // 150 m accuracy display fix after recent 12 m fix -> rejected once, repeats ignored
            double dLon40m = 40.0 / (111320.0 * Math.Cos(BaseLat * Math.PI / 180.0));
            _nowNanos += 2L * NanosPerSec;
            _adapter.DeliverFix(isGps: false, BaseLat, BaseLon + dLon40m, 150f, _nowNanos);
            _adapter.GpsFix = default;

            for (int i = 0; i < 8; i++)
            {
                TickAndFeed();
            }

            object filter = Get(_follower, "_filter");
            Assert.AreEqual(1, (int)GetProp(filter, "RejectedCount"), "repeated polls of a 150 m degraded fix must be processed once");
            object filtered = GetProp(_follower, "FilteredLocation");
            Assert.AreEqual(BaseLon, (double)filtered.GetType().GetField("y").GetValue(filtered), 1e-6);
        }

        [Test]
        public void LateNetworkFixAfterDisplayAdvance_DroppedCleanlyBeforeArbitration()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);

            // 101 s: pin-qualified GPS accepted
            _nowNanos = 101L * NanosPerSec;
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 12f, _nowNanos);
            TickAndFeed();

            // 102 s: current-epoch display GPS (45 m, 1 m east) advances the filter clock
            double dLon1m = 1.0 / (111320.0 * Math.Cos(BaseLat * Math.PI / 180.0));
            _nowNanos = 102L * NanosPerSec;
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon + dLon1m, 45f, _nowNanos);
            TickAndFeed();

            // 101.5 s: late 12 m network fix arrives after 102 s display fix -> dropped BEFORE arbitration
            double dLon10m = 10.0 / (111320.0 * Math.Cos(BaseLat * Math.PI / 180.0));
            _nowNanos = 102_500_000_000L;
            _adapter.DeliverFix(isGps: false, BaseLat, BaseLon + dLon10m, 12f, 101_500_000_000L);
            _adapter.GpsFix = default;
            TickAndFeed();

            object filter = Get(_follower, "_filter");
            Assert.AreEqual(0, (int)GetProp(filter, "RejectedCount"), "late fix must be dropped cleanly, not rejected as too fast");
            object loc = Get(_provider, "_currentLocation");
            Assert.IsFalse((bool)Get(loc, "IsLocationUpdated"), "late fix must not publish as an update");
        }

        [Test]
        public void SameEpochLongGap_SnapsThroughFollower()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 12f, _nowNanos);
            TickAndFeed();

            double dLon300m = 300.0 / (111320.0 * Math.Cos(BaseLat * Math.PI / 180.0));
            _nowNanos += 200L * NanosPerSec;
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon + dLon300m, 12f, _nowNanos);
            TickAndFeed();

            object filtered = GetProp(_follower, "FilteredLocation");
            double err = GeoTriangleMath.HaversineMeters(
                BaseLat, BaseLon + dLon300m,
                (double)filtered.GetType().GetField("x").GetValue(filtered),
                (double)filtered.GetType().GetField("y").GetValue(filtered));
            Assert.LessOrEqual(err, 1.0, "same-epoch >10s gap must snap through follower");
        }

        [Test]
        public void ApproximateWithLocationOff_ShowsDisabledBannerAndNotReadyMessage()
        {
            _adapter.ServiceAvailable = false;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(false, true);
            Call(_provider, "TickOnce");

            Assert.IsFalse(TryGetPin(out _, out string refusal));
            Assert.AreEqual("현재 위치를 확인할 수 없습니다. 위치 권한과 GPS를 확인한 뒤 다시 시도해 주세요.", refusal);

            Type hudType = RuntimeType("MapHudController");
            GameObject hudGo = NewGo("TestHud");
            hudGo.SetActive(false);
            Component hud = hudGo.AddComponent(hudType);
            GameObject banner = NewGo("Banner");
            TextMeshProUGUI text = NewGo("BannerText").AddComponent<TextMeshProUGUI>();
            Set(hud, "_gpsBannerGo", banner);
            Set(hud, "_gpsBannerText", text);

            Call(hud, "UpdateGpsBanner", true);
            Assert.IsTrue(banner.activeSelf);
            Assert.AreEqual("위치 서비스/권한이 꺼져 있습니다 (기기 설정에서 위치 허용 필요)", text.text);
        }

        [Test]
        public void FreshNativeFix_HidesAgeWhenAndroidClockFarAheadOfUnity()
        {
            _nowNanos = 100_000L * NanosPerSec;
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 10f, _nowNanos - 2 * NanosPerSec);
            TickAndFeed();

            double age = (double)GetProp(_follower, "LastFixAgeSeconds");
            Assert.GreaterOrEqual(age, 0.0);
            Assert.Less(age, 5.0, "native fix age must use Android elapsed clock, not Unity uptime");
        }

        [Test]
        public void ThreeStationaryLockUnlockCycles_NoDuplicateListenersOrSnap()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(true, true);
            _provider.gameObject.SetActive(true);
            _adapter.DeliverFix(isGps: true, BaseLat, BaseLon, 12f, _nowNanos);
            TickAndFeed();

            double dLon12m = 12.0 / (111320.0 * Math.Cos(BaseLat * Math.PI / 180.0));
            for (int i = 0; i < 3; i++)
            {
                Call(_provider, "OnApplicationPause", true);
                Assert.AreEqual(0, _adapter.ActiveListenerCount);
                _nowNanos += 2L * NanosPerSec;
                Call(_provider, "OnApplicationPause", false);
                _adapter.DeliverFix(isGps: true, BaseLat, BaseLon + dLon12m, 25f, _nowNanos);
                TickAndFeed();
                Assert.AreEqual(NativeLocationConstants.ProviderBitNetwork | NativeLocationConstants.ProviderBitGps, _adapter.RegisteredMask);
                Assert.AreEqual(2, _adapter.ActiveListenerCount, "must hold exactly 1 network + 1 gps listener");
                Assert.IsTrue(_adapter.SensorsActive);
            }

            // 12 m offset with 25 m accuracy blends (0.4 -> 4.8 m on first cycle), must not snap to full 12 m
            object filtered = GetProp(_follower, "FilteredLocation");
            double dist = GeoTriangleMath.HaversineMeters(
                BaseLat, BaseLon,
                (double)filtered.GetType().GetField("x").GetValue(filtered),
                (double)filtered.GetType().GetField("y").GetValue(filtered));
            Assert.Greater(dist, 4.0);
            Assert.Less(dist, 11.5);
        }

        [Test]
        public void ApproximateMode_Displays8MinFix_ExpiresAt15Min_SnapsNewer_BlocksPins()
        {
            _adapter.ServiceAvailable = true;
            _adapter.Permissions = new NativeLocationPermissionSnapshot(false, true);
            long fix1Nanos = _nowNanos - 480L * NanosPerSec; // 8 min old
            _adapter.DeliverFix(isGps: false, BaseLat, BaseLon, 1500f, fix1Nanos);
            TickAndFeed();

            Assert.IsTrue((bool)GetProp(_follower, "HasFix"));
            Assert.IsFalse(TryGetPin(out _, out string msgInUse));
            Assert.AreEqual("대략적인 위치를 사용 중입니다. 핀을 꽂으려면 설정에서 정확한 위치를 허용해 주세요.", msgInUse);

            // Newer coarse capture snaps in full
            double lat2 = BaseLat + 0.01;
            _nowNanos += NanosPerSec;
            _adapter.DeliverFix(isGps: false, lat2, BaseLon, 2000f, _nowNanos);
            TickAndFeed();
            object filtered = GetProp(_follower, "FilteredLocation");
            Assert.AreEqual(lat2, (double)filtered.GetType().GetField("x").GetValue(filtered), 1e-5);

            // Older coarse sample ignored
            _adapter.DeliverFix(isGps: false, BaseLat, BaseLon, 1000f, fix1Nanos);
            TickAndFeed();
            filtered = GetProp(_follower, "FilteredLocation");
            Assert.AreEqual(lat2, (double)filtered.GetType().GetField("x").GetValue(filtered), 1e-5);

            // Advance past 15-minute expiry without a new fix -> waiting copy!
            _nowNanos += 901L * NanosPerSec;
            Assert.IsFalse(TryGetPin(out _, out string msgWaiting));
            Assert.AreEqual("대략적인 위치를 확인하는 중입니다. 핀을 꽂으려면 설정에서 정확한 위치를 허용해 주세요.", msgWaiting);
        }

        private void TickAndFeed()
        {
            Call(_provider, "TickOnce");
            object loc = Get(_provider, "_currentLocation");
            Call(_follower, "ProcessLocation", loc, false);
        }

        private bool TryGetPin(out object location, out string message)
        {
            Type poiType = RuntimeType("Mapbox.Examples.MapPOIManager");
            MethodInfo gate = poiType.GetMethod("TryGetPinLocation", Any, null, new[] { _latLonDefault.GetType().MakeByRefType(), typeof(string).MakeByRefType() }, null);
            object[] args = { null, null };
            bool ok = (bool)gate.Invoke(null, args);
            location = args[0];
            message = (string)args[1];
            return ok;
        }

        private void BackUpSaveFiles()
        {
            string path = Path.Combine(Application.persistentDataPath, "playerData.json");
            foreach (string file in new[] { path, path + ".bak" })
            {
                byte[] original = File.Exists(file) ? File.ReadAllBytes(file) : null;
                _restore.Add(() =>
                {
                    if (original != null) File.WriteAllBytes(file, original);
                    else if (File.Exists(file)) File.Delete(file);
                });
            }
        }

        private GameObject NewGo(string name)
        {
            var go = new GameObject(name);
            _created.Add(go);
            return go;
        }

        private static Type RuntimeType(string fullName)
        {
            Type t = Type.GetType(fullName + ", Assembly-CSharp");
            Assert.IsNotNull(t, "Missing runtime type: " + fullName);
            return t;
        }

        private static object Get(object target, string field)
        {
            FieldInfo f = target.GetType().GetField(field, Any);
            Assert.IsNotNull(f, $"Missing field {target.GetType().Name}.{field}");
            return f.GetValue(target);
        }

        private static object GetProp(object target, string prop)
        {
            PropertyInfo p = target.GetType().GetProperty(prop, Any);
            Assert.IsNotNull(p, $"Missing property {target.GetType().Name}.{prop}");
            return p.GetValue(target);
        }

        private static void Set(object target, string field, object value)
        {
            FieldInfo f = target.GetType().GetField(field, Any);
            Assert.IsNotNull(f, $"Missing field {target.GetType().Name}.{field}");
            f.SetValue(target, value);
        }

        private static void SetStatic(Type type, string field, object value)
        {
            FieldInfo f = type.GetField(field, Any);
            Assert.IsNotNull(f, $"Missing static field {type.Name}.{field}");
            f.SetValue(null, value);
        }

        private static object Call(object target, string method, params object[] args)
        {
            MethodInfo m = target.GetType().GetMethod(method, Any);
            Assert.IsNotNull(m, $"Missing method {target.GetType().Name}.{method}");
            return m.Invoke(target, args);
        }

        private sealed class FakeAndroidAdapter : INativeLocationAdapter
        {
            private readonly Func<long> _now;
            public bool ServiceAvailable;
            public NativeLocationPermissionSnapshot Permissions;
            public int RegisteredMask;
            public long EpochNanos;
            public int BoundPrecisionMode;
            public bool GnssRegistered;
            public float LastRequestedMinDistance = -1f;
            public int ActiveListenerCount;
            public bool SensorsActive;
            public int SensorStartCount;
            public int SensorStopCount;
            public NativeFixSample NetworkFix;
            public NativeFixSample GpsFix;

            public FakeAndroidAdapter(Func<long> now) { _now = now; }

            public void DeliverFix(bool isGps, double lat, double lon, float acc, long captureNanos)
            {
                var sample = new NativeFixSample(true, lat, lon, acc, captureNanos / 1_000_000L, captureNanos, isGps ? "gps" : "network", false, 0f, 0f);
                if (isGps) GpsFix = sample;
                else NetworkFix = sample;
            }

            public bool EnsureActivity() => true;

            public bool EnsureInstances()
            {
                if (!SensorsActive)
                {
                    SensorsActive = true;
                    SensorStartCount++;
                }
                return true;
            }

            public NativeLocationPermissionSnapshot ReadPermissions() => Permissions;
            public void RequestPermissions(string[] permissions, Action onComplete) => onComplete?.Invoke();

            public int ReconcileListeners(float minDistanceMeters, long minTimeMs)
            {
                LastRequestedMinDistance = minDistanceMeters;
                if (!ServiceAvailable || !Permissions.HasAnyPermission)
                {
                    StopLocationListeners();
                    return 0;
                }
                int mode = (int)Permissions.Mode;
                int eligible = Permissions.Mode == LocationPrecisionMode.Approximate
                    ? NativeLocationConstants.ProviderBitNetwork
                    : NativeLocationConstants.ProviderBitNetwork | NativeLocationConstants.ProviderBitGps;

                if (BoundPrecisionMode != mode)
                {
                    StopLocationListeners();
                    EpochNanos = _now();
                }

                if ((eligible & NativeLocationConstants.ProviderBitNetwork) != 0 && (RegisteredMask & NativeLocationConstants.ProviderBitNetwork) == 0)
                {
                    RegisteredMask |= NativeLocationConstants.ProviderBitNetwork;
                    ActiveListenerCount++;
                }
                if ((eligible & NativeLocationConstants.ProviderBitGps) != 0 && (RegisteredMask & NativeLocationConstants.ProviderBitGps) == 0)
                {
                    RegisteredMask |= NativeLocationConstants.ProviderBitGps;
                    ActiveListenerCount++;
                }
                if (EpochNanos <= 0L)
                    EpochNanos = _now();

                BoundPrecisionMode = mode;
                GnssRegistered = Permissions.Mode == LocationPrecisionMode.Precise;
                return RegisteredMask;
            }

            public NativeBindingSnapshot ReadSnapshot() => new NativeBindingSnapshot(
                ServiceAvailable,
                RegisteredMask,
                EpochNanos,
                BoundPrecisionMode,
                GnssRegistered,
                Permissions.Mode == LocationPrecisionMode.Precise && ServiceAvailable,
                GnssRegistered,
                GnssRegistered ? 8 : 0,
                GnssRegistered ? 5 : 0,
                0f,
                NetworkFix,
                GpsFix);

            public void StopLocationListeners()
            {
                if ((RegisteredMask & NativeLocationConstants.ProviderBitNetwork) != 0)
                    ActiveListenerCount--;
                if ((RegisteredMask & NativeLocationConstants.ProviderBitGps) != 0)
                    ActiveListenerCount--;
                if (ActiveListenerCount < 0)
                    ActiveListenerCount = 0;
                RegisteredMask = 0;
                EpochNanos = 0L;
                BoundPrecisionMode = 0;
                GnssRegistered = false;
            }

            public void StopSensorListeners()
            {
                if (SensorsActive)
                    SensorStopCount++;
                SensorsActive = false;
            }

            public void Dispose() { }
        }
    }
}
