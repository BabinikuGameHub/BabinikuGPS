using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class CharacterPromotionCurveTests
    {
        // Every per-level ability tunable of a family, in the order its description states them.
        private static List<double[]> Tunables(string family)
        {
            EconomyConfig c = EconomyConfig.Default;
            switch (family)
            {
                case "Daming": return Table(c.damingPBonusLv1, c.damingPBonusLv2, c.damingPBonusLv3);
                case "Kumir": return Table(c.kumirPBonusLv1, c.kumirPBonusLv2, c.kumirPBonusLv3);
                case "Ahab": return Table(c.ahabXBonusLv1, c.ahabXBonusLv2, c.ahabXBonusLv3);
                case "Hoshia":
                    return Table(c.hoshiaXPerOtherLevelLv1, c.hoshiaXPerOtherLevelLv2, c.hoshiaXPerOtherLevelLv3);
                case "Lemomi":
                {
                    List<double[]> both = Table(c.lemomiXBaseBonusLv1, c.lemomiXBaseBonusLv2, c.lemomiXBaseBonusLv3);
                    both.AddRange(Table(c.lemomiXTeamBonusLv1, c.lemomiXTeamBonusLv2, c.lemomiXTeamBonusLv3));
                    return both;
                }
                case "Soruka":
                    return Table(c.sorukaXBonusPerMatchingLevelLv1, c.sorukaXBonusPerMatchingLevelLv2,
                        c.sorukaXBonusPerMatchingLevelLv3);
                case "Saruko": return Table(c.sarukoXMultiplierLv1, c.sarukoXMultiplierLv2, c.sarukoXMultiplierLv3);
                default: return new List<double[]>();
            }
        }

        private static List<double[]> Table(double lv1, double lv2, double lv3)
            => new List<double[]> { new[] { lv1, lv2, lv3 } };

        [TestCaseSource(typeof(SquadHarness), nameof(SquadHarness.AllFamilies))]
        public void EveryAbilityTunableIsStrictlyIncreasing(string family)
        {
            List<double[]> tables = Tunables(family);
            Assert.IsNotEmpty(tables, family);
            foreach (double[] table in tables)
            {
                Assert.Less(table[0], table[1], family + " Lv1 -> Lv2");
                Assert.Less(table[1], table[2], family + " Lv2 -> Lv3");
            }
        }

        [Test]
        public void NoSinglePromotionLowersAnyLegalSquad()
        {
            List<string> regressions = new List<string>();
            foreach (string[] squad in SquadHarness.Combinations(SquadHarness.AllFamilies, 3))
            {
                Dictionary<int, long> scores = new Dictionary<int, long>();
                for (int code = 0; code < 27; code++)
                    scores[code] = SquadHarness.Evaluate(200, squad, Levels(code)).TotalScore;

                int soruka = System.Array.IndexOf(squad, "Soruka");
                for (int code = 0; code < 27; code++)
                {
                    int[] levels = Levels(code);
                    for (int i = 0; i < 3; i++)
                    {
                        if (levels[i] == 3) continue;
                        // Soruka rewards pins of its own level, so a promotion that breaks that match may lower the score.
                        if (soruka >= 0 && (i == soruka || levels[i] == levels[soruka])) continue;

                        int promoted = code + (i == 0 ? 9 : i == 1 ? 3 : 1);
                        if (scores[promoted] < scores[code])
                            regressions.Add($"{string.Join("+", squad)} Lv{string.Join("/", levels)} promote {squad[i]}: " +
                                            $"{scores[code]} -> {scores[promoted]}");
                    }
                }
            }

            Assert.IsEmpty(regressions,
                regressions.Count + " promotions lower the score, e.g.\n" + string.Join("\n", regressions.Take(5)));
        }

        // Soruka is left out: promoting Soruka alone changes which pins match its level.
        [TestCase("Daming", "Kumir", "Ahab")]
        [TestCase("Kumir", "Daming", "Ahab")]
        [TestCase("Ahab", "Daming", "Kumir")]
        [TestCase("Hoshia", "Daming", "Kumir")]
        [TestCase("Lemomi", "Daming", "Kumir")]
        [TestCase("Saruko", "Daming", "Kumir")]
        public void PromotingACharacterBelowTheCapStrictlyRaisesTheScore(string family, string partnerA, string partnerB)
        {
            string[] squad = { family, partnerA, partnerB };
            long lv1 = SquadHarness.Evaluate(200, squad, new[] { 1, 1, 1 }).TotalScore;
            long lv2 = SquadHarness.Evaluate(200, squad, new[] { 2, 1, 1 }).TotalScore;
            long lv3 = SquadHarness.Evaluate(200, squad, new[] { 3, 1, 1 }).TotalScore;
            Assert.Less(lv1, lv2, family + " Lv1 -> Lv2");
            Assert.Less(lv2, lv3, family + " Lv2 -> Lv3");
        }

        [TestCaseSource(typeof(SquadHarness), nameof(SquadHarness.AllFamilies))]
        public void AbilityDescriptionsStateExactlyTheConfiguredNumbers(string family)
        {
            List<double[]> tables = Tunables(family);
            for (int level = 1; level <= 3; level++)
            {
                string description = SquadHarness.Field<string>(
                    SquadHarness.LoadCharacter(family, level), "AbilityDescription");
                double[] stated = Regex.Matches(description, @"\d+(?:,\d{3})*(?:\.\d+)?")
                    .Cast<Match>()
                    .Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture))
                    .ToArray();
                double[] expected = tables.Select(t => t[level - 1]).ToArray();
                CollectionAssert.AreEqual(expected, stated, family + level + ": " + description);
            }
        }

        private static int[] Levels(int code)
            => new[] { code / 9 + 1, code / 3 % 3 + 1, code % 3 + 1 };
    }
}
