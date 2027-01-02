using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    internal enum DecisionKind { Basic, Skill, LeaveToAutoBattle }

    /// <summary>플레이어 턴 하나의 행동. Skill 은 Kind 가 Skill 일 때만 있다.</summary>
    internal readonly struct Decision
    {
        private Decision(DecisionKind kind, SkillInstance skill)
        {
            Kind = kind;
            Skill = skill;
        }

        public DecisionKind Kind { get; }
        public SkillInstance Skill { get; }

        public static Decision Basic => new Decision(DecisionKind.Basic, null);
        /// <summary>이 턴만 전투의 자동전투 정책이 고른다.</summary>
        public static Decision LeaveToAutoBattle => new Decision(DecisionKind.LeaveToAutoBattle, null);
        public static Decision Use(SkillInstance skill) => new Decision(DecisionKind.Skill, skill ?? throw new ArgumentNullException(nameof(skill)));
    }

    /// <summary>
    /// 플레이 방식. 전투가 공개한 플레이어 상태만 읽고 행동을 고른다. 전투의 난수는 읽지도 뽑지도 않는다.
    /// 스킬은 id 가 아니라 코스트와 사용 가능 여부로만 본다.
    /// </summary>
    internal abstract class PlayStyle
    {
        /// <summary>false 면 전투를 자동전투로 두고 묻지 않는다.</summary>
        public virtual bool Manual => true;

        /// <summary>판 하나를 시작할 때 부른다. 방식이 쓰는 난수는 전투 시드에서 따로 만든다.</summary>
        public virtual void Begin(int battleSeed) { }

        public abstract Decision Decide(BattleUnit player);
    }

    /// <summary>
    /// 터미널에서 부르는 이름과 방식. 방식은 판마다 상태를 가지므로 스레드마다 새로 만든다.
    /// 자동전투 정책을 바꾸는 방식은 설정 파일의 정책에서 에너지 쓰는 때와 회복 먼저만 바꾼다. 규칙은 게임과 같은 AutoBattlePolicy 하나다.
    /// </summary>
    internal static class PlayStyles
    {
        private static readonly Dictionary<string, (Func<PlayStyle> Create, Func<AutoBattlePolicy, AutoBattlePolicy> Policy)> Registry =
            new Dictionary<string, (Func<PlayStyle>, Func<AutoBattlePolicy, AutoBattlePolicy>)>
            {
                ["auto"] = (() => new AutoStyle(), Unchanged),
                ["immediate"] = (() => new AutoStyle(), Immediate),
                ["highest"] = (() => new AutoStyle(), Highest),
                ["save"] = (() => new SaveStyle(), Immediate),
                ["random"] = (() => new RandomStyle(), Unchanged)
            };

        public static IReadOnlyList<string> Names { get; } = Registry.Keys.ToList();

        /// <summary>이름의 방식. 없는 이름이면 false 다.</summary>
        public static bool TryGet(string name, out PolicyChoice choice)
        {
            choice = Registry.TryGetValue(name, out var entry) ? new PolicyChoice(name, entry.Create, entry.Policy) : null;
            return choice != null;
        }

        private static AutoBattlePolicy Unchanged(AutoBattlePolicy policy) => policy;

        /// <summary>바로 쓰기. 낼 수 있는 스킬을 바로 쓰고 회복을 앞세우지 않는다. 몬스터가 쓰는 규칙과 같다.</summary>
        private static AutoBattlePolicy Immediate(AutoBattlePolicy policy) =>
            new AutoBattlePolicy(policy.SkillPriority, policy.HealThresholdPercent, policy.PreferAoeWhenEnemies, EnergyUse.Immediate, false);

        /// <summary>가장 비싼 스킬까지 모았다 쓰기. 회복 먼저와 나머지는 설정 파일 그대로다.</summary>
        private static AutoBattlePolicy Highest(AutoBattlePolicy policy) => WithEnergyUse(policy, EnergyUse.SaveForHighestCost);

        /// <summary>정책에서 에너지 쓰는 때만 바꾼다.</summary>
        internal static AutoBattlePolicy WithEnergyUse(AutoBattlePolicy policy, EnergyUse energyUse) =>
            new AutoBattlePolicy(policy.SkillPriority, policy.HealThresholdPercent, policy.PreferAoeWhenEnemies, energyUse, policy.HealFirst);
    }

    /// <summary>실험에 넣은 방식 하나. 이름은 결과에 쓰고, 판을 돌릴 때는 Create 로 새로 만든다. Policy 는 판의 자동전투 정책을 바꾼다.</summary>
    internal sealed class PolicyChoice
    {
        internal PolicyChoice(string name, Func<PlayStyle> create, Func<AutoBattlePolicy, AutoBattlePolicy> policy = null)
        {
            Name = name;
            Create = create;
            Policy = policy ?? (same => same);
        }

        public string Name { get; }
        public Func<PlayStyle> Create { get; }
        public Func<AutoBattlePolicy, AutoBattlePolicy> Policy { get; }
    }

    /// <summary>전투가 행동을 고른다. auto 는 설정 파일의 정책 그대로, immediate 는 바로 쓰기, highest 는 가장 비싼 스킬까지 모았다 쓰기다.</summary>
    internal sealed class AutoStyle : PlayStyle
    {
        public override bool Manual => false;
        public override Decision Decide(BattleUnit player) => Decision.LeaveToAutoBattle;
    }

    /// <summary>
    /// 에너지를 모았다 쓰기. 자동전투와 같은 목표(AutoBattlePolicy.SavingGoal)까지 일반 공격으로 모으고,
    /// 모이면 그 턴은 바로 쓰기 정책이 고른다. 목표가 없으면(상한 안의 능동 스킬이 없으면) 일반 공격만 한다.
    /// 자동전투의 모았다 쓰기를 정할 때 비교한 기준이라 회복을 앞세우지 않는다.
    /// </summary>
    internal sealed class SaveStyle : PlayStyle
    {
        public override Decision Decide(BattleUnit player)
        {
            var goal = AutoBattlePolicy.SavingGoal(player);
            if (goal == 0) return Decision.Basic;

            return player.Energy >= goal ? Decision.LeaveToAutoBattle : Decision.Basic;
        }
    }

    /// <summary>일반 공격과 지금 낼 수 있는 스킬 중 하나를 고르게 뽑는다. 난수는 전투 시드에서 따로 만든 수열이다.</summary>
    internal sealed class RandomStyle : PlayStyle
    {
        /// <summary>전투의 수열과 같은 시작점이 되지 않게 시드에 섞는 값.</summary>
        private const int Salt = 0x2545F491;
        private BattleRandom _random;

        public override void Begin(int battleSeed) => _random = new BattleRandom(battleSeed ^ Salt);

        public override Decision Decide(BattleUnit player)
        {
            var usable = player.Skills.Where(player.CanUse).ToList();
            var pick = _random.Range(0, usable.Count);
            return pick == usable.Count ? Decision.Basic : Decision.Use(usable[pick]);
        }
    }
}
