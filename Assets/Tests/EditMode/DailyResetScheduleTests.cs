using System;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class DailyResetScheduleTests
    {
        [Test]
        public void IsResetDue_LateNightBeforeFourAm_DoesNotResetAtMidnight()
        {
            DateTime placedAt = new DateTime(2026, 11, 18, 23, 50, 0);
            DateTime now = new DateTime(2026, 11, 19, 0, 10, 0);

            Assert.IsFalse(DailyResetSchedule.IsResetDue(placedAt, now));
        }

        [Test]
        public void IsResetDue_CrossesFourAmBoundary_ReturnsTrue()
        {
            DateTime lastReset = new DateTime(2026, 11, 19, 3, 59, 59);
            DateTime now = new DateTime(2026, 11, 19, 4, 0, 0);

            Assert.IsTrue(DailyResetSchedule.IsResetDue(lastReset, now));
        }

        [Test]
        public void IsResetDue_SameCycleAfterFourAm_ReturnsFalse()
        {
            DateTime lastReset = new DateTime(2026, 11, 19, 4, 5, 0);
            DateTime now = new DateTime(2026, 11, 19, 23, 30, 0);

            Assert.IsFalse(DailyResetSchedule.IsResetDue(lastReset, now));
        }

        [Test]
        public void TimeUntilNextReset_BeforeAndAfterFourAm_ComputesAccurateSpan()
        {
            DateTime at3Am = new DateTime(2026, 11, 19, 3, 15, 0);
            DateTime at5Am = new DateTime(2026, 11, 19, 5, 0, 0);

            Assert.AreEqual(TimeSpan.FromMinutes(45), DailyResetSchedule.TimeUntilNextReset(at3Am));
            Assert.AreEqual(TimeSpan.FromHours(23), DailyResetSchedule.TimeUntilNextReset(at5Am));
        }
    }
}
