using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class UiLayoutAndCopyTests
    {
        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [TestCase(false)]
        [TestCase(true)]
        public void SettlementModalRowsNeverOverlapEachOtherOrTheConfirmButton(bool boosted)
        {
            Type popup = SquadHarness.RuntimeType("ScorePopupScript");
            object rows = popup.GetMethod("BuildBreakdownRows", AnyStatic).Invoke(null,
                new object[] { new PinScoreBreakdown(5000, 0, 1, 5000), default(DailyDepthSettlementSummary), 5000L, boosted });
            GameObject host = new GameObject("Host", typeof(RectTransform), typeof(Canvas));
            try
            {
                GameObject modal = (GameObject)popup.GetMethod("BuildModal", AnyStatic)
                    .Invoke(null, new[] { host.transform, rows });
                Transform card = modal.transform.Find("Card");
                List<RectTransform> children = card.Cast<RectTransform>().ToList();
                RectTransform confirm = children.Single(c => c.name == "ConfirmButton");
                RectTransform title = children.Single(c => c.name == "Title");
                List<RectTransform> labels = children
                    .Where(c => c.name.StartsWith("Label_") || c.name == "TotalLabel").ToList();
                Assert.AreEqual(boosted ? 8 : 7, labels.Count);

                float ceiling = title.anchorMin.y;
                foreach (RectTransform label in labels)
                {
                    Assert.LessOrEqual(label.anchorMax.y, ceiling + 1e-4f, label.name + " overlaps the row above");
                    ceiling = label.anchorMin.y;
                }
                Assert.GreaterOrEqual(ceiling, confirm.anchorMax.y + 0.02f, "total row touches the confirm button");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        // Panel heights on the 1080-wide canvas: Fold 7 unfolded, 9:16, Fold 7 cover screen.
        [TestCase(994f)]
        [TestCase(1593.6f)]
        [TestCase(2091.6f)]
        public void GachaScreenElementsOccupySeparateVerticalBands(float panelHeight)
        {
            bool ignored = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            Scene scene = EditorSceneManager.OpenScene("Assets/00.Scenes/MainScene.unity", OpenSceneMode.Additive);
            try
            {
                Type buttonType = SquadHarness.RuntimeType("GachaButtonScript");
                Component gacha = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren(buttonType, true)).Single();
                RectTransform panel = (RectTransform)gacha.transform.parent;
                panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
                panel.sizeDelta = new Vector2(972f, panelHeight);

                buttonType.GetMethod("BuildSinglePullButton", AnyInstance).Invoke(gacha, null);
                buttonType.GetMethod("ApplyLayout", AnyInstance)?.Invoke(gacha, null);
                Type bannerType = SquadHarness.RuntimeType("GachaOddsBannerScript");
                Component banner = panel.GetComponentInChildren(bannerType, true);
                bannerType.GetMethod("LayoutOddsText", AnyInstance).Invoke(banner, null);

                RectTransform bannerRect = (RectTransform)banner.transform;
                UnityEngine.UI.Image art = banner.GetComponent<UnityEngine.UI.Image>();
                float artHeight = Mathf.Min(bannerRect.rect.height,
                    bannerRect.rect.width * art.sprite.rect.height / art.sprite.rect.width);
                Vector2 artBand = Band(panel, bannerRect);
                float artCenter = (artBand.x + artBand.y) * 0.5f;

                // Bottom to top.
                var bands = new List<KeyValuePair<string, Vector2>>
                {
                    Named("odds text", Band(panel, (RectTransform)banner.transform.Find("OddsText"))),
                    Named("banner art", new Vector2(artCenter - artHeight * 0.5f, artCenter + artHeight * 0.5f)),
                    Named("single pull button", Band(panel, (RectTransform)panel.Find("SinglePullButton"))),
                    Named("ON AIR", Band(panel, (RectTransform)gacha.transform.Find("OnAir"))),
                    Named("dial", Band(panel, (RectTransform)gacha.transform.Find("DialAndBackground"))),
                };

                float floor = 0f;
                foreach (KeyValuePair<string, Vector2> band in bands)
                {
                    Assert.GreaterOrEqual(band.Value.x, floor - 0.5f,
                        $"{band.Key} [{band.Value.x:0}..{band.Value.y:0}] overlaps what is below it (top {floor:0})");
                    floor = band.Value.y;
                }
                Assert.LessOrEqual(floor, panelHeight + 0.5f, "dial leaves the panel");
                Assert.GreaterOrEqual(bands[4].Value.y - bands[4].Value.x, 400f, "dial stays large enough to tap");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                LogAssert.ignoreFailingMessages = ignored;
            }
        }

        [Test]
        public void TutorialStatesTheRealInstructions()
        {
            string[] bodies = (string[])SquadHarness.RuntimeType("TutorialOverlayScript")
                .GetField("StepBodies", AnyStatic).GetValue(null);
            StringAssert.Contains("오늘 하루만 출근하며", bodies[0]);
            StringAssert.Contains("결산 전에는 [마지막 회수 / 전체 회수]로 자유롭게 수정할 수 있어요.", bodies[1]);
            StringAssert.Contains("첫 7일", bodies[1]);
            StringAssert.Contains("왼쪽 위 [점수 결산] 버튼", bodies[2]);
            StringAssert.Contains("1회 뽑기는 1,000 포인트", bodies[2]);
        }

        private static KeyValuePair<string, Vector2> Named(string name, Vector2 band)
            => new KeyValuePair<string, Vector2>(name, band);

        // Vertical extent of a rect in panel pixels, measured from the panel's bottom edge.
        private static Vector2 Band(RectTransform panel, RectTransform target)
        {
            Vector3[] corners = new Vector3[4];
            target.GetWorldCorners(corners);
            float bottom = panel.InverseTransformPoint(corners[0]).y - panel.rect.yMin;
            float top = panel.InverseTransformPoint(corners[1]).y - panel.rect.yMin;
            return new Vector2(bottom, top);
        }
    }
}
