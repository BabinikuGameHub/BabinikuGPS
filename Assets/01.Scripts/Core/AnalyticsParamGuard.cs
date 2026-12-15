using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace BabinikuGPS.Core
{
    /// <summary>
    /// 위치정보법 guardrail: no coordinate, place name or location-derived value may reach Analytics.
    /// Rejects banned parameter keys (matched per word, so "locationString" and "pin_lat" fail while
    /// "placed_count" and "latency_ms" pass) and string values that contain a coordinate pair.
    /// </summary>
    public static class AnalyticsParamGuard
    {
        private static readonly HashSet<string> BannedWords = new HashSet<string>
        {
            "lat", "lon", "lng", "latitude", "longitude", "latlon", "latlng",
            "location", "coord", "coords", "coordinate", "coordinates",
            "geo", "geohash", "place", "address", "district", "polygon"
        };

        private static readonly Regex DecimalNumber = new Regex(@"-?\d{1,3}\.\d{3,}", RegexOptions.Compiled);

        public static bool IsKeyAllowed(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;

            foreach (string word in SplitWords(key))
            {
                if (BannedWords.Contains(word))
                    return false;
                if (word.Length > 3 && word[word.Length - 1] == 's' && BannedWords.Contains(word.Substring(0, word.Length - 1)))
                    return false;
            }
            return true;
        }

        public static bool IsValueAllowed(object value)
        {
            switch (value)
            {
                case null:
                    return false;
                case string text:
                    return !LooksLikeCoordinates(text);
                case bool _:
                case byte _:
                case sbyte _:
                case short _:
                case ushort _:
                case int _:
                case uint _:
                case long _:
                case ulong _:
                case float _:
                case double _:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Throws ArgumentException naming the event and key. The message never echoes a value.</summary>
        public static void Validate(string eventName, IEnumerable<KeyValuePair<string, object>> parameters)
        {
            if (parameters == null)
                return;

            foreach (KeyValuePair<string, object> pair in parameters)
            {
                if (!IsKeyAllowed(pair.Key))
                    throw new ArgumentException($"Analytics event '{eventName}': parameter key '{pair.Key}' is not allowed.");
                if (!IsValueAllowed(pair.Value))
                    throw new ArgumentException($"Analytics event '{eventName}': value of '{pair.Key}' is not allowed.");
            }
        }

        private static bool LooksLikeCoordinates(string text)
        {
            int hits = 0;
            foreach (Match match in DecimalNumber.Matches(text))
            {
                if (double.TryParse(match.Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double number) && Math.Abs(number) <= 180.0)
                    hits++;
            }
            return hits >= 2;
        }

        private static IEnumerable<string> SplitWords(string key)
        {
            var word = new StringBuilder();
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (!char.IsLetterOrDigit(c))
                {
                    if (word.Length > 0) { yield return word.ToString().ToLowerInvariant(); word.Clear(); }
                    continue;
                }
                bool camelBoundary = word.Length > 0 && char.IsUpper(c) && char.IsLower(key[i - 1]);
                if (camelBoundary)
                {
                    yield return word.ToString().ToLowerInvariant();
                    word.Clear();
                }
                word.Append(c);
            }
            if (word.Length > 0)
                yield return word.ToString().ToLowerInvariant();
        }
    }
}
