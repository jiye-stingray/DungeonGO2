namespace DungeonGO2.Battle
{
    public enum Side { Ally, Enemy }

    public enum UnitType { Player, Normal, Elite, Boss }

    public enum Phase { TurnStart, EnergyGain, ActionSelect, Targeting, Resolve, TurnEnd, RoundEnd }

    public enum Result { None, Win, Lose }

    public enum EndReason { None, EnemiesDefeated, PlayerDied, RoundLimit }

    public enum EventType { RoundStarted, TurnStarted, ActionChosen, Damaged, UnitDied, BattleEnded, EnergyChanged, TargetsResolved, FocusChanged, StatChanged, Miss, ShieldBroken, PassiveTriggered, Healed, ShieldChanged, StatusApplied, StatusTicked, StatusExpired, StatusRemoved, ActionSkipped }

    public enum TriggerType { BattleStart, RoundStart, TurnStart, BeforeAction, AfterAction, TurnEnd, RoundEnd, UnitDied, HitTaken, BattleEnd }

    public enum ActionType { BasicAttack, Skill }

    public enum Chooser { Manual, AutoBattle, Pattern }

    public enum SkillPriority { HighestCost, LowestCost, Sequential }

    /// <summary>
    /// 자동전투가 플레이어의 에너지를 쓰는 때. SaveForHighestCost 는 상한 안의 가장 비싼 능동 스킬 코스트까지 일반 공격으로 모은 뒤 쓴다.
    /// Rotate 는 이 판에서 가장 덜 쓴 능동 스킬을 목표로 모았다 써서 가진 스킬을 돌아가며 쓴다(AutoBattlePolicy.RotateGoal).
    /// </summary>
    public enum EnergyUse { Immediate, SaveForHighestCost, Rotate }

    /// <summary>
    /// 행동과 효과가 대상을 고르는 방식. Enemy 는 행위자의 상대 진영이다.
    /// 뒤의 둘은 패시브 전용이고 트리거가 대상을 준다. Attacker 는 방금 때린 유닛, ActionTarget 은 발동시킨 행동의 대상 중 살아 있는 상대다.
    /// </summary>
    public enum TargetType { SingleEnemy, AllEnemies, RandomEnemy, LowestHpEnemy, Self, Attacker, ActionTarget }

    /// <summary>포커스를 정한 주체. Default 는 전투 시작과 재설정.</summary>
    public enum FocusSource { Default, PlayerTap }

    /// <summary>SingleEnemy 의 1차 대상을 고르는 규칙. Default 는 생존 적 중 맨 앞.</summary>
    public enum TargetRule { Focus, Default }

    /// <summary>스킬의 효과. 뒤의 셋은 이름만 있고 아직 실행할 수 없다.</summary>
    public enum EffectType { Damage, Heal, Shield, ApplyStatus, StatMod, EnergyMod, ExtraBasicAttack, Dispel, Summon }

    /// <summary>Active 는 골라서 쓰고 Passive 는 조건이 맞으면 스스로 발동한다.</summary>
    public enum SkillKind { Active, Passive }

    /// <summary>
    /// 스킬이 발동하는 때. OnSelect 만 능동이다. 행동 뒤에는 OnAfterAction 이 OnKill 보다, 피해 뒤에는 OnHpBelow 가 OnHitTaken 보다 먼저다.
    /// Always 는 발동하지 않고 늘 켜져 있는 패시브다. 효과 없이 조건부 피해만 가진다.
    /// </summary>
    public enum SkillTrigger { OnSelect, OnBattleStart, OnRoundStart, OnTurnStart, OnAttack, OnAfterAction, OnHitTaken, OnKill, OnHpBelow, OnEveryNRounds, OnTurnEnd, Always }

    /// <summary>스킬이 온 곳. 스킬 번호, 슬롯, 같은 트리거의 발동은 이 순서를 따른다.</summary>
    public enum SkillSource { Character, Weapon, Pet, Talent, Run, Monster }

    /// <summary>상태가 만료되기 전에 치워진 까닭. ShieldBroken 은 쉴드가 0 이 된 것이다. Dispel 과 RemovedBy 는 이름만 있다.</summary>
    public enum StatusRemoval { Dispel, Death, BattleEnd, RemovedBy, ShieldBroken }

    public enum SourceKind { Unit, Companion, Equipment }

    /// <summary>이벤트를 낸 발동의 종류. Status 는 상태 하나의 틱이나 만료, Trigger 는 Subscribe 로 등록한 콜백 한 번이다.</summary>
    public enum ActivationKind { Action, Passive, Status, Trigger }

    public enum StepResult { Advanced, WaitingForInput, Ended }
}
