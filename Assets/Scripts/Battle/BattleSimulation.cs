using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    public sealed class BattleSimulation
    {
        private readonly IBattleRules _rules;
        private readonly BattleRandom _random;
        private readonly DamageCalculator _damage;
        private readonly AutoBattlePolicy _policy;
        private readonly SkillEffects _effects;
        private readonly PassiveSkills _passives;
        private readonly Statuses _statuses;
        private readonly int[] _speedOptions;
        private readonly Dictionary<TriggerType, List<Action<TriggerType, BattleUnit, BattleUnit>>> _subscribers =
            new Dictionary<TriggerType, List<Action<TriggerType, BattleUnit, BattleUnit>>>();

        private bool _started;
        private bool _waiting;
        private bool _submitted;
        /// <summary>받은 입력의 스킬. null 이면 일반 공격이다.</summary>
        private SkillInstance _submittedSkill;
        private bool _selecting;
        /// <summary>지금 행동하는 유닛과 그 행동이 대상을 고르는 기준. 행동 밖이면 null 이다.</summary>
        private (BattleUnit Unit, TargetRule Rule)? _action;
        private int _nextIndex;
        private bool _inStep;
        private bool _broken;
        private int _damageDepth;
        private int _nextModifierId;
        /// <summary>열려 있는 발동. 마지막이 가장 안쪽이고, 그동안 기록한 이벤트가 그 발동의 것이다.</summary>
        private readonly List<Activation> _activations = new List<Activation>();
        private int _nextActivationId = 1;

        public BattleSimulation(BattleSetup setup, IBattleRules rules)
        {
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            setup.Validate();
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));

            _speedOptions = (int[])setup.Config.SpeedOptions.Clone();
            _random = new BattleRandom(setup.Seed);
            _damage = new DamageCalculator(setup.Config.Damage, _random);
            _policy = setup.AutoBattlePolicy;
            _effects = new SkillEffects(this);
            _passives = new PassiveSkills(this, _effects);
            _statuses = new Statuses(this);
            State = new BattleState
            {
                BattleId = setup.BattleId,
                Seed = setup.Seed,
                MaxRounds = setup.Config.MaxRounds,
                Speed = setup.Speed,
                AutoBattle = setup.AutoBattle
            };

            // 펫 번호와 패시브 순서는 장착 칸 순서다. 같은 라운드의 펫 발동이 칸 번호가 작은 것부터 나간다(09 규칙 3-4).
            var companions = setup.Companions.OrderBy(companion => companion.Slot).ToArray();
            var petSkills = companions.SelectMany((companion, id) => companion.Skills.Select(def => new SkillSetup(def, id)));
            State.UnitList.Add(new BattleUnit(0, Side.Ally, UnitType.Player, setup.Player, setup.Config.StatLimits, setup.Player.Skills.Concat(petSkills), 0));
            State.Slots = new SkillSlots(Player.Skills);
            var skillCount = State.UnitList[0].Skills.Count;
            foreach (var enemy in setup.Enemies.OrderBy(unit => unit.SlotIndex))
            {
                var unit = new BattleUnit(State.UnitList.Count, Side.Enemy, enemy.UnitType, enemy, setup.Config.StatLimits, enemy.Skills, skillCount);
                skillCount += unit.Skills.Count;
                State.UnitList.Add(unit);
            }

            foreach (var companion in companions)
            {
                var id = State.CompanionList.Count;
                var skillIds = Player.Skills
                    .Where(skill => skill.SourceRef.Kind == SourceKind.Companion && skill.SourceRef.Id == id)
                    .Select(skill => skill.InstanceId)
                    .ToReadOnlyView();
                State.CompanionList.Add(new BattleCompanion(id, companion.Slot, companion.PetId, Player.UnitId, skillIds));
            }
        }

        public BattleState State { get; }

        private BattleUnit Player => State.UnitList[0];

        /// <summary>결과가 정해졌거나 예외로 멈췄다. 어느 쪽이든 더 나아가지 않는다.</summary>
        internal bool IsOver => _broken || State.Result != Result.None;

        /// <summary>플레이어의 행동을 기다리는 중이고 아직 받지 않았다.</summary>
        private bool AcceptsInput => !IsOver && _waiting && !_submitted;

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
            if (!AcceptsInput || !Enum.IsDefined(typeof(ActionType), action)) return false;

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

        /// <summary>적을 탭한다. 입력 대기 중, 행동을 넣기 전, 수동일 때 살아 있는 적만 받는다.</summary>
        public bool SetFocus(int unitId)
        {
            if (!AcceptsInput || State.AutoBattle) return false;
            if (!State.UnitList.Any(unit => unit.UnitId == unitId && unit.Side == Side.Enemy && unit.IsAlive)) return false;

            if (State.Focus.UnitId != unitId) ChangeFocus(unitId, FocusSource.PlayerTap);
            return true;
        }

        public bool SetAutoBattle(bool autoBattle)
        {
            if (IsOver) return false;
            ThrowIfSelecting();

            State.AutoBattle = autoBattle;
            return true;
        }

        public bool SetSpeed(int speed)
        {
            if (IsOver) return false;
            ThrowIfSelecting();
            if (Array.IndexOf(_speedOptions, speed) < 0) return false;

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

        /// <summary>percent 의 확률로 성공하는가. 0 이나 100 이어도 난수를 하나 쓴다.</summary>
        internal bool Succeeds(int percent) => _random.Range(0, 99) < percent;

        /// <summary>
        /// 시점 콜백과 규칙이 대상을 묻는다. 그 안에서만 부른다. 바로 확정해 TargetsResolved 를 남긴다.
        /// attacker 는 Attacker 타입에만 준다. 행동이 대상을 주는 ActionTarget 은 받지 않는다. 끝난 전투에는 빈 대상을 주고 이벤트가 없다.
        /// </summary>
        public TargetSelection SelectTargets(BattleUnit owner, TargetType type, BattleUnit attacker = null, SourceRef? sourceRef = null)
        {
            ThrowIfCannotTarget(nameof(SelectTargets));
            if (!Enum.IsDefined(typeof(TargetType), type)) throw new ArgumentException("type is unknown");
            if (type == TargetType.ActionTarget) throw new ArgumentException("ActionTarget is only for passives");
            if ((type == TargetType.Attacker) != (attacker != null))
            {
                throw new ArgumentException("attacker is required for Attacker and not allowed otherwise");
            }

            ThrowIfForeign(owner, attacker);
            return Select(owner, type, attacker == null ? null : new[] { attacker }, sourceRef);
        }

        /// <summary>
        /// 효과의 대상을 고르고 바로 확정한다. given 은 트리거가 준 대상이다.
        /// 자기 행동 동안은 그 행동과 같은 기준을 쓰고, 행동 밖의 플레이어는 지금의 자동전투 여부를 본다.
        /// </summary>
        internal TargetSelection Select(BattleUnit owner, TargetType type, IReadOnlyList<BattleUnit> given, SourceRef? sourceRef)
        {
            var rule = owner == Player && !State.AutoBattle ? TargetRule.Focus : TargetRule.Default;
            if (_action?.Unit == owner) rule = _action.Value.Rule;
            var targets = new TargetSelection(this, owner, type, given, rule);
            if (IsOver) return targets;

            targets.Choose();
            Confirm(targets, sourceRef);
            return targets;
        }

        /// <summary>대상을 묻는 일은 트리거와 규칙 안에서만, 고르는 중이 아닐 때만 된다.</summary>
        internal void ThrowIfCannotTarget(string name)
        {
            if (!_inStep) throw new InvalidOperationException(name + " is allowed only from a trigger or a rule");
            ThrowIfBroken();
            ThrowIfSelecting();
        }

        /// <summary>살아 있는 상대를 슬롯 순으로 모은 living 과, 그중 필터를 거친 candidates.</summary>
        internal void Candidates(BattleUnit actor, out IReadOnlyList<BattleUnit> living, out IReadOnlyList<BattleUnit> candidates)
        {
            var opponents = State.UnitList.Where(unit => unit.Side != actor.Side && unit.IsAlive).ToReadOnlyView();
            living = opponents;
            candidates = opponents;
            if (opponents.Count == 0) return;

            var kept = Ask(() =>
            {
                var filtered = _rules.FilterTargets(this, actor, opponents)?.ToList();
                if (filtered == null || filtered.Any(unit => !opponents.Contains(unit)))
                {
                    throw new ArgumentException("FilterTargets must return units from the candidates");
                }

                return opponents.Where(filtered.Contains).ToList();
            });
            if (kept.Count > 0) candidates = kept;
        }

        /// <summary>고르기만 하는 규칙을 부른다. 그동안 전투를 바꿀 수 없고, 예외가 나면 전투가 멈춘다.</summary>
        private T Ask<T>(Func<T> rule)
        {
            _selecting = true;
            try
            {
                return rule();
            }
            catch
            {
                // 부른 콜백이 예외를 삼켜도 전투는 멈춘다.
                _broken = true;
                throw;
            }
            finally
            {
                _selecting = false;
            }
        }

        private void Confirm(TargetSelection targets, SourceRef? sourceRef = null)
        {
            var payload = targets.Confirm();
            Record(EventType.TargetsResolved, targets.Owner.UnitId, null, sourceRef, payload);
        }

        /// <summary>
        /// 피해로 쉴드와 HP 를 깎는 단 하나의 창구. 최대 HP 가 줄어 잘리는 것은 보정이 맡고 StatChanged 에 남는다.
        /// 트리거와 규칙 안에서만 부른다. 죽은 대상과 끝난 전투에는 아무 일도 하지 않고 null 이다.
        /// </summary>
        public DamageResult DealDamage(DamageRequest request)
        {
            if (!_inStep) throw new InvalidOperationException("DealDamage is allowed only from a trigger or a rule");
            ThrowIfBroken();
            ThrowIfSelecting();
            if (request == null) throw new ArgumentNullException(nameof(request));
            request.Validate();
            ThrowIfForeign(request.Target, request.Attacker);
            return Deal(request, null);
        }

        /// <summary>상태가 붙은 유닛에 지속 피해를 한 번 준다. 공격력은 부여할 때의 것이다.</summary>
        internal void DealTick(BattleUnit unit, StatusInstance status)
        {
            BeginStatus(status);
            Deal(new DamageRequest(State.UnitList[status.SourceUnitId], unit, DamageKind.Dot)
            {
                SnapshotAtk = status.SnapshotAtk,
                CoefPercent = StatNumber.FromTenths(status.Def.TickCoefPercent.Value.Tenths * status.Stacks),
                Skill = status.Skill,
                SourceRef = status.SourceRef
            }, status);
            EndActivation();
        }

        /// <summary>ticked 가 있으면 그 상태의 지속 피해로 기록한다.</summary>
        private DamageResult Deal(DamageRequest request, StatusInstance ticked)
        {
            var target = request.Target;
            var attacker = request.Attacker;
            if (IsOver || !target.IsAlive) return null;

            var result = _damage.Calculate(request);
            if (result.IsMiss)
            {
                Record(EventType.Miss, attacker.UnitId, target.UnitId, request.SourceRef, result);
                return result;
            }

            _damageDepth++;
            target.Shield -= result.ShieldAbsorbed;
            if (result.ShieldAbsorbed > 0 && target.Shield == 0)
            {
                Record(EventType.ShieldBroken, attacker.UnitId, target.UnitId, request.SourceRef);
            }

            target.CurrentHp = result.TargetHpAfter;
            if (ticked == null) Record(EventType.Damaged, attacker.UnitId, target.UnitId, request.SourceRef, result);
            else Record(EventType.StatusTicked, attacker.UnitId, target.UnitId, request.SourceRef, new StatusTickedPayload(ticked.InstanceId, result));
            if (target.Shield == 0) _statuses.ClearShields(target);

            if (target.CurrentHp == 0)
            {
                target.IsAlive = false;
                Record(EventType.UnitDied, attacker.UnitId, target.UnitId, request.SourceRef);
                _statuses.Clear(target, StatusRemoval.Death);
                if (target.UnitId == State.Focus.UnitId) ChangeFocus(DefaultTargetId(), FocusSource.Default);
                Fire(TriggerType.UnitDied, target, attacker);
            }
            else
            {
                if (result.HpDamage > 0) _passives.Fire(SkillTrigger.OnHpBelow, target);
                // 지속 피해와 자신이 준 피해는 맞은 것이 아니다.
                if (request.Kind != DamageKind.Dot && attacker != target)
                {
                    Fire(TriggerType.HitTaken, target, attacker);
                    _passives.Fire(SkillTrigger.OnHitTaken, target, new[] { attacker });
                }
            }

            _damageDepth--;

            if (IsOver) return result;

            // 패배는 HP 가 바뀔 때마다, 승리는 가장 바깥 변경이 끝나고 행동 밖일 때 본다.
            if (!Player.IsAlive) End(Result.Lose, EndReason.PlayerDied);
            else if (_damageDepth == 0 && _action == null) CheckVictory();
            return result;
        }

        /// <summary>스킬이 HP 를 채운다. 최대 HP 를 넘는 만큼은 버린다. 죽은 대상과 끝난 전투에는 아무 일도 하지 않는다.</summary>
        internal void Heal(BattleUnit target, int amount, SkillInstance skill)
        {
            if (IsOver || !target.IsAlive) return;

            var applied = Math.Min(amount, target.MaxHp - target.CurrentHp);
            target.CurrentHp += applied;
            RecordSkill(EventType.Healed, skill, target, new HealedPayload(skill.InstanceId, amount, applied, target.CurrentHp));
        }

        /// <summary>
        /// 스킬이 쉴드를 더한다. 대상의 최대 HP 가 상한이고, 이미 넘은 쉴드는 줄이지 않는다.
        /// durationTurns 가 있고 실제로 더해졌으면 만료를 세는 상태가 붙는다. 죽은 대상과 끝난 전투에는 아무 일도 하지 않는다.
        /// </summary>
        internal void AddShield(BattleUnit target, int amount, SkillInstance skill, int? durationTurns)
        {
            if (IsOver || !target.IsAlive) return;

            var applied = Math.Max(0, Math.Min(amount, target.MaxHp - target.Shield));
            target.Shield += applied;
            RecordSkill(EventType.ShieldChanged, skill, target, new ShieldChangedPayload(skill.InstanceId, amount, applied, target.Shield));
            if (durationTurns.HasValue && applied > 0) _statuses.Apply(target, skill, new StatusGrant(StatusDef.TimedShield, 1, durationTurns, applied));
        }

        /// <summary>시한 쉴드가 끝나 부여했던 양을 뺀다. 남은 것보다 많이 빼지 않는다.</summary>
        internal void TakeShield(BattleUnit target, int amount, SkillInstance skill)
        {
            var taken = Math.Min(amount, target.Shield);
            if (taken == 0) return;

            target.Shield -= taken;
            RecordSkill(EventType.ShieldChanged, skill, target, new ShieldChangedPayload(skill.InstanceId, -amount, -taken, target.Shield));
        }

        /// <summary>스킬이 상태를 붙이거나 갱신한다. 죽은 대상과 끝난 전투에는 아무 일도 하지 않는다.</summary>
        internal void ApplyStatus(BattleUnit target, SkillInstance skill, StatusGrant grant)
        {
            _statuses.Apply(target, skill, grant);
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

            SetEnergy(target, (long)target.Energy.Value + amount, actor, sourceRef);
        }

        /// <summary>0 과 지금의 상한 사이로 자른 값으로 바꾼다. 그대로면 이벤트가 없다.</summary>
        private void SetEnergy(BattleUnit target, long energy, BattleUnit actor, SourceRef? sourceRef)
        {
            var before = target.Energy.Value;
            var after = (int)Math.Max(0L, Math.Min(target.MaxEnergy, energy));
            if (after == before) return;

            target.Energy = after;
            Record(EventType.EnergyChanged, actor?.UnitId, target.UnitId, sourceRef, new EnergyChangedPayload(after - before, after));
        }

        /// <summary>
        /// 전투 중 스탯 보정을 붙이고 뗄 때 쓸 번호를 준다. 출처가 Buff 인 보정만 받는다. 트리거와 규칙 안에서만 부른다.
        /// 죽은 유닛과 끝난 전투에는 아무 일도 하지 않고 null 이다.
        /// </summary>
        public int? AddModifier(BattleUnit target, StatModifier modifier, BattleUnit actor = null, SourceRef? sourceRef = null)
        {
            ThrowIfCannotModify(nameof(AddModifier), target, actor);
            if (modifier == null) throw new ArgumentNullException(nameof(modifier));
            if (modifier.Source.Kind != StatSourceKind.Buff) throw new ArgumentException("modifier source must be Buff in a battle");
            if (IsOver || !target.IsAlive) return null;

            var id = _nextModifierId++;
            target.Buffs.Add(new KeyValuePair<int, StatModifier>(id, modifier));
            Recalculate(target, modifier.Stat, actor, sourceRef);
            return id;
        }

        /// <summary>
        /// AddModifier 로 붙인 보정을 뗀다. 트리거와 규칙 안에서만 부른다.
        /// 그 유닛에 없는 번호, 죽은 유닛, 끝난 전투에는 아무 일도 하지 않고 false 다.
        /// </summary>
        public bool RemoveModifier(BattleUnit target, int modifierId, BattleUnit actor = null, SourceRef? sourceRef = null)
        {
            ThrowIfCannotModify(nameof(RemoveModifier), target, actor);
            if (IsOver || !target.IsAlive) return false;

            var index = target.Buffs.FindIndex(buff => buff.Key == modifierId);
            if (index < 0) return false;

            var stat = target.Buffs[index].Value.Stat;
            target.Buffs.RemoveAt(index);
            Recalculate(target, stat, actor, sourceRef);
            return true;
        }

        private void ThrowIfCannotModify(string name, BattleUnit target, BattleUnit actor)
        {
            if (!_inStep) throw new InvalidOperationException(name + " is allowed only from a trigger or a rule");
            ThrowIfBroken();
            ThrowIfSelecting();
            ThrowIfForeign(target, actor);
        }

        /// <summary>
        /// 스탯을 다시 계산하고, 줄어든 최대치에 맞춰 HP 와 에너지를 자른다. 최대 HP 는 1 이상이라 이 일로 죽지 않는다.
        /// </summary>
        internal void Recalculate(BattleUnit target, StatType stat, BattleUnit actor, SourceRef? sourceRef)
        {
            var before = target.Stats[stat];
            target.RecalculateStats();
            var after = target.Stats[stat];
            if (after.Tenths == before.Tenths) return;

            target.CurrentHp = Math.Min(target.CurrentHp, target.MaxHp);
            Record(EventType.StatChanged, actor?.UnitId, target.UnitId, sourceRef,
                new StatChangedPayload(stat, before, after, stat == StatType.Hp ? target.CurrentHp : (int?)null));
            if (target.Energy.HasValue) SetEnergy(target, target.Energy.Value, actor, sourceRef);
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
                ChangeFocus(DefaultTargetId(), FocusSource.Default);
                Fire(TriggerType.BattleStart);
                _passives.FireAll(SkillTrigger.OnBattleStart);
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
                .OrderByDescending(unit => unit.Stats[StatType.Spd].Whole)
                .Select(unit => unit.UnitId)
                .ToReadOnlyView();
            State.TurnIndex = 0;
            _nextIndex = 0;

            Record(EventType.RoundStarted, null, null, null, new RoundStartedPayload(State.Round, State.TurnQueue));
            Fire(TriggerType.RoundStart);
            _passives.FireAll(SkillTrigger.OnRoundStart);
        }

        private void EndRound()
        {
            State.Phase = Phase.RoundEnd;
            Fire(TriggerType.RoundEnd);
            _passives.FireAll(SkillTrigger.OnEveryNRounds);
            if (IsOver) return;

            if (State.Round >= State.MaxRounds) End(Result.Lose, EndReason.RoundLimit);
            else StartRound();
        }

        private void TakeTurn(BattleUnit unit)
        {
            State.Phase = Phase.TurnStart;
            Record(EventType.TurnStarted, unit.UnitId);
            var dots = _statuses.StartTurn(unit);
            _passives.StartTurn();
            Fire(TriggerType.TurnStart, unit);
            _statuses.Tick(unit, dots);
            _passives.Fire(SkillTrigger.OnTurnStart, unit);
            if (IsOver || !unit.IsAlive) return;

            State.Phase = Phase.EnergyGain;
            ChangeEnergy(unit, unit.Stats[StatType.EnergyGainPerTurn].Whole, unit);

            var blocker = _statuses.Blocker(unit);
            if (blocker != null)
            {
                Record(EventType.ActionSkipped, unit.UnitId, null, null, new ActionSkippedPayload(blocker.Def.Id));
                EndTurn(unit);
                return;
            }

            State.Phase = Phase.ActionSelect;
            if (unit == Player && !State.AutoBattle)
            {
                _waiting = true;
                return;
            }

            ActAndEndTurn(unit);
        }

        private void ActAndEndTurn(BattleUnit unit)
        {
            Act(unit);
            if (!IsOver && unit.IsAlive) EndTurn(unit);
        }

        private void EndTurn(BattleUnit unit)
        {
            State.Phase = Phase.TurnEnd;
            // 다른 시점과 달리 패시브가 먼저고, 구독은 남은 턴을 줄인 뒤다.
            _passives.Fire(SkillTrigger.OnTurnEnd, unit);
            if (IsOver || !unit.IsAlive) return;

            _statuses.CountDown(unit);
            Fire(TriggerType.TurnEnd, unit);
        }

        private void Act(BattleUnit unit)
        {
            var skill = Choose(unit, out var chosenBy);
            var action = skill == null ? ActionType.BasicAttack : ActionType.Skill;

            var energyBefore = unit.Energy;
            if (skill != null)
            {
                unit.Energy -= skill.Def.Cost;
                skill.UsesThisBattle++;
            }

            State.Phase = Phase.Targeting;
            var rule = chosenBy == Chooser.Manual ? TargetRule.Focus : TargetRule.Default;
            var targets = new TargetSelection(this, unit, skill?.Def.TargetType ?? TargetType.SingleEnemy, null, rule);
            var targetIds = targets.Choose();
            BeginActivation(ActivationKind.Action, skill?.InstanceId);
            Record(EventType.ActionChosen, unit.UnitId, null, null,
                new ActionChosenPayload(action, skill?.InstanceId, targetIds, energyBefore, unit.Energy, chosenBy));

            _action = (unit, rule);
            Fire(TriggerType.BeforeAction, unit);
            if (skill == null || skill.Def.DealsDamage) _passives.Fire(SkillTrigger.OnAttack, unit, LivingOpponents(unit, targets), action);

            var kills = 0;
            if (!IsOver && unit.IsAlive)
            {
                State.Phase = Phase.Resolve;
                Confirm(targets);
                kills = skill == null ? _effects.BasicAttack(unit, targets) : _effects.Run(unit, skill, targets);
            }

            if (skill == null) ChangeEnergy(unit, unit.Stats[StatType.EnergyGainPerBasic].Whole, unit);

            Fire(TriggerType.AfterAction, unit);
            _passives.Fire(SkillTrigger.OnAfterAction, unit, LivingOpponents(unit, targets), action);
            for (var kill = 0; kill < kills; kill++) _passives.Fire(SkillTrigger.OnKill, unit, null, action);
            _action = null;

            if (!IsOver) CheckVictory();
            EndActivation();
        }

        /// <summary>패시브의 ActionTarget 이 가리키는 유닛. 행동의 대상 중 살아 있는 상대다.</summary>
        private static IReadOnlyList<BattleUnit> LivingOpponents(BattleUnit unit, TargetSelection targets)
        {
            return targets.Remaining().Where(target => target.Side != unit.Side).ToArray();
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

            if (unit.Energy == null)
            {
                chosenBy = null;
                return null;
            }

            SkillInstance pattern = null;
            if (unit != Player && Ask(() => _rules.TryGetPattern(this, unit, out pattern)))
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

        /// <summary>생존 적 중 맨 앞. 없으면 null.</summary>
        private int? DefaultTargetId() => State.UnitList.FirstOrDefault(unit => unit.Side == Side.Enemy && unit.IsAlive)?.UnitId;

        /// <summary>포커스를 바꾸는 단 하나의 창구.</summary>
        private void ChangeFocus(int? unitId, FocusSource reason)
        {
            var from = State.Focus.UnitId;
            State.Focus = new FocusState(unitId, reason);
            Record(EventType.FocusChanged, payload: new FocusChangedPayload(from, unitId, reason));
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
            foreach (var unit in State.UnitList) _statuses.Clear(unit, StatusRemoval.BattleEnd);
            Record(EventType.BattleEnded, null, null, null, new BattleEndedPayload(result, reason, State.Round));
        }

        /// <summary>
        /// 결과가 정해지면 BattleEnd 가 아닌 시점의 남은 콜백은 부르지 않는다.
        /// 피격 시는 살아 있는 유닛의 일이라, 앞의 콜백이 그 유닛을 죽이면 남은 콜백도 부르지 않는다.
        /// </summary>
        private void Fire(TriggerType trigger, BattleUnit unit = null, BattleUnit source = null)
        {
            if (!_subscribers.TryGetValue(trigger, out var list)) return;

            foreach (var callback in list)
            {
                if (_broken || (IsOver && trigger != TriggerType.BattleEnd)) break;
                if (trigger == TriggerType.HitTaken && !unit.IsAlive) break;
                try
                {
                    BeginActivation(ActivationKind.Trigger, null, callbackTrigger: trigger);
                    callback(trigger, unit, source);
                    EndActivation();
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

        /// <summary>스킬이 한 일을 남긴다. 주인이 행위자이고 발동 주체는 스킬이 정한다.</summary>
        internal void RecordSkill(EventType type, SkillInstance skill, BattleUnit target, object payload)
        {
            Record(type, skill.OwnerUnitId, target?.UnitId, skill.SourceRef, payload);
        }

        /// <summary>
        /// 발동 하나를 연다. EndActivation 으로 닫을 때까지 기록한 이벤트가 이 발동의 것이다.
        /// 예외가 나면 닫지 않지만, 그 전투는 더 나아가지 않으므로 남은 발동은 쓰이지 않는다.
        /// </summary>
        internal void BeginActivation(ActivationKind kind, int? skillInstanceId, SkillTrigger? passiveTrigger = null,
            TriggerType? callbackTrigger = null, int? statusInstanceId = null)
        {
            var parent = _activations.Count == 0 ? (int?)null : _activations[_activations.Count - 1].Id;
            _activations.Add(new Activation(_nextActivationId++, parent, kind, skillInstanceId, statusInstanceId, passiveTrigger, callbackTrigger));
        }

        /// <summary>상태 하나의 틱이나 만료를 연다.</summary>
        internal void BeginStatus(StatusInstance status) => BeginActivation(ActivationKind.Status, status.Skill.InstanceId, statusInstanceId: status.InstanceId);

        internal void EndActivation() => _activations.RemoveAt(_activations.Count - 1);

        /// <summary>가장 안쪽 발동이 스킬 효과 목록의 index 번째 효과를 실행한다. 일반 공격은 0 이다.</summary>
        internal void BeginEffect(int index)
        {
            var current = _activations[_activations.Count - 1];
            current.Effect = index;
            current.Hit = null;
        }

        /// <summary>가장 안쪽 발동의 피해 효과가 hit 번째 히트를 시작한다.</summary>
        internal void BeginHit(int hit) => _activations[_activations.Count - 1].Hit = hit;

        /// <summary>가장 안쪽 발동이 효과를 마쳤다.</summary>
        internal void EndEffect()
        {
            var current = _activations[_activations.Count - 1];
            current.Effect = null;
            current.Hit = null;
        }

        private void Record(EventType type, int? actorId = null, int? targetId = null, SourceRef? sourceRef = null, object payload = null)
        {
            var origin = _activations.Count == 0 ? null : _activations[_activations.Count - 1].Origin();
            State.EventList.Add(new BattleEvent(State.EventList.Count + 1, type, actorId, targetId, sourceRef, payload, origin));
        }

        /// <summary>열려 있는 발동 하나와 그 안에서 지금 실행 중인 효과와 히트.</summary>
        private sealed class Activation
        {
            private readonly int? _parentId;
            private readonly ActivationKind _kind;
            private readonly int? _skillInstanceId;
            private readonly int? _statusInstanceId;
            private readonly SkillTrigger? _passiveTrigger;
            private readonly TriggerType? _callbackTrigger;

            public Activation(int id, int? parentId, ActivationKind kind, int? skillInstanceId, int? statusInstanceId,
                SkillTrigger? passiveTrigger, TriggerType? callbackTrigger)
            {
                Id = id;
                _parentId = parentId;
                _kind = kind;
                _skillInstanceId = skillInstanceId;
                _statusInstanceId = statusInstanceId;
                _passiveTrigger = passiveTrigger;
                _callbackTrigger = callbackTrigger;
            }

            public int Id { get; }
            public int? Effect { get; set; }
            public int? Hit { get; set; }

            public EventOrigin Origin() => new EventOrigin(Id, _parentId, _kind, _skillInstanceId, _statusInstanceId, _passiveTrigger, _callbackTrigger, Effect, Hit);
        }
    }
}
