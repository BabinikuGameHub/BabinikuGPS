using System;
using System.Collections;
using System.Collections.Generic;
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
    internal static class SquadHarness
    {
        public static readonly string[] PFamilies = { "Daming", "Kumir" };
        public static readonly string[] XFamilies = { "Ahab", "Hoshia", "Lemomi", "Soruka", "Saruko" };
        public static readonly string[] AllFamilies = PFamilies.Concat(XFamilies).ToArray();

        public static PinScoreBreakdown Evaluate(double side, string[] families, int[] levels)
        {
            Type characterType = RuntimeType("CharacterSO");
            Type abilityType = RuntimeType("CharacterAbility");
            MethodInfo createStep = RuntimeType("Mapbox.Examples.MapPOIManager")
                .GetMethod("CreateAbilityStep", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(createStep, "MapPOIManager.CreateAbilityStep not found.");

            ScriptableObject[] squad = families.Select((family, i) => LoadCharacter(family, levels[i])).ToArray();
            List<PinAbilityStep> steps = new List<PinAbilityStep>();
            for (int i = 0; i < squad.Length; i++)
            {
                Component ability = Field<GameObject>(squad[i], "CharacterPrefab").GetComponent(abilityType);
                Assert.IsNotNull(ability, "Ability script missing on " + families[i] + levels[i]);

                IList others = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(characterType));
                for (int j = 0; j < squad.Length; j++)
                    if (j != i) others.Add(squad[j]);

                steps.Add((PinAbilityStep)createStep.Invoke(null, new object[] { ability, others }));
            }

            double area = Math.Sqrt(3) * side * side / 4;
            return PinScoringEngine.EvaluateEconomy(area, side, steps, EconomyConfig.Default);
        }

        public static long BestScore(double side, int level, string[] pool)
            => Combinations(pool, 3)
                .Max(squad => Evaluate(side, squad, new[] { level, level, level }).TotalScore);

        public static IEnumerable<string[]> Combinations(string[] source, int count, int start = 0)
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

        public static ScriptableObject LoadCharacter(string family, int level)
        {
            string path = $"Assets/01.Scripts/CharacterScripts/CharacterSOs/{family}{level}SO.asset";
            ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            Assert.IsNotNull(asset, "Missing character asset: " + path);
            return asset;
        }

        public static T Field<T>(object target, string name)
            => (T)target.GetType().GetField(name).GetValue(target);

        public static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + name);
            return type;
        }
    }
}
