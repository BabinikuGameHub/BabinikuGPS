using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using BabinikuGPS.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BabinikuGPS.Tests.EditMode
{
    /// <summary>
    /// Regression tests for the 2026-12-30 M12 codebase audit (F-01..F-09, F-14). Runtime scripts live in
    /// Assembly-CSharp, so they are driven through reflection. Components added here never receive Awake/Start
    /// in Edit Mode (except ExecuteInEditMode ones), so each test wires only the state it needs.
    /// </summary>
    public class M12AuditFixTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string GpsMessage = "현재 위치를 확인할 수 없습니다. 위치 권한과 GPS를 확인한 뒤 다시 시도해 주세요.";

        private readonly List<Object> _created = new List<Object>();
        private readonly List<Action> _restore = new List<Action>();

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

        // ---- F-01 ----------------------------------------------------------------------------------------------

        [TestCase(false, 37.5665, 126.9780, GpsMessage)]
        [TestCase(true, 0.0, 0.0, "현재 위치를 확인하는 중입니다. 잠시 후 다시 시도해 주세요.")]
        public void F01_CreatePinWithoutValidFix_ShowsGpsToastAndPlacesNothing(bool serviceEnabled, double lat, double lon, string expectedMessage)
        {
            GameObject panel = SetUpPopupGameManager();
            SetUpLocationProvider(serviceEnabled, lat, lon);
            Component poi = Add("Mapbox.Examples.MapPOIManager");
            Set(poi, "_remainingPin", 3);
            IList locations = NewListFor(poi, "_locationDatas");

            // ScorePopupScript.PopupEvent schedules Destroy(gameObject, 3f), which Unity logs as an error in edit mode.
            LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));
            Call(poi, "CreatePOI", new object[] { null });

            Assert.AreEqual(1, panel.transform.childCount, "GPS toast expected");
            Assert.AreEqual(expectedMessage, panel.transform.GetChild(0).GetComponentInChildren<TextMeshProUGUI>().text);
            Assert.AreEqual(0, locations.Count);
        }

        [Test]
        public void F01_PinLocationGate_AcceptsAValidEnabledFix()
        {
            Component provider = Add("Mapbox.Unity.Location.DeviceLocationProvider");
            Type factoryType = SquadHarness.RuntimeType("Mapbox.Unity.Location.LocationProviderFactory");
            Component factory = New("M12.LegacyFactory").AddComponent(factoryType);
            SetStatic(factoryType, "_instance", factory);
            _restore.Add(() => SetStatic(factoryType, "_instance", null));
            Set(factory, "_defaultLocationProvider", provider);
            object loc = Get(provider, "_currentLocation");
            Set(loc, "IsLocationServiceEnabled", true);
            Set(loc, "LatitudeLongitude", Activator.CreateInstance(Field(loc, "LatitudeLongitude").FieldType, 37.5665, 126.9780));
            Set(provider, "_currentLocation", loc);

            Type type = SquadHarness.RuntimeType("Mapbox.Examples.MapPOIManager");
            MethodInfo gate = type.GetMethod("TryGetPinLocation", Any, null, new[] { Field(loc, "LatitudeLongitude").FieldType.MakeByRefType() }, null);
            Assert.IsNotNull(gate, "MapPOIManager.TryGetPinLocation");
            object[] args = { null };
            Assert.IsTrue((bool)gate.Invoke(null, args));
            Assert.AreEqual(37.5665, (double)args[0].GetType().GetField("x").GetValue(args[0]), 1e-9);
        }

        [Test]
        public void F01_NativePinGate_RefusesEpochZeroDisplayOnlyAndUnacceptedFollower()
        {
            Component provider = SetUpLocationProvider(true, 37.5665, 126.9780);
            Type poiType = SquadHarness.RuntimeType("Mapbox.Examples.MapPOIManager");
            object latLon = Get(Get(provider, "_currentLocation"), "LatitudeLongitude");
            MethodInfo gate = poiType.GetMethod("TryGetPinLocation", Any, null, new[] { latLon.GetType().MakeByRefType(), typeof(string).MakeByRefType() }, null);
            Assert.IsNotNull(gate);

            // 1. Native epoch 0
            object[] args1 = { null, null };
            Assert.IsFalse((bool)gate.Invoke(null, args1));
            Assert.AreEqual("현재 위치를 확인하는 중입니다. 잠시 후 다시 시도해 주세요.", args1[1]);

            // 2. Positive epoch with display-only fix (IsPinQualified = false)
            long nowNanos = (long)Call(provider, "GetElapsedRealtimeNanos");
            object loc = Get(provider, "_currentLocation");
            Set(loc, "AndroidTrackingEpochNanos", nowNanos - 5_000_000_000L);
            Set(loc, "AndroidFixElapsedRealtimeNanos", nowNanos - 1_000_000_000L);
            Set(loc, "Accuracy", 45f);
            Set(loc, "IsPinQualified", false);
            Set(provider, "_currentLocation", loc);
            object[] args2 = { null, null };
            Assert.IsFalse((bool)gate.Invoke(null, args2));
            Assert.AreEqual("현재 위치를 확인하는 중입니다. 잠시 후 다시 시도해 주세요.", args2[1]);

            // 3. Qualified native snapshot without follower that accepted its epoch
            Set(loc, "Accuracy", 10f);
            Set(loc, "IsPinQualified", true);
            Set(provider, "_currentLocation", loc);
            object[] args3 = { null, null };
            Assert.IsFalse((bool)gate.Invoke(null, args3));
            Assert.AreEqual("현재 위치를 확인하는 중입니다. 잠시 후 다시 시도해 주세요.", args3[1]);
        }

        // ---- F-02 ----------------------------------------------------------------------------------------------

        [TestCase(false, 37.5665, 126.9780)]
        [TestCase(true, 0.0, 0.0)]
        public void F02_MapInitializerIgnoresInvalidTicks(bool serviceEnabled, double lat, double lon)
        {
            Component provider = SetUpLocationProvider(serviceEnabled, lat, lon);
            Component initializer = Add("Mapbox.Unity.Map.InitializeMapWithLocationProvider");
            Delegate handler = Subscribe(initializer, "LocationProvider_OnLocationUpdated", provider, "OnLocationUpdated");
            Set(initializer, "_locationProvider", provider);

            handler.DynamicInvoke(Get(provider, "_currentLocation"));

            Assert.AreEqual(1, Count(provider, "OnLocationUpdated", initializer), "stays subscribed for a real fix");
        }

        [Test]
        public void F02_MapInitializerNeverInitializesTwice()
        {
            Component provider = SetUpLocationProvider(true, 37.5665, 126.9780);
            Component initializer = Add("Mapbox.Unity.Map.InitializeMapWithLocationProvider");
            Set(initializer, "_hasInitialized", true);

            IEnumerator start = (IEnumerator)Call(initializer, "StartProcess");
            while (start.MoveNext()) { }

            Assert.AreEqual(0, Count(provider, "OnLocationUpdated", initializer));
        }

        [Test]
        public void F02_MapInitializerUnsubscribesOnDisable()
        {
            Component provider = SetUpLocationProvider(false, 0, 0);
            Component initializer = Add("Mapbox.Unity.Map.InitializeMapWithLocationProvider");
            Subscribe(initializer, "LocationProvider_OnLocationUpdated", provider, "OnLocationUpdated");
            Set(initializer, "_locationProvider", provider);

            Call(initializer, "OnDisable");

            Assert.AreEqual(0, Count(provider, "OnLocationUpdated", initializer));
        }

        // ---- F-03 ----------------------------------------------------------------------------------------------

        [Test]
        public void F03_GpsBannerShowsWhenThereIsNoFollower()
        {
            Component hud = Add("MapHudController");
            GameObject banner = New("GpsBanner", typeof(RectTransform));
            TextMeshProUGUI text = New("GpsText", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            Set(hud, "_gpsBannerGo", banner);
            Set(hud, "_gpsBannerText", text);
            // A fix was seen long ago, so the banner does not depend on how long the Editor has been running.
            object bannerState = Get(hud, "_gpsBannerState");
            Set(bannerState, "_hasEverHadUsableFix", true);
            Set(bannerState, "_unusableDurationSeconds", 100.0);
            banner.SetActive(false);

            Call(hud, "UpdateGpsBanner", true);

            Assert.IsTrue(banner.activeSelf, "no follower means no fix");
        }

        [TestCase(false, true, true, true)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, true, false)]
        [TestCase(true, false, false, true)]
        public void F03_LocationAccessNeedsServiceAndRuntimePermission(bool editor, bool service, bool permission, bool expected)
        {
            MethodInfo method = SquadHarness.RuntimeType("MapHudController").GetMethod("HasLocationAccess", Any);
            Assert.IsNotNull(method, "MapHudController.HasLocationAccess");
            Assert.AreEqual(expected, method.Invoke(null, new object[] { editor, service, permission }));
        }

        [TestCase(false, true, true)]
        [TestCase(false, false, true)]
        [TestCase(true, true, false)]
        public void F03_FallbackProviderRequestsWheneverPermissionIsMissing(bool permission, bool service, bool expected)
        {
            MethodInfo method = SquadHarness.RuntimeType("Mapbox.Unity.Location.DeviceLocationProvider")
                .GetMethod("NeedsLocationPermission", Any);
            Assert.IsNotNull(method, "DeviceLocationProvider.NeedsLocationPermission");
            Assert.AreEqual(expected, method.Invoke(null, new object[] { permission, service }));
        }

        [Test]
        public void F03_FallbackProviderClearsItsPollRoutineOnDisable()
        {
            Component provider = Add("Mapbox.Unity.Location.DeviceLocationProvider");
            Set(provider, "_pollRoutine", ((MonoBehaviour)provider).StartCoroutine(Idle()));

            Call(provider, "OnDisable");

            Assert.IsNull(Get(provider, "_pollRoutine"), "OnEnable must be able to restart polling");
        }

        [Test]
        public void F03_FallbackProviderRestartsWhenLocationBecomesAvailable()
        {
            Component other = SetUpLocationProvider(false, 0, 0);
            Component provider = Add("Mapbox.Unity.Location.DeviceLocationProvider");
            object factory = SquadHarness.RuntimeType("Mapbox.Unity.Location.LocationProviderFactory")
                .GetProperty("Instance").GetValue(null);

            // Another provider is selected, so polling ends before its first yield.
            Call(provider, "OnEnable");
            Assert.IsNull(Get(provider, "_pollRoutine"), "a finished routine leaves no handle");

            Set(factory, "_defaultLocationProvider", provider);
            Set(provider, "_isLocationAvailable", (Func<bool>)(() => false));
            Set(provider, "_nextRestartTime", 0f);
            Call(provider, "Update");
            Assert.IsNull(Get(provider, "_pollRoutine"), "stays idle while location is off");

            Set(provider, "_isLocationAvailable", (Func<bool>)(() => true));
            Set(provider, "_nextRestartTime", 0f); // the re-check interval has passed
            Call(provider, "Update");
            Assert.IsNotNull(Get(provider, "_pollRoutine"), "polls again without being disabled");
        }

        [Test]
        public void F04_NestedLocationFactoryDoesNotCallDontDestroyOnLoad()
        {
            Component editorProvider = Add("Mapbox.Unity.Location.DeviceLocationProviderAndroidNative");
            Type type = SquadHarness.RuntimeType("Mapbox.Unity.Location.LocationProviderFactory");
            SetStatic(type, "_instance", null);
            GameObject child = New("M12.NestedFactory");
            child.transform.SetParent(New("M12.FactoryParent").transform);
            Component factory = child.AddComponent(type);
            Set(factory, "_editorLocationProvider", editorProvider);
            Set(factory, "_dontDestroyOnLoad", true);

            // DontDestroyOnLoad throws in Edit Mode, so reaching it at all fails here.
            Assert.DoesNotThrow(() => Call(factory, "Awake"));
        }

        // ---- F-04 ----------------------------------------------------------------------------------------------

        [Test]
        public void F04_NativeProviderStopsOnPauseAndKeepsPermissionStateOnResume()
        {
            Component provider = Add("Mapbox.Unity.Location.DeviceLocationProviderAndroidNative");
            object flow = Get(provider, "_permissionFlow");
            ((LocationPermissionFlow)flow).Evaluate(false, false); // request dialog is up; it pauses the app
            Set(provider, "_pollLocation", ((MonoBehaviour)provider).StartCoroutine(Idle()));

            Call(provider, "OnApplicationPause", true);
            Assert.IsNull(Get(provider, "_pollLocation"));

            Call(provider, "OnApplicationPause", false);
            Assert.AreEqual(LocationPermissionStep.WaitForResponse, ((LocationPermissionFlow)flow).Evaluate(false, false),
                "resume must not re-prompt");
        }

        [Test]
        public void F04_NativeWatchdogRecoversFromQuickSettingsOffToOn()
        {
            Component provider = Add("Mapbox.Unity.Location.DeviceLocationProviderAndroidNative");
            long nowNanos = 100L * NativeLocationConstants.NanosPerSecond;
            var fake = new FakeNativeAdapter
            {
                Permissions = new NativeLocationPermissionSnapshot(true, true),
                ServiceAvailable = false,
                NowNanos = () => nowNanos,
            };

            Set(provider, "_adapter", fake);
            Set(provider, "_elapsedNanosProvider", (ElapsedRealtimeNanosProvider)(() => nowNanos));

            // t = 0: Location Off -> zero registrations, watchdog waits 1 s
            float wait0 = (float)Call(provider, "TickOnce");
            Assert.AreEqual(1f, wait0, 1e-4f);
            Assert.AreEqual(0, fake.RegisteredMask);

            // t = 5.0: still Off
            nowNanos += 5L * NativeLocationConstants.NanosPerSecond;
            Assert.AreEqual(1f, (float)Call(provider, "TickOnce"), 1e-4f);
            Assert.AreEqual(0, fake.RegisteredMask);

            // t = 5.5: user switches Location On
            nowNanos += 500_000_000L;
            fake.ServiceAvailable = true;
            fake.NetworkFix = new NativeFixSample(true, 37.5, 127.0, 45f, 1_700_000_000_000L, nowNanos - 5_000_000_000L, "network");

            // t = 6.0: watchdog binds on this tick with no tab change!
            nowNanos += 500_000_000L;
            float waitAfterOn = (float)Call(provider, "TickOnce");
            Assert.Less(waitAfterOn, 1.001f);
            Assert.AreEqual(NativeLocationConstants.ProviderBitNetwork | NativeLocationConstants.ProviderBitGps, fake.RegisteredMask);
            Assert.AreEqual(0f, fake.LastMinDistance, 1e-6f, "must always request minDistance = 0");

            // Stale pre-epoch cached sample is display-only
            object loc1 = Get(provider, "_currentLocation");
            Assert.IsFalse((bool)Get(loc1, "IsPinQualified"));

            // New qualifying capture arrives
            nowNanos += NativeLocationConstants.NanosPerSecond;
            fake.GpsFix = new NativeFixSample(true, 37.5001, 127.0001, 10f, 1_700_000_006_000L, nowNanos, "gps");
            Call(provider, "TickOnce");
            object loc2 = Get(provider, "_currentLocation");
            Assert.IsTrue((bool)Get(loc2, "IsPinQualified"));

            // Transient activity/instance failure recovers on the next 1 s watchdog tick
            fake.HasActivity = false;
            Assert.AreEqual(1f, (float)Call(provider, "TickOnce"), 1e-4f);
            fake.HasActivity = true;
            fake.HasInstances = false;
            Assert.AreEqual(1f, (float)Call(provider, "TickOnce"), 1e-4f);
            fake.HasInstances = true;
            int prevReconciles = fake.ReconcileCalls;
            Call(provider, "TickOnce");
            Assert.AreEqual(prevReconciles + 1, fake.ReconcileCalls);
        }

        private sealed class FakeNativeAdapter : INativeLocationAdapter
        {
            public bool HasActivity = true;
            public bool HasInstances = true;
            public NativeLocationPermissionSnapshot Permissions = new NativeLocationPermissionSnapshot(true, true);
            public bool ServiceAvailable;
            public int RegisteredMask;
            public long BindingEpochNanos;
            public int BoundPrecisionMode;
            public bool IsGnssStatusRegistered;
            public float LastMinDistance = -1f;
            public int ReconcileCalls;
            public Func<long> NowNanos = () => 100L * NativeLocationConstants.NanosPerSecond;
            public NativeFixSample NetworkFix;
            public NativeFixSample GpsFix;

            public bool EnsureActivity() => HasActivity;
            public bool EnsureInstances() => HasInstances;
            public NativeLocationPermissionSnapshot ReadPermissions() => Permissions;
            public void RequestPermissions(string[] permissions, Action onComplete) => onComplete?.Invoke();

            public int ReconcileListeners(float minDistanceMeters, long minTimeMs)
            {
                ReconcileCalls++;
                LastMinDistance = minDistanceMeters;
                if (!ServiceAvailable || !Permissions.HasAnyPermission)
                {
                    RegisteredMask = 0;
                    BindingEpochNanos = 0L;
                    BoundPrecisionMode = 0;
                    IsGnssStatusRegistered = false;
                    return 0;
                }

                int mode = (int)Permissions.Mode;
                int eligible = Permissions.Mode == LocationPrecisionMode.Approximate
                    ? NativeLocationConstants.ProviderBitNetwork
                    : NativeLocationConstants.ProviderBitNetwork | NativeLocationConstants.ProviderBitGps;

                if (RegisteredMask == 0 || BoundPrecisionMode != mode)
                    BindingEpochNanos = NowNanos();

                RegisteredMask = eligible;
                BoundPrecisionMode = mode;
                IsGnssStatusRegistered = Permissions.Mode == LocationPrecisionMode.Precise;
                return RegisteredMask;
            }

            public NativeBindingSnapshot ReadSnapshot() => new NativeBindingSnapshot(
                ServiceAvailable,
                RegisteredMask,
                BindingEpochNanos,
                BoundPrecisionMode,
                IsGnssStatusRegistered,
                Permissions.Mode == LocationPrecisionMode.Precise && ServiceAvailable,
                IsGnssStatusRegistered,
                IsGnssStatusRegistered ? 8 : 0,
                IsGnssStatusRegistered ? 5 : 0,
                0f,
                NetworkFix,
                GpsFix);

            public void StopLocationListeners()
            {
                RegisteredMask = 0;
                BindingEpochNanos = 0L;
                BoundPrecisionMode = 0;
                IsGnssStatusRegistered = false;
            }

            public void StopSensorListeners() { }
            public void Dispose() { }
        }

        // ---- F-05 ----------------------------------------------------------------------------------------------

        [TestCase(true, "StatusNotYetSet", false)]
        [TestCase(false, "TokenInvalid", true)]
        [TestCase(false, "TokenValid", false)]
        public void F05_AccessTokenSurvivesTransportErrors(bool hasError, string status, bool discard)
        {
            MethodInfo method = SquadHarness.RuntimeType("Mapbox.Unity.MapboxAccess").GetMethod("ShouldDiscardToken", Any);
            Assert.IsNotNull(method, "MapboxAccess.ShouldDiscardToken");
            object parsed = Enum.Parse(SquadHarness.RuntimeType("Mapbox.Tokens.MapboxTokenStatus"), status);
            Assert.AreEqual(discard, method.Invoke(null, new[] { hasError, parsed }));
        }

        [Test]
        public void F05_TileRetryBacksOffAndRetriesAtOnceWhenConnectivityReturns()
        {
            Type type = Type.GetType("BabinikuGPS.Core.TileRetryPolicy, BabinikuGPS.Core");
            Assert.IsNotNull(type, "TileRetryPolicy");
            object policy = Activator.CreateInstance(type);
            MethodInfo step = type.GetMethod("ShouldRetry");
            bool Step(double now, bool errored, bool online) => (bool)step.Invoke(policy, new object[] { now, errored, online });

            Assert.IsFalse(Step(0, true, true), "first failure waits");
            Assert.IsTrue(Step(2, true, true));
            Assert.IsFalse(Step(3, false, true), "tile is downloading again");
            Assert.IsFalse(Step(4, true, true), "delay doubled and kept while the retry was in flight");
            Assert.IsTrue(Step(6, true, true));
            Assert.IsFalse(Step(100, true, false), "never retries offline");
            Assert.IsTrue(Step(101, true, true), "connectivity returned");
            Assert.IsFalse(Step(102, false, true));
            Assert.IsFalse(Step(140, false, true), "clean for over 30 s");
            Assert.IsFalse(Step(141, true, true), "delay reset after recovery");
            Assert.IsTrue(Step(143, true, true));
            double now = 143;
            for (int i = 0; i < 10; i++)
                Assert.IsTrue(Step(now += 60, true, true), "delay is capped at 60 s");
        }

        // ---- F-06 ----------------------------------------------------------------------------------------------

        [Test]
        public void F06_UnityTileKeepsOneMaterialAndDestroysItWithItsMesh()
        {
            Component tile = Add("Mapbox.Unity.MeshGeneration.Data.UnityTile");
            MeshRenderer renderer = (MeshRenderer)Prop(tile, "MeshRenderer");
            MeshFilter filter = (MeshFilter)Prop(tile, "MeshFilter");
            Material material = new Material(Shader.Find("Sprites/Default"));
            _created.Add(material);
            renderer.sharedMaterial = material;
            Mesh mesh = filter.sharedMesh;
            _created.Add(mesh);
            FieldInfo state = tile.GetType().GetField("_rasterDataState", Any);
            state.SetValue(tile, Enum.Parse(state.FieldType, "Loading"));

            Call(tile, "SetRasterData", null, true, false);
            Assert.AreSame(material, renderer.sharedMaterial, "no second material clone");

            Call(tile, "OnDestroy");
            Assert.IsTrue(material == null, "tile material destroyed");
            Assert.IsTrue(mesh == null, "tile mesh destroyed");
        }

        [Test]
        public void F06_PlayerMarkerDestroysItsDotMaterial()
        {
            Component marker = Add("PlayerHereMarker");
            Call(marker, "CreateDot", new object[] { marker.transform });
            SpriteRenderer dot = (SpriteRenderer)Get(marker, "_dot");
            Material material = dot.sharedMaterial;

            Call(marker, "OnDestroy");

            Assert.IsTrue(material == null);
        }

        [TestCase("Mapbox.Examples.MapPOIManager", "OnInitialized", "RefreshPOIPositions")]
        [TestCase("Mapbox.Examples.MapPOIManager", "OnUpdated", "RefreshPOIPositions")]
        [TestCase("PlayerLocationFollower", "OnInitialized", "HandleMapInitialized")]
        [TestCase("MapCameraController", "OnInitialized", "HandleMapInitialized")]
        public void F06_MapDelegatesAreRemovedOnDestroy(string typeName, string eventName, string handlerName)
        {
            object map = FormatterServices.GetUninitializedObject(SquadHarness.RuntimeType("Mapbox.Unity.Map.AbstractMap"));
            Component component = Add(typeName);
            Subscribe(component, handlerName, map, eventName);
            Set(component, typeName == "MapCameraController" ? "_mapManager" : "_map", map);

            Call(component, "OnDestroy");

            Assert.AreEqual(0, Count(map, eventName, component));
        }

        [Test]
        public void F06_HttpRequestIsDisposedWhenTheCallbackThrows()
        {
            Type type = SquadHarness.RuntimeType("Mapbox.Unity.Utilities.HTTPRequest");
            object request = FormatterServices.GetUninitializedObject(type);
            Type responseType = SquadHarness.RuntimeType("Mapbox.Platform.Response");
            Delegate callback = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(responseType),
                typeof(M12AuditFixTests).GetMethod(nameof(Throw), Any).MakeGenericMethod(responseType));
            Set(request, "_callback", callback);
            Set(request, "_request", new UnityEngine.Networking.UnityWebRequest("http://localhost/"));
            MethodInfo complete = type.GetMethod("Complete", Any);
            Assert.IsNotNull(complete, "HTTPRequest.Complete");

            Assert.Throws<TargetInvocationException>(() => complete.Invoke(request, new object[] { null }));

            Assert.IsNull(Get(request, "_request"));
        }

        private static void Throw<T>(T _) => throw new InvalidOperationException("callback failure");

        // ---- F-07 ----------------------------------------------------------------------------------------------

        [Test]
        public void F07_SaveBeforeLoadWritesNothing()
        {
            Component manager = Add("GameManager");

            Assert.DoesNotThrow(() => Call(manager, "SaveProgress"));
            Assert.DoesNotThrow(() => Call(manager, "OnApplicationQuit"));
            Assert.DoesNotThrow(() => Call(manager, "OnApplicationPause", true));
        }

        [Test]
        public void F07_PauseSavesAndKeepsLoadedPinsWhenPinManagerIsGone()
        {
            string path = BackUpSave();
            Component manager = SetUpLoadedGameManager();

            Call(manager, "OnApplicationPause", true);

            string json = File.ReadAllText(path);
            StringAssert.Contains("kept-pin", json);
            StringAssert.Contains("\"RemainingPins\":2", json);
            StringAssert.Contains("\"points\":777", json);
        }

        [Test]
        public void F07_FailedWriteDoesNotThrowIntoTheCaller()
        {
            string path = BackUpSave();
            Component manager = SetUpLoadedGameManager();
            Directory.CreateDirectory(path + ".tmp"); // the temp file cannot be created over a directory
            _restore.Add(() => Directory.Delete(path + ".tmp"));
            LogAssert.Expect(LogType.Warning, new Regex("Save failed"));

            Assert.DoesNotThrow(() => Call(manager, "SaveProgress"));
        }

        // ---- F-08 / F-09 ---------------------------------------------------------------------------------------

        [Test]
        public void F08_SafeAreaRootHoldsEverythingButTheFullBleedFrame()
        {
            Type type = SquadHarness.RuntimeType("SafeAreaFitter");
            GameObject canvas = New("MainCanvus", typeof(RectTransform));
            foreach (string name in new[] { "RedFrame", "TopNotch", "Main", "BottomSwipeMenu" })
                new GameObject(name, typeof(RectTransform)).transform.SetParent(canvas.transform, false);

            type.GetMethod("WrapCanvasChildren", Any).Invoke(null, new object[] { canvas.transform });

            CollectionAssert.AreEqual(new[] { "RedFrame", "SafeAreaRoot" },
                canvas.transform.Cast<Transform>().Select(t => t.name).ToArray());
            CollectionAssert.AreEqual(new[] { "TopNotch", "Main", "BottomSwipeMenu" },
                canvas.transform.Find("SafeAreaRoot").Cast<Transform>().Select(t => t.name).ToArray());
        }

        [Test]
        public void F08_SafeAreaBecomesAnchors()
        {
            Type type = SquadHarness.RuntimeType("SafeAreaFitter");
            RectTransform rect = New("Safe", typeof(RectTransform)).GetComponent<RectTransform>();

            type.GetMethod("Apply", Any).Invoke(null, new object[] { rect, new Rect(0, 100, 1000, 1800), 1000, 2000 });

            Assert.AreEqual(new Vector2(0f, 0.05f), rect.anchorMin);
            Assert.AreEqual(new Vector2(1f, 0.95f), rect.anchorMax);
        }

        [Test]
        public void F09_ConsentCardExpandsCapsItsWidthAndScrollsTheBody()
        {
            Component gate = Add("ConsentGate");

            Call(gate, "BuildUi");

            CanvasScaler scaler = gate.GetComponentInChildren<CanvasScaler>();
            Assert.AreEqual(CanvasScaler.ScreenMatchMode.Expand, scaler.screenMatchMode);
            RectTransform card = gate.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Card");
            Assert.AreEqual(960f, card.sizeDelta.x);
            Assert.AreEqual(card.anchorMin.x, card.anchorMax.x);
            Assert.IsNotNull(card.GetComponentInParent(SquadHarness.RuntimeType("SafeAreaFitter")));
            ScrollRect scroll = card.GetComponentInChildren<ScrollRect>();
            Assert.IsNotNull(scroll);
            Assert.AreEqual("Body", scroll.content.name);
        }

        [Test]
        public void F09_ConsentSafeAreaKeepsItsInsetsAfterBuild()
        {
            Type type = SquadHarness.RuntimeType("SafeAreaFitter");
            SetStatic(type, "ReadSafeArea",
                (Func<Rect>)(() => new Rect(0f, Screen.height * 0.05f, Screen.width, Screen.height * 0.9f)));
            Component gate = Add("ConsentGate");

            Call(gate, "BuildUi");

            RectTransform safe = gate.GetComponentsInChildren<RectTransform>().Single(r => r.name == "SafeArea");
            Assert.AreEqual(0.05f, safe.anchorMin.y, 0.001f);
            Assert.AreEqual(0.95f, safe.anchorMax.y, 0.001f);
        }

        // ---- F-14 ----------------------------------------------------------------------------------------------

        [Test]
        public void F14_ZTestReadoutIsSilentForShadersWithoutTheProperty()
        {
            Material material = new Material(Shader.Find("Sprites/Default"));
            _created.Add(material);

            object value = SquadHarness.RuntimeType("FontDiagnostics").GetMethod("ReadZTest", Any)
                .Invoke(null, new object[] { material });

            Assert.AreEqual(UiFontShaderLogic.ZTestUnset, value);
            LogAssert.NoUnexpectedReceived();
        }

        // ---- helpers -------------------------------------------------------------------------------------------

        private static IEnumerator Idle()
        {
            while (true) yield return null;
        }

        private GameObject New(string name, params Type[] components)
        {
            GameObject go = new GameObject(name, components);
            _created.Add(go);
            return go;
        }

        private Component Add(string typeName)
        {
            Type type = SquadHarness.RuntimeType(typeName);
            return New("M12." + type.Name).AddComponent(type);
        }

        private static FieldInfo Field(object target, string name)
        {
            for (Type type = target.GetType(); type != null; type = type.BaseType)
            {
                FieldInfo field = type.GetField(name, Any | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
            }
            Assert.Fail($"{target.GetType().Name}.{name} field not found");
            return null;
        }

        private static object Get(object target, string name) => Field(target, name).GetValue(target);
        private static void Set(object target, string name, object value) => Field(target, name).SetValue(target, value);

        private static object Prop(object target, string name) => target.GetType().GetProperty(name, Any).GetValue(target);

        private static MethodInfo Method(object target, string name, int parameters)
        {
            for (Type type = target.GetType(); type != null; type = type.BaseType)
            {
                MethodInfo method = type.GetMethods(Any | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == parameters);
                if (method != null)
                    return method;
            }
            Assert.Fail($"{target.GetType().Name}.{name} method not found");
            return null;
        }

        private static object Call(object target, string name, params object[] args)
        {
            return Method(target, name, args.Length).Invoke(target, args);
        }

        private static Delegate Subscribe(object subscriber, string handlerName, object publisher, string eventName)
        {
            FieldInfo field = Field(publisher, eventName);
            int parameters = field.FieldType.GetMethod("Invoke").GetParameters().Length;
            Delegate handler = Delegate.CreateDelegate(field.FieldType, subscriber, Method(subscriber, handlerName, parameters));
            field.SetValue(publisher, Delegate.Combine((Delegate)field.GetValue(publisher), handler));
            return handler;
        }

        private static int Count(object publisher, string eventName, object subscriber)
        {
            Delegate value = (Delegate)Get(publisher, eventName);
            return value == null ? 0 : value.GetInvocationList().Count(d => ReferenceEquals(d.Target, subscriber));
        }

        private IList NewListFor(object target, string field)
        {
            IList list = (IList)Activator.CreateInstance(Field(target, field).FieldType);
            Set(target, field, list);
            return list;
        }

        private void SetStatic(Type type, string field, object value)
        {
            FieldInfo info = type.GetField(field, Any);
            object previous = info.GetValue(null);
            info.SetValue(null, value);
            _restore.Add(() => info.SetValue(null, previous));
        }

        private Component SetUpLocationProvider(bool serviceEnabled, double lat, double lon)
        {
            Component provider = Add("Mapbox.Unity.Location.DeviceLocationProviderAndroidNative");
            object location = Get(provider, "_currentLocation");
            Set(location, "IsLocationServiceEnabled", serviceEnabled);
            Set(location, "LatitudeLongitude",
                Activator.CreateInstance(SquadHarness.RuntimeType("Mapbox.Utils.Vector2d"), lat, lon));
            Set(provider, "_currentLocation", location);

            Component factory = Add("Mapbox.Unity.Location.LocationProviderFactory");
            SetStatic(factory.GetType(), "_instance", factory);
            Set(factory, "_defaultLocationProvider", provider);
            return provider;
        }

        private GameObject SetUpPopupGameManager()
        {
            Component manager = Add("GameManager");
            SetStatic(manager.GetType(), "Instance", manager);
            GameObject panel = New("M12.CommonPanel", typeof(RectTransform));
            Set(manager, "CommonPanel", panel);
            GameObject prefab = New("M12.Popup", typeof(RectTransform));
            Component popup = prefab.AddComponent(SquadHarness.RuntimeType("ScorePopupScript"));
            TextMeshProUGUI text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(prefab.transform, false);
            Set(popup, "_scoreText", text);
            Set(manager, "_popupPrefab", prefab);
            return panel;
        }

        private Component SetUpLoadedGameManager()
        {
            Component manager = Add("GameManager");
            SetStatic(manager.GetType(), "Instance", manager);
            SetStatic(SquadHarness.RuntimeType("Mapbox.Examples.MapPOIManager"), "Instance", null);
            Set(manager, "<IsSaveLoaded>k__BackingField", true);
            Set(manager, "_currentScore", 777L);

            object data = Activator.CreateInstance(SquadHarness.RuntimeType("PlayerData"));
            IList pins = (IList)Activator.CreateInstance(Field(data, "poiData").FieldType);
            object pin = Activator.CreateInstance(SquadHarness.RuntimeType("Mapbox.Examples.POICharacterData"));
            Set(pin, "Name", "kept-pin");
            pins.Add(pin);
            Set(data, "poiData", pins);
            Set(data, "RemainingPins", 2);
            Set(data, "MaxPins", 3);
            Set(manager, "_playerData", data);
            return manager;
        }

        /// <summary>Protects the developer's real Editor save while a test writes to persistentDataPath.</summary>
        private string BackUpSave()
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
            return path;
        }
    }
}
