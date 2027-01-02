using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>행동 패턴의 한 단계(기획서 12 규칙 4). 자기 HP 가 비율 이하가 되면 들어가 행동을 차례로 되풀이한다.</summary>
    public sealed class PatternPhase
    {
        /// <summary>행동 순서에서 일반 공격을 가리키는 말. 나머지는 그 유닛의 능동 스킬 id 다.</summary>
        public const string BasicAttack = "basic";

        public PatternPhase(int hpBelowPercent, IEnumerable<string> actions)
        {
            var given = actions?.ToArray() ?? throw new ArgumentException("pattern phase actions is null");
            if (given.Length == 0) throw new ArgumentException("pattern phase actions is empty");
            if (given.Any(string.IsNullOrEmpty)) throw new ArgumentException("pattern phase actions has an empty value");
            if (hpBelowPercent < 1 || hpBelowPercent > 100) throw new ArgumentException("pattern phase hpBelowPercent must be between 1 and 100");
            HpBelowPercent = hpBelowPercent;
            Actions = Array.AsReadOnly(given);
        }

        /// <summary>들어가는 HP 비율. 이 값 이하가 되면 들어간다. 첫 단계는 100 이다.</summary>
        public int HpBelowPercent { get; }
        public IReadOnlyList<string> Actions { get; }
    }

    /// <summary>
    /// 몬스터의 행동 패턴(기획서 12 PatternDef). 첫 단계는 전투 시작부터이고 뒤 단계일수록 들어가는 HP 비율이 낮다.
    /// 난수를 쓰지 않는다(12 규칙 4-8).
    /// </summary>
    public sealed class PatternDef
    {
        public PatternDef(string id, IEnumerable<PatternPhase> phases)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("pattern id is empty");
            var given = phases?.ToArray() ?? throw new ArgumentException("pattern " + id + ": phases is null");
            if (given.Length == 0 || given.Contains(null)) throw new ArgumentException("pattern " + id + ": phases is empty or has a null value");
            if (given[0].HpBelowPercent != 100) throw new ArgumentException("pattern " + id + ": the first phase must start at hpBelowPercent 100");
            for (var i = 1; i < given.Length; i++)
            {
                if (given[i].HpBelowPercent >= given[i - 1].HpBelowPercent)
                {
                    throw new ArgumentException("pattern " + id + ": hpBelowPercent must get lower phase by phase");
                }
            }

            Id = id;
            Phases = Array.AsReadOnly(given);
        }

        public string Id { get; }
        public IReadOnlyList<PatternPhase> Phases { get; }

        /// <summary>
        /// phase 번째 단계(0 부터)의 행동 순서로 전투를 시작하는 패턴. 그 단계가 첫 단계(HP 100% 부터)가 되고 앞 단계들은 없어지며, 뒤 단계는 그대로다.
        /// 단계가 그만큼 없으면 마지막 단계로 시작한다. 0 이면 이 패턴 그대로다. id 는 같다.
        /// </summary>
        public PatternDef StartingAt(int phase)
        {
            if (phase < 0) throw new ArgumentException("phase is negative");
            var from = Math.Min(phase, Phases.Count - 1);
            if (from == 0) return this;
            var first = new PatternPhase(100, Phases[from].Actions);
            return new PatternDef(Id, new[] { first }.Concat(Phases.Skip(from + 1)));
        }

        /// <summary>basic 이 아닌 행동의 스킬 id. 겹치지 않는다.</summary>
        public IEnumerable<string> SkillIds => Phases.SelectMany(phase => phase.Actions).Where(action => action != PatternPhase.BasicAttack).Distinct();

        /// <summary>행동 id 가 가리키는 스킬: id 가 같은 능동 스킬이다. 검사와 전투가 같은 판정을 쓴다.</summary>
        internal static bool Names(string action, SkillDef skill) => skill.Id == action && skill.Kind == SkillKind.Active;

        /// <summary>skills 에서 정확히 하나로 풀리지 않는 행동 id. 모두 풀리면 null 이다.</summary>
        internal string Unresolved(IEnumerable<SkillDef> skills)
        {
            var owned = skills.ToArray();
            return SkillIds.FirstOrDefault(action => owned.Count(skill => Names(action, skill)) != 1);
        }
    }

    /// <summary>전투 안에서 유닛 하나가 패턴의 어디에 있는가.</summary>
    internal sealed class PatternCursor
    {
        private readonly PatternDef _def;
        /// <summary>단계마다 행동 자리의 스킬. null 은 일반 공격이다.</summary>
        private readonly SkillInstance[][] _actions;

        public PatternCursor(PatternDef def, IReadOnlyList<SkillInstance> skills)
        {
            _def = def;
            _actions = def.Phases
                .Select(phase => phase.Actions.Select(action => action == PatternPhase.BasicAttack ? null : skills.Single(skill => PatternDef.Names(action, skill.Def))).ToArray())
                .ToArray();
        }

        public int Phase { get; private set; }
        public int Position { get; private set; }

        /// <summary>자기 턴이 시작될 때 부른다. 지금 HP 로 들어갈 수 있는 가장 뒤 단계로 가고, 단계가 바뀌면 첫 행동부터다(12 규칙 4-2 ~ 4-4).</summary>
        public void Update(int hp, int maxHp)
        {
            for (var phase = _def.Phases.Count - 1; phase > Phase; phase--)
            {
                if ((long)hp * 100 > (long)maxHp * _def.Phases[phase].HpBelowPercent) continue;
                Phase = phase;
                Position = 0;
                return;
            }
        }

        /// <summary>
        /// 이번 행동. null 이면 일반 공격이다. 스킬의 코스트를 낼 수 없으면 일반 공격을 하고 자리를 넘기지 않는다(12 규칙 4-5).
        /// 부르지 않은 턴(기절)에는 자리가 그대로다(4-6).
        /// </summary>
        public SkillInstance Next(BattleUnit unit)
        {
            var actions = _actions[Phase];
            var planned = actions[Position];
            if (planned != null && !unit.CanUse(planned)) return null;

            Position = (Position + 1) % actions.Length;
            return planned;
        }
    }
}
