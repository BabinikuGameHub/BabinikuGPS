using System;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;
using UnityEngine;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class LocationPermissionFlowTests
    {
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [Test]
        public void NativeProvider_RequestsFineAndCoarsePermissionBeforeStartingListeners()
        {
            GameObject go = new GameObject("NativeLocationTest");
            try
            {
                Type providerType = SquadHarness.RuntimeType("Mapbox.Unity.Location.DeviceLocationProviderAndroidNative");
                Component provider = go.AddComponent(providerType);
                MethodInfo step = providerType.GetMethod("EvaluatePermissionStep", AnyInstance);
                Assert.IsNotNull(step,
                    "DeviceLocationProviderAndroidNative must gate native listener startup behind a runtime permission step");

                string[] requested = null;
                Action notifyComplete = null;
                int requestCount = 0;
                Action<string[], Action> requester = (perms, onDone) =>
                {
                    requestCount++;
                    requested = perms;
                    notifyComplete = onDone;
                };

                // 1. Fresh install: neither fine nor coarse permission granted yet -> issues request and waits.
                object first = step.Invoke(provider, new object[] { false, false, requester });
                Assert.AreEqual(LocationPermissionStep.RequestAndWait, first);
                Assert.AreEqual(1, requestCount);
                CollectionAssert.Contains(requested, LocationPermissionFlow.FineLocationPermission);
                CollectionAssert.Contains(requested, LocationPermissionFlow.CoarseLocationPermission);

                // 2. While awaiting user response, provider stays in WaitForResponse without re-prompting.
                object second = step.Invoke(provider, new object[] { false, false, requester });
                Assert.AreEqual(LocationPermissionStep.WaitForResponse, second);
                Assert.AreEqual(1, requestCount);

                // 3. Once coarse (or fine) permission is granted, provider transitions to Ready so updates flow.
                notifyComplete?.Invoke();
                object grantedCoarse = step.Invoke(provider, new object[] { false, true, requester });
                Assert.AreEqual(LocationPermissionStep.Ready, grantedCoarse);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PermissionFlow_DenialStopsWaitingAndLaterGrantRecovers()
        {
            var flow = new LocationPermissionFlow();
            Assert.AreEqual(LocationPermissionStep.RequestAndWait, flow.Evaluate(false, false));
            Assert.AreEqual(LocationPermissionStep.WaitForResponse, flow.Evaluate(false, false));

            flow.NotifyResponseReceived();
            Assert.AreEqual(LocationPermissionStep.Denied, flow.Evaluate(false, false));

            // User later grants permission in system settings -> recovers cleanly.
            Assert.AreEqual(LocationPermissionStep.Ready, flow.Evaluate(true, false));
        }

        [Test]
        public void UnityFallbackProvider_WiresPermissionCallbackHandlers()
        {
            GameObject go = new GameObject("UnityLocationTest");
            try
            {
                Type providerType = SquadHarness.RuntimeType("Mapbox.Unity.Location.DeviceLocationProvider");
                Component provider = go.AddComponent(providerType);
                MethodInfo request = providerType.GetMethod("RequestAndroidLocationPermission", AnyInstance);
                Assert.IsNotNull(request,
                    "DeviceLocationProvider must use a callback-wired runtime location permission request instead of dropping UniAndroidPermission callbacks");

                FieldInfo gotResponse = providerType.GetField("_gotPermissionRequestResponse", AnyInstance);
                Assert.IsNotNull(gotResponse, "_gotPermissionRequestResponse field must exist");

                string[] requested = null;
                Action<bool> callback = null;
                Action<string[], Action<bool>> requester = (perms, onResult) =>
                {
                    requested = perms;
                    callback = onResult;
                };

                // Simulate grant
                request.Invoke(provider, new object[] { requester });
                CollectionAssert.Contains(requested, LocationPermissionFlow.FineLocationPermission);
                CollectionAssert.Contains(requested, LocationPermissionFlow.CoarseLocationPermission);
                Assert.IsFalse((bool)gotResponse.GetValue(provider), "must wait until callback fires");
                callback(true);
                Assert.IsTrue((bool)gotResponse.GetValue(provider), "grant callback must release wait loop");

                // Simulate deny
                request.Invoke(provider, new object[] { requester });
                Assert.IsFalse((bool)gotResponse.GetValue(provider));
                callback(false);
                Assert.IsTrue((bool)gotResponse.GetValue(provider), "deny callback must also release wait loop");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NativeProvider_ApproximateUsesNetworkOnlyAnd15MinuteWindow()
        {
            GameObject go = new GameObject("ApproxNativeTest");
            try
            {
                Type providerType = SquadHarness.RuntimeType("Mapbox.Unity.Location.DeviceLocationProviderAndroidNative");
                Component provider = go.AddComponent(providerType);
                long nowNanos = 1_000L * NativeLocationConstants.NanosPerSecond;
                var fake = new CoarseFakeAdapter
                {
                    Permissions = new NativeLocationPermissionSnapshot(false, true),
                    NowNanos = () => nowNanos,
                    NetworkFix = new NativeFixSample(true, 37.55, 126.98, 1500f, 1_700_000_000_000L, nowNanos - 480L * NativeLocationConstants.NanosPerSecond, "network"),
                    GpsFix = new NativeFixSample(true, 37.56, 126.99, 8f, 1_700_000_479_000L, nowNanos - NativeLocationConstants.NanosPerSecond, "gps"),
                };
                providerType.GetField("_adapter", AnyInstance).SetValue(provider, fake);
                providerType.GetField("_elapsedNanosProvider", AnyInstance).SetValue(provider, (ElapsedRealtimeNanosProvider)(() => nowNanos));

                MethodInfo tick = providerType.GetMethod("TickOnce", AnyInstance);
                tick.Invoke(provider, null);

                Assert.AreEqual(NativeLocationConstants.ProviderBitNetwork, fake.RegisteredMask, "coarse must bind network only");
                Assert.IsFalse(fake.GnssRegistered, "coarse must never register GNSS");
                object loc = providerType.GetField("_currentLocation", AnyInstance).GetValue(provider);
                Assert.IsFalse((bool)loc.GetType().GetField("IsPinQualified").GetValue(loc));
                Assert.IsNull(loc.GetType().GetField("HasGpsFix").GetValue(loc));
                Assert.IsNull(loc.GetType().GetField("SatellitesInView").GetValue(loc));
                Assert.IsNull(loc.GetType().GetField("SatellitesUsed").GetValue(loc));
                Assert.AreEqual("network", loc.GetType().GetField("Provider").GetValue(loc));
                Assert.IsTrue((bool)providerType.GetMethod("IsUsableCoarseAtNow", AnyInstance).Invoke(provider, null));

                // Advance past the 15-minute coarse boundary without a new callback -> no longer usable!
                nowNanos += 421L * NativeLocationConstants.NanosPerSecond;
                Assert.IsFalse((bool)providerType.GetMethod("IsUsableCoarseAtNow", AnyInstance).Invoke(provider, null));

                // Upgrade to Precise -> new epoch opened, GNSS registered, old coarse fix cannot qualify pins.
                fake.Permissions = new NativeLocationPermissionSnapshot(true, true);
                tick.Invoke(provider, null);
                Assert.AreEqual(NativeLocationConstants.ProviderBitNetwork | NativeLocationConstants.ProviderBitGps, fake.RegisteredMask);
                Assert.IsTrue(fake.GnssRegistered);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PermissionFlow_PrecisionModeDerivation()
        {
            Assert.AreEqual(LocationPrecisionMode.Denied, LocationPermissionFlow.GetPrecisionMode(false, false));
            Assert.AreEqual(LocationPrecisionMode.Approximate, LocationPermissionFlow.GetPrecisionMode(false, true));
            Assert.AreEqual(LocationPrecisionMode.Precise, LocationPermissionFlow.GetPrecisionMode(true, false));
            Assert.AreEqual(LocationPrecisionMode.Precise, LocationPermissionFlow.GetPrecisionMode(true, true));
        }

        private sealed class CoarseFakeAdapter : INativeLocationAdapter
        {
            public NativeLocationPermissionSnapshot Permissions;
            public int RegisteredMask;
            public long EpochNanos;
            public bool GnssRegistered;
            public Func<long> NowNanos = () => 1_000L * NativeLocationConstants.NanosPerSecond;
            public NativeFixSample NetworkFix;
            public NativeFixSample GpsFix;

            public bool EnsureActivity() => true;
            public bool EnsureInstances() => true;
            public NativeLocationPermissionSnapshot ReadPermissions() => Permissions;
            public void RequestPermissions(string[] permissions, Action onComplete) => onComplete?.Invoke();

            public int ReconcileListeners(float minDistanceMeters, long minTimeMs)
            {
                if (!Permissions.HasAnyPermission)
                {
                    RegisteredMask = 0;
                    EpochNanos = 0L;
                    GnssRegistered = false;
                    return 0;
                }
                int newMask = Permissions.Mode == LocationPrecisionMode.Approximate
                    ? NativeLocationConstants.ProviderBitNetwork
                    : NativeLocationConstants.ProviderBitNetwork | NativeLocationConstants.ProviderBitGps;
                if (newMask != RegisteredMask)
                    EpochNanos = NowNanos();
                RegisteredMask = newMask;
                GnssRegistered = Permissions.Mode == LocationPrecisionMode.Precise;
                return RegisteredMask;
            }

            public NativeBindingSnapshot ReadSnapshot() => new NativeBindingSnapshot(
                true,
                RegisteredMask,
                EpochNanos,
                (int)Permissions.Mode,
                GnssRegistered,
                Permissions.Mode == LocationPrecisionMode.Precise,
                false,
                0,
                0,
                0f,
                NetworkFix,
                GpsFix);

            public void StopLocationListeners()
            {
                RegisteredMask = 0;
                EpochNanos = 0L;
                GnssRegistered = false;
            }

            public void StopSensorListeners() { }
            public void Dispose() { }
        }
    }
}
