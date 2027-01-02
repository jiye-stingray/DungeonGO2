using System;
using DungeonGO2.Battle;
using DungeonGO2.Hero;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>
    /// 고정한 시작 구성(규칙 6-1)에 얻은 것을 입혀 판의 파티와 전투 밖의 최대 HP 를 만든다(08 조립).
    /// 진행과 저장한 상태의 확인이 같이 쓴다.
    /// </summary>
    internal sealed class AdventurePlayer
    {
        private readonly AdventureData _data;
        private readonly AdventureStart _start;

        /// <summary>시작 구성이 데이터에 없거나 조립되지 않으면 ArgumentException 이다.</summary>
        public AdventurePlayer(AdventureData data, AdventureStart start)
        {
            _data = data ?? throw new ArgumentException("data is null");
            data.CheckStart(start);
            _start = start;
            Rules = data.Rules(start);
        }

        /// <summary>이 시작 구성의 카드 규칙. 캐릭터·무기 스킬은 후보에서 빠진다.</summary>
        public AugmentRules Rules { get; }

        /// <summary>시작 구성에 가진 것의 스킬·보정과 시작 HP 를 넣어 조립한 파티.</summary>
        public Party Assemble(AdventureHand hand, int? startHp)
        {
            var loadout = _data.Loadout(_start);
            loadout.RunSkills = hand.Skills(Rules);
            loadout.RunModifiers = hand.RunModifiers(Rules);
            loadout.StartHp = startHp;
            return PartyAssembler.Assemble(loadout);
        }

        /// <summary>전투 밖의 최대 HP. 펫·카드·유물·이벤트 보정을 모두 얹은 값이다.</summary>
        public int MaxHp(AdventureHand hand)
        {
            var player = Assemble(hand, null).Player;
            return new StatSheet(player.BaseStats, player.Modifiers, _data.StatLimits).Final[StatType.Hp].Whole;
        }
    }
}
