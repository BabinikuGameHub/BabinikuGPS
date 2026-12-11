using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public enum NotificationType
    {
        SettleReminder,
        TipJarFull,
        NewDay,
        WeeklyStreakReminder
    }

    public readonly struct NotificationPreferences
    {
        public readonly bool MuteAll;
        public readonly bool EnableSettleReminder;
        public readonly bool EnableTipJarFull;
        public readonly bool EnableNewDay;
        public readonly bool EnableWeeklyStreakReminder;

        public NotificationPreferences(bool muteAll, bool enableSettleReminder, bool enableTipJarFull, bool enableNewDay)
            : this(muteAll, enableSettleReminder, enableTipJarFull, enableNewDay, true)
        {
        }

        public NotificationPreferences(bool muteAll, bool enableSettleReminder, bool enableTipJarFull, bool enableNewDay, bool enableWeeklyStreakReminder)
        {
            MuteAll = muteAll;
            EnableSettleReminder = enableSettleReminder;
            EnableTipJarFull = enableTipJarFull;
            EnableNewDay = enableNewDay;
            EnableWeeklyStreakReminder = enableWeeklyStreakReminder;
        }

        public static NotificationPreferences Default => new NotificationPreferences(false, true, true, true, true);

        public bool IsEnabled(NotificationType type)
        {
            switch (type)
            {
                case NotificationType.SettleReminder: return EnableSettleReminder;
                case NotificationType.TipJarFull: return EnableTipJarFull;
                case NotificationType.NewDay: return EnableNewDay;
                case NotificationType.WeeklyStreakReminder: return EnableWeeklyStreakReminder;
                default: return false;
            }
        }
    }

    public readonly struct NotificationScheduleInput
    {
        public readonly DateTime NowLocal;
        public readonly DateTime NowUtc;
        public readonly bool HasResolvedToday;
        public readonly long LastTipJarClaimUtcTicks;
        public readonly int CafeHourlyRate;
        public readonly NotificationPreferences Preferences;
        public readonly bool PermissionGranted;
        public readonly bool TutorialCompleted;
        public readonly int SettledDaysThisWeek;

        public NotificationScheduleInput(DateTime nowLocal, DateTime nowUtc, bool hasResolvedToday,
            long lastTipJarClaimUtcTicks, int cafeHourlyRate, NotificationPreferences preferences,
            bool permissionGranted = true, bool tutorialCompleted = true, int settledDaysThisWeek = 0)
        {
            NowLocal = nowLocal;
            NowUtc = nowUtc;
            HasResolvedToday = hasResolvedToday;
            LastTipJarClaimUtcTicks = lastTipJarClaimUtcTicks;
            CafeHourlyRate = cafeHourlyRate;
            Preferences = preferences;
            PermissionGranted = permissionGranted;
            TutorialCompleted = tutorialCompleted;
            SettledDaysThisWeek = settledDaysThisWeek;
        }
    }

    public readonly struct ScheduledNotification
    {
        public readonly NotificationType Type;
        public readonly string ChannelId;
        public readonly string ChannelNameKo;
        public readonly string TitleKo;
        public readonly string BodyKo;
        public readonly DateTime FireTimeLocal;
        public readonly TimeSpan DelayFromNow;

        public ScheduledNotification(NotificationType type, string channelId, string channelNameKo,
            string titleKo, string bodyKo, DateTime fireTimeLocal, TimeSpan delayFromNow)
        {
            Type = type;
            ChannelId = channelId;
            ChannelNameKo = channelNameKo;
            TitleKo = titleKo;
            BodyKo = bodyKo;
            FireTimeLocal = fireTimeLocal;
            DelayFromNow = delayFromNow;
        }
    }

    public sealed class NotificationPlan
    {
        public IReadOnlyList<ScheduledNotification> ToSchedule { get; }
        public IReadOnlyList<NotificationType> ToCancel { get; }

        public NotificationPlan(IReadOnlyList<ScheduledNotification> toSchedule, IReadOnlyList<NotificationType> toCancel)
        {
            ToSchedule = toSchedule;
            ToCancel = toCancel;
        }
    }

    /// <summary>Pure notification scheduling rules; adapters own OS channel registration and delivery.</summary>
    public static class NotificationScheduleLogic
    {
        public const int DefaultSettleReminderHour = 21;
        public const int DefaultNewDayHour = 8;
        public const int DefaultWeeklyStreakReminderHour = 19;
        public const string SettleReminderChannelId = "settle_reminder";
        public const string TipJarFullChannelId = "tip_jar_full";
        public const string NewDayChannelId = "new_day";
        public const string WeeklyStreakChannelId = "weekly_streak";

        private static readonly NotificationType[] AllTypes =
        {
            NotificationType.SettleReminder, NotificationType.TipJarFull, NotificationType.NewDay, NotificationType.WeeklyStreakReminder
        };

        public static NotificationPlan BuildPlan(NotificationScheduleInput input)
            => BuildPlan(input, EconomyConfig.Default.maxCafeAccumulationHours);

        public static NotificationPlan BuildPlan(NotificationScheduleInput input, double maxCafeAccumulationHours)
        {
            var schedule = new List<ScheduledNotification>();
            var cancel = new List<NotificationType>();
            if (!input.PermissionGranted || !input.TutorialCompleted || input.Preferences.MuteAll)
            {
                cancel.AddRange(AllTypes);
                return new NotificationPlan(schedule.ToArray(), cancel.ToArray());
            }

            DateTime settleTime = input.NowLocal.Date.AddHours(DefaultSettleReminderHour);
            // Before 04:00, today's calendar date still belongs to yesterday's game day; its 21:00 reminder is stale.
            bool inPreResetWindow = input.NowLocal < input.NowLocal.Date.AddHours(DailyResetSchedule.DefaultResetHour);
            if (!input.Preferences.IsEnabled(NotificationType.SettleReminder) || input.HasResolvedToday || inPreResetWindow || input.NowLocal >= settleTime)
                cancel.Add(NotificationType.SettleReminder);
            else
                schedule.Add(Create(NotificationType.SettleReminder, SettleReminderChannelId, "정산 알림", "오늘의 정산", "오늘의 기록을 정산해 주세요.", settleTime, input.NowLocal));

            DateTime nowUtc = NormalizeUtc(input.NowUtc);
            if (!input.Preferences.IsEnabled(NotificationType.TipJarFull) || input.CafeHourlyRate <= 0 || input.LastTipJarClaimUtcTicks <= 0)
            {
                cancel.Add(NotificationType.TipJarFull);
            }
            else
            {
                DateTime claimUtc;
                try { claimUtc = new DateTime(input.LastTipJarClaimUtcTicks, DateTimeKind.Utc); }
                catch (ArgumentOutOfRangeException) { claimUtc = DateTime.MinValue; }
                TimeSpan elapsed = nowUtc - claimUtc;
                TimeSpan cap = TimeSpan.FromHours(Math.Max(0, maxCafeAccumulationHours));
                if (elapsed < TimeSpan.Zero || elapsed >= cap)
                    cancel.Add(NotificationType.TipJarFull);
                else
                {
                    DateTime fireUtc = claimUtc.Add(cap);
                    DateTime fireLocal = input.NowLocal + (fireUtc - nowUtc);
                    schedule.Add(Create(NotificationType.TipJarFull, TipJarFullChannelId, "팁 항아리", "팁 항아리가 가득 찼어요", "카페의 팁 항아리를 확인해 보세요.", fireLocal, input.NowLocal));
                }
            }

            if (!input.Preferences.IsEnabled(NotificationType.NewDay))
                cancel.Add(NotificationType.NewDay);
            else
            {
                DateTime newDayTime = input.NowLocal.Date.AddHours(DefaultNewDayHour);
                if (newDayTime <= input.NowLocal) newDayTime = newDayTime.AddDays(1);
                schedule.Add(Create(NotificationType.NewDay, NewDayChannelId, "새로운 하루", "새로운 하루가 시작됐어요", "새로운 핀 3개가 준비됐어요", newDayTime, input.NowLocal));
            }

            DateTime weeklyStreakTime = input.NowLocal.Date.AddHours(DefaultWeeklyStreakReminderHour);
            int nextMilestone = GetOneDayAwayWeeklyMilestone(input.SettledDaysThisWeek);
            if (!input.Preferences.IsEnabled(NotificationType.WeeklyStreakReminder) || input.HasResolvedToday || inPreResetWindow || input.NowLocal >= weeklyStreakTime || nextMilestone <= 0)
                cancel.Add(NotificationType.WeeklyStreakReminder);
            else
                schedule.Add(Create(NotificationType.WeeklyStreakReminder, WeeklyStreakChannelId, "주간 연속 정산", "주간 보너스까지 1일!", "오늘 정산하면 이번 주 " + nextMilestone + "일 보너스를 받을 수 있어요.", weeklyStreakTime, input.NowLocal));

            return new NotificationPlan(schedule.ToArray(), cancel.ToArray());
        }

        private static int GetOneDayAwayWeeklyMilestone(int settledDaysThisWeek)
        {
            switch (settledDaysThisWeek)
            {
                case 2: return 3;
                case 4: return 5;
                case 6: return 7;
                default: return 0;
            }
        }

        private static DateTime NormalizeUtc(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc) return value;
            if (value.Kind == DateTimeKind.Local) return value.ToUniversalTime();
            return DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }

        private static ScheduledNotification Create(NotificationType type, string channelId, string channelName,
            string title, string body, DateTime fireTime, DateTime now)
        {
            return new ScheduledNotification(type, channelId, channelName, title, body, fireTime, fireTime - now);
        }
    }
}
