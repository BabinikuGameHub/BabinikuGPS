using System;
using System.Collections.Generic;

namespace BabinikuGPS.Core
{
    public readonly struct PinPickerEntry
    {
        public readonly string Id;
        public readonly string Name;
        public readonly int Level;
        public readonly int OwnedCount;
        public readonly int DeployedCount;
        public readonly bool IsFamilyDeployed;

        public int AvailableCount => IsFamilyDeployed ? 0 : Math.Max(0, OwnedCount - Math.Max(0, DeployedCount));

        public PinPickerEntry(string id, string name, int level, int ownedCount, int deployedCount, bool isFamilyDeployed = false)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Level = level;
            OwnedCount = ownedCount;
            DeployedCount = deployedCount;
            IsFamilyDeployed = isFamilyDeployed;
        }
    }

    /// <summary>
    /// Filters out unowned characters and sorts available characters first,
    /// followed by Level descending and Name ascending.
    /// </summary>
    public static class PinPickerLogic
    {
        public static bool IsSameBaseName(string left, string right)
        {
            string a = CharacterPromotionLogic.NormalizeCharacterBaseName(left);
            string b = CharacterPromotionLogic.NormalizeCharacterBaseName(right);
            return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        public static List<PinPickerEntry> BuildSortedOwnedList(IEnumerable<PinPickerEntry> entries)
        {
            List<PinPickerEntry> result = new List<PinPickerEntry>();
            if (entries == null)
                return result;

            HashSet<string> deployedFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PinPickerEntry entry in entries)
            {
                if (entry.DeployedCount > 0)
                {
                    string family = CharacterPromotionLogic.NormalizeCharacterBaseName(entry.Name);
                    if (!string.IsNullOrEmpty(family))
                        deployedFamilies.Add(family);
                }
            }

            foreach (PinPickerEntry entry in entries)
            {
                if (entry.OwnedCount > 0)
                {
                    string family = CharacterPromotionLogic.NormalizeCharacterBaseName(entry.Name);
                    bool familyDeployed = !string.IsNullOrEmpty(family) && deployedFamilies.Contains(family);
                    result.Add(new PinPickerEntry(entry.Id, entry.Name, entry.Level,
                        entry.OwnedCount, entry.DeployedCount, familyDeployed));
                }
            }

            result.Sort(CompareEntries);
            return result;
        }

        private static int CompareEntries(PinPickerEntry a, PinPickerEntry b)
        {
            bool aAvail = a.AvailableCount > 0;
            bool bAvail = b.AvailableCount > 0;
            if (aAvail != bAvail)
                return bAvail.CompareTo(aAvail);

            int levelCmp = b.Level.CompareTo(a.Level);
            if (levelCmp != 0)
                return levelCmp;

            int nameCmp = string.CompareOrdinal(a.Name, b.Name);
            if (nameCmp != 0)
                return nameCmp;

            return string.CompareOrdinal(a.Id, b.Id);
        }
    }
}
