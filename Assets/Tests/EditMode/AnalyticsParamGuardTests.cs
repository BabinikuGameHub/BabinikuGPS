using System;
using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class AnalyticsParamGuardTests
    {
        private static readonly string[] BannedKeys =
        {
            "lat", "lon", "latitude", "longitude", "location", "coord", "geo", "place", "address"
        };

        [TestCaseSource(nameof(BannedKeys))]
        public void RejectsBannedKeys(string key)
        {
            Assert.IsFalse(AnalyticsParamGuard.IsKeyAllowed(key));
            Assert.IsFalse(AnalyticsParamGuard.IsKeyAllowed(key.ToUpperInvariant()));
        }

        [TestCase("locationString")]
        [TestCase("pin_lat")]
        [TestCase("player-lon")]
        [TestCase("geoHash")]
        [TestCase("place_name")]
        [TestCase("homeAddress")]
        [TestCase("coords")]
        [TestCase("")]
        [TestCase(null)]
        public void RejectsKeysThatContainABannedWord(string key)
        {
            Assert.IsFalse(AnalyticsParamGuard.IsKeyAllowed(key));
        }

        [TestCase("area_m2")]
        [TestCase("multiplier_x")]
        [TestCase("score")]
        [TestCase("pin_count")]
        [TestCase("latency_ms")]
        [TestCase("placed_count")]
        public void AllowsPlainGameKeys(string key)
        {
            Assert.IsTrue(AnalyticsParamGuard.IsKeyAllowed(key));
        }

        [TestCase("37.5665,126.9780")]
        [TestCase("37.566535, 126.977969")]
        [TestCase("lat=37.5665 lon=126.9780")]
        [TestCase("(-33.8688; 151.2093)")]
        public void RejectsCoordinateLikeStringValues(string value)
        {
            Assert.IsFalse(AnalyticsParamGuard.IsValueAllowed(value));
        }

        [Test]
        public void AllowsNumbersAndPlainStrings()
        {
            Assert.IsTrue(AnalyticsParamGuard.IsValueAllowed(12345.678));
            Assert.IsTrue(AnalyticsParamGuard.IsValueAllowed(3L));
            Assert.IsTrue(AnalyticsParamGuard.IsValueAllowed(true));
            Assert.IsTrue(AnalyticsParamGuard.IsValueAllowed("granted"));
            Assert.IsTrue(AnalyticsParamGuard.IsValueAllowed("1.5"));
        }

        [Test]
        public void RejectsUnsupportedValueTypes()
        {
            Assert.IsFalse(AnalyticsParamGuard.IsValueAllowed(null));
            Assert.IsFalse(AnalyticsParamGuard.IsValueAllowed(new double[] { 37.5, 126.9 }));
            Assert.IsFalse(AnalyticsParamGuard.IsValueAllowed(new object()));
        }

        [Test]
        public void ValidateThrowsNamingTheOffendingKey()
        {
            var bad = new Dictionary<string, object> { { "score", 10L }, { "lat", 37.5 } };
            ArgumentException ex = Assert.Throws<ArgumentException>(() => AnalyticsParamGuard.Validate("settle", bad));
            StringAssert.Contains("lat", ex.Message);
        }

        [Test]
        public void ValidateErrorDoesNotEchoACoordinateValue()
        {
            var bad = new Dictionary<string, object> { { "note", "37.566535,126.977969" } };
            ArgumentException ex = Assert.Throws<ArgumentException>(() => AnalyticsParamGuard.Validate("settle", bad));
            StringAssert.DoesNotContain("37.566535", ex.Message);
        }

        [Test]
        public void ValidateAcceptsAnEmptyOrCleanSet()
        {
            Assert.DoesNotThrow(() => AnalyticsParamGuard.Validate("session_start", null));
            Assert.DoesNotThrow(() => AnalyticsParamGuard.Validate("settle",
                new Dictionary<string, object> { { "area_m2", 1500.25 }, { "multiplier_x", 1.5 }, { "score", 1200L } }));
        }
    }

    public class AnalyticsEventsTests
    {
        private static void AssertClean(AnalyticsEvent evt)
        {
            Assert.IsNotEmpty(evt.Name);
            Assert.LessOrEqual(evt.Name.Length, 40);
            Assert.DoesNotThrow(() => AnalyticsParamGuard.Validate(evt.Name, evt.Parameters));
        }

        [Test]
        public void SessionStartHasNoParameters()
        {
            AnalyticsEvent evt = AnalyticsEvents.SessionStart();
            Assert.AreEqual("session_start", evt.Name);
            Assert.AreEqual(0, evt.Parameters.Count);
            AssertClean(evt);
        }

        [Test]
        public void PermissionResultCarriesOnlyThePermissionAndOutcome()
        {
            AnalyticsEvent evt = AnalyticsEvents.PermissionResult(AnalyticsEvents.PermissionLocation, true);
            Assert.AreEqual("permission_result", evt.Name);
            Assert.AreEqual("location", evt.Parameters["permission"]);
            Assert.AreEqual("granted", evt.Parameters["result"]);
            Assert.AreEqual(2, evt.Parameters.Count);
            AssertClean(evt);
            Assert.AreEqual("denied", AnalyticsEvents.PermissionResult(AnalyticsEvents.PermissionNotifications, false).Parameters["result"]);
        }

        [Test]
        public void PinPlacedCarriesTheRunningPinCountOnly()
        {
            AnalyticsEvent evt = AnalyticsEvents.PinPlaced(2);
            Assert.AreEqual("pin_placed", evt.Name);
            Assert.AreEqual(2L, evt.Parameters["pin_count"]);
            Assert.AreEqual(1, evt.Parameters.Count);
            AssertClean(evt);
        }

        [Test]
        public void SettleCarriesAreaMultiplierAndScore()
        {
            AnalyticsEvent evt = AnalyticsEvents.Settle(1500.25, 1.5, 1200);
            Assert.AreEqual("settle", evt.Name);
            Assert.AreEqual(1500.25, evt.Parameters["area_m2"]);
            Assert.AreEqual(1.5, evt.Parameters["multiplier_x"]);
            Assert.AreEqual(1200L, evt.Parameters["score"]);
            Assert.AreEqual(3, evt.Parameters.Count);
            AssertClean(evt);
        }

        [Test]
        public void SettleRejectsNonFiniteNumbers()
        {
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.Settle(double.NaN, 1.0, 1));
            Assert.Throws<ArgumentException>(() => AnalyticsEvents.Settle(1.0, double.PositiveInfinity, 1));
        }

        [Test]
        public void PullPromoteTipClaimAndNotificationEventsAreClean()
        {
            AnalyticsEvent pull = AnalyticsEvents.Pull(10, true);
            Assert.AreEqual("gacha_pull", pull.Name);
            Assert.AreEqual(10L, pull.Parameters["pull_count"]);
            Assert.AreEqual(true, pull.Parameters["guided"]);
            AssertClean(pull);

            AnalyticsEvent promote = AnalyticsEvents.Promote(3);
            Assert.AreEqual("character_promote", promote.Name);
            Assert.AreEqual(3L, promote.Parameters["new_level"]);
            AssertClean(promote);

            AnalyticsEvent tip = AnalyticsEvents.TipClaim(480);
            Assert.AreEqual("tip_claim", tip.Name);
            Assert.AreEqual(480L, tip.Parameters["points"]);
            AssertClean(tip);

            AnalyticsEvent notif = AnalyticsEvents.NotificationOpened(NotificationType.TipJarFull);
            Assert.AreEqual("notification_opened", notif.Name);
            Assert.AreEqual("TipJarFull", notif.Parameters["type"]);
            AssertClean(notif);
        }

        [Test]
        public void EveryEventNameIsFirebaseSafeAndUnique()
        {
            string[] names = AnalyticsEvents.AllEventNames;
            Assert.GreaterOrEqual(names.Length, 8);
            Assert.LessOrEqual(names.Length, 10);
            var seen = new HashSet<string>();
            foreach (string name in names)
            {
                Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(name, "^[a-z][a-z0-9_]{0,39}$"), name);
                Assert.IsTrue(seen.Add(name), "duplicate " + name);
            }
        }
    }
}
