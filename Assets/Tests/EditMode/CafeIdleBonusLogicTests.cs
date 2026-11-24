using System;
using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class CafeIdleBonusLogicTests
    {
        [Test]
        public void ComputeHourlyRate_PromotingFiveLv1ToOneLv2StrictlyIncreasesRate()
        {
            int fiveLv1Rate = CafeIdleBonusLogic.ComputeHourlyRate(new List<CafeRosterEntry>
            {
                new CafeRosterEntry(1, 5)
            });
            int oneLv2Rate = CafeIdleBonusLogic.ComputeHourlyRate(new List<CafeRosterEntry>
            {
                new CafeRosterEntry(2, 1)
            });

            Assert.AreEqual(50, fiveLv1Rate); // 30 + 4*5
            Assert.AreEqual(90, oneLv2Rate);
            Assert.Greater(oneLv2Rate, fiveLv1Rate);
        }

        [Test]
        public void ComputeHourlyRate_CapsExtraCopiesOrderIndependentlyAndIgnoresEmpty()
        {
            Assert.AreEqual(0, CafeIdleBonusLogic.ComputeHourlyRate(null));
            Assert.AreEqual(0, CafeIdleBonusLogic.ComputeHourlyRate(new[] { new CafeRosterEntry(1, 0) }));

            int orderA = CafeIdleBonusLogic.ComputeHourlyRate(new[]
            {
                new CafeRosterEntry(1, 41), // +30 base, up to 30 extras -> 180
                new CafeRosterEntry(2, 11)  // +90 base, 0 remaining extras -> 90
            });
            int orderB = CafeIdleBonusLogic.ComputeHourlyRate(new[]
            {
                new CafeRosterEntry(2, 11),
                new CafeRosterEntry(1, 41)
            });

            Assert.AreEqual(orderA, orderB);
            Assert.AreEqual(30 + 90 + (30 * 5), orderA);
        }

        [Test]
        public void Evaluate_EnforcesMinThresholdAndTwelveHourCapAndClockSkew()
        {
            DateTime start = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
            int rate = 30; // 30 P/h -> 10 P at 20m

            // 12 minutes = 6 P (< 10 P min threshold)
            CafeIdleStatus tooShort = CafeIdleBonusLogic.Evaluate(
                start.Ticks,
                start.AddMinutes(12).Ticks,
                rate);
            Assert.AreEqual(6, tooShort.PendingPoints);
            Assert.IsFalse(tooShort.CanClaim);
            Assert.IsFalse(tooShort.IsCapped);

            // 30 minutes = 15 P (>= 10 P)
            CafeIdleStatus claimable = CafeIdleBonusLogic.Evaluate(
                start.Ticks,
                start.AddMinutes(30).Ticks,
                rate);
            Assert.AreEqual(15, claimable.PendingPoints);
            Assert.IsTrue(claimable.CanClaim);
            Assert.IsFalse(claimable.IsCapped);

            // 20 hours -> clamped to 12 hours = 360 P, capped
            CafeIdleStatus capped = CafeIdleBonusLogic.Evaluate(
                start.Ticks,
                start.AddHours(20).Ticks,
                rate);
            Assert.AreEqual(360, capped.PendingPoints);
            Assert.IsTrue(capped.CanClaim);
            Assert.IsTrue(capped.IsCapped);
            Assert.AreEqual(12.0, capped.ElapsedHours, 1e-6);

            // Negative clock skew -> 0 safe
            CafeIdleStatus skew = CafeIdleBonusLogic.Evaluate(
                start.Ticks,
                start.AddHours(-1).Ticks,
                rate);
            Assert.AreEqual(0, skew.PendingPoints);
            Assert.IsFalse(skew.CanClaim);
        }
    }
}
