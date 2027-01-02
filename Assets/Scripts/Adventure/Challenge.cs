using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>도전 단계의 조건 종류(기획서 11 규칙 9 의 표).</summary>
    public enum ChallengeConditionKind
    {
        /// <summary>모든 적의 Atk 에 Value% 를 더 곱한다.</summary>
        EnemyAtkPercent,
        /// <summary>모든 적의 Hp 에 Value% 를 더 곱한다.</summary>
        EnemyHpPercent,
        /// <summary>전투를 이긴 뒤의 회복(스테이지 마지막 방 포함)이 Value% 가 된다. 50 이면 절반이다.</summary>
        WinHealPercent,
        /// <summary>첫 스테이지의 엘리트도 특성을 가진다(12 규칙 7-2). 값이 없다.</summary>
        FirstStageEliteTraits,
        /// <summary>보스가 처음부터 패턴의 두 번째 단계 행동 순서로 싸운다(12 규칙 4). 값이 없다.</summary>
        BossFromSecondPhase
    }

    /// <summary>도전 단계 하나가 더하는 조건 하나. 값이 없는 종류는 Value 가 0 이다.</summary>
    public sealed class ChallengeCondition
    {
        public ChallengeCondition(ChallengeConditionKind kind, int value)
        {
            if (!Enum.IsDefined(typeof(ChallengeConditionKind), kind)) throw new ArgumentException("challenge condition kind is unknown");
            if (HasValue(kind))
            {
                if (kind == ChallengeConditionKind.WinHealPercent ? value < 0 || value > 100 : value < 1) throw new ArgumentException(kind + ": value is out of range");
            }
            else if (value != 0) throw new ArgumentException(kind + " has no value");

            Kind = kind;
            Value = value;
        }

        public ChallengeConditionKind Kind { get; }
        public int Value { get; }

        /// <summary>값을 받는 종류인가.</summary>
        public static bool HasValue(ChallengeConditionKind kind) =>
            kind == ChallengeConditionKind.EnemyAtkPercent || kind == ChallengeConditionKind.EnemyHpPercent || kind == ChallengeConditionKind.WinHealPercent;

        /// <summary>화면에 보이는 한 줄. 숫자는 데이터의 것이다.</summary>
        public string Text
        {
            get
            {
                switch (Kind)
                {
                    case ChallengeConditionKind.EnemyAtkPercent: return $"적 Atk +{Value}%";
                    case ChallengeConditionKind.EnemyHpPercent: return $"적 Hp +{Value}%";
                    case ChallengeConditionKind.WinHealPercent: return Value == 50 ? "전투와 스테이지 뒤의 회복이 절반" : $"전투와 스테이지 뒤의 회복이 {Value}%";
                    case ChallengeConditionKind.FirstStageEliteTraits: return "첫 스테이지의 엘리트도 특성을 가진다";
                    default: return "보스가 처음부터 두 번째 단계의 행동 순서로 싸운다";
                }
            }
        }

        public override string ToString() => Text;
    }

    /// <summary>
    /// 한 도전 단계에서 쌓인 조건 모두(11 규칙 9-2). 0 단계는 조건이 없다.
    /// 같은 종류가 여러 단계에 있으면 적의 비율은 더하고, 회복 비율은 곱하고(50% 두 번이면 25%), 켜는 조건은 한 번이라도 있으면 켠다.
    /// </summary>
    public sealed class ChallengeRules
    {
        internal ChallengeRules(int level, IEnumerable<ChallengeCondition> conditions)
        {
            Level = level;
            Conditions = Array.AsReadOnly(conditions.ToArray());
            var atk = 0;
            var hp = 0;
            var heal = new List<int>();
            foreach (var condition in Conditions)
            {
                switch (condition.Kind)
                {
                    case ChallengeConditionKind.EnemyAtkPercent: atk += condition.Value; break;
                    case ChallengeConditionKind.EnemyHpPercent: hp += condition.Value; break;
                    case ChallengeConditionKind.WinHealPercent: heal.Add(condition.Value); break;
                    case ChallengeConditionKind.FirstStageEliteTraits: FirstStageEliteTraits = true; break;
                    case ChallengeConditionKind.BossFromSecondPhase: BossFromSecondPhase = true; break;
                }
            }

            WinHealCuts = heal.AsReadOnly();
            Enemies = atk == 0 && hp == 0 && !BossFromSecondPhase ? null : new EnemyTuning(hp, atk, BossFromSecondPhase);
        }

        /// <summary>단계(0 이 보통).</summary>
        public int Level { get; }
        /// <summary>1 단계부터 이 단계까지의 조건. 단계 순서다.</summary>
        public IReadOnlyList<ChallengeCondition> Conditions { get; }
        /// <summary>전투를 이긴 뒤의 회복(스테이지 마지막 방 포함)에 차례로 곱하는 비율(%)들. 조건이 없으면 비어 있다.</summary>
        public IReadOnlyList<int> WinHealCuts { get; }
        public bool FirstStageEliteTraits { get; }
        public bool BossFromSecondPhase { get; }
        /// <summary>적에게 얹는 조정. 적을 바꾸는 조건이 없으면 null 이다.</summary>
        public EnemyTuning Enemies { get; }

        /// <summary>
        /// 이긴 뒤 최대 HP 에서 회복하는 양. 챕터의 회복 비율(winPercent 나 stageEndPercent)에 <see cref="WinHealCuts"/> 를 모두 곱해 한 번에 나누고 버린다(75% 와 50% 는 37.5%).
        /// 조건이 없으면 maxHp × chapterPercent / 100 과 같다.
        /// </summary>
        public long WinHeal(int maxHp, int chapterPercent)
        {
            var amount = (decimal)maxHp * chapterPercent / 100;
            foreach (var cut in WinHealCuts) amount = amount * cut / 100;
            return (long)decimal.Floor(amount);
        }
    }

    /// <summary>
    /// 도전 단계 정의(기획서 11 규칙 9, challenges.json). 1 단계부터 차례로 있고, 단계마다 그 단계가 더하는 조건이 있다. 0 단계(보통)는 파일에 없다.
    /// 어느 챕터든 같은 단계표를 쓴다. 단계가 열리는 것은 런 밖 기록(깬 단계)이 정한다.
    /// </summary>
    public sealed class ChallengeBook
    {
        private readonly ChallengeRules[] _rules;

        public ChallengeBook(IEnumerable<IEnumerable<ChallengeCondition>> levels)
        {
            var given = (levels ?? throw new ArgumentException("levels is null")).Select(level => (level ?? throw new ArgumentException("a challenge level is null")).ToArray()).ToArray();
            if (given.Length == 0) throw new ArgumentException("challenges needs 1 or more levels");
            if (given.Any(level => level.Length == 0 || level.Contains(null))) throw new ArgumentException("a challenge level needs 1 or more conditions and no null value");
            Added = Array.AsReadOnly(given.Select(level => (IReadOnlyList<ChallengeCondition>)Array.AsReadOnly(level)).ToArray());
            _rules = Enumerable.Range(0, given.Length + 1).Select(level => new ChallengeRules(level, given.Take(level).SelectMany(added => added))).ToArray();
        }

        /// <summary>가장 높은 단계.</summary>
        public int MaxLevel => Added.Count;

        /// <summary>단계마다 그 단계가 더하는 조건. i 번째가 i + 1 단계다.</summary>
        public IReadOnlyList<IReadOnlyList<ChallengeCondition>> Added { get; }

        /// <summary>그 단계에서 쌓인 조건. 0 ~ <see cref="MaxLevel"/> 밖이면 ArgumentException 이다.</summary>
        public ChallengeRules At(int level) =>
            level >= 0 && level <= MaxLevel ? _rules[level] : throw new ArgumentException("challenge " + level + " is outside 0.." + MaxLevel);

        /// <summary>
        /// 고를 수 있는 가장 높은 단계(11 규칙 9-1). 챕터를 깬 적이 없으면(null) 0 이고, 깬 가장 높은 단계의 다음 단계까지 열린다. <see cref="MaxLevel"/> 를 넘지 않는다.
        /// </summary>
        public int OpenUpTo(int? cleared)
        {
            if (cleared < 0) throw new ArgumentException("cleared is negative");
            return cleared == null ? 0 : Math.Min(MaxLevel, cleared.Value + 1);
        }

        /// <summary>challenges.json 을 읽는다. 모르는 키와 빠진 키를 거절한다.</summary>
        public static ChallengeBook Read(byte[] json)
        {
            var root = RunJson.Parse(json);
            RunJson.Keys(root, "challenges", "levels");
            var levels = RunJson.Items(root, "levels").Select((level, i) =>
            {
                var what = "challenges.levels[" + i + "]";
                RunJson.Keys(level, what, "level", "conditions");
                if (RunJson.Whole(level, "level") != i + 1) throw new ArgumentException(what + ": level must be " + (i + 1) + "; levels go up one by one from 1");
                return RunJson.Items(level, "conditions").Select((condition, j) =>
                {
                    var at = what + ".conditions[" + j + "]";
                    RunJson.Keys(condition, at, "kind", "value");
                    var kind = RunJson.Named<ChallengeConditionKind>(at + ".kind", RunJson.Text(condition, "kind"));
                    if (ChallengeCondition.HasValue(kind)) return new ChallengeCondition(kind, RunJson.Whole(condition, "value"));
                    if (condition.Element("value") != null) throw new ArgumentException(at + ": " + kind + " has no value");
                    return new ChallengeCondition(kind, 0);
                }).ToList();
            }).ToList();
            return new ChallengeBook(levels);
        }
    }
}
