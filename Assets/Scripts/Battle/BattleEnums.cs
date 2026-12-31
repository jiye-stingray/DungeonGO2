namespace DungeonGO2.Battle
{
    public enum Side { Ally, Enemy }

    public enum UnitType { Player, Normal, Elite, Boss }

    public enum Phase { TurnStart, EnergyGain, ActionSelect, Targeting, Resolve, TurnEnd, RoundEnd }

    public enum Result { None, Win, Lose }

    public enum EndReason { None, EnemiesDefeated, PlayerDied, RoundLimit }

    public enum EventType { RoundStarted, TurnStarted, ActionChosen, Damaged, UnitDied, BattleEnded, EnergyChanged, TargetsResolved, FocusChanged, StatChanged, Miss, ShieldBroken }

    public enum TriggerType { BattleStart, RoundStart, TurnStart, BeforeAction, AfterAction, TurnEnd, RoundEnd, UnitDied, HitTaken, BattleEnd }

    public enum ActionType { BasicAttack, Skill }

    public enum Chooser { Manual, AutoBattle, Pattern }

    public enum SkillPriority { HighestCost, LowestCost, Sequential }

    /// <summary>행동과 효과가 대상을 고르는 방식. Enemy 는 행위자의 상대 진영이다.</summary>
    public enum TargetType { SingleEnemy, AllEnemies, RandomEnemy, LowestHpEnemy, Self, Attacker }

    /// <summary>포커스를 정한 주체. Default 는 전투 시작과 재설정.</summary>
    public enum FocusSource { Default, PlayerTap }

    /// <summary>SingleEnemy 의 1차 대상을 고르는 규칙. Default 는 생존 적 중 맨 앞.</summary>
    public enum TargetRule { Focus, Default }

    /// <summary>임시 목록. 스킬의 효과.</summary>
    public enum EffectType { Damage, Heal }

    public enum SourceKind { Unit, Companion, Equipment }

    public enum StepResult { Advanced, WaitingForInput, Ended }
}
