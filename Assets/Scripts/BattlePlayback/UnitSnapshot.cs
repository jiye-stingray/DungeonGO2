namespace DungeonGO2.Battle.Playback
{
    /// <summary>재생이 보여 주는 유닛 하나의 한 순간. 전투 규칙의 유닛에서 읽기만 한다.</summary>
    public sealed class UnitSnapshot
    {
        public UnitSnapshot(int unitId, Side side, UnitType unitType, string sourceId, int slotIndex, int maxHp, int hp, int shield, bool isAlive)
        {
            UnitId = unitId;
            Side = side;
            UnitType = unitType;
            SourceId = sourceId;
            SlotIndex = slotIndex;
            MaxHp = maxHp;
            Hp = hp;
            Shield = shield;
            IsAlive = isAlive;
        }

        public int UnitId { get; }
        public Side Side { get; }
        public UnitType UnitType { get; }
        public string SourceId { get; }
        public int SlotIndex { get; }
        public int MaxHp { get; }
        public int Hp { get; }
        public int Shield { get; }
        public bool IsAlive { get; }

        public static UnitSnapshot Of(BattleUnit unit)
        {
            return new UnitSnapshot(unit.UnitId, unit.Side, unit.UnitType, unit.SourceId, unit.SlotIndex, unit.MaxHp, unit.CurrentHp, unit.Shield, unit.IsAlive);
        }

        internal UnitSnapshot With(int hp, int shield, bool isAlive) => With(MaxHp, hp, shield, isAlive);

        internal UnitSnapshot With(int maxHp, int hp, int shield, bool isAlive)
        {
            return new UnitSnapshot(UnitId, Side, UnitType, SourceId, SlotIndex, maxHp, hp, shield, isAlive);
        }

        /// <summary>이 유닛이 동작을 받은 뒤. 이 유닛의 동작이 아니거나 값을 바꾸지 않는 동작이면 그대로다.</summary>
        public UnitSnapshot After(PlaybackCue cue)
        {
            if (cue.UnitId != UnitId) return this;

            switch (cue.Kind)
            {
                case CueKind.Hit: return With(cue.HpAfter, cue.ShieldAfter, IsAlive);
                case CueKind.ShieldBreak: return With(Hp, 0, IsAlive);
                case CueKind.Death: return With(Hp, Shield, false);
                case CueKind.HpSet: return With(cue.MaxHpAfter, cue.HpAfter, Shield, IsAlive);
                case CueKind.Heal: return With(cue.HpAfter, Shield, IsAlive);
                case CueKind.ShieldGain:
                case CueKind.ShieldLoss: return With(Hp, cue.ShieldAfter, IsAlive);
                default: return this;
            }
        }

        /// <summary>재생이 바꾸는 값(최대 HP, HP, 쉴드, 생존)만 적는다.</summary>
        public override string ToString() => $"unit {UnitId} hp={Hp}/{MaxHp} shield={Shield} alive={IsAlive}";
    }
}
