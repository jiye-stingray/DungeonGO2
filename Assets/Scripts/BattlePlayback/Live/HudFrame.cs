using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>유닛에 붙은 상태 하나를 화면에 보일 값.</summary>
    public sealed class HudStatus
    {
        public HudStatus(int instanceId, string defId, string iconKey, int stacks, int? remainingTurns, bool showsStacks, bool blocksAction)
        {
            InstanceId = instanceId;
            DefId = defId;
            IconKey = iconKey;
            Stacks = stacks;
            RemainingTurns = remainingTurns;
            ShowsStacks = showsStacks;
            BlocksAction = blocksAction;
        }

        public int InstanceId { get; }
        public string DefId { get; }
        /// <summary>상태 정의의 아이콘 키. 정의를 모르는 상태(규칙이 안에서 만든 시한 쉴드 등)는 null 이다.</summary>
        public string IconKey { get; }
        public int Stacks { get; }
        /// <summary>null 이면 전투가 끝날 때까지다.</summary>
        public int? RemainingTurns { get; }
        /// <summary>스택이 쌓이는 상태. 칩의 숫자가 스택 수다. 아니면 남은 턴이다.</summary>
        public bool ShowsStacks { get; }
        /// <summary>행동을 막는 상태(기절 등). 행동 순서 초상화가 돌 색이 된다.</summary>
        public bool BlocksAction { get; }

        /// <summary>칩 옆의 숫자. 스택형은 스택 수, 나머지는 남은 턴이고 끝이 없으면 null 이다.</summary>
        public int? ChipNumber => ShowsStacks ? Stacks : RemainingTurns;

        internal HudStatus With(int stacks, int? remainingTurns) =>
            new HudStatus(InstanceId, DefId, IconKey, stacks, remainingTurns, ShowsStacks, BlocksAction);

        internal static HudStatus Of(int instanceId, string defId, int stacks, int? remainingTurns, StatusDef def) =>
            new HudStatus(instanceId, defId, def?.IconKey, stacks, remainingTurns, def != null && def.MaxStacks > 1, def?.ControlType != null);

        public override string ToString() => $"{DefId}#{InstanceId} x{Stacks} {RemainingTurns?.ToString() ?? "-"}";
    }

    /// <summary>유닛 하나의 HUD 값. HP·쉴드·생존은 재생 모델(PlaybackModel)이 맡는다.</summary>
    public sealed class HudUnit
    {
        public HudUnit(int unitId, int? energy, int maxEnergy, IEnumerable<HudStatus> statuses)
        {
            UnitId = unitId;
            Energy = energy;
            MaxEnergy = maxEnergy;
            Statuses = ReadOnlyItems.Of(statuses);
        }

        public int UnitId { get; }
        /// <summary>에너지가 없는 유닛은 null 이다.</summary>
        public int? Energy { get; }
        public int MaxEnergy { get; }
        /// <summary>붙은 순서다.</summary>
        public IReadOnlyList<HudStatus> Statuses { get; }
        public bool CannotAct => Statuses.Any(status => status.BlocksAction);

        public override string ToString() =>
            $"unit {UnitId} energy={Energy?.ToString() ?? "-"}/{MaxEnergy} statuses=[{string.Join(", ", Statuses)}]";
    }

    /// <summary>
    /// 화면 위쪽과 유닛 둘레에 보일 전투 값 한 벌. 토막이 끝날 때마다 전투 상태에서 찍고,
    /// 재생 중에는 HudTracker 가 보여 준 이벤트까지만 반영해 만든다.
    /// </summary>
    public sealed class HudFrame
    {
        public HudFrame(int round, IEnumerable<int> turnQueue, int? actorId, int? focusId, IEnumerable<HudUnit> units,
            IEnumerable<int> actionTargets, Result result, EndReason endReason)
        {
            Round = round;
            TurnQueue = ReadOnlyItems.Of(turnQueue);
            ActorId = actorId;
            FocusId = focusId;
            Units = ReadOnlyItems.Of(units);
            ActionTargets = ReadOnlyItems.Of(actionTargets);
            Result = result;
            EndReason = endReason;
        }

        /// <summary>0 이면 아직 첫 라운드 전이다.</summary>
        public int Round { get; }
        /// <summary>이번 라운드의 행동 순서(unitId).</summary>
        public IReadOnlyList<int> TurnQueue { get; }
        /// <summary>지금 턴의 유닛. 턴이 시작되기 전이면 null 이다.</summary>
        public int? ActorId { get; }
        /// <summary>타겟 마커가 붙은 적. 생존 적이 없으면 null 이다.</summary>
        public int? FocusId { get; }
        /// <summary>인덱스가 unitId 다.</summary>
        public IReadOnlyList<HudUnit> Units { get; }
        /// <summary>지금 재생 중인 행동이 고른 대상. 행동 밖이면 비어 있다.</summary>
        public IReadOnlyList<int> ActionTargets { get; }
        public Result Result { get; }
        public EndReason EndReason { get; }

        /// <summary>전투 상태에서 찍는다. 재생 중인 행동이 없으므로 ActionTargets 는 비어 있다.</summary>
        public static HudFrame Of(BattleState state, IReadOnlyDictionary<string, StatusDef> statusDefs)
        {
            int? actor = state.Round > 0 && state.TurnIndex < state.TurnQueue.Count ? state.TurnQueue[state.TurnIndex] : (int?)null;
            var units = state.Units.Select(unit => new HudUnit(unit.UnitId, unit.Energy, unit.MaxEnergy,
                unit.Statuses.Select(status => HudStatus.Of(status.InstanceId, status.Def.Id, status.Stacks, status.RemainingTurns,
                    statusDefs.TryGetValue(status.Def.Id, out var def) ? def : null))));
            return new HudFrame(state.Round, state.TurnQueue, actor, state.Focus.UnitId, units, new int[0], state.Result, state.EndReason);
        }

        /// <summary>
        /// 행동 순서 줄에 보일 유닛. 지금 턴의 유닛부터 이번 라운드가 끝날 때까지, 살아 있는 유닛만 최대 count 개다.
        /// isAlive 는 화면에 보이는 생존이다.
        /// </summary>
        public IReadOnlyList<int> UpcomingTurns(System.Func<int, bool> isAlive, int count)
        {
            var from = ActorId.HasValue ? System.Math.Max(0, IndexOf(TurnQueue, ActorId.Value)) : 0;
            return ReadOnlyItems.Of(TurnQueue.Skip(from).Where(id => id == ActorId || isAlive(id)).Take(count));
        }

        private static int IndexOf(IReadOnlyList<int> list, int value)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] == value) return i;
            }

            return -1;
        }
    }
}
