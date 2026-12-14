using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

namespace BabinikuGPS.Tests.EditMode
{
    public class GameManagerHardeningTests
    {
        private GameObject _gameObject;
        private Component _manager;
        private Type _managerType;

        [SetUp]
        public void SetUp()
        {
            _managerType = RuntimeType("GameManager");
            _gameObject = new GameObject("GameManagerHardeningTests");
            _manager = _gameObject.AddComponent(_managerType);
        }

        [TearDown]
        public void TearDown()
        {
            if (_gameObject != null)
                UnityEngine.Object.DestroyImmediate(_gameObject);
            _managerType.GetField("Instance").SetValue(null, null);
        }

        [Test]
        public void SetPoints_NotifiesScoreListenersAfterUpdatingBalance()
        {
            UnityEvent scoreUpdate = new UnityEvent();
            _managerType.GetField("ScoreUpdate").SetValue(_manager, scoreUpdate);
            int notifications = 0;
            scoreUpdate.AddListener(() => notifications++);

            _managerType.GetMethod("SetPoints").Invoke(_manager, new object[] { 1234L });

            Assert.AreEqual(1234L, _managerType.GetField("_currentScore", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_manager));
            Assert.AreEqual(1, notifications);
        }

        private static Type RuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + typeName);
            return type;
        }
    }
}
