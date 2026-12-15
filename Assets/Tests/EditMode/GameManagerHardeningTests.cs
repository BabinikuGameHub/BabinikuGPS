using System;
using System.Collections;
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
        private GameObject _mapGameObject;
        private Component _mapManager;
        private Type _mapManagerType;
        private GameObject _gachaGameObject;
        private UnityEngine.Object _character;
        private GameObject _markerPrefab;
        private GameObject _poiHolder;
        private readonly System.Collections.Generic.List<GameObject> _extraObjects = new System.Collections.Generic.List<GameObject>();
        private Type _gachaManagerType;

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
            if (_mapGameObject != null)
                UnityEngine.Object.DestroyImmediate(_mapGameObject);
            if (_gachaGameObject != null)
                UnityEngine.Object.DestroyImmediate(_gachaGameObject);
            foreach (GameObject extra in _extraObjects)
                if (extra != null)
                    UnityEngine.Object.DestroyImmediate(extra);
            if (_markerPrefab != null)
                UnityEngine.Object.DestroyImmediate(_markerPrefab);
            if (_poiHolder != null)
                UnityEngine.Object.DestroyImmediate(_poiHolder);
            if (_character != null)
                UnityEngine.Object.DestroyImmediate(_character);
            _managerType.GetField("Instance").SetValue(null, null);
            _mapManagerType?.GetField("Instance").SetValue(null, null);
            _gachaManagerType?.GetField("Instance").SetValue(null, null);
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

        [Test]
        public void SetLocations_DropsNullAndMalformedSaveEntries()
        {
            _mapManagerType = RuntimeType("Mapbox.Examples.MapPOIManager");
            _mapGameObject = new GameObject("MapPOIManagerHardeningTests");
            _mapGameObject.SetActive(false);
            _mapManager = _mapGameObject.AddComponent(_mapManagerType);

            Type poiDataType = RuntimeType("Mapbox.Examples.POICharacterData");
            Type listType = typeof(System.Collections.Generic.List<>).MakeGenericType(poiDataType);
            var entries = (System.Collections.IList)Activator.CreateInstance(listType);
            entries.Add(null);
            object malformedEntry = Activator.CreateInstance(poiDataType);
            poiDataType.GetField("locationString").SetValue(malformedEntry, "not-a-coordinate");
            entries.Add(malformedEntry);

            _mapManagerType.GetMethod("SetLocations").Invoke(_mapManager, new object[] { entries });

            Assert.AreEqual(0, _mapManagerType.GetProperty("PinCount").GetValue(_mapManager));
            Assert.AreEqual(0, ((System.Collections.ICollection)_mapManagerType.GetProperty("PinDatas").GetValue(_mapManager)).Count);
        }

        [Test]
        public void ReadOnlyNewerSave_SkipsGuidedPullAndAllowsLeavingGacha()
        {
            _managerType.GetMethod("BlockSaveWrites").Invoke(_manager, null);

            Assert.IsFalse((bool)_managerType.GetProperty("ShouldAutoStartFreeGuidedPull").GetValue(_manager));
            Assert.IsTrue((bool)_managerType.GetProperty("CanLeaveGacha").GetValue(_manager));
        }

        [Test]
        public void SetCharacters_ClampsNegativeCountsFromSave()
        {
            _gachaManagerType = RuntimeType("GachaManager");
            _gachaGameObject = new GameObject("GachaManagerHardeningTests");
            _gachaGameObject.SetActive(false);
            Component gachaManager = _gachaGameObject.AddComponent(_gachaManagerType);
            _gachaManagerType.GetField("Instance").SetValue(null, gachaManager);

            Type characterType = RuntimeType("CharacterSO");
            _character = ScriptableObject.CreateInstance(characterType);
            const string characterId = "hardening-test-character";
            characterType.GetField("uniqueID").SetValue(_character, characterId);
            characterType.GetField("CharacterName").SetValue(_character, "Hardening Test Character");
            Type characterListType = typeof(System.Collections.Generic.List<>).MakeGenericType(characterType);
            var characters = (System.Collections.IList)Activator.CreateInstance(characterListType);
            characters.Add(_character);
            _gachaManagerType.GetField("AllCharacterList", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(gachaManager, characters);

            _managerType.GetMethod("SetCharacters").Invoke(_manager,
                new object[] { new System.Collections.Generic.Dictionary<string, int> { [characterId] = -4 } });

            IDictionary roster = (IDictionary)_managerType
                .GetField("_currentCharacters", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_manager);
            Assert.AreEqual(0, roster[_character]);
        }

        [Test]
        public void DepthPreview_CanIncludeCurrentGameDayAfterSettlement()
        {
            _mapManagerType = RuntimeType("Mapbox.Examples.MapPOIManager");
            _mapGameObject = new GameObject("MapPOIDepthPreviewHardeningTests");
            _mapGameObject.SetActive(false);
            _mapManager = _mapGameObject.AddComponent(_mapManagerType);

            Type vectorType = RuntimeType("Mapbox.Utils.Vector2d");
            Type vectorListType = typeof(System.Collections.Generic.List<>).MakeGenericType(vectorType);
            var locations = (System.Collections.IList)Activator.CreateInstance(vectorListType);
            locations.Add(Activator.CreateInstance(vectorType, new object[] { 37.0, 127.0 }));
            locations.Add(Activator.CreateInstance(vectorType, new object[] { 37.001, 127.0 }));
            locations.Add(Activator.CreateInstance(vectorType, new object[] { 37.0, 127.001 }));
            _mapManagerType.GetField("_locations", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_mapManager, locations);

            Type poiDataType = RuntimeType("Mapbox.Examples.POICharacterData");
            Type poiListType = typeof(System.Collections.Generic.List<>).MakeGenericType(poiDataType);
            var poiData = (System.Collections.IList)Activator.CreateInstance(poiListType);
            for (int i = 0; i < 3; i++)
                poiData.Add(Activator.CreateInstance(poiDataType));
            _mapManagerType.GetField("_locationDatas", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_mapManager, poiData);

            MethodInfo previewMethod = Array.Find(_mapManagerType.GetMethods(), method =>
                method.Name == "TryGetDepthPreview" && method.GetParameters().Length == 2
                && method.GetParameters()[1].ParameterType == typeof(bool));
            object[] withoutTodayArgs = { null, false };
            object[] withTodayArgs = { null, true };
            Assert.IsTrue((bool)previewMethod.Invoke(_mapManager, withoutTodayArgs));
            Assert.IsTrue((bool)previewMethod.Invoke(_mapManager, withTodayArgs));

            object withoutToday = withoutTodayArgs[0];
            object withToday = withTodayArgs[0];
            object withoutTodayStreak = withoutToday.GetType().GetField("WeeklyStreak").GetValue(withoutToday);
            object withTodayStreak = withToday.GetType().GetField("WeeklyStreak").GetValue(withToday);
            int daysWithoutToday = (int)withoutTodayStreak.GetType().GetField("SettledDaysThisWeek").GetValue(withoutTodayStreak);
            int daysWithToday = (int)withTodayStreak.GetType().GetField("SettledDaysThisWeek").GetValue(withTodayStreak);
            Assert.AreEqual(daysWithoutToday + 1, daysWithToday);
        }

        [Test]
        public void SetLocations_KeepsValidEntryNextToCorruptOnes()
        {
            _mapManagerType = RuntimeType("Mapbox.Examples.MapPOIManager");
            _mapGameObject = new GameObject("MapPOIManagerValidEntryTests");
            _mapGameObject.SetActive(false);
            _mapManager = _mapGameObject.AddComponent(_mapManagerType);

            _gachaManagerType = RuntimeType("GachaManager");
            _gachaGameObject = new GameObject("GachaManagerValidEntryTests");
            _gachaGameObject.SetActive(false);
            Component gachaManager = _gachaGameObject.AddComponent(_gachaManagerType);
            _gachaManagerType.GetField("Instance").SetValue(null, gachaManager);
            _gachaManagerType.GetField("AllCharacterList", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(gachaManager, Activator.CreateInstance(
                    typeof(System.Collections.Generic.List<>).MakeGenericType(RuntimeType("CharacterSO"))));

            _markerPrefab = new GameObject("MarkerPrefab");
            _markerPrefab.AddComponent(RuntimeType("CharPrefabScript"));
            _poiHolder = new GameObject("PoiHolder");
            BindingFlags nonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
            _mapManagerType.GetField("_markerPrefab", nonPublic).SetValue(_mapManager, _markerPrefab);
            _mapManagerType.GetField("_poiHolderObject", nonPublic).SetValue(_mapManager, _poiHolder);

            Type poiDataType = RuntimeType("Mapbox.Examples.POICharacterData");
            Type listType = typeof(System.Collections.Generic.List<>).MakeGenericType(poiDataType);
            var entries = (System.Collections.IList)Activator.CreateInstance(listType);
            entries.Add(null);
            object malformed = Activator.CreateInstance(poiDataType);
            poiDataType.GetField("locationString").SetValue(malformed, "not-a-coordinate");
            entries.Add(malformed);
            object outOfRange = Activator.CreateInstance(poiDataType);
            poiDataType.GetField("locationString").SetValue(outOfRange, "123.0,127.0");
            entries.Add(outOfRange);
            object valid = Activator.CreateInstance(poiDataType);
            poiDataType.GetField("locationString").SetValue(valid, "37.5,127.0");
            entries.Add(valid);

            _mapManagerType.GetMethod("SetLocations").Invoke(_mapManager, new object[] { entries });

            Assert.AreEqual(1, _mapManagerType.GetProperty("PinCount").GetValue(_mapManager));
            var pinDatas = (System.Collections.IList)_mapManagerType.GetProperty("PinDatas").GetValue(_mapManager);
            Assert.AreEqual(1, pinDatas.Count);
            Assert.AreSame(valid, pinDatas[0]);
        }

        [Test]
        public void ReadOnlyNewerSave_MapButtonOpensMapFromGacha()
        {
            Type menuType = RuntimeType("BottomMenuScript");
            Type panelType = RuntimeType("CurrentPanel");
            BindingFlags nonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
            _managerType.GetField("Instance").SetValue(null, _manager);

            foreach (string cameraField in new[] { "MainCamera", "MapCamera", "CafeCamera" })
            {
                GameObject cameraObject = new GameObject("HardeningTests." + cameraField);
                _extraObjects.Add(cameraObject);
                _managerType.GetField(cameraField).SetValue(_manager, cameraObject.AddComponent<Camera>());
            }

            Type centerType = RuntimeType("CenterPanelScript");
            Type panelScriptType = RuntimeType("PanelScript");
            GameObject centerObject = NewObject("CenterPanel");
            Component center = centerObject.AddComponent(centerType);
            foreach (string field in new[] { "CafePanelScript", "GachaPanelScript", "MapPanelScript" })
                centerType.GetField(field, nonPublic).SetValue(center, NewObject(field).AddComponent(panelScriptType));
            centerType.GetField("FrameButton", nonPublic).SetValue(center, NewObject("FrameButton"));

            GameObject menuObject = NewObject("BottomMenu");
            Component menu = menuObject.AddComponent(menuType);
            GameObject mapUi = NewObject("MapUI");
            GameObject gachaUi = NewObject("GachaUI");
            foreach (string field in new[] { "_cafeField", "_mapField", "_gachaField", "_cafeUI", "_cafeButton", "_mapButton", "_gachaButton" })
                menuType.GetField(field, nonPublic).SetValue(menu, NewObject(field));
            menuType.GetField("_mapUI", nonPublic).SetValue(menu, mapUi);
            menuType.GetField("_gachaUI", nonPublic).SetValue(menu, gachaUi);
            menuType.GetField("_centerPanelScript", nonPublic).SetValue(menu, center);
            FieldInfo currentPanel = menuType.GetField("CurrentPanel");
            object gacha = Enum.Parse(panelType, "GACHA");
            object map = Enum.Parse(panelType, "MAP");
            currentPanel.SetValue(menu, gacha);

            MethodInfo onMapButtonClick = menuType.GetMethod("OnMapButtonClick");
            onMapButtonClick.Invoke(menu, null);
            Assert.AreEqual(gacha, currentPanel.GetValue(menu), "map stays locked until the free guided pull is used");

            _managerType.GetMethod("BlockSaveWrites").Invoke(_manager, null);
            onMapButtonClick.Invoke(menu, null);

            Assert.AreEqual(map, currentPanel.GetValue(menu));
            Assert.IsTrue(mapUi.activeSelf);
            Assert.IsFalse(gachaUi.activeSelf);
        }

        private GameObject NewObject(string objectName)
        {
            GameObject created = new GameObject("HardeningTests." + objectName);
            _extraObjects.Add(created);
            return created;
        }

        private static Type RuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + typeName);
            return type;
        }
    }
}
