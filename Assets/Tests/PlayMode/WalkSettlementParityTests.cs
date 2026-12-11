using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.PlayMode
{
    public class WalkSettlementParityTests
    {
        [TestCase(0, 11972L)]
        [TestCase(7, 5986L)]
        public void HudPreviewAndSettlementPopupMatchIndependentExpectedTotal(int completedResetDays, long expected)
        {
            EconomyConfig config = EconomyConfig.Default;
            PinScoreBreakdown breakdown = new PinScoreBreakdown(5000, 0, 1, 5000);
            DailyDepthSettlementSummary depth = new DailyDepthSettlementSummary(
                new ShapeBonusEvaluation(1, 486, ""),
                new DailyObjectiveEvaluation(true, new DailyObjectiveDefinition(DailyTriangleObjectiveType.TouchNature, "", "", 300)),
                new WeeklyStreakEvaluation(3, 5, 200, ""));

            long hudPreview = (long)InvokeRuntimeStatic(
                "MapHudController", "CalculatePreviewSettlementForDays",
                5000L, 986, completedResetDays, config);
            long settlement = (long)InvokeRuntimeStatic(
                "Mapbox.Examples.MapPOIManager", "CalculateSettlementScore",
                5000L, 986, completedResetDays, config);
            object popupRows = InvokeRuntimeStatic(
                "ScorePopupScript", "BuildBreakdownRows",
                breakdown, depth, settlement, completedResetDays < config.firstWeekDays);
            string popupTotal = FindRowValue(popupRows, "최종 합계");

            Assert.AreEqual(expected, hudPreview, "Independent expected HUD value.");
            Assert.AreEqual(expected, settlement, "Independent expected settlement value.");
            Assert.AreEqual(expected.ToString("N0") + " P", popupTotal, "Settlement popup row value.");
        }

        private static object InvokeRuntimeStatic(string typeName, string methodName, params object[] arguments)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + typeName);
            MethodInfo method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .SingleOrDefault(candidate => candidate.Name == methodName && candidate.GetParameters().Length == arguments.Length);
            Assert.IsNotNull(method, "Production method not found: " + typeName + "." + methodName);
            return method.Invoke(null, arguments);
        }

        private static string FindRowValue(object rows, string label)
        {
            Assert.IsInstanceOf<IEnumerable>(rows);
            foreach (object row in (IEnumerable)rows)
            {
                Type rowType = row.GetType();
                string rowLabel = (string)rowType.GetField("Label").GetValue(row);
                if (rowLabel == label)
                    return (string)rowType.GetField("Value").GetValue(row);
            }
            Assert.Fail("Popup total row was not produced.");
            return string.Empty;
        }
    }
}
