using System;
using System.Collections.Generic;
using BabinikuGPS.Core;
using Mapbox.Examples;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_ANDROID && UNITY_MOBILE_NOTIFICATIONS
using Unity.Notifications.Android;
#endif

/// <summary>
/// Bridges NotificationScheduleLogic to OS local notifications with a package-safe backend.
/// Define UNITY_MOBILE_NOTIFICATIONS once com.unity.mobile.notifications is installed.
/// </summary>
public class LocalNotificationManager : MonoBehaviour
{
    private const string MuteAllPrefKey = "BabinikuGPS_Notif_MuteAll";
    private const string SettlePrefKey = "BabinikuGPS_Notif_SettleReminder";
    private const string TipJarPrefKey = "BabinikuGPS_Notif_TipJarFull";
    private const string NewDayPrefKey = "BabinikuGPS_Notif_NewDay";

    public static LocalNotificationManager Instance { get; private set; }

    private INotificationBackend _backend;

    public NotificationPreferences Preferences { get; private set; }
    public bool IsMuted => Preferences.MuteAll;
    public event Action<NotificationPreferences> PreferencesChanged;

    /// <summary>Number of times a schedule has been built from game state since launch.</summary>
    public int ScheduleRefreshCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static LocalNotificationManager EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        LocalNotificationManager existing = FindObjectOfType<LocalNotificationManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("LocalNotificationManager");
        return go.AddComponent<LocalNotificationManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        Preferences = LoadPreferences();
        _backend = CreateBackend();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        RefreshSchedule();
    }

    // The manager starts in the first scene, before the map scene's GameManager exists.
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshSchedule();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
            RefreshSchedule();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
            RefreshSchedule();
    }

    public void ToggleMute()
    {
        SetMuted(!Preferences.MuteAll);
    }

    public void SetMuted(bool muted)
    {
        if (Preferences.MuteAll == muted)
            return;

        SetPreferences(new NotificationPreferences(
            muted,
            Preferences.EnableSettleReminder,
            Preferences.EnableTipJarFull,
            Preferences.EnableNewDay));
    }

    public void SetPreferences(NotificationPreferences preferences)
    {
        Preferences = preferences;
        SavePreferences(preferences);
        PreferencesChanged?.Invoke(Preferences);
        RefreshSchedule();
    }

    public void OnTutorialCompleted()
    {
        _backend?.RequestPermissionIfNeeded();
        RefreshSchedule();
    }

    public void RefreshSchedule()
    {
        if (_backend == null || GameManager.Instance == null || !GameManager.Instance.IsSaveLoaded)
            return;

        bool hasResolvedToday = MapPOIManager.Instance != null
            ? MapPOIManager.Instance.HasResolvedToday
            : GameManager.Instance.GetResolveNum() <= 0;
        IReadOnlyList<string> settledDates = GameManager.Instance.TerritoryHistory != null
            ? GameManager.Instance.TerritoryHistory.GetSettledGameDayDates()
            : Array.Empty<string>();
        int settledDaysThisWeek = DailyTriangleDepthLogic.EvaluateWeeklyStreak(settledDates, DateTime.Now).SettledDaysThisWeek;

        NotificationScheduleInput input = new NotificationScheduleInput(
            DateTime.Now,
            DateTime.UtcNow,
            hasResolvedToday,
            GameManager.Instance.LastCafeClaimUtcTicks,
            GameManager.Instance.GetCafeHourlyRate(),
            Preferences,
            _backend.HasPermission(),
            GameManager.Instance.HasCompletedTutorial,
            settledDaysThisWeek);

        NotificationPlan plan = NotificationScheduleLogic.BuildPlan(input, EconomyConfig.Default.maxCafeAccumulationHours);

        _backend.EnsureChannels();

        for (int i = 0; i < plan.ToCancel.Count; i++)
            _backend.Cancel(plan.ToCancel[i]);

        for (int i = 0; i < plan.ToSchedule.Count; i++)
            _backend.Schedule(plan.ToSchedule[i]);

        ScheduleRefreshCount++;
    }

    private static NotificationPreferences LoadPreferences()
    {
        return new NotificationPreferences(
            PlayerPrefs.GetInt(MuteAllPrefKey, 0) == 1,
            PlayerPrefs.GetInt(SettlePrefKey, 1) == 1,
            PlayerPrefs.GetInt(TipJarPrefKey, 1) == 1,
            PlayerPrefs.GetInt(NewDayPrefKey, 1) == 1);
    }

    private static void SavePreferences(NotificationPreferences prefs)
    {
        PlayerPrefs.SetInt(MuteAllPrefKey, prefs.MuteAll ? 1 : 0);
        PlayerPrefs.SetInt(SettlePrefKey, prefs.EnableSettleReminder ? 1 : 0);
        PlayerPrefs.SetInt(TipJarPrefKey, prefs.EnableTipJarFull ? 1 : 0);
        PlayerPrefs.SetInt(NewDayPrefKey, prefs.EnableNewDay ? 1 : 0);
        PlayerPrefs.Save();
    }

    private static INotificationBackend CreateBackend()
    {
#if UNITY_ANDROID && UNITY_MOBILE_NOTIFICATIONS
        return new AndroidMobileNotificationBackend();
#else
        return new NoOpNotificationBackend();
#endif
    }

    internal interface INotificationBackend
    {
        void EnsureChannels();
        void Schedule(ScheduledNotification notification);
        void Cancel(NotificationType type);
        bool HasPermission();
        void RequestPermissionIfNeeded();
    }

    private sealed class NoOpNotificationBackend : INotificationBackend
    {
        public void EnsureChannels() { }
        public void Schedule(ScheduledNotification notification) { }
        public void Cancel(NotificationType type) { }
        public bool HasPermission() => true;
        public void RequestPermissionIfNeeded() { }
    }

