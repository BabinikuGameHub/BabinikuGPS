using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class TileZoomPolicyTests
    {
        // ---- when to switch tile zoom --------------------------------------------------------------

        [Test]
        public void NoSwitch_WhenRenderZoomIsCloseToTileZoom()
        {
            Assert.IsFalse(TileZoomPolicy.ShouldSwitch(15.3f, 15, 5f));
            Assert.IsFalse(TileZoomPolicy.ShouldSwitch(14.45f, 15, 5f));
            Assert.IsFalse(TileZoomPolicy.ShouldSwitch(15f, 15, 0f));
        }

        [Test]
        public void DuringAGesture_SmallDriftWaitsForAPause()
        {
            // 1 level away, finger still moving (input 0.05 s ago): keep scaling the existing tiles
            Assert.IsFalse(TileZoomPolicy.ShouldSwitch(14f, 15, 0.05f));
            Assert.IsFalse(TileZoomPolicy.ShouldSwitch(16.2f, 15, 0.19f));
        }

        [Test]
        public void AfterThePause_SwitchesToTheNewDetailLevel()
        {
            Assert.IsTrue(TileZoomPolicy.ShouldSwitch(14f, 15, 0.2f));
            Assert.IsTrue(TileZoomPolicy.ShouldSwitch(16.2f, 15, 1f));
        }

        [Test]
        public void TwoOrMoreLevelsAway_SwitchesImmediately()
        {
            Assert.IsTrue(TileZoomPolicy.ShouldSwitch(13f, 15, 0f));
            Assert.IsTrue(TileZoomPolicy.ShouldSwitch(9.5f, 12, 0.01f));
            Assert.IsTrue(TileZoomPolicy.ShouldSwitch(17.5f, 15, 0f));
        }

        [Test]
        public void FastPinch_17To12_SwitchesOnceAtTheEndNotFourTimes()
        {
            // Simulate a pinch: render zoom drops 17 -> 12 over 25 frames (0.4 s) with continuous input.
            int tileZoom = 17;
            int switches = 0;
            float seconds = 0f;
            for (int frame = 0; frame < 25; frame++)
            {
                float render = 17f - 5f * (frame / 24f);
                seconds += 1f / 60f;
                // input is continuous: seconds since last input stays ~0
                if (TileZoomPolicy.ShouldSwitch(render, tileZoom, 0f))
                {
                    tileZoom = TileZoomPolicy.TargetTileZoom(render);
                    switches++;
                }
            }
            Assert.LessOrEqual(switches, 2, "a fast pinch must not rebuild every level");

            // finger lifted: pause passes, final switch lands on the settled level
            if (TileZoomPolicy.ShouldSwitch(12f, tileZoom, TileZoomPolicy.PauseSeconds))
                tileZoom = TileZoomPolicy.TargetTileZoom(12f);
            Assert.AreEqual(12, tileZoom);
        }

        [Test]
        public void TargetTileZoom_RoundsToNearestLevel()
        {
            Assert.AreEqual(15, TileZoomPolicy.TargetTileZoom(15.4f));
            Assert.AreEqual(16, TileZoomPolicy.TargetTileZoom(15.6f));
            Assert.AreEqual(2, TileZoomPolicy.TargetTileZoom(2f));
        }

        // ---- prefetch ----------------------------------------------------------------------------------

        [Test]
        public void PrefetchZooms_AreOneLevelAboveAndBelow()
        {
            CollectionAssert.AreEqual(new[] { 14, 16 }, TileZoomPolicy.PrefetchZooms(15));
        }

        [Test]
        public void PrefetchZooms_StayInsideTheValidRange()
        {
            CollectionAssert.AreEqual(new[] { 3 }, TileZoomPolicy.PrefetchZooms(2, 2, 3));
            CollectionAssert.AreEqual(new[] { 17 }, TileZoomPolicy.PrefetchZooms(18, 2, 18));
            CollectionAssert.AreEqual(new int[0], TileZoomPolicy.PrefetchZooms(5, 5, 5));
        }

        // ---- holding old tiles --------------------------------------------------------------------------

        [Test]
        public void HoldOldTiles_OnlyWhenZoomingIn()
        {
            Assert.IsFalse(TileZoomPolicy.ShouldHoldOldTiles(15, 14));
            Assert.IsFalse(TileZoomPolicy.ShouldHoldOldTiles(16, 7));
            Assert.IsTrue(TileZoomPolicy.ShouldHoldOldTiles(10, 13));
            Assert.IsFalse(TileZoomPolicy.ShouldHoldOldTiles(15, 15));
        }

        [Test]
        public void HeldTiles_ReleaseWhenNewOnesAreBuiltOrAfterTheTimeout()
        {
            Assert.IsFalse(TileZoomPolicy.ShouldReleaseHeldTiles(false, 0.4f));
            Assert.IsTrue(TileZoomPolicy.ShouldReleaseHeldTiles(true, 0.4f));
            Assert.IsTrue(TileZoomPolicy.ShouldReleaseHeldTiles(false, TileZoomPolicy.MaxHoldSeconds));
            Assert.IsFalse(TileZoomPolicy.ShouldReleaseHeldTiles(false, TileZoomPolicy.MaxHoldSeconds - 0.1f));
        }

        // ---- build time budget ----------------------------------------------------------------------------

        [Test]
        public void FrameBudget_YieldsOnceTheBudgetIsSpent()
        {
            Assert.IsFalse(FrameBudget.ShouldYield(0.0, FrameBudget.DefaultMilliseconds));
            Assert.IsFalse(FrameBudget.ShouldYield(FrameBudget.DefaultMilliseconds - 0.1, FrameBudget.DefaultMilliseconds));
            Assert.IsTrue(FrameBudget.ShouldYield(FrameBudget.DefaultMilliseconds, FrameBudget.DefaultMilliseconds));
            Assert.IsTrue(FrameBudget.ShouldYield(20.0, FrameBudget.DefaultMilliseconds));
        }

        [Test]
        public void FrameBudget_DefaultIsAFewMilliseconds()
        {
            Assert.That(FrameBudget.DefaultMilliseconds, Is.InRange(4.0, 8.0));
        }
    }
}
