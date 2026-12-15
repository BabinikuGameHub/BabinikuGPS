using System;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace BabinikuGPS.Tests.EditMode
{
    public class GachaReadOnlySaveTests
    {
        private const BindingFlags NonPublicInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private Type _managerType;
        private Type _buttonType;
        private GameObject _managerObject;
        private GameObject _panelObject;
        private GameObject _popupPrefab;
        private GameObject _buttonObject;
        private Component _manager;
        private Component _button;

        [SetUp]
        public void SetUp()
        {
            _managerType = RuntimeType("GameManager");
            _buttonType = RuntimeType("GachaButtonScript");
            Type popupType = RuntimeType("ScorePopupScript");

            _managerObject = new GameObject("GachaReadOnlySaveTests.Manager");
            _manager = _managerObject.AddComponent(_managerType);
            _managerType.GetField("Instance").SetValue(null, _manager);

            _panelObject = new GameObject("GachaReadOnlySaveTests.CommonPanel", typeof(RectTransform));
            _managerType.GetField("CommonPanel").SetValue(_manager, _panelObject);

            _popupPrefab = new GameObject("GachaReadOnlySaveTests.Popup", typeof(RectTransform));
            Component popup = _popupPrefab.AddComponent(popupType);
            TextMeshProUGUI text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(_popupPrefab.transform, false);
            popupType.GetField("_scoreText", NonPublicInstance).SetValue(popup, text);
            _managerType.GetField("_popupPrefab", NonPublicInstance).SetValue(_manager, _popupPrefab);

            _buttonObject = new GameObject("GachaReadOnlySaveTests.Button");
            _button = _buttonObject.AddComponent(_buttonType);
            _buttonType.GetField("_gachaRollAnimation", NonPublicInstance)
                .SetValue(_button, _buttonObject.AddComponent<Animation>());

            _managerType.GetMethod("BlockSaveWrites").Invoke(_manager, null);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _panelObject.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(_panelObject.transform.GetChild(i).gameObject);
            UnityEngine.Object.DestroyImmediate(_buttonObject);
            UnityEngine.Object.DestroyImmediate(_popupPrefab);
            UnityEngine.Object.DestroyImmediate(_panelObject);
            UnityEngine.Object.DestroyImmediate(_managerObject);
            _managerType.GetField("Instance").SetValue(null, null);
        }

        [TestCase("RollGacha")]
        [TestCase("RollSingleGacha")]
        public void ReadOnlyNewerSave_PullShowsNewerSavePopupAndDoesNotStartTheDial(string method)
        {
            // ScorePopupScript.PopupEvent schedules Destroy(gameObject, 3f), which Unity logs as an error in edit mode.
            LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));
            _buttonType.GetMethod(method).Invoke(_button, null);

            Assert.AreEqual(1, _panelObject.transform.childCount, "newer-save popup expected");
            string shown = _panelObject.transform.GetChild(0).GetComponentInChildren<TextMeshProUGUI>().text;
            Assert.AreEqual((string)_managerType.GetField("NewerSaveMessage").GetValue(null), shown);
            Assert.IsFalse((bool)_buttonType.GetField("_isGuidedPull", NonPublicInstance).GetValue(_button),
                "guided pull must not start");
            Assert.IsFalse(_buttonObject.GetComponent<Animation>().isPlaying);
        }

        private static Type RuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + typeName);
            return type;
        }
    }
}
