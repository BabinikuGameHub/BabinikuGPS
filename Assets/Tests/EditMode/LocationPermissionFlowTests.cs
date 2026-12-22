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
    }
}
