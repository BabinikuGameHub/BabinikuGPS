using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace BabinikuGPS.Tests.EditMode
{
    public class ConsentAndAttributionWiringTests
    {
        private const string MainScenePath = "Assets/00.Scenes/MainScene.unity";
        private const string ConsentScenePath = "Assets/00.Scenes/ConsentScene.unity";

        [Test]
        public void ConsentSceneIsFirstInTheBuildAndMainSceneFollows()
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.AreEqual(new[] { ConsentScenePath, MainScenePath }, scenes);
        }

        [Test]
        public void ConsentSceneHoldsOnlyTheGateAndTheMainSceneLoadsByName()
        {
            Scene scene = EditorSceneManager.OpenScene(ConsentScenePath, OpenSceneMode.Additive);
            try
            {
                System.Type gateType = SquadHarness.RuntimeType("ConsentGate");
                Assert.AreEqual(1, scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren(gateType, true)).Count());
                Assert.IsFalse(scene.GetRootGameObjects().Any(r => r.name.Contains("Map") || r.name.Contains("Canvus")));
                Assert.AreEqual("MainScene", gateType.GetField("MainSceneName").GetRawConstantValue());
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void AttributionSitsInTheMapPanelLowerRightAboveTheBottomMenu()
        {
            Scene scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject canvas = scene.GetRootGameObjects().Single(r => r.name == "MainCanvus");
                RectTransform main = (RectTransform)canvas.transform.Find("Main");
                RectTransform attribution = (RectTransform)canvas.transform.Find("Main/[Panel] Map/Attribution");
                Assert.IsNotNull(attribution, "Attribution prefab instance under [Panel] Map");
                Assert.IsTrue(PrefabUtility.IsPartOfPrefabInstance(attribution.gameObject));
                Assert.AreEqual(attribution.parent.childCount - 1, attribution.GetSiblingIndex(), "drawn above the map HUD");

                RectTransform logo = (RectTransform)attribution.Find("MapboxLogo");
                RectTransform info = (RectTransform)logo.Find("PopupButton");
                Assert.AreEqual(new Vector2(1f, 0f), logo.anchorMin);
                Assert.AreEqual(new Vector2(1f, 0f), logo.anchorMax);

                float scale = logo.localScale.x;
                float logoRight = logo.anchoredPosition.x + (1f - logo.pivot.x) * logo.sizeDelta.x * scale;
                float infoRight = logoRight + (info.anchoredPosition.x + (1f - info.pivot.x) * info.sizeDelta.x) * scale;
                float logoBottom = logo.anchoredPosition.y - logo.pivot.y * logo.sizeDelta.y * scale;
                Assert.Less(infoRight, 0f, "(i) button stays inside the panel's right edge");
                Assert.Greater(logoBottom, 0f, "logo stays inside the panel's bottom edge");

                RectTransform bottomMenu = (RectTransform)canvas.transform.Find("BottomSwipeMenu");
                Assert.GreaterOrEqual(main.anchorMin.y, bottomMenu.anchorMax.y, "Map panel starts above the bottom menu");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void InstantiatingAttributionPrefabInMainSceneKeepsOnlyOneActiveEventSystem()
        {
            Scene scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Additive);
            GameObject spawned = null;
            try
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Mapbox/Prefabs/Attribution.prefab");
                Assert.IsNotNull(prefab, "Attribution.prefab must exist");

                spawned = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Assert.IsNotNull(spawned);

                EventSystem[] activeInScene = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<EventSystem>(false))
                    .Where(es => es.enabled && es.gameObject.activeInHierarchy)
                    .ToArray();

                Assert.AreEqual(1, activeInScene.Length,
                    $"Expected exactly 1 active EventSystem in MainScene after instantiating Attribution.prefab, found {activeInScene.Length}: " +
                    string.Join(", ", activeInScene.Select(es => es.gameObject.name)));
            }
            finally
            {
                if (spawned != null)
                    Object.DestroyImmediate(spawned);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
