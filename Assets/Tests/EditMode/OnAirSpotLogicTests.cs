using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class OnAirSpotLogicTests
    {
        [Test]
        public void DeduplicateCandidates_PicksStationOverLandmarkInSameCellAndIsDeterministic()
        {
            OnAirSpotCandidate landmark = new OnAirSpotCandidate(
                null, "출구 카페", 37.56650, 126.97800, OnAirSpotCategory.Landmark);
            OnAirSpotCandidate station = new OnAirSpotCandidate(
                null, "시청역", 37.56652, 126.97803, OnAirSpotCategory.Station);

            List<OnAirSpotCandidate> firstOrder = OnAirSpotLogic.DeduplicateCandidates(
                new[] { landmark, station });
            List<OnAirSpotCandidate> secondOrder = OnAirSpotLogic.DeduplicateCandidates(
                new[] { station, landmark });

            Assert.AreEqual(1, firstOrder.Count);
            Assert.AreEqual(1, secondOrder.Count);
            Assert.AreEqual(OnAirSpotCategory.Station, firstOrder[0].Category);
            Assert.AreEqual(1500, firstOrder[0].BonusP);
            Assert.AreEqual(firstOrder[0].SpotId, secondOrder[0].SpotId);
            Assert.IsFalse(string.IsNullOrEmpty(firstOrder[0].SpotId));
        }

        [Test]
        public void TryFindSnapSpot_Respects35mRadiusDailyClaimsAndOtherPinReservations()
        {
            OnAirSpotCandidate station = new OnAirSpotCandidate(
                "st_cityhall", "시청역", 37.56650, 126.97800, OnAirSpotCategory.Station);
            OnAirSpotCandidate landmark = new OnAirSpotCandidate(
                "lm_plaza", "서울광장", 37.56665, 126.97810, OnAirSpotCategory.Landmark); // ~19m away
            List<OnAirSpotCandidate> spots = new List<OnAirSpotCandidate> { station, landmark };

            // ~15m from station -> snaps to station
            Assert.IsTrue(OnAirSpotLogic.TryFindSnapSpot(
                37.56660, 126.97810, spots,
                null, null, OnAirSpotLogic.DefaultSnapRadiusMeters,
                out OnAirSpotCandidate hit1, out double dist1));
            Assert.AreEqual("lm_plaza", hit1.SpotId);
            Assert.LessOrEqual(dist1, OnAirSpotLogic.DefaultSnapRadiusMeters);

            // Exact match on station -> snaps to station unless reserved by another pin
            HashSet<string> reserved = new HashSet<string> { "st_cityhall" };
            Assert.IsTrue(OnAirSpotLogic.TryFindSnapSpot(
                37.56650, 126.97800, spots,
                null, reserved, OnAirSpotLogic.DefaultSnapRadiusMeters,
                out OnAirSpotCandidate fallbackHit, out _));
            Assert.AreEqual("lm_plaza", fallbackHit.SpotId);

            // Both claimed today -> no snap
            HashSet<string> claimedToday = new HashSet<string> { "st_cityhall", "lm_plaza" };
            Assert.IsFalse(OnAirSpotLogic.TryFindSnapSpot(
                37.56650, 126.97800, spots,
                claimedToday, null, OnAirSpotLogic.DefaultSnapRadiusMeters,
                out _, out _));

            // Far away (> 35m) -> no snap
            Assert.IsFalse(OnAirSpotLogic.TryFindSnapSpot(
                37.56750, 126.97900, spots,
                null, null, OnAirSpotLogic.DefaultSnapRadiusMeters,
                out _, out _));
        }

        [Test]
        public void CreateSpotBonusStep_AddsToPBeforeMultiplier()
        {
            PinAbilityStep spotStep = OnAirSpotLogic.CreateSpotBonusStep(OnAirSpotCategory.Station);
            PinAbilityStep multStep = new PinAbilityStep(null, x => x * 2.0, true);

            // (500 + 1500) * 2 = 4000
            PinScoreBreakdown result = PinScoringEngine.Evaluate(
                500.0,
                new List<PinAbilityStep> { multStep, spotStep });

            Assert.AreEqual(1500.0, result.AreaBonusP, 1e-6);
            Assert.AreEqual(4000, result.TotalScore);
        }
    }
}
