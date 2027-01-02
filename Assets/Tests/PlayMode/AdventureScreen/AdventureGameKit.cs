using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonGO2.Adventure;
using DungeonGO2.AdventureScreen;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.CardScreen;
using DungeonGO2.Save;
using NUnit.Framework;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DungeonGO2.Tests.PlayMode.AdventureScreen
{
    /// <summary>모험 게임 시험의 도구: 에셋 채우기, 메모리 저장소, 시험이 정하는 판, 시험용 몬스터 데이터, 두 모험 견주기.</summary>
    internal static class AdventureGameKit
    {
        public static T Load<T>(string path) where T : UnityEngine.Object
        {
#if UNITY_EDITOR
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path);
            return asset;
#else
            throw new InvalidOperationException("the adventure game tests read assets in the editor");
#endif
        }

        /// <summary>씬의 것과 같은 에셋으로 채운다.</summary>
        public static void Fill(AdventureGame game, DungeonGO2.AdventureScreen.AdventureScreen screen)
        {
            screen.art = Load<AdventureScreenArt>("Assets/Data/AdventureScreen/AdventureScreenArt.asset");
            screen.spriteMaterial = Load<BattlePlaybackArt>("Assets/Data/BattlePlayback/BattlePlaybackArt.asset").spriteMaterial;
            game.screen = screen;
            game.settings = Load<CardScreenSettings>("Assets/Data/CardScreen/CardScreenSettings.asset");
            game.spriteMaterial = screen.spriteMaterial;
            game.skills = Load<TextAsset>("Assets/Data/Battle/skills.json");
            game.statuses = Load<TextAsset>("Assets/Data/Battle/statuses.json");
            game.battleConfig = Load<TextAsset>("Assets/Data/Battle/battle-config.json");
            game.characters = Load<TextAsset>("Assets/Data/Battle/characters.json");
            game.pets = Load<TextAsset>("Assets/Data/Battle/pets.json");
            game.augments = Load<TextAsset>("Assets/Data/Run/augments.json");
            game.augmentTexts = Load<TextAsset>("Assets/Data/Run/augment-texts.json");
            game.runPlan = Load<TextAsset>("Assets/Data/Run/trial-run.json");
            game.monsters = Load<TextAsset>("Assets/Data/Monster/monsters.json");
            game.patterns = Load<TextAsset>("Assets/Data/Monster/patterns.json");
            game.encounters = Load<TextAsset>("Assets/Data/Monster/encounters.json");
            game.traits = Load<TextAsset>("Assets/Data/Monster/elite-traits.json");
            game.relics = Load<TextAsset>("Assets/Data/Relic/relics.json");
            game.chapter = Load<TextAsset>("Assets/Data/Adventure/chapter-1.json");
            game.events = Load<TextAsset>("Assets/Data/Adventure/events.json");
            game.adventureBattle = Load<TextAsset>("Assets/Data/Adventure/adventure-battle.json");
            game.challenges = Load<TextAsset>("Assets/Data/Adventure/challenges.json");
        }

        /// <summary>씬과 같은 파일로 읽은 모험 데이터(시험용 몬스터 아님).</summary>
        public static AdventureData ReadData() => AdventureData.Read(new AdventureFiles
        {
            Config = Load<TextAsset>("Assets/Data/Battle/battle-config.json").bytes,
            Statuses = Load<TextAsset>("Assets/Data/Battle/statuses.json").bytes,
            Characters = Load<TextAsset>("Assets/Data/Battle/characters.json").bytes,
            Pets = Load<TextAsset>("Assets/Data/Battle/pets.json").bytes,
            Skills = new[] { Load<TextAsset>("Assets/Data/Battle/skills.json").bytes },
            Augments = Load<TextAsset>("Assets/Data/Run/augments.json").bytes,
            Monsters = Load<TextAsset>("Assets/Data/Monster/monsters.json").bytes,
            Patterns = Load<TextAsset>("Assets/Data/Monster/patterns.json").bytes,
            Encounters = Load<TextAsset>("Assets/Data/Monster/encounters.json").bytes,
            Traits = Load<TextAsset>("Assets/Data/Monster/elite-traits.json").bytes,
            Relics = Load<TextAsset>("Assets/Data/Relic/relics.json").bytes,
            Chapter = Load<TextAsset>("Assets/Data/Adventure/chapter-1.json").bytes,
            Events = Load<TextAsset>("Assets/Data/Adventure/events.json").bytes,
            Battle = Load<TextAsset>("Assets/Data/Adventure/adventure-battle.json").bytes,
            Challenges = Load<TextAsset>("Assets/Data/Adventure/challenges.json").bytes
        });

        /// <summary>앱을 켜기 전의 저장을 만든다.</summary>
        public static void Seed(MemoryStorage storage, AdventureData data, SaveData saved)
        {
            var result = new SaveStore(storage).Load(null, data).Save(saved);
            Assert.IsTrue(result.Succeeded, result.Problem);
        }

        /// <summary>마지막 판의 몬스터.</summary>
        public const string BossMonster = "mon_slime_king";

        /// <summary>
        /// 시험용 몬스터: 모두 HP 1, 공격력 1 이라 어떤 밸런스에서도 플레이어가 이긴다. strongBoss 면 보스만 아주 세서 마지막 방에서 진다.
        /// 승패가 지금 수치에 기대지 않게 한다.
        /// </summary>
        public static AdventureFiles TestMonsters(AdventureFiles files, bool strongBoss)
        {
            var text = Encoding.UTF8.GetString(files.Monsters);
            text = Regex.Replace(text, "\"hp\":\\s*\\d+", "\"hp\": 1");
            text = Regex.Replace(text, "\"atk\":\\s*\\d+", "\"atk\": 1");
            if (strongBoss)
            {
                var boss = new Regex("(\"id\":\\s*\"" + BossMonster + "\"[\\s\\S]*?)\"hp\": 1([\\s\\S]*?)\"atk\": 1");
                Assert.IsTrue(boss.IsMatch(text), "보스 몬스터를 찾았다");
                text = boss.Replace(text, "$1\"hp\": 900000$2\"atk\": 90000", 1);
            }

            files.Monsters = Encoding.UTF8.GetBytes(text);
            return files;
        }

        /// <summary>모험의 지금 모습을 저장 형식 그대로의 바이트로. 두 모험이 같은지 견줄 때 쓴다.</summary>
        public static string Bytes(AdventureSession adventure)
        {
            var storage = new MemoryStorage();
            var result = new SaveStore(storage).Load(null, adventure.Data).Save(SaveData.Empty.WithRun(SavedRun.Of(adventure)));
            Assert.IsTrue(result.Succeeded, result.Problem);
            return Encoding.UTF8.GetString(storage.Files.Values.Single());
        }

        /// <summary>모험의 지금 모습을 한 줄로(실패 메시지용).</summary>
        public static string Describe(AdventureSession s) =>
            s.Phase + " d=" + s.Depth + " hp=" + s.Hp + "/" + s.MaxHp + " c=" + s.Coins + " rooms=" +
            string.Join(";", s.Rooms.Select(room => room.Depth + ":" + room.Kind + ":" + room.EncounterId + ":" + room.EventId)) +
            " hand=" + string.Join(";", s.Hand.Select(card => card.AugmentId + ":" + card.Level)) +
            " relics=" + string.Join(",", s.Relics.Select(relic => relic.Relic.Id));

        /// <summary>화면 없이 규칙만으로 같은 시드·같은 선택의 모험을 돌린다. 판은 시험용 판과 같은 자동전투로 끝낸다.</summary>
        public static AdventureSession RulesOnly(AdventureData data, AdventureStart start, int seed, IReadOnlyList<AdventureChoice> choices, int challenge = 0)
        {
            var adventure = new AdventureSession(data, start, seed, challenge);
            var next = 0;
            for (var guard = 0; guard < 1000 && !adventure.IsOver; guard++)
            {
                if (adventure.Phase == AdventurePhase.Battle)
                {
                    var (result, hp) = HeadlessBattleHost.RunAutoBattle(adventure.PrepareBattle());
                    adventure.FinishBattle(result, hp);
                    continue;
                }

                Assert.Less(next, choices.Count, "화면의 선택이 모자란다: " + Describe(adventure));
                Assert.IsTrue(adventure.Submit(choices[next]), $"규칙이 {choices[next]} 를 받는다: {Describe(adventure)}");
                next++;
            }

            Assert.AreEqual(choices.Count, next, "화면의 선택을 모두 썼다");
            return adventure;
        }
    }

    /// <summary>메모리의 저장 폴더. Fail 이면 쓰기가 실패한다.</summary>
    internal sealed class MemoryStorage : ISaveStorage
    {
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        public bool Fail;
        public int Writes;

        public byte[] Read(string name) => Files.TryGetValue(name, out var bytes) ? bytes.ToArray() : null;

        public void WriteDurably(string name, byte[] bytes)
        {
            if (Fail) throw new IOException("disk is full");
            Writes++;
            Files[name] = bytes.ToArray();
        }

        public void Delete(string name) => Files.Remove(name);

        public IReadOnlyList<string> Names() => Files.Keys.ToList();
    }

    /// <summary>시험이 끝내는 판. 시험이 <see cref="Resolve"/> 를 부르면 자동전투로 끝까지 돌려 알린다.</summary>
    internal sealed class TestBattleHost : RunBattleHost
    {
        private Func<BattleSetup> _pending;
        public int Played;
        public (int Speed, bool Auto)? Used;
        /// <summary>판을 이기면 결과 창에 보일 코인.</summary>
        public int Reward = -1;
        public IReadOnlyList<DungeonGO2.Battle.View.Screen.RelicBadge> Relics;

        public bool Waiting => _pending != null;

        public override void Play(Func<BattleSetup> makeSetup)
        {
            _pending = makeSetup ?? throw new ArgumentNullException(nameof(makeSetup));
            Played++;
        }

        public override void Hide() { }

        public override void SetRelics(IReadOnlyList<DungeonGO2.Battle.View.Screen.RelicBadge> relics) => Relics = relics;

        public override void UseSettings(int speed, bool autoBattle) => Used = (speed, autoBattle);

        public override void SetReward(int coins) => Reward = coins;

        /// <summary>플레이어가 판 안에서 배속이나 자동전투를 바꾼 것처럼.</summary>
        public void Change(int speed, bool autoBattle) => ChangeSettings(speed, autoBattle);

        /// <summary>승패가 나 결과 창이 떠 있다. 결과 창을 닫으면 사라진다.</summary>
        public (Result Result, int Hp)? Shown;

        /// <summary>판을 자동전투로 끝내고 결과 창을 닫는다.</summary>
        public void Resolve()
        {
            Decide();
            Close();
        }

        /// <summary>판을 자동전투로 끝내 결과 창을 띄운다(아직 닫지 않는다).</summary>
        public void Decide()
        {
            var make = _pending ?? throw new InvalidOperationException("no battle is waiting");
            _pending = null;
            var (result, hp) = HeadlessBattleHost.RunAutoBattle(make());
            Shown = (result, hp);
            Decide(result, hp);
        }

        /// <summary>결과 창의 "계속"을 누른다.</summary>
        public void Close()
        {
            var shown = Shown ?? throw new InvalidOperationException("no result is shown");
            Shown = null;
            Finish(shown.Result, shown.Hp);
        }
    }
}
