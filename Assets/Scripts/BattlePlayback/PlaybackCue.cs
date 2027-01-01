using System.Collections.Generic;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>화면이 하는 동작 하나.</summary>
    public enum CueKind
    {
        /// <summary>라운드가 시작된다. 잠깐 멈춘다.</summary>
        RoundStart,
        /// <summary>유닛의 턴이 시작된다. 그 유닛이 살짝 뛴다.</summary>
        TurnStart,
        /// <summary>유닛이 상대 쪽으로 짧게 돌진했다 돌아온다.</summary>
        Lunge,
        /// <summary>맞아서 깜빡이고 숫자가 뜬다.</summary>
        Hit,
        /// <summary>빗나가서 피하고 MISS 가 뜬다.</summary>
        Miss,
        /// <summary>쉴드가 깨지는 이펙트.</summary>
        ShieldBreak,
        /// <summary>깜빡이다 사라진다.</summary>
        Death,
        /// <summary>최대 HP 가 바뀌어 HP 가 잘렸다. 보이는 동작은 없다.</summary>
        HpSet,
        /// <summary>HP 를 회복해 초록 숫자가 뜬다.</summary>
        Heal,
        /// <summary>쉴드를 얻어 쉴드가 모이는 이펙트와 청록 숫자가 뜬다.</summary>
        ShieldGain,
        /// <summary>시한 쉴드가 끝나 쉴드가 줄었다. 쉴드 깨짐 이펙트가 뜨고 숫자는 없다.</summary>
        ShieldLoss,
        /// <summary>전투가 끝났다.</summary>
        BattleEnd
    }

    /// <summary>
    /// 재생의 동작 하나와 그 뒤의 유닛 값. 값은 이벤트에 적힌 것만 옮긴다.
    /// </summary>
    public sealed class PlaybackCue
    {
        private PlaybackCue(CueKind kind, int seq, int? unitId)
        {
            Kind = kind;
            Seq = seq;
            UnitId = unitId;
            TargetIds = ReadOnlyItems.Of(new int[0]);
        }

        public CueKind Kind { get; private set; }
        /// <summary>이 동작을 만든 이벤트의 번호. ShieldBreak 는 ShieldBroken, Hit 는 Damaged 의 번호다.</summary>
        public int Seq { get; private set; }
        /// <summary>움직이는 유닛. Lunge 는 공격자, TurnStart 는 턴의 주인, 나머지는 값이 바뀌는 유닛이다.</summary>
        public int? UnitId { get; private set; }
        /// <summary>Lunge 가 향하는 상대.</summary>
        public IReadOnlyList<int> TargetIds { get; private set; }
        /// <summary>펫의 스킬이 낸 Lunge 면 그 펫의 번호(BattleCompanion.CompanionId). 이때 UnitId 인 주인은 제자리에 있고 펫이 돌진한다.</summary>
        public int? CompanionId { get; private set; }
        public int Round { get; private set; }
        /// <summary>쉴드가 막기 전의 피해.</summary>
        public int Damage { get; private set; }
        public int ShieldAbsorbed { get; private set; }
        /// <summary>HP 로 간 피해.</summary>
        public int HpDamage { get; private set; }
        public bool IsCrit { get; private set; }
        /// <summary>Heal, ShieldGain, ShieldLoss 로 실제로 바뀐 양. 이벤트의 applied 이고 넘친 양은 들지 않는다. ShieldLoss 는 음수다.</summary>
        public int Applied { get; private set; }
        /// <summary>Hit, HpSet, Heal 뒤의 HP.</summary>
        public int HpAfter { get; private set; }
        /// <summary>HpSet 뒤의 최대 HP.</summary>
        public int MaxHpAfter { get; private set; }
        /// <summary>Hit, ShieldGain, ShieldLoss 뒤의 쉴드.</summary>
        public int ShieldAfter { get; private set; }
        public Result Result { get; private set; }

        internal static PlaybackCue RoundStart(int seq, int round) => new PlaybackCue(CueKind.RoundStart, seq, null) { Round = round };

        internal static PlaybackCue TurnStart(int seq, int unitId) => new PlaybackCue(CueKind.TurnStart, seq, unitId);

        internal static PlaybackCue Lunge(int seq, int actorId, IReadOnlyList<int> targetIds, int? companionId = null) =>
            new PlaybackCue(CueKind.Lunge, seq, actorId) { TargetIds = ReadOnlyItems.Of(targetIds), CompanionId = companionId };

        internal static PlaybackCue Hit(int seq, int targetId, DamageResult damage, int shieldAfter) =>
            new PlaybackCue(CueKind.Hit, seq, targetId)
            {
                Damage = damage.FinalDamage,
                ShieldAbsorbed = damage.ShieldAbsorbed,
                HpDamage = damage.HpDamage,
                IsCrit = damage.IsCrit,
                HpAfter = damage.TargetHpAfter,
                ShieldAfter = shieldAfter
            };

        internal static PlaybackCue Miss(int seq, int targetId) => new PlaybackCue(CueKind.Miss, seq, targetId);

        internal static PlaybackCue ShieldBreak(int seq, int targetId) => new PlaybackCue(CueKind.ShieldBreak, seq, targetId);

        internal static PlaybackCue Death(int seq, int unitId) => new PlaybackCue(CueKind.Death, seq, unitId);

        internal static PlaybackCue HpSet(int seq, int unitId, StatChangedPayload stat) =>
            new PlaybackCue(CueKind.HpSet, seq, unitId) { HpAfter = stat.Hp.Value, MaxHpAfter = stat.After.Whole };

        internal static PlaybackCue Heal(int seq, int unitId, HealedPayload healed) =>
            new PlaybackCue(CueKind.Heal, seq, unitId) { Applied = healed.Applied, HpAfter = healed.Hp };

        internal static PlaybackCue ShieldGain(int seq, int unitId, ShieldChangedPayload shield) =>
            new PlaybackCue(CueKind.ShieldGain, seq, unitId) { Applied = shield.Applied, ShieldAfter = shield.Shield };

        internal static PlaybackCue ShieldLoss(int seq, int unitId, ShieldChangedPayload shield) =>
            new PlaybackCue(CueKind.ShieldLoss, seq, unitId) { Applied = shield.Applied, ShieldAfter = shield.Shield };

        internal static PlaybackCue BattleEnd(int seq, Result result) => new PlaybackCue(CueKind.BattleEnd, seq, null) { Result = result };
    }

    /// <summary>함께 시작하는 동작들. 전체 공격의 피격처럼 한꺼번에 보인다.</summary>
    public sealed class PlaybackGroup
    {
        internal PlaybackGroup(IEnumerable<PlaybackCue> cues)
        {
            Cues = ReadOnlyItems.Of(cues);
        }

        public IReadOnlyList<PlaybackCue> Cues { get; }
    }

    /// <summary>재생이 알지 못해 건너뛴 이벤트.</summary>
    public readonly struct SkippedEvent
    {
        public SkippedEvent(int seq, string type)
        {
            Seq = seq;
            Type = type;
        }

        public int Seq { get; }
        public string Type { get; }

        public override string ToString() => Seq + " " + Type;
    }
}
