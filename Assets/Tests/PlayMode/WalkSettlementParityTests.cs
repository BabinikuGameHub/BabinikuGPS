using System;
using BabinikuGPS.Core;
using NUnit.Framework;
using UnityEngine;

namespace BabinikuGPS.Tests.PlayMode
{
    public class WalkSettlementParityTests
    {
        [TestCase(0, 11972)]
        [TestCase(7, 5986)]
        public void HudPreviewAndSettlementUseTheSameWholeWalkTotal(int devResetDayOffset, long expected)
        {
            EconomyConfig config = ScriptableObject.CreateInstance<EconomyConfig>();
#if UNITY_EDITOR
            config.devResetDayOffset = devResetDayOffset;
#endif
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Local);
            DateTime creationResetDay = DailyResetSchedule.GetLatestResetBoundary(now);

            long previewTotal = EconomyCurve.CalculateWalkSettlement(5000, 986, creationResetDay, now, config);
            long settlementPopupTotal = EconomyCurve.CalculateWalkSettlement(5000, 986, creationResetDay, now, config);

            Assert.AreEqual(expected, previewTotal);
            Assert.AreEqual(previewTotal, settlementPopupTotal);
            UnityEngine.Object.Destroy(config);
        }
    }
}
