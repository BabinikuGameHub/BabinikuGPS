using System;
using System.Linq;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class NotificationScheduleLogicTests
    {
        private static DateTime Local(int hour, int minute = 0) => new DateTime(2026, 11, 19, hour, minute, 0, DateTimeKind.Unspecified);
        private static NotificationScheduleInput Input(DateTime local, bool resolved = false, long claimTicks = 0,
            int rate = 30, NotificationPreferences? preferences = null, bool permission = true, bool tutorial = true,
            int settledDaysThisWeek = 0)
        {
            DateTime utc = new DateTime(2026, 11, 19, local.Hour, local.Minute, 0, DateTimeKind.Utc);
            return new NotificationScheduleInput(local, utc, resolved, claimTicks, rate,
                preferences ?? NotificationPreferences.Default, permission, tutorial, settledDaysThisWeek);
        }

        private static ScheduledNotification Scheduled(NotificationPlan plan, NotificationType type) =>
            plan.ToSchedule.Single(n => n.Type == type);

        private static void IsCancelled(NotificationPlan plan, NotificationType type)
        {
            Assert.IsFalse(plan.ToSchedule.Any(n => n.Type == type));
            CollectionAssert.Contains(plan.ToCancel, type);
        }

        [Test]
        public void SettleReminder_BeforeNine_UnsettledSchedulesAndSettledCancels()
        {
            NotificationPlan plan = NotificationScheduleLogic.BuildPlan(Input(Local(20, 59)));
            Assert.AreEqual(Local(21), Scheduled(plan, NotificationType.SettleReminder).FireTimeLocal);
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(20), resolved: true)), NotificationType.SettleReminder);
        }

        [TestCase(21)]
        [TestCase(22)]
        [TestCase(0)]
        [TestCase(3)]
        public void SettleReminder_AtOrAfterNineOrBeforeReset_DoesNotScheduleStaleReminder(int hour)
        {
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(hour))), NotificationType.SettleReminder);
        }

        [Test]
        public void TipJarFull_FreshClaimSchedulesTwelveHoursAndPartialProgressSchedulesRemaining()
        {
            DateTime claim = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
            NotificationPlan fresh = NotificationScheduleLogic.BuildPlan(Input(Local(0), claimTicks: claim.Ticks));
            Assert.AreEqual(TimeSpan.FromHours(12), Scheduled(fresh, NotificationType.TipJarFull).DelayFromNow);
            NotificationPlan partial = NotificationScheduleLogic.BuildPlan(Input(Local(5), claimTicks: claim.Ticks));
            Assert.AreEqual(TimeSpan.FromHours(7), Scheduled(partial, NotificationType.TipJarFull).DelayFromNow);
        }

        [Test]
        public void TipJarFull_AtOrBeyondCapAndInvalidStateCancel()
        {
            DateTime claim = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(12), claimTicks: claim.Ticks)), NotificationType.TipJarFull);
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(1), claimTicks: claim.Ticks, rate: 0)), NotificationType.TipJarFull);
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(1), claimTicks: 0)), NotificationType.TipJarFull);
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(1), claimTicks: -1)), NotificationType.TipJarFull);
        }

        [Test]
        public void TipJarFull_FutureClaimCancelsInsteadOfSchedulingBeyondTwelveHours()
        {
            DateTime futureClaim = new DateTime(2026, 11, 19, 2, 0, 0, DateTimeKind.Utc);
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(1), claimTicks: futureClaim.Ticks)), NotificationType.TipJarFull);
        }

        [Test]
        public void TipJarNotification_UsesConfiguredAccumulationCap()
        {
            DateTime claim = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
            NotificationPlan plan = NotificationScheduleLogic.BuildPlan(Input(Local(7), claimTicks: claim.Ticks), 6.0);
            IsCancelled(plan, NotificationType.TipJarFull);
        }

        [TestCase(3, 8)]
        [TestCase(5, 8)]
        [TestCase(8, 8)]
        [TestCase(14, 8)]
        public void NewDay_AlwaysTargetsStrictlyUpcomingEight(int nowHour, int expectedHour)
        {
            NotificationPlan plan = NotificationScheduleLogic.BuildPlan(Input(Local(nowHour)));
            DateTime expected = Local(expectedHour);
            if (nowHour >= 8) expected = expected.AddDays(1);
            Assert.AreEqual(expected, Scheduled(plan, NotificationType.NewDay).FireTimeLocal);
        }

        [Test]
        public void Preferences_MuteAllCancelsEverythingAndChannelFlagsAreIndependent()
        {
            NotificationPreferences muted = new NotificationPreferences(true, true, true, true);
            NotificationPlan allMuted = NotificationScheduleLogic.BuildPlan(Input(Local(10), claimTicks: new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc).Ticks, preferences: muted));
            CollectionAssert.IsEmpty(allMuted.ToSchedule);
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(NotificationType)), allMuted.ToCancel);

            NotificationPreferences selective = new NotificationPreferences(false, false, true, false);
            NotificationPlan plan = NotificationScheduleLogic.BuildPlan(Input(Local(10), claimTicks: new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc).Ticks, preferences: selective));
            CollectionAssert.AreEqual(new[] { NotificationType.TipJarFull }, plan.ToSchedule.Select(n => n.Type).ToArray());
            CollectionAssert.Contains(plan.ToCancel, NotificationType.SettleReminder);
            CollectionAssert.Contains(plan.ToCancel, NotificationType.NewDay);
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void PermissionOrTutorialGate_CancelsAllTypes(bool permission, bool tutorial)
        {
            NotificationPlan plan = NotificationScheduleLogic.BuildPlan(Input(Local(10), permission: permission, tutorial: tutorial));
            CollectionAssert.IsEmpty(plan.ToSchedule);
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(NotificationType)), plan.ToCancel);
        }

        [Test]
        public void KoreanTextAndChannelIds_AreNonEmptyAndDeterministic()
        {
            DateTime claim = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
            NotificationPlan first = NotificationScheduleLogic.BuildPlan(Input(Local(5), claimTicks: claim.Ticks));
            NotificationPlan second = NotificationScheduleLogic.BuildPlan(Input(Local(5), claimTicks: claim.Ticks));
            Assert.AreEqual(first.ToSchedule.Count, second.ToSchedule.Count);
            foreach (ScheduledNotification notification in first.ToSchedule)
            {
                Assert.IsNotEmpty(notification.ChannelId);
                Assert.IsNotEmpty(notification.ChannelNameKo);
                Assert.IsNotEmpty(notification.TitleKo);
                Assert.IsNotEmpty(notification.BodyKo);
                ScheduledNotification matching = second.ToSchedule.Single(n => n.Type == notification.Type);
                Assert.AreEqual(notification.ChannelId, matching.ChannelId);
                Assert.AreEqual(notification.BodyKo, matching.BodyKo);
            }
            Assert.AreEqual("새로운 핀 3개가 준비됐어요", Scheduled(first, NotificationType.NewDay).BodyKo);
        }

        [TestCase(2, 3)]
        [TestCase(4, 5)]
        [TestCase(6, 7)]
        public void WeeklyStreakReminder_OneDayBeforeMilestone_SchedulesAtNineteenWithKoreanCopy(int settledDays, int expectedNext)
        {
            NotificationPlan plan = NotificationScheduleLogic.BuildPlan(Input(Local(18, 59), settledDaysThisWeek: settledDays));
            ScheduledNotification reminder = Scheduled(plan, NotificationType.WeeklyStreakReminder);
            Assert.AreEqual(NotificationScheduleLogic.WeeklyStreakChannelId, reminder.ChannelId);
            Assert.AreEqual("주간 연속 정산", reminder.ChannelNameKo);
            Assert.AreEqual("주간 보너스까지 1일!", reminder.TitleKo);
            Assert.AreEqual("오늘 정산하면 이번 주 " + expectedNext + "일 보너스를 받을 수 있어요.", reminder.BodyKo);
            Assert.AreEqual(Local(19), reminder.FireTimeLocal);
            Assert.AreEqual(TimeSpan.FromMinutes(1), reminder.DelayFromNow);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(3)]
        [TestCase(5)]
        [TestCase(7)]
        public void WeeklyStreakReminder_NotOneDayBeforeMilestone_Cancels(int settledDays)
        {
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(10), settledDaysThisWeek: settledDays)),
                NotificationType.WeeklyStreakReminder);
        }

        [TestCase(19)]
        [TestCase(20)]
        [TestCase(0)]
        [TestCase(3)]
        public void WeeklyStreakReminder_AtOrAfterNineteenOrPreReset_Cancels(int hour)
        {
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(hour), settledDaysThisWeek: 2)),
                NotificationType.WeeklyStreakReminder);
        }

        [Test]
        public void WeeklyStreakReminder_WhenResolvedOrDisabledInPreferences_Cancels()
        {
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(10), resolved: true, settledDaysThisWeek: 4)),
                NotificationType.WeeklyStreakReminder);

            NotificationPreferences disabled = new NotificationPreferences(false, true, true, true, false);
            Assert.IsFalse(disabled.IsEnabled(NotificationType.WeeklyStreakReminder));
            IsCancelled(NotificationScheduleLogic.BuildPlan(Input(Local(10), preferences: disabled, settledDaysThisWeek: 4)),
                NotificationType.WeeklyStreakReminder);

            // 4-arg constructor keeps WeeklyStreakReminder enabled by default for backwards compatibility.
            NotificationPreferences legacyFourArg = new NotificationPreferences(false, true, true, true);
            Assert.IsTrue(legacyFourArg.EnableWeeklyStreakReminder);
            Assert.IsTrue(legacyFourArg.IsEnabled(NotificationType.WeeklyStreakReminder));
        }
    }
}
