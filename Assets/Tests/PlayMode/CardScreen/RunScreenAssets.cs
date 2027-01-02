using System;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.CardScreen;
using DungeonGO2.Run;
using NUnit.Framework;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DungeonGO2.Tests.PlayMode.CardScreen
{
    /// <summary>런 화면이 쓰는 저장소의 에셋. 에디터에서만 읽는다(PlayMode 테스트는 에디터에서 돈다).</summary>
    internal static class RunScreenAssets
    {
        private static readonly string[] Battles = { "trial-1-battle", "trial-2-battle", "trial-3-battle", "trial-4-battle", "trial-5-battle" };

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
#if UNITY_EDITOR
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path);
            return asset;
#else
            throw new InvalidOperationException("the card screen tests read assets in the editor");
#endif
        }

        public static void Fill(RunScreen screen)
        {
            screen.art = Load<CardScreenArt>("Assets/Data/CardScreen/CardScreenArt.asset");
            screen.settings = Load<CardScreenSettings>("Assets/Data/CardScreen/CardScreenSettings.asset");
            screen.spriteMaterial = Load<BattlePlaybackArt>("Assets/Data/BattlePlayback/BattlePlaybackArt.asset").spriteMaterial;
            screen.skills = Load<TextAsset>("Assets/Data/Battle/skills.json");
            screen.statuses = Load<TextAsset>("Assets/Data/Battle/statuses.json");
            screen.characters = Load<TextAsset>("Assets/Data/Battle/characters.json");
            screen.pets = Load<TextAsset>("Assets/Data/Battle/pets.json");
            screen.battleConfig = Load<TextAsset>("Assets/Data/Battle/battle-config.json");
            screen.augments = Load<TextAsset>("Assets/Data/Run/augments.json");
            screen.augmentTexts = Load<TextAsset>("Assets/Data/Run/augment-texts.json");
            screen.runPlan = Load<TextAsset>("Assets/Data/Run/trial-run.json");
            screen.battles = Battles.Select(name => Load<TextAsset>("Assets/Data/Run/" + name + ".json")).ToArray();
        }

        private static RunData _data;
        private static RunData _withoutPets;

        /// <summary>화면과 같은 파일로 읽은 시험 런.</summary>
        public static RunData Data => _data ?? (_data = Read(Load<TextAsset>("Assets/Data/Run/trial-run.json").text));

        /// <summary>시험 런에서 펫만 뺀 것. 펫이 있는 시험 런은 늘 이겨서, 지는 런을 보는 시험이 쓴다.</summary>
        public static RunData WithoutPets => _withoutPets ?? (_withoutPets = Read(System.Text.RegularExpressions.Regex.Replace(
            Load<TextAsset>("Assets/Data/Run/trial-run.json").text, "\"pets\":\\s*\\[[^\\]]*\\]", "\"pets\": []")));

        private static RunData Read(string plan) => RunData.Read(new RunFiles
        {
            Config = Load<TextAsset>("Assets/Data/Battle/battle-config.json").bytes,
            Statuses = Load<TextAsset>("Assets/Data/Battle/statuses.json").bytes,
            Characters = Load<TextAsset>("Assets/Data/Battle/characters.json").bytes,
            Pets = Load<TextAsset>("Assets/Data/Battle/pets.json").bytes,
            Skills = new[] { Load<TextAsset>("Assets/Data/Battle/skills.json").bytes },
            Augments = Load<TextAsset>("Assets/Data/Run/augments.json").bytes,
            Run = System.Text.Encoding.UTF8.GetBytes(plan),
            Battle = name => Load<TextAsset>("Assets/Data/Run/" + name).bytes
        });
    }

    /// <summary>화면 시험이 런에서 보려는 것.</summary>
    public enum RunGoal
    {
        /// <summary>첫 3택을 건너뛰고, 새 능동으로 칸을 채운 뒤 교체가 필요한 카드를 고른다.</summary>
        SkipAndReplace,
        /// <summary>같은 스킬을 거듭 골라 진화까지 간다.</summary>
        Evolve
    }

    /// <summary>
    /// 화면 시험이 따르는 고르기 방법. 판의 결과는 늘 승리다. 3택은 판 결과의 HP 와 상관없이 런 시드로만 뽑히므로
    /// RunSession 만으로 어떤 런이 되는지 미리 알고, 원하는 일이 모두 일어나는 시드를 고른다.
    /// </summary>
    internal static class RunPlans
    {
        public readonly struct Step
        {
            public Step(bool skip, int index)
            {
                Skip = skip;
                Index = index;
            }

            public bool Skip { get; }
            public int Index { get; }
        }

        public sealed class Plan
        {
            public bool Skipped;
            public bool Replaced;
            public bool Evolved;

            public bool Reached(RunGoal goal) => goal == RunGoal.Evolve ? Evolved : Skipped && Replaced;
        }

        public static Step Next(RunSession run, RunGoal goal, bool skipped)
        {
            if (goal == RunGoal.SkipAndReplace && !skipped) return new Step(true, -1);
            var cards = Enumerable.Range(0, run.Offer.AugmentIds.Count).Select(run.Preview).ToList();
            int pick;
            if (goal == RunGoal.Evolve)
            {
                pick = cards.FindIndex(card => card.Evolves);
                if (pick < 0) pick = cards.FindIndex(card => !card.IsNew && card.Card.IsSkill);
                if (pick < 0) pick = cards.FindIndex(card => card.Card.IsSkill && !card.NeedsReplace);
            }
            else
            {
                pick = cards.FindIndex(card => card.NeedsReplace);
                if (pick < 0) pick = cards.FindIndex(card => card.IsNew && card.Card.Kind == AugmentKind.ActiveSkill);
            }

            return new Step(false, Math.Max(0, pick));
        }

        /// <summary>이 방법으로 모두 이겼을 때 goal 을 채우는 첫 시드.</summary>
        public static int FindSeed(RunGoal goal)
        {
            for (var seed = 1; seed <= 5000; seed++)
            {
                var run = new RunSession(RunScreenAssets.Data, seed);
                var plan = new Plan();
                while (!run.IsOver)
                {
                    if (run.Phase == RunPhase.Battle)
                    {
                        run.FinishBattle(Result.Win, Math.Max(1, run.State.Hp - 7));
                        continue;
                    }

                    var step = Next(run, goal, plan.Skipped);
                    if (step.Skip)
                    {
                        run.Submit(RunChoice.Skip);
                        plan.Skipped = true;
                        continue;
                    }

                    if (run.Preview(step.Index).Evolves) plan.Evolved = true;
                    run.Submit(RunChoice.Pick(step.Index));
                    if (run.Phase == RunPhase.Replace)
                    {
                        run.Submit(run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace));
                        plan.Replaced = true;
                    }
                }

                if (plan.Reached(goal)) return seed;
            }

            Assert.Fail("no seed made the wanted run: " + goal);
            return 0;
        }
    }
}
