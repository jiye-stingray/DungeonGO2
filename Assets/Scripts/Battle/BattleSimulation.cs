using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    public sealed class BattleSimulation
    {
        private readonly IBattleRules _rules;
        private readonly BattleRandom _random;
        private readonly AutoBattlePolicy _policy;
        private readonly int[] _speedOptions;
        private readonly Dictionary<TriggerType, List<Action<TriggerType, BattleUnit, BattleUnit>>> _subscribers =
            new Dictionary<TriggerType, List<Action<TriggerType, BattleUnit, BattleUnit>>>();

        private bool _started;
        private bool _waiting;
        private bool _submitted;
        /// <summary>받은 입력의 스킬. null 이면 일반 공격이다.</summary>
        private SkillInstance _submittedSkill;
        private bool _selecting;
        private bool _inAction;
        private int _nextIndex;
        private bool _inStep;
        private bool _broken;
        private int _damageDepth;

        public BattleSimulation(BattleSetup setup, IBattleRules rules)
        {
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            setup.Validate();
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));

            _speedOptions = (int[])setup.Config.SpeedOptions.Clone();
            _random = new BattleRandom(setup.Seed);
            _policy = setup.AutoBattlePolicy;
            State = new BattleState
            {
                BattleId = setup.BattleId,
                Seed = setup.Seed,
                MaxRounds = setup.Config.MaxRounds,
                Speed = setup.Speed,
                AutoBattle = setup.AutoBattle
            };

            State.UnitList.Add(new BattleUnit(0, Side.Ally, UnitType.Player, setup.Player, 0));
            var skillCount = State.UnitList[0].Skills.Count;
            foreach (var enemy in setup.Enemies.OrderBy(unit => unit.SlotIndex))
            {
                var unit = new BattleUnit(State.UnitList.Count, Side.Enemy, enemy.UnitType, enemy, skillCount);
                skillCount += unit.Skills.Count;
                State.UnitList.Add(unit);
            }

            foreach (var companion in setup.Companions)
            {
                State.CompanionList.Add(new BattleCompanion(State.CompanionList.Count, companion.Slot, companion.PetId, Player.UnitId));
            }
        }

        public BattleState State { get; }

        private BattleUnit Player => State.UnitList[0];

        /// <summary>결과가 정해졌거나 예외로 멈췄다. 어느 쪽이든 더 나아가지 않는다.</summary>
        private bool IsOver => _broken || State.Result != Result.None;

        /// <summary>첫 Step 전에만 등록한다. 콜백은 시점, 유닛, 원인 유닛을 받는다.</summary>
        public void Subscribe(TriggerType trigger, Action<TriggerType, BattleUnit, BattleUnit> callback)
        {
            if (_started) throw new InvalidOperationException("Subscribe is allowed only before the first Step");
            if (callback == null) throw new ArgumentNullException(nameof(callback));

            if (!_subscribers.TryGetValue(trigger, out var list))
            {
                list = new List<Action<TriggerType, BattleUnit, BattleUnit>>();
                _subscribers.Add(trigger, list);
            }

            list.Add(callback);
        }

        /// <summary>유닛 턴 하나까지 나아간다. 트리거나 규칙에서 예외가 난 전투는 더 나아가지 않는다.</summary>
        public StepResult Step()
        {
            if (_inStep) throw new InvalidOperationException("Step cannot be called from a trigger or a rule");
            ThrowIfBroken();
            if (IsOver) return StepResult.Ended;
            if (_waiting && !_submitted && !State.AutoBattle) return StepResult.WaitingForInput;

            _inStep = true;
            try
            {
                Advance();
            }
            catch
            {
                _broken = true;
                throw;
            }
            finally
            {
                _inStep = false;
            }

            ThrowIfBroken();

            if (IsOver) return StepResult.Ended;
            return _waiting ? StepResult.WaitingForInput : StepResult.Advanced;
        }

        /// <summary>입력 대기 중인 턴의 행동을 넣는다. 한 턴에 처음 하나만 받는다. 코스트가 모자란 스킬은 받지 않는다.</summary>
        public bool SubmitAction(ActionType action, int? skillInstanceId = null)
        {
            if (IsOver || !_waiting || _submitted || !Enum.IsDefined(typeof(ActionType), action)) return false;

            SkillInstance skill = null;
            if (action == ActionType.Skill)
            {
                skill = Player.Skills.FirstOrDefault(owned => owned.InstanceId == skillInstanceId);
                if (skill == null || !Player.CanUse(skill)) return false;
            }
            else if (skillInstanceId != null) return false;

            _submitted = true;
            _submittedSkill = skill;
            return true;
        }

        public bool SetAutoBattle(bool autoBattle)
        {
            ThrowIfSelecting();
            if (IsOver) return false;

            State.AutoBattle = autoBattle;
            return true;
        }

        public bool SetSpeed(int speed)
        {
            ThrowIfSelecting();
            if (IsOver || Array.IndexOf(_speedOptions, speed) < 0) return false;

            State.Speed = speed;
            return true;
        }

        /// <summary>min 이상 max 이하의 난수. 트리거와 규칙 안에서만 뽑는다. 밖에서 뽑으면 같은 입력의 결과가 달라진다.</summary>
        public int Roll(int min, int max)
        {
            if (!_inStep) throw new InvalidOperationException("Roll is allowed only from a trigger or a rule");
            ThrowIfBroken();
            return _random.Range(min, max);
        }

        /// <summary>HP 를 바꾸는 단 하나의 창구. 트리거와 규칙 안에서만 부른다. 죽은 대상과 끝난 전투에는 아무 일도 하지 않는다.</summary>
        public void ApplyDamage(BattleUnit target, int amount, BattleUnit actor, SourceRef? sourceRef = null)
        {
            if (!_inStep) throw new InvalidOperationException("ApplyDamage is allowed only from a trigger or a rule");
            ThrowIfBroken();
            ThrowIfSelecting();
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            ThrowIfForeign(target, actor);
            if (IsOver || !target.IsAlive) return;

            _damageDepth++;
            target.CurrentHp = Math.Max(0, target.CurrentHp - amount);
            Record(EventType.Damaged, actor?.UnitId, target.UnitId, sourceRef, new DamagedPayload(amount, target.CurrentHp));

            if (target.CurrentHp == 0)
            {
                target.IsAlive = false;
                Record(EventType.UnitDied, actor?.UnitId, target.UnitId, sourceRef);
                Fire(TriggerType.UnitDied, target, actor);
            }

            _damageDepth--;

            if (IsOver) return;

            // 패배는 HP 가 바뀔 때마다, 승리는 가장 바깥 변경이 끝나고 행동 밖일 때 본다.
            if (!Player.IsAlive) End(Result.Lose, EndReason.PlayerDied);
            else if (_damageDepth == 0 && !_inAction) CheckVictory();
        }

        /// <summary>
        /// 에너지를 획득하거나 소모한다. 0 과 상한 사이로 자른다. 트리거와 규칙 안에서만 부른다.
        /// 에너지가 없는 유닛, 죽은 유닛, 끝난 전투에는 아무 일도 하지 않는다.
        /// </summary>
        public void ChangeEnergy(BattleUnit target, int amount, BattleUnit actor, SourceRef? sourceRef = null)
        {
            if (!_inStep) throw new InvalidOperationException("ChangeEnergy is allowed only from a trigger or a rule");
            ThrowIfBroken();
            ThrowIfSelecting();
            ThrowIfForeign(target, actor);
            if (IsOver || !target.IsAlive || target.Energy == null) return;

            var before = target.Energy.Value;
            var after = (int)Math.Max(0L, Math.Min(target.EnergyConfig.MaxEnergy, (long)before + amount));
            if (after == before) return;

            target.Energy = after;
            Record(EventType.EnergyChanged, actor?.UnitId, target.UnitId, sourceRef, new EnergyChangedPayload(after - before, after));
        }

        private void ThrowIfSelecting()
        {
            if (_selecting) throw new InvalidOperationException("the battle cannot change while choosing an action or targets");
        }

        private void ThrowIfForeign(BattleUnit target, BattleUnit actor)
        {
            if (!State.UnitList.Contains(target)) throw new ArgumentException("target is not a unit of this battle");
            if (actor != null && !State.UnitList.Contains(actor)) throw new ArgumentException("actor is not a unit of this battle");
        }

        private void Advance()
        {
            if (!_started)
            {
                _started = true;
                Fire(TriggerType.BattleStart);
                if (IsOver) return;
                StartRound();
            }

            if (_waiting)
            {
                _waiting = false;
                ActAndEndTurn(Player);
                return;
            }

            while (!IsOver)
            {
                while (_nextIndex < State.TurnQueue.Count)
                {
                    var index = _nextIndex++;
                    var unit = State.UnitList[State.TurnQueue[index]];
                    if (!unit.IsAlive) continue;

                    State.TurnIndex = index;
                    TakeTurn(unit);
                    return;
                }

                EndRound();
            }
        }

        private void StartRound()
        {
            State.Round++;
            State.Phase = Phase.TurnStart;
            // UnitList 는 플레이어, 적 슬롯 순이고 정렬은 같은 값의 순서를 지킨다.
            State.TurnQueue = State.UnitList
                .Where(unit => unit.IsAlive)
                .OrderByDescending(unit => unit.Stats.Spd)
                .Select(unit => unit.UnitId)
                .ToList()
                .AsReadOnly();
            State.TurnIndex = 0;
            _nextIndex = 0;

            Record(EventType.RoundStarted, null, null, null, new RoundStartedPayload(State.Round, State.TurnQueue));
            Fire(TriggerType.RoundStart);
        }

        private void EndRound()
        {
            State.Phase = Phase.RoundEnd;
            Fire(TriggerType.RoundEnd);
            if (IsOver) return;

            if (State.Round >= State.MaxRounds) End(Result.Lose, EndReason.RoundLimit);
            else StartRound();
        }

        private void TakeTurn(BattleUnit unit)
        {
            State.Phase = Phase.TurnStart;
            Record(EventType.TurnStarted, unit.UnitId);
            Fire(TriggerType.TurnStart, unit);
            if (IsOver || !unit.IsAlive) return;

            State.Phase = Phase.EnergyGain;
            if (unit.EnergyConfig != null) ChangeEnergy(unit, unit.EnergyConfig.GainPerTurn, unit);

            var canAct = _rules.CanAct(this, unit);
            if (IsOver || !unit.IsAlive) return;

            if (canAct)
            {
                State.Phase = Phase.ActionSelect;
                if (unit == Player && !State.AutoBattle)
                {
                    _waiting = true;
                    return;
                }

                ActAndEndTurn(unit);
                return;
            }

            EndTurn(unit);
        }

        private void ActAndEndTurn(BattleUnit unit)
        {
            Act(unit);
            if (!IsOver && unit.IsAlive) EndTurn(unit);
        }

        private void EndTurn(BattleUnit unit)
        {
            State.Phase = Phase.TurnEnd;
            Fire(TriggerType.TurnEnd, unit);
        }

        private void Act(BattleUnit unit)
        {
            _selecting = true;
            var skill = Choose(unit, out var chosenBy);
            var action = skill == null ? ActionType.BasicAttack : ActionType.Skill;

            var energyBefore = unit.Energy;
            if (skill != null) unit.Energy -= skill.Def.Cost;

            State.Phase = Phase.Targeting;
            var targets = _rules.SelectTargets(this, unit, skill);
            _selecting = false;

            var targetIds = targets.Select(target => target.UnitId).ToList().AsReadOnly();
            Record(EventType.ActionChosen, unit.UnitId, null, null,
                new ActionChosenPayload(action, skill?.InstanceId, targetIds, energyBefore, unit.Energy, chosenBy));

            _inAction = true;
            Fire(TriggerType.BeforeAction, unit);
            if (!IsOver && unit.IsAlive)
            {
                State.Phase = Phase.Resolve;
                _rules.ResolveAction(this, unit, skill, targets);
            }

            if (skill == null && unit.EnergyConfig != null) ChangeEnergy(unit, unit.EnergyConfig.GainPerBasicAttack, unit);

            Fire(TriggerType.AfterAction, unit);
            _inAction = false;

            if (!IsOver) CheckVictory();
        }

        /// <summary>이 턴에 쓸 스킬(null 이면 일반 공격)과 고른 주체. 에너지가 없는 유닛은 고르는 주체가 없다.</summary>
        private SkillInstance Choose(BattleUnit unit, out Chooser? chosenBy)
        {
            if (_submitted)
            {
                var submitted = _submittedSkill;
                _submitted = false;
                _submittedSkill = null;
                chosenBy = Chooser.Manual;
                return submitted;
            }

            if (unit.EnergyConfig == null)
            {
                chosenBy = null;
                return null;
            }

            if (unit != Player && _rules.TryGetPattern(this, unit, out var pattern))
            {
                if (pattern != null && !unit.Skills.Contains(pattern))
                {
                    throw new ArgumentException("the pattern skill does not belong to the unit");
                }

                chosenBy = Chooser.Pattern;
                return pattern != null && unit.CanUse(pattern) ? pattern : null;
            }

            chosenBy = Chooser.AutoBattle;
            return _policy.Choose(unit, State.UnitList.Count(other => other.Side != unit.Side && other.IsAlive));
        }

        private void CheckVictory()
        {
            if (State.UnitList.All(unit => unit.Side != Side.Enemy || !unit.IsAlive))
            {
                End(Result.Win, EndReason.EnemiesDefeated);
            }
        }

        private void End(Result result, EndReason reason)
        {
            State.Result = result;
            State.EndReason = reason;
            Fire(TriggerType.BattleEnd);
            Record(EventType.BattleEnded, null, null, null, new BattleEndedPayload(result, reason, State.Round));
        }

        /// <summary>결과가 정해지면 BattleEnd 가 아닌 시점의 남은 콜백은 부르지 않는다.</summary>
        private void Fire(TriggerType trigger, BattleUnit unit = null, BattleUnit source = null)
        {
            if (!_subscribers.TryGetValue(trigger, out var list)) return;

            foreach (var callback in list)
            {
                if (_broken || (IsOver && trigger != TriggerType.BattleEnd)) break;
                try
                {
                    callback(trigger, unit, source);
                }
                catch
                {
                    // 바깥 콜백이 예외를 삼켜도 전투는 멈춘다.
                    _broken = true;
                    throw;
                }
            }
        }

        private void ThrowIfBroken()
        {
            if (_broken) throw new InvalidOperationException("a trigger or a rule threw, the battle cannot go on");
        }

        private void Record(EventType type, int? actorId = null, int? targetId = null, SourceRef? sourceRef = null, object payload = null)
        {
            State.EventList.Add(new BattleEvent(State.EventList.Count + 1, type, actorId, targetId, sourceRef, payload));
        }
    }
}
