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
                Line(text, $"unit {unit.UnitId} {unit.Side} {unit.UnitType} {unit.SourceId} slot={unit.SlotIndex} hp={unit.Stats.Hp} atk={unit.Stats.Atk} spd={unit.Stats.Spd}");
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
                        Append(text, $" action={action.Action} targets={Ids(action.TargetIds)}");
                        break;
                    case DamagedPayload damaged:
                        Append(text, $" amount={damaged.Amount} hp={damaged.Hp}");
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
            return string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        }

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
