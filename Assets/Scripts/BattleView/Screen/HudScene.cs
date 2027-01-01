using System.Collections.Generic;
using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>화면에서 누를 수 있는 것.</summary>
    public enum HudButton { None, Attack, Skill0, Skill1, Skill2, Skill3, Speed, Auto, Continue, Retry, Exit, Pick, Relic }

    /// <summary>스킬 칸 하나.</summary>
    public sealed class SkillSlotView
    {
        public int? InstanceId;
        public string SkillId;
        public string Name;
        public int Cost;
        public bool Locked;
        public bool AllEnemies;
        public bool Affordable;
    }

    /// <summary>패시브 칸 하나.</summary>
    public sealed class PassiveView
    {
        public int InstanceId;
        public string SkillId;
        public bool FromPet;
        /// <summary>펫의 배틀 스킬이면 그 펫의 그림. 칸에 스킬 아이콘 대신 그린다.</summary>
        public Sprite PetSprite;
        /// <summary>펫의 배틀 스킬이 다음에 발동할 때까지 남은 라운드. 이번 라운드 끝에 발동하면 1 이다. 펫이 아니면 null.</summary>
        public int? RoundsLeft;
        public bool Lit;
    }

    /// <summary>전장에 선 펫 하나. 그림은 재생이 그리고, HUD 는 발밑 표시만 그린다.</summary>
    public sealed class CompanionView
    {
        public int CompanionId;
        public int Slot;
        /// <summary>발 가운데(캔버스).</summary>
        public Vector2Int Feet;
        /// <summary>누를 자리. 돌진해 나간 자리까지 든다.</summary>
        public RectInt Tap;
    }

    /// <summary>결과 창에 보일 값.</summary>
    public sealed class ResultView
    {
        public Result Result;
        public EndReason Reason;
        public int Round;
        public int EnemiesLeft;
        /// <summary>임시 보상. 보상 시스템이 생기면 바꾼다.</summary>
        public int Reward;
        /// <summary>진 판을 "다시"로 되돌릴 수 있다. 아니면 진 판도 "계속" 하나다(런 도중).</summary>
        public bool CanRetry = true;
    }

    /// <summary>판 고르기 목록 한 줄.</summary>
    public sealed class PickView
    {
        public string Label;
        public string Detail;
    }

    /// <summary>
    /// 한 프레임에 그릴 HUD 의 모든 값. 화면 흐름(BattleScreen)이 채우고 BattleHudPainter 가 그린다.
    /// 유닛의 HP·쉴드·생존은 재생 모델, 나머지 전투 값은 재생이 보여 준 이벤트까지의 HudFrame 이다.
    /// </summary>
    public sealed class HudScene
    {
        public IReadOnlyList<UnitSnapshot> Units;
        public HudFrame Hud;
        /// <summary>unitId → 서 있는 그림(첫 대기 프레임).</summary>
        public IReadOnlyDictionary<int, Sprite> UnitSprites;
        /// <summary>unitId → 발 가운데(캔버스).</summary>
        public IReadOnlyDictionary<int, Vector2Int> Feet;
        /// <summary>unitId → 그 유닛의 모든 프레임을 합친 불투명 상자(뒤집기 전). HUD 자리를 이것으로 잰다.</summary>
        public IReadOnlyDictionary<int, SpriteBox> UnitBoxes;
        /// <summary>장착 칸 순서의 펫. 없으면 비어 있다.</summary>
        public IReadOnlyList<CompanionView> Companions = new CompanionView[0];
        public List<PassiveView> Passives = new List<PassiveView>();
        public SkillSlotView[] Slots = new SkillSlotView[0];
        public int Speed = 1;
        public bool AutoBattle;
        public bool WaitingForInput;
        public HudButton Pressed;
        public string Hint = "";
        /// <summary>에너지가 모자랄 때의 알림 두 줄. 없으면 null.</summary>
        public string[] Toast;
        /// <summary>유닛 위에 잠깐 뜨는 글자(행동 불가 등). unitId → 글자.</summary>
        public Dictionary<int, string> Notices = new Dictionary<int, string>();
        public ResultView Result;
        /// <summary>판 고르기 목록. null 이면 보이지 않는다.</summary>
        public IReadOnlyList<PickView> Picks;
        /// <summary>위 막대 아래 벽 위에 얻은 순서로 놓는 유물 칸. 모험 밖의 판이면 비어 있다.</summary>
        public IReadOnlyList<RelicBadge> Relics = new RelicBadge[0];
        /// <summary>발동해 반짝이는 유물 칸(Relics 의 순서).</summary>
        public ISet<int> RelicLit = new HashSet<int>();
        /// <summary>설명 창을 연 유물 칸. 없으면 -1.</summary>
        public int OpenRelic = -1;
        public int PickPressed = -1;
    }
}
