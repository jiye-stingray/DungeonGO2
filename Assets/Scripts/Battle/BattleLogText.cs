using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DungeonGO2.Battle
{
    /// <summary>전투를 글로 바꾼다. 머리(시드, 유닛과 보정이 있는 스탯, 스킬, 동반자) 뒤에 이벤트가 한 줄씩 온다.</summary>
    public static class BattleLogText
    {
        public static string Write(BattleState state)
        {
            var text = new StringBuilder();
            Line(text, $"battle seed={state.Seed} maxRounds={state.MaxRounds}");

            foreach (var unit in state.Units)
            {
                var stats = unit.StartStats.Final;
                Append(text, $"unit {unit.UnitId} {unit.Side} {unit.UnitType} {unit.SourceId} slot={unit.SlotIndex} hp={stats[StatType.Hp]} atk={stats[StatType.Atk]} spd={stats[StatType.Spd]}");

                if (unit.InitialEnergy.HasValue)
                {
                    Append(text, $" energy={unit.InitialEnergy.Value}/{stats[StatType.EnergyMax]} gainPerTurn={stats[StatType.EnergyGainPerTurn]} gainPerBasicAttack={stats[StatType.EnergyGainPerBasic]}");
                }

                if (unit.StartHp != stats[StatType.Hp].Whole) Append(text, $" startHp={unit.StartHp}");
                if (unit.ImmuneCategories.Length > 0) Append(text, $" immune={string.Join(",", unit.ImmuneCategories)}");
                text.Append('\n');

                foreach (var stat in StatTypes.All)
                {
                    var breakdown = unit.StartStats.Breakdown(stat);
                    if (breakdown.FlatBySource.Count + breakdown.PercentBySource.Count > 0) AppendStat(text, unit, breakdown);
                }

                foreach (var skill in unit.Skills)
                {
                    Append(text, $"skill {unit.UnitId} {Name(skill)} source={skill.Source}");
                    if (skill.SlotIndex.HasValue) Append(text, $" slot={skill.SlotIndex.Value}");
                    if (skill.Locked) text.Append(" locked=True");
                    if (skill.Level != 1) Append(text, $" level={skill.Level}");
                    text.Append('\n');
                }
            }

            foreach (var companion in state.Companions)
            {
                var skills = state.Units[companion.OwnerUnitId].Skills.Where(skill => companion.SkillInstanceIds.Contains(skill.InstanceId)).Select(Name);
                Line(text, $"companion {companion.CompanionId} {companion.PetId} slot={companion.Slot} owner={companion.OwnerUnitId} skills={string.Join(",", skills.DefaultIfEmpty("-"))}");
            }

            var statuses = new Dictionary<int, string>();
            foreach (var e in state.Events)
            {
                Append(text, $"{e.Seq} {e.Type}");
                if (e.ActorId.HasValue) Append(text, $" actor={e.ActorId.Value}");
                if (e.TargetId.HasValue) Append(text, $" target={e.TargetId.Value}");
                if (e.SourceRef.HasValue && !(e.SourceRef.Value.Kind == SourceKind.Unit && e.SourceRef.Value.Id == e.ActorId))
                {
                    Append(text, $" source={e.SourceRef.Value.Kind}:{e.SourceRef.Value.Id}");
                }

                switch (e.Payload)
                {
                    case RoundStartedPayload round:
                        Append(text, $" round={round.Round} queue={Ids(round.Queue)}");
                        break;
                    case ActionChosenPayload action:
                        Append(text, $" action={action.Action}");
                        AppendSkill(text, state, e.ActorId.Value, action.SkillInstanceId);
                        Append(text, $" targets={Ids(action.TargetIds)}");
                        if (action.EnergyBefore.HasValue) Append(text, $" energy={action.EnergyBefore.Value}->{action.EnergyAfter.Value}");
                        if (action.ChosenBy.HasValue) Append(text, $" by={action.ChosenBy.Value}");
                        break;
                    case TargetsResolvedPayload resolved:
                        Append(text, $" type={resolved.TargetType}");
                        if (resolved.Rule.HasValue) Append(text, $" rule={resolved.Rule.Value}");
                        Append(text, $" requested={Ids(resolved.RequestedIds)} resolved={Ids(resolved.ResolvedIds)}");
                        if (resolved.FallbackApplied) text.Append(" fallback=True");
                        if (resolved.FilterApplied) text.Append(" filter=True");
                        break;
                    case FocusChangedPayload focus:
                        Append(text, $" from={Id(focus.FromUnitId)} to={Id(focus.ToUnitId)} reason={focus.Reason}");
                        break;
                    case DamageResult damage:
                        Append(text, $" kind={damage.Kind}");
                        AppendSkill(text, state, e.ActorId.Value, damage.SkillInstanceId);
                        if (!damage.IsMiss) AppendDamage(text, damage);
                        break;
                    case EnergyChangedPayload changed:
                        Append(text, $" amount={changed.Amount} energy={changed.Energy}");
                        break;
                    case StatChangedPayload stat:
                        Append(text, $" stat={stat.Stat} before={stat.Before} after={stat.After}");
                        if (stat.Hp.HasValue) Append(text, $" hp={stat.Hp.Value}");
                        break;
                    case PassiveTriggeredPayload passive:
                        AppendSkill(text, state, e.ActorId.Value, passive.SkillInstanceId);
                        Append(text, $" trigger={passive.Trigger}");
                        break;
                    case HealedPayload healed:
                        AppendSkill(text, state, e.ActorId.Value, healed.SkillInstanceId);
                        Append(text, $" amount={healed.Amount} applied={healed.Applied} hp={healed.Hp}");
                        break;
                    case ShieldChangedPayload shield:
                        AppendSkill(text, state, e.ActorId.Value, shield.SkillInstanceId);
                        Append(text, $" amount={shield.Amount} applied={shield.Applied} shield={shield.Shield}");
                        break;
                    case StatusAppliedPayload applied:
                        statuses[applied.InstanceId] = applied.DefId;
                        Append(text, $" status={applied.InstanceId}:{applied.DefId} stacks={applied.Stacks} turns={Id(applied.RemainingTurns)}");
                        if (applied.WasRefreshed) text.Append(" refreshed=True");
                        break;
                    case StatusTickedPayload ticked:
                        Append(text, $" status={ticked.InstanceId}:{statuses[ticked.InstanceId]} kind={ticked.Damage.Kind}");
                        AppendSkill(text, state, e.ActorId.Value, ticked.Damage.SkillInstanceId);
                        AppendDamage(text, ticked.Damage);
                        break;
                    case StatusExpiredPayload expired:
                        Append(text, $" status={expired.InstanceId}:{expired.DefId}");
                        break;
                    case StatusRemovedPayload removed:
                        Append(text, $" status={removed.InstanceId}:{removed.DefId} reason={removed.Reason}");
                        break;
                    case ActionSkippedPayload skipped:
                        Append(text, $" cause={skipped.CauseDefId}");
                        break;
                    case BattleEndedPayload ended:
                        Append(text, $" result={ended.Result} reason={ended.Reason} round={ended.Round}");
                        break;
                }

                text.Append('\n');
            }

            return text.ToString();
        }

        /// <summary>유닛이 전투를 시작할 때의 스탯 17개와 내역을 한 줄씩.</summary>
        public static string WriteStats(BattleUnit unit)
        {
            var text = new StringBuilder();
            foreach (var stat in StatTypes.All) AppendStat(text, unit, unit.StartStats.Breakdown(stat));
            return text.ToString();
        }

        private static void AppendSkill(StringBuilder text, BattleState state, int ownerId, int? skillInstanceId)
        {
            if (skillInstanceId == null) return;
            Append(text, $" skill={Name(state.Units[ownerId].Skills.First(owned => owned.InstanceId == skillInstanceId))}");
        }

        private static string Name(SkillInstance skill) => FormattableString.Invariant($"{skill.InstanceId}:{skill.Def.Id}");

        /// <summary>steps 는 단계를 지난 피해, layers 는 지난 층의 배율(퍼센트)이다.</summary>
        private static void AppendDamage(StringBuilder text, DamageResult damage)
        {
            Append(text, $" damage={damage.FinalDamage}");
            if (damage.IsCrit) text.Append(" crit=True");
            if (damage.ShieldAbsorbed > 0) Append(text, $" absorbed={damage.ShieldAbsorbed} hpDamage={damage.HpDamage}");
            Append(text, $" hp={damage.TargetHpAfter} steps=base:{damage.BaseDamage},defense:{damage.AfterDefense},bonus:{damage.AfterBonus},crit:{damage.AfterCrit}");
            if (damage.Layers.Count > 0)
            {
                Append(text, $" layers={string.Join(",", damage.Layers.OrderBy(layer => layer.Key).Select(layer => layer.Key + ":" + layer.Value))}");
            }

            if (damage.ConditionalBonuses.Count > 0)
            {
                Append(text, $" conditional={string.Join(",", damage.ConditionalBonuses.Select(bonus => FormattableString.Invariant($"{bonus.SkillInstanceId}:{bonus.SkillId}:{bonus.BonusPercent}")))}");
            }
        }

        private static void AppendStat(StringBuilder text, BattleUnit unit, StatBreakdown stat)
        {
            Append(text, $"stat {unit.UnitId} {stat.Stat} final={stat.Final} base={stat.Base}");
            AppendSources(text, "flat", stat.FlatBySource);
            AppendSources(text, "percent", stat.PercentBySource);
            if (stat.Clamped) text.Append(" clamped=True");
            text.Append('\n');
        }

        private static void AppendSources(StringBuilder text, string name, IReadOnlyDictionary<StatSourceKind, StatNumber> sums)
        {
            if (sums.Count == 0) return;
            Append(text, $" {name}={string.Join(",", sums.OrderBy(sum => sum.Key).Select(sum => sum.Key + ":" + sum.Value))}");
        }

        private static string Ids(IEnumerable<int> ids)
        {
            var text = string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            return text.Length == 0 ? "-" : text;
        }

        private static string Id(int? id) => Ids(id.HasValue ? new[] { id.Value } : new int[0]);

        private static void Append(StringBuilder text, FormattableString part)
        {
            text.Append(FormattableString.Invariant(part));
        }

        private static void Line(StringBuilder text, FormattableString line)
        {
            Append(text, line);
            text.Append('\n');
        }
    }
}
