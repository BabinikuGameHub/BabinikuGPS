using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace BabinikuGPS.Tests.PlayMode
{
    /// <summary>
    /// One 200 m walk with Ahab + Lemomi + Soruka (all Lv1) and 986 P of daily bonuses, on the creation day and
    /// again with the dev reset-day offset faking day 8: HUD preview, saved settlement and rendered popup must agree.
    /// </summary>
    public class WalkSettlementParityTests
    {
        private const int DailyBonuses = 486 + 300 + 200;

#if UNITY_EDITOR
        [TestCase(0, 12684L, true)]
        [TestCase(7, 6342L, false)]
        public void HudPreviewSettlementAndRenderedPopupAgree(int devResetDayOffset, long expected, bool boosted)
        {
            EconomyConfig config = EconomyConfig.Default;
            int originalOffset = config.devResetDayOffset;
            GameObject host = new GameObject("Host", typeof(RectTransform), typeof(Canvas));
            try
            {
                config.devResetDayOffset = devResetDayOffset;
                DateTime now = DateTime.Now;
                int completedDays = EconomyCurve.GetEffectiveCompletedResetDays(
                    DailyResetSchedule.GetLatestResetBoundary(now), now, config);
                Assert.AreEqual(devResetDayOffset, completedDays);

                PinScoreBreakdown breakdown = Evaluate(200, "Ahab", "Lemomi", "Soruka");
                DailyDepthSettlementSummary depth = new DailyDepthSettlementSummary(
                    new ShapeBonusEvaluation(1, 486, ""),
                    new DailyObjectiveEvaluation(true, new DailyObjectiveDefinition(DailyTriangleObjectiveType.TouchNature, "", "", 300)),
                    new WeeklyStreakEvaluation(3, 5, 200, ""));
                Assert.AreEqual(DailyBonuses, depth.TotalBonusPoints);

                long hudPreview = (long)InvokeStatic("MapHudController", "CalculatePreviewSettlementForDays",
                    breakdown.TotalScore, depth.TotalBonusPoints, completedDays, config);
                long settlement = (long)InvokeStatic("Mapbox.Examples.MapPOIManager", "CalculateSettlementScore",
                    breakdown.TotalScore, depth.TotalBonusPoints, completedDays, config);
                object rows = InvokeStatic("ScorePopupScript", "BuildBreakdownRows", breakdown, depth, settlement,
                    EconomyCurve.IsFirstWeekBoostActive(completedDays, config));
                GameObject modal = (GameObject)InvokeStatic("ScorePopupScript", "BuildModal", host.transform, rows);

                Assert.AreEqual(expected, hudPreview, "HUD preview");
                Assert.AreEqual(expected, settlement, "saved settlement");

                List<RectTransform> card = modal.transform.Find("Card").Cast<RectTransform>().ToList();
                Assert.AreEqual(expected.ToString("N0") + " P", Text(card, "TotalValue"), "rendered popup total");
                Assert.AreEqual(boosted, card.Any(c => c.TryGetComponent(out TextMeshProUGUI t) && t.text == "첫 주 보너스"));

                RectTransform confirm = card.Single(c => c.name == "ConfirmButton");
                List<RectTransform> labels = card.Where(c => c.name.StartsWith("Label_") || c.name == "TotalLabel").ToList();
                for (int i = 1; i < labels.Count; i++)
                    Assert.LessOrEqual(labels[i].anchorMax.y, labels[i - 1].anchorMin.y + 1e-4f, labels[i].name);
                Assert.GreaterOrEqual(labels.Last().anchorMin.y, confirm.anchorMax.y + 0.02f, "total row vs confirm");
            }
            finally
            {
                config.devResetDayOffset = originalOffset;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static PinScoreBreakdown Evaluate(double side, params string[] families)
        {
            Type characterType = RuntimeType("CharacterSO");
            ScriptableObject[] squad = families.Select(family => UnityEditor.AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                $"Assets/01.Scripts/CharacterScripts/CharacterSOs/{family}1SO.asset")).ToArray();
            List<PinAbilityStep> steps = new List<PinAbilityStep>();
            foreach (ScriptableObject character in squad)
            {
                GameObject prefab = (GameObject)characterType.GetField("CharacterPrefab").GetValue(character);
                IList others = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(characterType));
                foreach (ScriptableObject other in squad)
                    if (other != character) others.Add(other);
                steps.Add((PinAbilityStep)InvokeStatic("Mapbox.Examples.MapPOIManager", "CreateAbilityStep",
                    prefab.GetComponent(RuntimeType("CharacterAbility")), others));
            }
            return PinScoringEngine.EvaluateEconomy(Math.Sqrt(3) * side * side / 4, side, steps, EconomyConfig.Default);
        }

        private static string Text(List<RectTransform> card, string name)
            => card.Single(c => c.name == name).GetComponent<TextMeshProUGUI>().text;

        private static Type RuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + typeName);
            return type;
        }

        private static object InvokeStatic(string typeName, string methodName, params object[] arguments)
        {
            MethodInfo method = RuntimeType(typeName)
                .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .SingleOrDefault(m => m.Name == methodName && m.GetParameters().Length == arguments.Length);
            Assert.IsNotNull(method, "Production method not found: " + typeName + "." + methodName);
            return method.Invoke(null, arguments);
        }
#endif
    }
}
