using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>전투가 한 번 나아가며 남긴 것: 재생할 동작, 그 이벤트, 토막 끝의 HUD 값.</summary>
    public sealed class BattlePart
    {
        internal BattlePart(PlaybackScript script, IReadOnlyList<BattleEvent> events, HudFrame end)
        {
            Script = script;
            Events = events;
            End = end;
        }

        public PlaybackScript Script { get; }
        /// <summary>이 토막에 새로 남은 이벤트. 번호 순이다.</summary>
        public IReadOnlyList<BattleEvent> Events { get; }
        public HudFrame End { get; }
    }

    /// <summary>
    /// 사람이 버튼으로 하는 전투. 규칙(BattleSimulation)의 입력 창구를 그대로 부르고, 한 번 나아갈 때마다
    /// 새로 남은 이벤트를 재생할 토막으로 바꾼다. 화면은 규칙을 직접 부르지 않고 이것만 부른다.
    /// 규칙이 한 번에 유닛 턴 하나만 나아가므로 자동전투를 도중에 끄면 다음 내 턴부터 입력을 기다린다.
    /// </summary>
    public sealed class LiveBattle
    {
        private readonly BattleSimulation _battle;
        private readonly IReadOnlyList<int> _speedOptions;
        private IReadOnlyList<UnitSnapshot> _units;
        private int _recorded;

        public LiveBattle(BattleSetup setup, IBattleRules rules)
        {
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            _battle = new BattleSimulation(setup, rules);
            _speedOptions = ReadOnlyItems.Of(setup.Config?.SpeedOptions ?? new[] { setup.Speed });
            StatusDefs = CollectStatusDefs(setup);
            _units = Snapshot();
            Start = _units;
            StartHud = HudFrame.Of(_battle.State, StatusDefs);
        }

        /// <summary>읽기만 한다. 값을 바꾸는 것은 이 클래스의 메서드로만 한다.</summary>
        public BattleState State => _battle.State;
        /// <summary>첫 진행 전의 유닛. 인덱스가 unitId 다.</summary>
        public IReadOnlyList<UnitSnapshot> Start { get; }
        public HudFrame StartHud { get; }
        /// <summary>이 판의 스킬이 붙일 수 있는 상태의 정의. id 로 찾는다.</summary>
        public IReadOnlyDictionary<string, StatusDef> StatusDefs { get; }
        public IReadOnlyList<int> SpeedOptions => _speedOptions;

        public bool IsOver => State.Result != Result.None;
        /// <summary>내 턴이고 행동을 기다린다. 자동전투를 켜면 기다리지 않고 나아간다.</summary>
        public bool WaitingForInput { get; private set; }
        /// <summary>넣은 행동이 있어 다음 Next 에서 실행된다.</summary>
        public bool HasSubmitted { get; private set; }
        /// <summary>지금까지 부른 Next 의 수. 규칙만 돌린 판과 입력 자리를 맞출 때 쓴다.</summary>
        public int Steps { get; private set; }
        /// <summary>Next 를 불러도 되는가. 끝났거나, 입력을 기다리는데 넣은 행동도 자동전투도 없으면 false 다.</summary>
        public bool CanAdvance => !IsOver && (!WaitingForInput || HasSubmitted || State.AutoBattle);

        /// <summary>유닛 턴 하나(또는 내 입력을 기다릴 때까지) 나아가고 그동안의 토막을 돌려준다.</summary>
        public BattlePart Next()
        {
            if (!CanAdvance) throw new InvalidOperationException(IsOver ? "the battle has ended" : "the battle is waiting for input");

            var result = _battle.Step();
            Steps++;
            WaitingForInput = result == StepResult.WaitingForInput;
            HasSubmitted = false;

            var events = State.Events.Skip(_recorded).ToArray();
            _recorded = State.Events.Count;
            var start = _units;
            _units = Snapshot();
            var script = PlaybackScript.BuildPart(start, events, _units, State.Result, _speedOptions, State.Speed);
            return new BattlePart(script, ReadOnlyItems.Of(events), HudFrame.Of(State, StatusDefs));
        }

        /// <summary>내 턴의 행동을 넣는다. 일반 공격은 skillInstanceId 가 null 이다. 코스트가 모자라면 받지 않는다(02 규칙 3-3).</summary>
        public bool Submit(ActionType action, int? skillInstanceId = null)
        {
            if (!WaitingForInput || HasSubmitted) return false;
            if (!_battle.SubmitAction(action, skillInstanceId)) return false;
            HasSubmitted = true;
            return true;
        }

        /// <summary>적을 탭해 마커를 옮긴다. 입력을 기다리는 동안, 행동을 넣기 전, 수동일 때만 받는다(03 규칙 2-3).</summary>
        public bool SetFocus(int unitId) => WaitingForInput && !HasSubmitted && _battle.SetFocus(unitId);

        /// <summary>언제든 바꿀 수 있고 다음 진행부터 적용된다(01 규칙 7-3).</summary>
        public bool SetAutoBattle(bool autoBattle) => _battle.SetAutoBattle(autoBattle);

        public bool SetSpeed(int speed) => _battle.SetSpeed(speed);

        /// <summary>플레이어가 지금 쓸 수 있는 능동 스킬인가(코스트 포함).</summary>
        public bool CanUse(int skillInstanceId)
        {
            var player = State.Units[0];
            var skill = player.Skills.FirstOrDefault(owned => owned.InstanceId == skillInstanceId);
            return skill != null && player.CanUse(skill);
        }

        /// <summary>이 판의 어느 스킬이 붙이는 상태든 찾을 수 있게 모은다. 같은 id 는 처음 것을 쓴다.</summary>
        private static IReadOnlyDictionary<string, StatusDef> CollectStatusDefs(BattleSetup setup)
        {
            var skills = new[] { setup.Player }.Concat(setup.Enemies)
                .SelectMany(unit => unit.Skills.Select(skill => skill.Def))
                .Concat(setup.Companions.SelectMany(companion => companion.Skills));
            var defs = new Dictionary<string, StatusDef>();
            foreach (var effect in skills.SelectMany(skill => skill.Effects))
            {
                var status = (effect as ApplyStatusEffect)?.Grant.Status ?? (effect as StatModEffect)?.Grant.Status;
                if (status != null && !defs.ContainsKey(status.Id)) defs.Add(status.Id, status);
            }

            return defs;
        }

        private IReadOnlyList<UnitSnapshot> Snapshot() => ReadOnlyItems.Of(State.Units.Select(UnitSnapshot.Of));
    }
}
