using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public readonly struct AnalyticsEvent
    {
        public readonly string Name;
        public readonly IReadOnlyDictionary<string, object> Parameters;

        public AnalyticsEvent(string name, IReadOnlyDictionary<string, object> parameters)
        {
            Name = name;
            Parameters = parameters;
        }
    }

    /// <summary>
    /// The complete set of Analytics events. Builders accept only numbers, flags and fixed words, and every event
    /// passes <see cref="AnalyticsParamGuard"/> before it is returned, so a sink never sees location data.
    /// </summary>
    public static class AnalyticsEvents
    {
        public const string SessionStartName = "session_start";
        public const string PermissionResultName = "permission_result";
        public const string PinPlacedName = "pin_placed";
        public const string SettleName = "settle";
        public const string PullName = "gacha_pull";
        public const string PromoteName = "character_promote";
        public const string TipClaimName = "tip_claim";
        public const string NotificationOpenedName = "notification_opened";

        public const string PermissionLocation = "location";
        public const string PermissionNotifications = "notifications";

        public static readonly string[] AllEventNames =
        {
            SessionStartName, PermissionResultName, PinPlacedName, SettleName,
            PullName, PromoteName, TipClaimName, NotificationOpenedName
        };

        public static AnalyticsEvent SessionStart() => Create(SessionStartName);

        public static AnalyticsEvent PermissionResult(string permission, bool granted) =>
            Create(PermissionResultName, ("permission", permission), ("result", granted ? "granted" : "denied"));

        public static AnalyticsEvent PinPlaced(int pinCount) =>
            Create(PinPlacedName, ("pin_count", (long)pinCount));

        public static AnalyticsEvent Settle(double areaM2, double multiplierX, long score)
        {
            RequireFinite(areaM2, nameof(areaM2));
            RequireFinite(multiplierX, nameof(multiplierX));
            return Create(SettleName, ("area_m2", areaM2), ("multiplier_x", multiplierX), ("score", score));
        }

        public static AnalyticsEvent Pull(int pullCount, bool guided) =>
            Create(PullName, ("pull_count", (long)pullCount), ("guided", guided));

        public static AnalyticsEvent Promote(int newLevel) =>
            Create(PromoteName, ("new_level", (long)newLevel));

        public static AnalyticsEvent TipClaim(long points) =>
            Create(TipClaimName, ("points", points));

        public static AnalyticsEvent NotificationOpened(NotificationType type) =>
            Create(NotificationOpenedName, ("type", type.ToString()));

        private static AnalyticsEvent Create(string name, params (string key, object value)[] parameters)
        {
            var dict = new Dictionary<string, object>(parameters.Length);
            foreach ((string key, object value) in parameters)
                dict[key] = value;
            AnalyticsParamGuard.Validate(name, dict);
            return new AnalyticsEvent(name, dict);
        }

        private static void RequireFinite(double value, string argument)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("Value must be finite.", argument);
        }
    }
}
