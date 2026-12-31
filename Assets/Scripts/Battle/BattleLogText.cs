using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DungeonGO2.Battle
{
    /// <summary>전투를 글로 바꾼다. 머리(시드, 유닛) 뒤에 이벤트가 한 줄씩 온다.</summary>
    public static class BattleLogText
    {
        public static string Write(BattleState state)
        {
            var text = new StringBuilder();
            Line(text, $"battle seed={state.Seed} maxRounds={state.MaxRounds}");

            foreach (var unit in state.Units)
            {
                Append(text, $"unit {unit.UnitId} {unit.Side} {unit.UnitType} {unit.SourceId} slot={unit.SlotIndex} hp={unit.Stats.Hp} atk={unit.Stats.Atk} spd={unit.Stats.Spd}");

                var energy = unit.EnergyConfig;
                if (energy != null)
                {
                    var skills = string.Join(",", unit.Skills.Select(skill => FormattableString.Invariant($"{skill.InstanceId}:{skill.Def.Id}")));
                    Append(text, $" energy={energy.InitialEnergy}/{energy.MaxEnergy} gainPerTurn={energy.GainPerTurn} gainPerBasicAttack={energy.GainPerBasicAttack} skills={skills}");
                }

                text.Append('\n');
            }

            foreach (var e in state.Events)
            {
                Append(text, $"{e.Seq} {e.Type}");
                if (e.ActorId.HasValue) Append(text, $" actor={e.ActorId.Value}");
                if (e.TargetId.HasValue) Append(text, $" target={e.TargetId.Value}");

                switch (e.Payload)
                {
                    case RoundStartedPayload round:
                        Append(text, $" round={round.Round} queue={Ids(round.Queue)}");
                        break;
                    case ActionChosenPayload action:
                        Append(text, $" action={action.Action}");
                        if (action.SkillInstanceId.HasValue)
                        {
                            var used = state.Units[e.ActorId.Value].Skills.First(skill => skill.InstanceId == action.SkillInstanceId);
                            Append(text, $" skill={used.InstanceId}:{used.Def.Id}");
                        }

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
                    case DamagedPayload damaged:
                        Append(text, $" amount={damaged.Amount} hp={damaged.Hp}");
                        break;
                    case EnergyChangedPayload changed:
                        Append(text, $" amount={changed.Amount} energy={changed.Energy}");
                        break;
                    case BattleEndedPayload ended:
                        Append(text, $" result={ended.Result} reason={ended.Reason} round={ended.Round}");
                        break;
                }

                text.Append('\n');
            }

            return text.ToString();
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
