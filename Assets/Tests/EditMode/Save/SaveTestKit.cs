using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using DungeonGO2.Save;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>쓰다가 꺼지는 것을 흉내 내는 메모리 저장소. 정한 번째 동작에서 <see cref="Crash"/> 를 던진다.</summary>
    internal sealed class MemoryStorage : ISaveStorage
    {
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        private int _operations;

        /// <summary>이 번째(1 부터) 동작에서 꺼진다. null 이면 꺼지지 않는다. 쓰기에서 꺼지면 앞 절반만 남는다.</summary>
        public int? CrashAt { get; set; }

        /// <summary>쓰기가 이 번째(1 부터)부터 디스크가 찬 것처럼 앞 절반만 쓰고 <see cref="System.IO.IOException"/> 을 던진다. null 이면 실패하지 않는다.</summary>
        public int? FullFromWrite { get; set; }

        private int _writes;

        public int Operations => _operations;

        public byte[] Read(string name) => Files.TryGetValue(name, out var bytes) ? bytes.ToArray() : null;

        public void WriteDurably(string name, byte[] bytes)
        {
            if (Tick())
            {
                Files[name] = bytes.Take(bytes.Length / 2).ToArray();
                throw new Crash();
            }

            if (++_writes >= FullFromWrite)
            {
                Files[name] = bytes.Take(bytes.Length / 2).ToArray();
                throw new System.IO.IOException("disk full");
            }

            Files[name] = bytes.ToArray();
        }

        public void Move(string from, string to)
        {
            if (Tick()) throw new Crash();
            if (!Files.ContainsKey(from)) throw new InvalidOperationException(from + " is missing");
            if (Files.ContainsKey(to)) throw new InvalidOperationException(to + " exists");
            Files[to] = Files[from];
            Files.Remove(from);
        }

        public void Delete(string name)
        {
            if (Tick()) throw new Crash();
            Files.Remove(name);
        }

        public bool Exists(string name) => Files.ContainsKey(name);

        public string Text(string name) => Encoding.UTF8.GetString(Files[name]);

        private bool Tick() => ++_operations == CrashAt;
    }

    internal sealed class Crash : Exception { }

    internal static class SaveTestKit
    {
        /// <summary>캐릭터 둘, 펫 셋(둘 장착), 설정을 바꾼 런 밖 상태.</summary>
        public static SaveData Meta() => SaveData.Empty
            .WithSettings(new GameSettings(3, true))
            .WithCharacters(new CharacterCollection(new Dictionary<string, int> { ["char_knight"] = 4, ["char_elf"] = 1 }, "char_knight"))
            .WithPets(new PetCollection(new[] { new OwnedPet("pet_freya", 2, 1), new OwnedPet("pet_moss", 1, 0), new OwnedPet("pet_pebble", 1, 0) },
                new[] { "pet_moss", null, "pet_freya" }));

        public static string Json(SaveData data) => Encoding.UTF8.GetString(SaveFormat.Current.Write(data));

        /// <summary>판 하나를 자동전투로 끝까지 싸운다. 결과, 남은 HP, 전투 로그다.</summary>
        public static (Result Result, int Hp, string Log) Fight(BattleSetup setup)
        {
            setup.AutoBattle = true;
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }
            return (battle.State.Result, battle.State.Units[0].CurrentHp, BattleLogText.Write(battle.State));
        }

        /// <summary>
        /// 런을 한 차례 나아가게 하고 한 일을 한 줄로 적는다. 전투는 자동전투로 싸우고, 3택은 가지지 않은 능동 스킬을 먼저(교체 차례가 나오게),
        /// 없으면 첫 자리를 고른다. 교체는 첫 런 칸을 버린다. 상태만 보고 고르므로 이은 런도 같은 것을 고른다.
        /// </summary>
        public static string Step(RunSession run)
        {
            switch (run.Phase)
            {
                case RunPhase.Battle:
                {
                    var index = run.State.BattleIndex;
                    var (result, hp, log) = Fight(run.PrepareBattle());
                    run.FinishBattle(result, hp);
                    return "battle " + index + " " + result + " hp=" + hp + " events=" + log.Split('\n').Length + "\n" + log;
                }
                case RunPhase.Offer:
                {
                    var ids = run.Offer.AugmentIds;
                    var slot = Enumerable.Range(0, ids.Count).FirstOrDefault(i =>
                        run.Data.Catalog[ids[i]].Kind == AugmentKind.ActiveSkill && run.Owned.All(card => card.AugmentId != ids[i]));
                    run.Submit(RunChoice.Pick(slot));
                    return "offer " + string.Join(",", ids) + " pick " + slot;
                }
                case RunPhase.Replace:
                {
                    var choice = run.Choices().First(c => c.Kind == RunChoiceKind.Replace);
                    run.Submit(choice);
                    return "replace " + choice;
                }
                default:
                    throw new InvalidOperationException("the run is over");
            }
        }

        /// <summary>런의 지금 모습. 상태를 저장 형식으로 적은 것이라 칸 하나만 달라도 다르다.</summary>
        public static string Snapshot(RunSession run) => Json(SaveData.Empty.WithRun(SavedRun.Of(run)));
    }
}