#if UNITY_ANDROID && UNITY_MOBILE_NOTIFICATIONS
    private sealed class AndroidMobileNotificationBackend : INotificationBackend
    {
        private const string PostNotificationsPermission = "android.permission.POST_NOTIFICATIONS";
        private bool _channelsRegistered;

        public void EnsureChannels()
        {
            if (_channelsRegistered)
                return;

            RegisterChannel(NotificationScheduleLogic.SettleReminderChannelId, "정산 알림", "오늘의 삼각형 정산 리마인더");
            RegisterChannel(NotificationScheduleLogic.TipJarFullChannelId, "팁 항아리", "카페 팁 항아리 가득 참 알림");
            RegisterChannel(NotificationScheduleLogic.NewDayChannelId, "새로운 하루", "일일 핀 초기화 알림");
            RegisterChannel(NotificationScheduleLogic.WeeklyStreakChannelId, "주간 연속 정산", "주간 연속 정산 보너스 알림");
            _channelsRegistered = true;
        }

        public void Schedule(ScheduledNotification notification)
        {
            EnsureChannels();

            int id = GetNotificationId(notification.Type);
            AndroidNotificationCenter.CancelScheduledNotification(id);

            // Note: Enable Reschedule Notifications on Device Restart in Project Settings > Mobile Notifications.
            AndroidNotification androidNotif = new AndroidNotification
            {
                Title = notification.TitleKo,
                Text = notification.BodyKo,
                FireTime = notification.FireTimeLocal,
                ShouldAutoCancel = true
            };

            AndroidNotificationCenter.SendNotificationWithExplicitID(androidNotif, notification.ChannelId, id);
        }

        public void Cancel(NotificationType type)
        {
            AndroidNotificationCenter.CancelScheduledNotification(GetNotificationId(type));
        }

        public bool HasPermission()
        {
            if (GetAndroidSdkInt() < 33)
                return true;

            return UnityEngine.Android.Permission.HasUserAuthorizedPermission(PostNotificationsPermission);
        }

        public void RequestPermissionIfNeeded()
        {
            if (GetAndroidSdkInt() < 33 || HasPermission())
                return;

            if (GameManager.Instance == null || !GameManager.Instance.HasCompletedTutorial)
                return;

            UnityEngine.Android.Permission.RequestUserPermission(PostNotificationsPermission);
        }

        private static void RegisterChannel(string id, string name, string description)
        {
            AndroidNotificationChannel channel = new AndroidNotificationChannel
            {
                Id = id,
                Name = name,
                Importance = Importance.Default,
                Description = description
            };
            AndroidNotificationCenter.RegisterNotificationChannel(channel);
        }

        private static int GetNotificationId(NotificationType type)
        {
            return 1000 + (int)type;
        }

        private static int GetAndroidSdkInt()
        {
            try
            {
                using AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION");
                return version.GetStatic<int>("SDK_INT");
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
#endif
}
