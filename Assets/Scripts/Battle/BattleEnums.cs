namespace DungeonGO2.Battle
{
    public enum Side { Ally, Enemy }

    public enum UnitType { Player, Normal, Elite, Boss }

    public enum Phase { TurnStart, EnergyGain, ActionSelect, Targeting, Resolve, TurnEnd, RoundEnd }

    public enum Result { None, Win, Lose }

    public enum EndReason { None, EnemiesDefeated, PlayerDied, RoundLimit }

    public enum EventType { RoundStarted, TurnStarted, ActionChosen, Damaged, UnitDied, BattleEnded, EnergyChanged }

    public enum TriggerType { BattleStart, RoundStart, TurnStart, BeforeAction, AfterAction, TurnEnd, RoundEnd, UnitDied, BattleEnd }

    public enum ActionType { BasicAttack, Skill }

    public enum Chooser { Manual, AutoBattle, Pattern }

    public enum SkillPriority { HighestCost, LowestCost, Sequential }

    /// <summary>임시 목록. 스킬이 고르는 대상.</summary>
    public enum TargetType { SingleEnemy, AllEnemies, Self }

    /// <summary>임시 목록. 스킬의 효과.</summary>
    public enum EffectType { Damage, Heal }

    public enum SourceKind { Unit, Companion, Equipment }

    public enum StepResult { Advanced, WaitingForInput, Ended }
}
