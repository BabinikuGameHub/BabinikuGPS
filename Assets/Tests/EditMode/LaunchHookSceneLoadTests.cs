using System;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BabinikuGPS.Tests.EditMode
{
    /// <summary>
    /// ConsentScene is the first scene, so every AfterSceneLoad bootstrap runs before MainScene exists.
    /// These tests reproduce the launch order: the hook starts first, MainScene objects appear later,
    /// and the next sceneLoaded must finish the hook's setup.
    /// </summary>
    public class LaunchHookSceneLoadTests
    {
        private const BindingFlags NonPublicInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private GameObject _trackerObject;
        private GameObject _factoryObject;
        private GameObject _managerObject;
        private GameObject _notificationObject;
        private Type _factoryType;
        private Type _gameManagerType;

        [SetUp]
        public void SetUp()
        {
            _factoryType = SquadHarness.RuntimeType("Mapbox.Unity.Location.LocationProviderFactory");
            _gameManagerType = SquadHarness.RuntimeType("GameManager");
            ClearStatics();
        }

        [TearDown]
        public void TearDown()
        {
            DestroyIfAlive(_trackerObject);
            DestroyIfAlive(_factoryObject);
            DestroyIfAlive(_managerObject);
            DestroyIfAlive(_notificationObject);
            ClearStatics();
        }

        [Test]
        public void MovementTrackerSubscribesToGpsWhenTheMapSceneLoadsAfterTheHookStarted()
        {
            Component tracker = CreateTracker();
            Assert.AreEqual(0, SampleCount(tracker));

            // MainScene arrives after the tracker was created: its LocationProviderFactory appears now.
            Component provider = CreateFactoryWithProvider();
            RaiseSceneLoaded(tracker);

            SendLocation(provider, speedMetersPerSecond: 20f);

            Assert.AreEqual(1, SampleCount(tracker), "GPS fixes after the scene load must be recorded");
        }

        [Test]
        public void FirstPinAttemptAfterTheSceneLoadSeesTheDrivingSpeed()
        {
            Component tracker = CreateTracker();
            Component provider = CreateFactoryWithProvider();
            RaiseSceneLoaded(tracker);

            SendLocation(provider, speedMetersPerSecond: 20f);

            MovementSafetyResult result = (MovementSafetyResult)tracker.GetType()
                .GetMethod("EvaluateCurrentSafety").Invoke(tracker, null);
            Assert.IsFalse(result.CanPlacePin, "72 km/h must block the first pin of the session");
            Assert.AreEqual(MovementBlockReason.SpeedTooHigh, result.Reason);
        }

        [Test]
        public void MovementTrackerKeepsOneSubscriptionAcrossRepeatedSceneLoads()
        {
            Component tracker = CreateTracker();
            Component provider = CreateFactoryWithProvider();
            RaiseSceneLoaded(tracker);
            RaiseSceneLoaded(tracker);

            SendLocation(provider, speedMetersPerSecond: 1f);

            Assert.AreEqual(1, SampleCount(tracker));
        }

        [Test]
        public void NotificationScheduleRefreshesWhenTheMapSceneLoadsAfterTheHookStarted()
        {
            Component notifications = CreateNotificationManager();
            RefreshOnceAtLaunch(notifications);
            Assert.AreEqual(0, RefreshCount(notifications), "no GameManager yet, nothing can be scheduled");

            _managerObject = new GameObject("GameManager");
            _managerObject.AddComponent(_gameManagerType);
            _gameManagerType.GetField("Instance").SetValue(null, _managerObject.GetComponent(_gameManagerType));

            RaiseSceneLoaded(notifications);

            Assert.AreEqual(1, RefreshCount(notifications), "the schedule must be rebuilt once MainScene is up");
        }

        private Component CreateTracker()
        {
            _trackerObject = new GameObject("MovementSafetyTracker");
            return _trackerObject.AddComponent(SquadHarness.RuntimeType("MovementSafetyTracker"));
        }

        private Component CreateNotificationManager()
        {
            _notificationObject = new GameObject("LocalNotificationManager");
            Component manager = _notificationObject.AddComponent(SquadHarness.RuntimeType("LocalNotificationManager"));
            Type type = manager.GetType();
            type.GetProperty("Preferences").SetValue(manager, new NotificationPreferences(false, true, true, true));
            Type noOp = type.GetNestedType("NoOpNotificationBackend", BindingFlags.NonPublic);
            type.GetField("_backend", NonPublicInstance).SetValue(manager, Activator.CreateInstance(noOp));
            return manager;
        }

        private Component CreateFactoryWithProvider()
        {
            _factoryObject = new GameObject("LocationProviderFactory");
            Component factory = _factoryObject.AddComponent(_factoryType);
            Component provider = _factoryObject.AddComponent(SquadHarness.RuntimeType("Mapbox.Unity.Location.TransformLocationProvider"));
            _factoryType.GetField("_defaultLocationProvider", NonPublicInstance).SetValue(factory, provider);
            _factoryType.GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, factory);
            return provider;
        }

        private static void SendLocation(Component provider, float speedMetersPerSecond)
        {
            Type locationType = SquadHarness.RuntimeType("Mapbox.Unity.Location.Location");
            Type vectorType = SquadHarness.RuntimeType("Mapbox.Utils.Vector2d");
            object location = Activator.CreateInstance(locationType);
            locationType.GetField("LatitudeLongitude").SetValue(location, Activator.CreateInstance(vectorType, 37.5665, 126.9780));
            locationType.GetField("Accuracy").SetValue(location, 5f);
            locationType.GetField("IsLocationUpdated").SetValue(location, true);
            locationType.GetField("SpeedMetersPerSecond").SetValue(location, (float?)speedMetersPerSecond);

            MethodInfo send = SquadHarness.RuntimeType("Mapbox.Unity.Location.AbstractLocationProvider")
                .GetMethod("SendLocation", NonPublicInstance);
            send.Invoke(provider, new[] { location });
        }

        private static int SampleCount(Component tracker)
            => (int)tracker.GetType().GetProperty("SampleCount").GetValue(tracker);

        private static int RefreshCount(Component notifications)
            => (int)notifications.GetType().GetProperty("ScheduleRefreshCount").GetValue(notifications);

        private static void RefreshOnceAtLaunch(Component notifications)
            => notifications.GetType().GetMethod("RefreshSchedule").Invoke(notifications, null);

        private static void RaiseSceneLoaded(Component hook)
        {
            MethodInfo handler = hook.GetType().GetMethod("OnSceneLoaded", NonPublicInstance);
            Assert.IsNotNull(handler, hook.GetType().Name + " must react to SceneManager.sceneLoaded");
            handler.Invoke(hook, new object[] { default(Scene), LoadSceneMode.Single });
        }

        private void ClearStatics()
        {
            _factoryType.GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
            _gameManagerType.GetField("Instance").SetValue(null, null);
        }

        private static void DestroyIfAlive(GameObject go)
        {
            if (go != null)
                UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
