namespace DungeonGO2.Battle
{
    public enum Side { Ally, Enemy }

    public enum UnitType { Player, Normal, Elite, Boss }

    public enum Phase { TurnStart, EnergyGain, ActionSelect, Targeting, Resolve, TurnEnd, RoundEnd }

    public enum Result { None, Win, Lose }

    public enum EndReason { None, EnemiesDefeated, PlayerDied, RoundLimit }

    public enum EventType { RoundStarted, TurnStarted, ActionChosen, Damaged, UnitDied, BattleEnded }

    public enum TriggerType { BattleStart, RoundStart, TurnStart, BeforeAction, AfterAction, TurnEnd, RoundEnd, UnitDied, BattleEnd }

    public enum ActionType { BasicAttack }

    public enum TieBreak { AllyFirstThenSlot }

    public enum SourceKind { Unit, Companion, Equipment }

    public enum StepResult { Advanced, WaitingForInput, Ended }
}
