using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BabinikuGPS.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BabinikuGPS.Tests.EditMode
{
    /// <summary>
    /// Runs the shipped CharacterSO assets and their prefab ability scripts through the same step
    /// builder and scoring engine as gameplay. The runtime scripts live in Assembly-CSharp, which a
    /// test asmdef cannot reference, so they are reached by reflection.
    /// </summary>
    [TestFixture]
    public class DamingSquadRuleTests
    {
        private static readonly string[] XFamilies = { "Ahab", "Hoshia", "Lemomi", "Soruka", "Saruko" };

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void DamingAddsItsBonusWithKumirAndAnyXFamily(int level)
        {
            foreach (string x in XFamilies)
            {
                PinScoreBreakdown result = Evaluate(level, 150, "Daming", "Kumir", x);
                Assert.AreEqual(DamingBonus(level) + KumirBonus(level), result.AreaBonusP,
                    "Daming + Kumir + " + x);
                Assert.Greater(DamingBonus(level), 0);
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void DamingAddsNothingWithoutAnotherPPin(int level)
        {
            foreach (string[] pair in Combinations(XFamilies, 2))
            {
                PinScoreBreakdown result = Evaluate(level, 150, "Daming", pair[0], pair[1]);
                Assert.AreEqual(0, result.AreaBonusP, "Daming + " + string.Join(" + ", pair));
            }
        }

        [TestCase(1)]
        [TestCase(3)]
        public void BestPHeavySquadIsWithinTwentyFivePercentOfBestXSquad(int level)
        {
            KeyValuePair<string, long> pHeavy = BestPHeavy(level, 150);
            KeyValuePair<string, long> allX = BestAllX(level, 150);
            double ratio = (double)pHeavy.Value / allX.Value;
            TestContext.WriteLine($"150m Lv{level}: P-heavy {pHeavy.Key}={pHeavy.Value}P | " +
                                  $"3-X {allX.Key}={allX.Value}P | ratio={ratio:0.000}");
            Assert.That(ratio, Is.InRange(0.75, 1.25));
        }

        [Test]
        public void NeitherLv1SquadExceedsTheSteadyTwoHundredMeterBand()
        {
            KeyValuePair<string, long> pHeavy = BestPHeavy(1, 200);
            KeyValuePair<string, long> allX = BestAllX(1, 200);
            TestContext.WriteLine($"200m Lv1: P-heavy {pHeavy.Key}={pHeavy.Value}P | 3-X {allX.Key}={allX.Value}P");
            Assert.LessOrEqual(pHeavy.Value, 10000);
            Assert.LessOrEqual(allX.Value, 10000);
        }

        [Test]
        public void PBonusesGrowWithEveryLevel()
        {
            Assert.Less(DamingBonus(1), DamingBonus(2));
            Assert.Less(DamingBonus(2), DamingBonus(3));
            Assert.Less(KumirBonus(1), KumirBonus(2));
            Assert.Less(KumirBonus(2), KumirBonus(3));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void AbilityDescriptionsStateTheConfiguredValues(int level)
        {
            string daming = DamingBonus(level).ToString("N0", CultureInfo.InvariantCulture);
            string kumir = KumirBonus(level).ToString("N0", CultureInfo.InvariantCulture);
            Assert.AreEqual($"다른 핀 중 P핀이 하나 이상 있으면 P핀에 {daming}을 추가합니다",
                Field<string>(LoadCharacter("Daming", level), "AbilityDescription"));
            StringAssert.Contains(kumir, Field<string>(LoadCharacter("Kumir", level), "AbilityDescription"));
        }

        private static int DamingBonus(int level)
        {
            EconomyConfig config = EconomyConfig.Default;
            return level == 1 ? config.damingPBonusLv1 : level == 2 ? config.damingPBonusLv2 : config.damingPBonusLv3;
        }

        private static int KumirBonus(int level)
        {
            EconomyConfig config = EconomyConfig.Default;
            return level == 1 ? config.kumirPBonusLv1 : level == 2 ? config.kumirPBonusLv2 : config.kumirPBonusLv3;
        }

        private static KeyValuePair<string, long> BestPHeavy(int level, double side)
            => Best(level, side, XFamilies.Select(x => new[] { "Daming", "Kumir", x }));

        private static KeyValuePair<string, long> BestAllX(int level, double side)
            => Best(level, side, Combinations(XFamilies, 3));

        private static KeyValuePair<string, long> Best(int level, double side, IEnumerable<string[]> squads)
        {
            KeyValuePair<string, long> best = default;
            foreach (string[] squad in squads)
            {
                long total = Evaluate(level, side, squad).TotalScore;
                if (total > best.Value)
                    best = new KeyValuePair<string, long>(string.Join("+", squad), total);
            }
            return best;
        }

        private static IEnumerable<string[]> Combinations(string[] source, int count, int start = 0)
        {
            if (count == 0)
            {
                yield return new string[0];
                yield break;
            }
            for (int i = start; i <= source.Length - count; i++)
                foreach (string[] rest in Combinations(source, count - 1, i + 1))
                    yield return new[] { source[i] }.Concat(rest).ToArray();
        }

        private static PinScoreBreakdown Evaluate(int level, double side, params string[] families)
        {
            Type characterType = RuntimeType("CharacterSO");
            Type abilityType = RuntimeType("CharacterAbility");
            MethodInfo createStep = RuntimeType("Mapbox.Examples.MapPOIManager")
                .GetMethod("CreateAbilityStep", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(createStep, "MapPOIManager.CreateAbilityStep not found.");

            ScriptableObject[] squad = families.Select(family => LoadCharacter(family, level)).ToArray();
            List<PinAbilityStep> steps = new List<PinAbilityStep>();
            for (int i = 0; i < squad.Length; i++)
            {
                Component ability = Field<GameObject>(squad[i], "CharacterPrefab").GetComponent(abilityType);
                Assert.IsNotNull(ability, "Ability script missing on " + families[i] + level);

                IList others = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(characterType));
                for (int j = 0; j < squad.Length; j++)
                    if (j != i) others.Add(squad[j]);

                steps.Add((PinAbilityStep)createStep.Invoke(null, new object[] { ability, others }));
            }

            double area = Math.Sqrt(3) * side * side / 4;
            return PinScoringEngine.EvaluateEconomy(area, side, steps, EconomyConfig.Default);
        }

        private static ScriptableObject LoadCharacter(string family, int level)
        {
            string path = $"Assets/01.Scripts/CharacterScripts/CharacterSOs/{family}{level}SO.asset";
            ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            Assert.IsNotNull(asset, "Missing character asset: " + path);
            return asset;
        }

        private static T Field<T>(object target, string name)
            => (T)target.GetType().GetField(name).GetValue(target);

        private static Type RuntimeType(params string[] candidates)
        {
            foreach (string candidate in candidates)
            {
                Type type = Type.GetType(candidate + ", Assembly-CSharp");
                if (type != null) return type;
            }
            Assert.Fail("Runtime type not loaded: " + string.Join(" / ", candidates));
            return null;
        }
    }
}
