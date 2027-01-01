using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>임시 규칙에 호출 기록과 바꿔 넣을 자리를 더한다.</summary>
    internal sealed class ScriptedRules : IBattleRules
    {
        private readonly TemporaryBattleRules _base = new TemporaryBattleRules();
        private readonly List<string> _log;

        public ScriptedRules(List<string> log)
        {
            _log = log;
        }

        public Action<BattleSimulation, BattleUnit> OnFilterTargets;
        /// <summary>주면 후보 대신 이 결과를 돌려준다.</summary>
        public Func<IReadOnlyList<BattleUnit>, IReadOnlyList<BattleUnit>> Filter;
        /// <summary>주면 패턴이 있다고 답한다. 돌려준 null 은 일반 공격이다.</summary>
        public Func<BattleUnit, SkillInstance> Pattern;

        public bool TryGetPattern(BattleSimulation battle, BattleUnit unit, out SkillInstance skill)
        {
            _log.Add("TryGetPattern " + unit.UnitId);
            skill = Pattern?.Invoke(unit);
            return Pattern != null;
        }

        public IReadOnlyList<BattleUnit> FilterTargets(BattleSimulation battle, BattleUnit actor,
            IReadOnlyList<BattleUnit> candidates)
        {
            _log.Add("FilterTargets " + actor.UnitId);
            OnFilterTargets?.Invoke(battle, actor);
            return Filter != null ? Filter(candidates) : _base.FilterTargets(battle, actor, candidates);
        }
    }

    /// <summary>에너지 스탯 셋과 초기 에너지.</summary>
    internal sealed class EnergySetup
    {
        public readonly int Max;
        public readonly int Initial;
        public readonly int GainPerTurn;
        public readonly int GainPerBasic;

        public EnergySetup(int max, int initial, int gainPerTurn, int gainPerBasic)
        {
            Max = max;
            Initial = initial;
            GainPerTurn = gainPerTurn;
            GainPerBasic = gainPerBasic;
        }
    }

    /// <summary>전투 하나와, 트리거·규칙 자리가 불린 순서.</summary>
    internal sealed class BattleTestKit
    {
        public readonly List<string> Log = new List<string>();
        public readonly ScriptedRules Rules;
        public readonly BattleSimulation Battle;
        private int _steps;

        public BattleTestKit(BattleSetup setup)
        {
            Rules = new ScriptedRules(Log);
            Battle = new BattleSimulation(setup, Rules);
            foreach (TriggerType trigger in Enum.GetValues(typeof(TriggerType)))
            {
                // 피해마다 불려 턴의 순서를 가린다. 보는 테스트가 따로 등록한다.
                if (trigger == TriggerType.HitTaken) continue;
                Battle.Subscribe(trigger, (type, unit, source) =>
                    Log.Add(unit == null ? type.ToString() : type + " " + unit.UnitId));
            }
        }

        public BattleUnit Unit(int unitId) => Battle.State.Units[unitId];

        public void Kill(int unitId) => DealPiercing(unitId, 99999, 0);

        /// <summary>쉴드와 스탯에 상관없이 HP 를 amount 만큼 깎는다.</summary>
        public DamageResult DealPiercing(int targetId, int amount, int attackerId)
        {
            return Battle.DealDamage(new DamageRequest(Unit(attackerId), Unit(targetId), DamageKind.True) { FlatDamage = amount, PiercesShield = true });
        }

        public void On(TriggerType trigger, int unitId, Action action)
        {
            Battle.Subscribe(trigger, (type, unit, source) =>
            {
                if (unit.UnitId == unitId) action();
            });
        }

        /// <summary>끝나지 않는 전투가 테스트를 멈춰 세우지 않게 부른 횟수를 막는다.</summary>
        public StepResult Step(int count = 1)
        {
            var result = StepResult.Advanced;
            for (var i = 0; i < count; i++)
            {
                Assert.Less(_steps++, 10000, "the battle does not end");
                result = Battle.Step();
            }

            return result;
        }

        public EventType[] EventTypes() => Battle.State.Events.Select(e => e.Type).ToArray();

        /// <summary>그 종류의 로그 줄에서 번호를 뺀 것. 주지 않으면 모든 이벤트다.</summary>
        public string[] Lines(params EventType[] types)
        {
            return BattleLogText.Write(Battle.State).Split('\n').Reverse().Skip(1).Take(Battle.State.Events.Count).Reverse()
                .Select(line => line.Substring(line.IndexOf(' ') + 1))
                .Where(line => types.Length == 0 || types.Any(type => line.StartsWith(type + " ", StringComparison.Ordinal)))
                .ToArray();
        }

        /// <summary>패시브가 발동한 순서대로 "유닛 스킬" 을.</summary>
        public string[] Fired()
        {
            return Battle.State.Events.Where(e => e.Type == EventType.PassiveTriggered)
                .Select(e => e.ActorId + " " + Unit(e.ActorId.Value).Skills.Single(skill => skill.InstanceId == ((PassiveTriggeredPayload)e.Payload).SkillInstanceId).Def.Id)
                .ToArray();
        }

        /// <summary>순서 기록에서 그 줄이 나온 횟수.</summary>
        public int Count(string entry) => Log.Count(line => line == entry);

        /// <summary>유닛이 고른 행동을 순서대로.</summary>
        public ActionChosenPayload[] Choices(int unitId)
        {
            return Battle.State.Events
                .Where(e => e.ActorId == unitId)
                .Select(e => e.Payload)
                .OfType<ActionChosenPayload>()
                .ToArray();
        }

        public ActionChosenPayload[] PlayerChoices() => Choices(0);

        public int PlayerChoices(Chooser chooser) => PlayerChoices().Count(choice => choice.ChosenBy == chooser);

        /// <summary>남은 TargetsResolved 를 순서대로.</summary>
        public TargetsResolvedPayload[] Resolved()
        {
            return Battle.State.Events.Select(e => e.Payload).OfType<TargetsResolvedPayload>().ToArray();
        }

        /// <summary>energy 를 주지 않으면 상한과 충전이 0 이라 에너지가 바뀌지 않는다.</summary>
        public static UnitSetup Player(int hp = 1000, int atk = 1, int spd = 10, EnergySetup energy = null, params SkillDef[] skills)
        {
            return new UnitSetup
            {
                SourceId = "player",
                BaseStats = Stats(hp, atk, spd, energy),
                InitialEnergy = energy?.Initial ?? 0,
                Skills = Own(SkillSource.Run, skills)
            };
        }

        public static UnitSetup Enemy(int slot, int hp = 1000, int atk = 1, int spd = 5,
            UnitType unitType = UnitType.Normal, EnergySetup energy = null, params SkillDef[] skills)
        {
            return new UnitSetup
            {
                SourceId = "mon_slime_01",
                UnitType = unitType,
                SlotIndex = slot,
                BaseStats = Stats(hp, atk, spd, energy),
                InitialEnergy = energy?.Initial,
                Skills = Own(SkillSource.Monster, skills)
            };
        }

        /// <summary>전투가 시작될 때 쉴드를 받게 한다. 확률을 굴려 난수를 하나 쓴다. 0 이면 아무것도 하지 않는다.</summary>
        public static void GiveShield(UnitSetup unit, int shield)
        {
            if (shield == 0) return;

            var hp = unit.BaseStats[StatType.Hp].Whole;
            Assert.AreEqual(0, shield * 1000 % hp, "the shield is not a tenth of a percent of the hp");
            var effect = new ShieldEffect(maxHpPercent: Tenths(shield * 1000 / hp));
            var source = unit.UnitType == UnitType.Player ? SkillSource.Talent : SkillSource.Monster;
            unit.Skills.Add(new SkillSetup(Passive("start_shield", SkillTrigger.OnBattleStart, TargetType.Self, effect), source));
        }

        /// <summary>전투 내내 행동하지 못하게 한다. 전투 시작에 난수를 둘 쓴다.</summary>
        public static UnitSetup Stunned(UnitSetup unit)
        {
            var stun = new StatusDef("stun", StatusCategory.Control, true, RefreshMode.Ignore, controlType: ControlType.Skip);
            var source = unit.UnitType == UnitType.Player ? SkillSource.Character : SkillSource.Monster;
            unit.Skills.Add(new SkillSetup(Passive("stunned", SkillTrigger.OnBattleStart, TargetType.Self, new ApplyStatusEffect(stun)), source));
            return unit;
        }

        public static StatusDef Burn => BattleDataFile.Statuses["status_burn"];
        public static StatusDef Poison => BattleDataFile.Statuses["status_poison"];
        public static StatusDef Stun => BattleDataFile.Statuses["status_stun"];

        /// <summary>한 출처에서 얻은 스킬들.</summary>
        public static List<SkillSetup> Own(SkillSource source, params SkillDef[] skills) => skills.Select(skill => new SkillSetup(skill, source)).ToList();

        /// <summary>
        /// 적지 않은 스탯은 보정이 없는 값이다. changes 는 그 위에 덮어쓴다.
        /// Def 1 의 방어 층(100/101)을 DmgDealt 1 의 층(101/100)이 정확히 되돌려 피해가 공격력 × 계수다.
        /// </summary>
        public static StatBlock Stats(int hp = 1000, int atk = 100, int spd = 10, EnergySetup energy = null,
            params (StatType Stat, StatNumber Value)[] changes)
        {
            var values = new Dictionary<StatType, StatNumber>
            {
                { StatType.Hp, hp },
                { StatType.Atk, atk },
                { StatType.Def, 1 },
                { StatType.Spd, spd },
                { StatType.CritDmg, 150 },
                { StatType.Accuracy, 100 },
                { StatType.DmgDealt, 1 },
                { StatType.EnergyMax, energy?.Max ?? 0 },
                { StatType.EnergyGainPerTurn, energy?.GainPerTurn ?? 0 },
                { StatType.EnergyGainPerBasic, energy?.GainPerBasic ?? 0 }
            };
            foreach (var change in changes) values[change.Stat] = change.Value;
            return new StatBlock(stat => values.TryGetValue(stat, out var value) ? value : 0);
        }

        /// <summary>battle-config.json 의 상한과 하한. changes 는 그 위에 덮어쓴다.</summary>
        public static StatLimits Limits(params (StatType Stat, StatRange Range)[] changes)
        {
            return new StatLimits(stat => changes.Where(change => change.Stat == stat).Select(change => change.Range).DefaultIfEmpty(BattleDataFile.Limit(stat)).First());
        }

        /// <summary>소수는 0.1 단위로 준다. 12.5 는 Tenths(125).</summary>
        public static StatNumber Tenths(long tenths) => StatNumber.FromTenths(tenths);

        public static StatModifier Flat(StatType stat, StatNumber value, StatSourceKind source = StatSourceKind.Buff)
        {
            return new StatModifier(stat, ModifierKind.Flat, value, new StatSource(source, 0));
        }

        public static StatModifier Percent(StatType stat, StatNumber value)
        {
            return new StatModifier(stat, ModifierKind.Percent, value, new StatSource(StatSourceKind.Buff, 0));
        }

        /// <summary>"12.5" 를 스탯 값으로.</summary>
        public static StatNumber Number(string text)
        {
            var parts = text.Split('.');
            var tenths = Whole(parts[0]) * 10L;
            if (parts.Length == 1) return Tenths(tenths);

            Assert.AreEqual(1, parts[1].Length, text);
            return Tenths(text.StartsWith("-") ? tenths - Whole(parts[1]) : tenths + Whole(parts[1]));
        }

        /// <summary>지역 설정과 상관없이 읽는 정수.</summary>
        public static int Whole(string text) => int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        /// <summary>"+30 Equipment:1, -10% Buff" 를 한 스탯의 보정들로. 출처 번호를 적지 않으면 0 이다.</summary>
        public static StatModifier[] Modifiers(StatType stat, string text)
        {
            return text.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Select(part =>
            {
                var words = part.Split(' ');
                var from = words[1].Split(':');
                var source = new StatSource((StatSourceKind)Enum.Parse(typeof(StatSourceKind), from[0]), from.Length == 1 ? 0 : Whole(from[1]));
                var kind = words[0].EndsWith("%") ? ModifierKind.Percent : ModifierKind.Flat;
                return new StatModifier(stat, kind, Number(words[0].TrimEnd('%')), source);
            }).ToArray();
        }

        /// <summary>효과 하나인 능동 스킬. Self 는 회복, 나머지는 피해다.</summary>
        public static SkillDef Skill(int cost, TargetType targetType = TargetType.SingleEnemy, int coefPercent = 100, string id = "skill", int hits = 1)
        {
            var effect = targetType == TargetType.Self ? (EffectDef)new HealEffect(coefPercent) : new DamageEffect(coefPercent, hits);
            return Active(cost, targetType, id, effect);
        }

        public static SkillDef Active(int cost, TargetType targetType, string id, params EffectDef[] effects)
        {
            return new SkillDef(id, SkillTrigger.OnSelect, targetType, effects, cost);
        }

        public static SkillDef Passive(SkillTrigger trigger, TargetType targetType, params EffectDef[] effects) => Passive("passive", trigger, targetType, effects);

        /// <summary>OnEveryNRounds 는 매 라운드, OnHpBelow 는 50% 다.</summary>
        public static SkillDef Passive(string id, SkillTrigger trigger, TargetType targetType, params EffectDef[] effects)
        {
            var param = trigger == SkillTrigger.OnEveryNRounds ? 1 : trigger == SkillTrigger.OnHpBelow ? 50 : (int?)null;
            return new SkillDef(id, trigger, targetType, effects, triggerParam: param);
        }

        public static BattleSetup Setup(UnitSetup player, params UnitSetup[] enemies)
        {
            return new BattleSetup
            {
                Seed = 1,
                Player = player,
                Enemies = enemies.ToList(),
                Config = Config(),
                AutoBattlePolicy = Policy(),
                AutoBattle = true
            };
        }

        /// <summary>편차가 없는 설정.</summary>
        public static BattleConfig Config()
        {
            return new BattleConfig { MaxEnemies = 5, MaxRounds = 50, SpeedOptions = new[] { 1, 2, 3 }, StatLimits = Limits(), Damage = Damage(0) };
        }

        /// <summary>K 가 100 인 피해 설정.</summary>
        public static DamageConfig Damage(StatNumber variancePercent, int minDamage = 1) => new DamageConfig(100, minDamage, variancePercent);

        /// <summary>기본은 바로 쓰기이고 회복을 앞세우지 않는다. 전투 규칙 시험이 에너지를 모으는 규칙에 묶이지 않게 한다.</summary>
        public static AutoBattlePolicy Policy(SkillPriority priority = SkillPriority.HighestCost, EnergyUse energyUse = EnergyUse.Immediate, bool healFirst = false)
        {
            return new AutoBattlePolicy(priority, 50, 3, energyUse, healFirst);
        }

        /// <summary>플레이어 1명과 슬라임 3마리. 편차는 데이터 파일과 같은 5 다.</summary>
        public static BattleSetup Sample(int seed)
        {
            var setup = Setup(Player(atk: 100),
                Enemy(0, hp: 300, atk: 40, spd: 8),
                Enemy(1, hp: 300, atk: 40, spd: 8),
                Enemy(2, hp: 300, atk: 40, spd: 8));
            setup.Seed = seed;
            setup.Config.Damage = Damage(5);
            return setup;
        }

        /// <summary>플레이어의 공격이 언제나 빗나간다.</summary>
        public static BattleSetup WithZeroAccuracy(BattleSetup setup)
        {
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.Accuracy, 0));
            return setup;
        }

        public static StatBlock Changed(StatBlock stats, params (StatType Stat, StatNumber Value)[] changes)
        {
            return new StatBlock(stat => changes.Where(change => change.Stat == stat).Select(change => change.Value).DefaultIfEmpty(stats[stat]).First());
        }

        public static BattleSetup SampleBattle() => BattleDataFile.Battle("sample-battle.json");

        public static BattleSetup BossBattle() => BattleDataFile.Battle("boss-battle.json");

        public static BattleSetup TargetBattle() => BattleDataFile.Battle("target-battle.json");

        public static BattleSetup StatBattle() => BattleDataFile.Battle("stat-battle.json");

        public static BattleSetup DamageBattle() => BattleDataFile.Battle("damage-battle.json");

        public static BattleSetup StatusBattle() => BattleDataFile.Battle("status-battle.json");

        public static BattleSetup SkillBattle() => BattleDataFile.Battle("skill-battle.json");

        /// <summary>플레이어 턴마다 actions 를 하나씩 넣고(null 은 일반 공격), 다 쓰면 자동전투를 켠다.</summary>
        public static BattleTestKit PlayManual(BattleSetup setup, params int?[] actions)
        {
            return PlayTaps(setup, actions.Select(skill => (Array.Empty<int>(), skill)).ToArray());
        }

        /// <summary>PlayManual 과 같되 행동마다 먼저 Taps 를 차례로 탭한다.</summary>
        public static BattleTestKit PlayTaps(BattleSetup setup, params (int[] Taps, int? Skill)[] actions)
        {
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            var used = 0;
            StepResult result;
            while ((result = kit.Step()) != StepResult.Ended)
            {
                if (result != StepResult.WaitingForInput) continue;
                if (used == actions.Length)
                {
                    kit.Battle.SetAutoBattle(true);
                    continue;
                }

                var (taps, skill) = actions[used++];
                foreach (var unitId in taps) Assert.IsTrue(kit.Battle.SetFocus(unitId));
                Assert.IsTrue(kit.Battle.SubmitAction(skill == null ? ActionType.BasicAttack : ActionType.Skill, skill));
            }

            Assert.AreEqual(actions.Length, used);
            return kit;
        }

        /// <summary>플레이어가 첫 턴에 0 번 스킬을 쓴다. 패시브는 능동과 같은 출처로 뒤에 둔다.</summary>
        public static BattleTestKit UseFirstSkill(BattleSetup setup, Action<BattleTestKit> subscribe = null)
        {
            var kit = Waiting(setup, subscribe);
            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.Skill, 0));
            kit.Step();
            return kit;
        }

        /// <summary>난수를 used 번 쓴 뒤 처음 나오는 값.</summary>
        public static int RollAfter(int seed, int used, int max = 1000000)
        {
            var random = new BattleRandom(seed);
            for (var i = 0; i < used; i++) random.Next();
            return random.Range(0, max);
        }

        /// <summary>난수를 used 번 쓴 뒤의 0~99 가 roll 인 가장 작은 시드.</summary>
        public static int SeedRolling(int roll, int used = 0) => Enumerable.Range(1, 100000).First(seed => RollAfter(seed, used, 99) == roll);

        /// <summary>수동 전투를 첫 입력 대기까지 돌린다.</summary>
        public static BattleTestKit Waiting(BattleSetup setup, Action<BattleTestKit> subscribe = null)
        {
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            subscribe?.Invoke(kit);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            return kit;
        }

        /// <summary>내역 하나를 "최종 = 기본값 [고정치] [퍼센트] 잘렸는가" 로.</summary>
        public static string Text(StatBreakdown stat)
        {
            string Sources(IReadOnlyDictionary<StatSourceKind, StatNumber> sums) =>
                string.Join(",", sums.OrderBy(sum => sum.Key).Select(sum => sum.Key + ":" + sum.Value));

            return stat.Final + " = " + stat.Base + " [" + Sources(stat.FlatBySource) + "] [" + Sources(stat.PercentBySource) + "] " + stat.Clamped;
        }

        /// <summary>전투의 지금 모습. 두 번 찍어 바뀐 것이 없는지 본다.</summary>
        public string Snapshot()
        {
            var state = Battle.State;
            var units = state.Units.Select(unit => unit.CurrentHp + ":" + unit.Shield + ":" + unit.Energy + ":" + unit.IsAlive);
            return string.Join(" ", units) + " queue=" + string.Join(",", state.TurnQueue) + " index=" + state.TurnIndex +
                " round=" + state.Round + " phase=" + state.Phase + " auto=" + state.AutoBattle + " speed=" + state.Speed +
                " focus=" + state.Focus.UnitId + ":" + state.Focus.SetBy +
                " calls=" + Log.Count +
                " stats=" + string.Join(",", state.Units.SelectMany(unit => StatTypes.All.Select(stat => Text(unit.CurrentStats.Breakdown(stat))))) + "\n" + BattleLogText.Write(state);
        }

        /// <summary>예외를 던지고 전투는 그대로여야 한다.</summary>
        public static void AssertRejected<T>(BattleTestKit kit, Action call) where T : Exception
        {
            var before = kit.Snapshot();
            Assert.Throws<T>(() => call());
            Assert.AreEqual(before, kit.Snapshot());
        }

        /// <summary>1차 대상과 최종 대상, 바뀐 이유.</summary>
        public static void AssertResolved(TargetsResolvedPayload resolved, int[] requested, int[] final,
            bool fallback = false, bool filter = false)
        {
            CollectionAssert.AreEqual(requested, resolved.RequestedIds);
            CollectionAssert.AreEqual(final, resolved.ResolvedIds);
            Assert.AreEqual(fallback, resolved.FallbackApplied, "fallback");
            Assert.AreEqual(filter, resolved.FilterApplied, "filter");
        }

        /// <summary>전투를 만들 수 없고 오류가 field 를 가리킨다.</summary>
        public static void AssertRejected(BattleSetup setup, string field)
        {
            var exception = Assert.Throws<ArgumentException>(() => new BattleSimulation(setup, new TemporaryBattleRules()));
            StringAssert.Contains(field, exception.Message);
        }

        /// <summary>끝까지 마친 행동 턴 하나의 기록.</summary>
        public static string[] Turn(int id)
        {
            return new[]
            {
                "TurnStart " + id, "FilterTargets " + id, "BeforeAction " + id,
                "AfterAction " + id, "TurnEnd " + id
            };
        }

        /// <summary>"1,2,3" 을 수의 배열로. 배열 인자는 NUnit 판마다 테스트 이름이 다르게 찍혀 글로 받는다.</summary>
        public static int[] Numbers(string text) => text.Split(',').Select(int.Parse).ToArray();

        /// <summary>문자열과 문자열 배열을 순서대로 잇는다.</summary>
        public static string[] Sequence(params object[] parts)
        {
            return parts.SelectMany(part => part as string[] ?? new[] { (string)part }).ToArray();
        }
    }
}
