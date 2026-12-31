using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>플레이어 턴 하나의 행동. Skill 이 null 이면 일반 공격이다.</summary>
    internal readonly struct Decision
    {
        private Decision(bool auto, SkillInstance skill)
        {
            Auto = auto;
            Skill = skill;
        }

        /// <summary>이 턴만 전투의 자동전투 정책에 맡긴다.</summary>
        public bool Auto { get; }
        public SkillInstance Skill { get; }

        public static Decision Basic => new Decision(false, null);
        public static Decision LeaveToAutoBattle => new Decision(true, null);
        public static Decision Use(SkillInstance skill) => new Decision(false, skill ?? throw new ArgumentNullException(nameof(skill)));
    }

    /// <summary>
    /// 플레이 방식. 전투가 공개한 상태만 읽고 행동을 고른다. 전투의 난수는 읽지도 뽑지도 않는다.
    /// 스킬은 id 가 아니라 코스트와 사용 가능 여부로만 본다.
    /// </summary>
    internal abstract class PlayStyle
    {
        public abstract string Name { get; }

        /// <summary>false 면 전투를 자동전투로 두고 묻지 않는다.</summary>
        public virtual bool Manual => true;

        /// <summary>판 하나를 시작할 때 부른다. 방식이 쓰는 난수는 전투 시드에서 따로 만든다.</summary>
        public virtual void Begin(int battleSeed) { }

        public abstract Decision Decide(BattleUnit player, BattleState state);

        public static readonly IReadOnlyList<string> Names = new[] { "auto", "save", "random" };

        /// <summary>플레이 방식 이름 하나를 새 방식으로 만든다. 방식은 판마다 상태를 가지므로 스레드마다 새로 만든다.</summary>
        public static PlayStyle Create(string name)
        {
            switch (name)
            {
                case "auto": return new AutoStyle();
                case "save": return new SaveStyle();
                case "random": return new RandomStyle();
                case "search":
                    throw new ArgumentException("--policy search is not available: the battle has no public way to copy its state with a new random seed, " +
                        "so a search could only look ahead with the real future rolls");
                default: throw new ArgumentException("--policy is unknown: " + name + " (use " + string.Join(", ", Names) + ")");
            }
        }
    }

    /// <summary>지금 자동전투 그대로. 전투가 행동을 고른다.</summary>
    internal sealed class AutoStyle : PlayStyle
    {
        public override string Name => "auto";
        public override bool Manual => false;
        public override Decision Decide(BattleUnit player, BattleState state) => Decision.LeaveToAutoBattle;
    }

    /// <summary>
    /// 에너지를 모았다 쓰기. 지금 상한 안에서 낼 수 있는 가장 비싼 스킬의 코스트까지 일반 공격으로 모으고,
    /// 모이면 그 턴은 자동전투 정책이 고른다. 스킬이 없거나 상한 안의 스킬이 없으면 일반 공격만 한다.
    /// </summary>
    internal sealed class SaveStyle : PlayStyle
    {
        public override string Name => "save";

        public override Decision Decide(BattleUnit player, BattleState state)
        {
            var reachable = player.Skills.Where(skill => skill.Def.Cost <= player.MaxEnergy).ToList();
            if (reachable.Count == 0) return Decision.Basic;

            var target = reachable.Max(skill => skill.Def.Cost);
            return player.Energy >= target ? Decision.LeaveToAutoBattle : Decision.Basic;
        }
    }

    /// <summary>일반 공격과 지금 낼 수 있는 스킬 중 하나를 고르게 뽑는다. 난수는 전투 시드에서 따로 만든 수열이다.</summary>
    internal sealed class RandomStyle : PlayStyle
    {
        /// <summary>전투의 수열과 같은 시작점이 되지 않게 시드에 섞는 값.</summary>
        private const int Salt = 0x2545F491;
        private BattleRandom _random;

        public override string Name => "random";

        public override void Begin(int battleSeed) => _random = new BattleRandom(battleSeed ^ Salt);

        public override Decision Decide(BattleUnit player, BattleState state)
        {
            var usable = player.Skills.Where(player.CanUse).ToList();
            var pick = _random.Range(0, usable.Count);
            return pick == usable.Count ? Decision.Basic : Decision.Use(usable[pick]);
        }
    }
}
