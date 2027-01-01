using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Run;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>저장소 동작 하나에 넣는 탈.</summary>
    internal enum Fault
    {
        /// <summary>앱이 꺼진다(<see cref="Crash"/>). 쓰기였으면 앞 절반만 남는다.</summary>
        Crash,
        /// <summary>디스크가 차거나 권한이 없어 <see cref="IOException"/>. 쓰기였으면 앞 절반만 남는다.</summary>
        Fail,
        /// <summary>쓰기가 앞 절반만 쓰고도 성공한 것처럼 돌아온다. 쓰기가 아닌 동작에는 아무 일도 없다.</summary>
        Torn,
        /// <summary>쓰기가 끝까지 쓰고 성공한 것처럼 돌아오지만 런의 HP 가 세 배(1000 → 3000)로 바뀌어 있다. 파일은 여전히 JSON 으로 읽힌다.</summary>
        Corrupt
    }

    /// <summary>메모리 저장소. 정한 번째 동작(읽기, 쓰기, 지우기, 이름 목록 모두 센다)에 탈을 넣는다.</summary>
    internal sealed class MemoryStorage : ISaveStorage
    {
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        private int _operations;

        /// <summary>이 번째(1 부터) 동작에 <see cref="FaultKind"/> 를 넣는다. null 이면 탈이 없다.</summary>
        public int? FaultAt { get; set; }
        public Fault FaultKind { get; set; }
        /// <summary>읽을 때마다 <see cref="IOException"/> 을 던지는 파일(권한 없음).</summary>
        public readonly HashSet<string> CannotRead = new HashSet<string>();
        /// <summary>켜면 모든 쓰기가 <see cref="IOException"/> 이다(디스크 가득, 읽기 전용 폴더). 파일은 바뀌지 않는다.</summary>
        public bool WritesFail { get; set; }
        /// <summary>켜면 모든 읽기가 <see cref="System.Security.SecurityException"/> 이다.</summary>
        public bool ReadsThrowSecurity { get; set; }
        /// <summary>켜면 모든 지우기가 <see cref="IOException"/> 이다.</summary>
        public bool DeletesFail { get; set; }

        public int Operations => _operations;

        public byte[] Read(string name)
        {
            var fault = Tick();
            if (fault == Fault.Crash) throw new Crash();
            if (ReadsThrowSecurity) throw new System.Security.SecurityException("no access to " + name);
            if (fault == Fault.Fail || CannotRead.Contains(name)) throw new IOException("cannot read " + name);
            return Files.TryGetValue(name, out var bytes) ? bytes.ToArray() : null;
        }

        public void WriteDurably(string name, byte[] bytes)
        {
            var fault = Tick();
            if (WritesFail) throw new IOException("disk full");
            var half = bytes.Take(bytes.Length / 2).ToArray();
            switch (fault)
            {
                case Fault.Crash:
                    Files[name] = half;
                    throw new Crash();
                case Fault.Fail:
                    Files[name] = half;
                    throw new IOException("disk full");
                case Fault.Torn:
                    Files[name] = half;
                    return;
                case Fault.Corrupt:
                    Files[name] = Encoding.UTF8.GetBytes(TripleHp(Encoding.UTF8.GetString(bytes)));
                    return;
                default:
                    Files[name] = bytes.ToArray();
                    return;
            }
        }

        public void Delete(string name)
        {
            var fault = Tick();
            if (fault == Fault.Crash) throw new Crash();
            if (fault == Fault.Fail || DeletesFail) throw new IOException("cannot delete " + name);
            Files.Remove(name);
        }

        public IReadOnlyList<string> Names()
        {
            var fault = Tick();
            if (fault == Fault.Crash) throw new Crash();
            if (fault == Fault.Fail) throw new IOException("cannot list");
            return Files.Keys.ToList();
        }

        public bool Exists(string name) => Files.ContainsKey(name);

        public string Text(string name) => Encoding.UTF8.GetString(Files[name]);

        /// <summary>파일 이름과 내용을 그대로 적은 것. 저장소가 바뀌었는지 견줄 때 쓴다.</summary>
        public string Dump() => string.Join("\n", Files.OrderBy(file => file.Key, StringComparer.Ordinal).Select(file => file.Key + "=" + Convert.ToBase64String(file.Value)));

        /// <summary>런의 HP 를 세 배로 바꾼 글. 런이 없으면 배속을 바꾼다.</summary>
        public static string TripleHp(string json)
        {
            var hp = new System.Text.RegularExpressions.Regex("\"hp\": ([0-9]+),");
            var match = hp.Match(json);
            if (match.Success) return hp.Replace(json, "\"hp\": " + (int.Parse(match.Groups[1].Value) * 3) + ",", 1);
            return new System.Text.RegularExpressions.Regex("\"speed\": ([0-9]+),").Replace(json, "\"speed\": 77,", 1);
        }

        private Fault? Tick() => ++_operations == FaultAt ? FaultKind : (Fault?)null;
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

        /// <summary>그 저장소를 시험 런 데이터로 읽고 한 번 저장한다. 성공해야 한다.</summary>
        public static SaveResult SaveOnce(ISaveStorage storage, SaveData data)
        {
            var result = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData).Save(data);
            NUnit.Framework.Assert.IsTrue(result.Succeeded, result.Problem);
            return result;
        }

        /// <summary>
        /// 손으로 고친 저장 글의 검사합을 다시 맞춘다. 고친 뒤에도 이 형식의 글 모양(두 칸 들여쓰기, 칸 순서)이어야 한다.
        /// 값이 규칙 밖인 런(HP -1 등)을 "런만 깨진 칸"으로 만들 때 쓴다.
        /// </summary>
        public static string Reseal(string json)
        {
            var field = new System.Text.RegularExpressions.Regex("\"checksum\": \"[0-9a-f]*\"");
            var blank = field.Replace(json, "\"checksum\": \"\"", 1);
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var hash = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(blank)).Select(b => b.ToString("x2")));
                return field.Replace(json, "\"checksum\": \"" + hash + "\"", 1);
            }
        }

        /// <summary>그 칸에 순번과 함께 바로 써 둔다. 시험의 처음 상태를 만들 때 쓴다.</summary>
        public static void Put(MemoryStorage storage, string slot, SaveData data, int seq) => storage.Files[slot] = SaveFormat.Current.Write(data, seq);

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
