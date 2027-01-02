using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.View.Screen;
using UnityEngine;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>
    /// 손으로 채운 모험 화면 값. 시안(mock_adv.py)의 예시값과 같아 시안과 나란히 놓고 비교한다.
    /// 모험 진행 규칙이 들어오기 전 화면을 맞추는 데와 견본 씬에서 쓴다. 게임은 규칙이 알려 준 값으로 같은 모양을 채운다.
    /// </summary>
    public sealed class AdventureSamples
    {
        private readonly AdventureScreenArt _art;

        public AdventureSamples(AdventureScreenArt art)
        {
            _art = art ? art : throw new ArgumentNullException(nameof(art));
        }

        /// <summary>시안 그림 파일 이름 차례(cross_five, cross_boss 와 도전 단계의 여섯은 시안에 없어 AI 가 정한 모양을 보이는 것). 한 화면 안의 상태(단련 목록, 고른 직후, 건너뛰기 한 번, 확인 창)는 그 화면을 띄운 뒤 눌러서 만든다.</summary>
        public static readonly string[] Names =
        {
            "start_run", "start_norun", "start_prev", "start_reset", "start_changed",
            "cross_a_3", "cross_a_2", "cross_a_3b", "cross_five", "cross_boss",
            "event_box", "event_box_result", "event_altar", "event_altar_low", "event_smith", "event_spring", "event_box_three",
            "rest_main", "rest_none", "rest_many", "treasure",
            "relic_two", "relic_one",
            "result_win", "result_lose",
            "start_locked", "start_challenge", "start_challenge_five", "cross_challenge", "result_opened", "result_all"
        };

        /// <summary>그 이름의 그림. 모험 그림, 전투 화면의 스킬·패시브 아이콘, 카드 화면의 스탯 아이콘에서 파일 이름으로 찾는다.</summary>
        public Sprite Icon(string name)
        {
            var battle = _art.Battle;
            return _art.sprites.Select(entry => entry.sprite)
                .Concat(battle.skills.Select(entry => entry.sprite))
                .Concat(battle.passives.Select(entry => entry.sprite))
                .Concat(_art.card.statIcons.Select(entry => entry.icon))
                .FirstOrDefault(sprite => sprite != null && sprite.name == name);
        }

        // ---------------------------------------------------------------- 유물과 런 막대

        private static readonly Dictionary<string, (string Name, string Description, string Icon)> RelicTexts = new Dictionary<string, (string, string, string)>
        {
            ["ember"] = ("불씨 항아리", "전투 시작 때 적 전체에 화상", "icon_relic_ember_jar"),
            ["heart"] = ("데워진 심장", "전투 시작 에너지 +1", "icon_relic_warm_heart"),
            ["hourglass"] = ("모래시계", "4라운드마다 에너지 +2", "icon_relic_hourglass"),
            ["thorn"] = ("가시 갑옷", "맞을 때마다 공격력의 25%로 되받아친다", "icon_relic_thorn_armor"),
            ["fang"] = ("붉은 송곳니", "적을 죽이면 최대 HP의 6% 회복", "icon_relic_red_fang"),
            ["glass"] = ("유리 검", "Atk +40%\n최대 HP -15%", "icon_relic_glass_sword")
        };

        public RelicBadge Relic(string key, string origin = null)
        {
            var (name, description, icon) = RelicTexts[key];
            return new RelicBadge { Id = key, Name = name, Description = description, Icon = _art.Get(icon), Origin = origin };
        }

        /// <summary>전투 화면 유물 줄의 시안 차례(6개).</summary>
        public IReadOnlyList<RelicBadge> BattleRelics(int count) =>
            new[] { "heart", "fang", "glass", "hourglass", "thorn", "ember" }.Take(count)
                .Select(key => Relic(key, key == "glass" ? "얻은 곳: 스테이지 2 엘리트" : null)).ToList();

        public RunBarView Bar(int hp = 640, int coins = 35) => new RunBarView
        {
            Stage = 2, Room = 3, Hp = hp, MaxHp = 1000, Coins = coins,
            Relics = new[] { Relic("heart"), Relic("fang") }
        };

        // ---------------------------------------------------------------- 화면

        public AdventureView Make(string name)
        {
            switch (name)
            {
                case "start_run": return Start(true, SaveNotice.None);
                case "start_norun": return Start(false, SaveNotice.None);
                case "start_prev": return Start(true, SaveNotice.RestoredPrevious);
                case "start_reset": return Start(false, SaveNotice.StartedOver);
                case "start_changed": return Start(false, SaveNotice.RunDiscarded);
                case "cross_a_3":
                    return Crossroad(Door(DoorKind.Battle, "mon_slime_01", "mon_goblin", "mon_goblin"),
                        Door(DoorKind.Elite, "mon_orc_warrior").With("재빠른", Relic("thorn")),
                        Door(DoorKind.Event));
                case "cross_a_2":
                    return Crossroad(Door(DoorKind.Rest), Door(DoorKind.Battle, "mon_skeleton", "mon_masked_orc"));
                case "cross_a_3b":
                    return Crossroad(Door(DoorKind.Treasure), Door(DoorKind.Battle, "mon_masked_orc", "mon_masked_orc"),
                        Door(DoorKind.Elite, "mon_orc_warrior", "mon_goblin").With("독을 품은", Relic("glass")));
                case "cross_five":
                    return Crossroad(Door(DoorKind.Battle, "mon_slime_01", "mon_slime_01", "mon_slime_01", "mon_slime_01", "mon_slime_01"),
                        Door(DoorKind.Elite, "mon_orc_warrior", "mon_goblin").With("독을 품은", null),
                        Door(DoorKind.Rest));
                case "cross_boss":
                    var boss = Crossroad(Door(DoorKind.Boss, "mon_slime_king", "mon_slime_01", "mon_slime_01"));
                    boss.Bar.Stage = 3;
                    boss.Bar.Room = 5;
                    boss.Bar.BossStage = true;
                    boss.Path = new[]
                    {
                        new PathStep { Kind = DoorKind.Battle, State = PathState.Done }, new PathStep { Kind = DoorKind.Treasure, State = PathState.Done },
                        new PathStep { Kind = DoorKind.Elite, State = PathState.Done }, new PathStep { Kind = DoorKind.Rest, State = PathState.Done },
                        new PathStep { Kind = DoorKind.Boss, State = PathState.Now }
                    };
                    return boss;
                case "event_box": return Box(false, false);
                case "event_box_three": return Box(false, true);
                case "event_box_result": return Box(true, false);
                case "event_altar": return Altar(640);
                case "event_altar_low": return Altar(150);
                case "event_spring":
                    return new EventView
                    {
                        Bar = Bar(), Scene = SceneArt.Spring, Title = "오래된 샘", Body = "맑은 물이 고인 샘이다. 바닥에 동전 몇 닢이 반짝인다.",
                        Options = new[]
                        {
                            Option("마신다", ChipPiece.Gold("HP +250 (25%)"), ChipPiece.Plain("640 → 890")),
                            Option("동전을 건진다", ChipPiece.Gold("코인 +20"), ChipPiece.Plain("35 → 55"))
                        }
                    };
                case "event_smith":
                    return new EventView
                    {
                        Bar = Bar(coins: 20), Scene = SceneArt.Smith, Title = "떠돌이 대장장이", Body = "대장장이가 모루를 내려놓는다. 코인을 내면 갑옷을 손봐 준다.",
                        Options = new[]
                        {
                            Off("코인 30 을 낸다", "코인이 모자라다 · 코인 -30"),
                            Option("이야기만 듣는다", ChipPiece.Gold("HP +100 (10%)"), ChipPiece.Plain("640 → 740"))
                        }
                    };
                case "rest_main": return Rest(true);
                case "rest_none": return Rest(false);
                case "rest_many": return Rest(true, 8);
                case "treasure":
                    return new CampView
                    {
                        Bar = Bar(), Scene = SceneArt.OpenChest, Title = "보물 상자", Body = "상자 안에 코인과 물약이 있다. 하나만 챙길 수 있다.",
                        First = new BigChoiceView { Icon = BigIcon.Coins, Name = "코인", Description = "코인 +40", Chips = new[] { ChipPiece.Plain("코인"), ChipPiece.Gold("35 → 75") } },
                        Second = new BigChoiceView
                        {
                            Icon = BigIcon.Potion, Name = "회복", Description = "HP 를 최대의 15% 회복",
                            Chips = new[] { ChipPiece.Plain("HP"), ChipPiece.Gold("640 → 790"), ChipPiece.Plain("/ 1000") }
                        }
                    };
                case "relic_two":
                    return RelicPick(new RelicOfferView { Relic = Relic("glass"), Chips = new[] { ChipPiece.Plain("최대 HP"), ChipPiece.Warning("1000 → 850") } },
                        new RelicOfferView { Relic = Relic("thorn") });
                case "relic_one": return RelicPick(new RelicOfferView { Relic = Relic("hourglass") });
                case "result_win": return Result(true);
                case "result_lose": return Result(false);
                case "start_locked": return Challenged(Start(false, SaveNotice.None), null, 0);
                case "start_challenge": return Challenged(Start(true, SaveNotice.None), 3, 3);
                case "start_challenge_five": return Challenged(Start(true, SaveNotice.None), 4, 3);
                case "cross_challenge":
                    var challenged = (CrossroadView)Make("cross_a_3");
                    challenged.Bar.Challenge = 5;
                    challenged.Bar.Relics = new[] { "heart", "fang", "glass", "hourglass", "thorn", "ember", "heart", "fang", "glass" }.Select(key => Relic(key)).ToList();
                    return challenged;
                case "result_opened":
                    var opened = Result(true);
                    opened.Challenge = 2;
                    opened.Opened = "도전 3단계가 열렸다!";
                    return opened;
                case "result_all":
                    var all = Result(true);
                    all.Challenge = 5;
                    all.Opened = "도전 5단계까지 모두 깼다!";
                    return all;
                default: throw new ArgumentException("모르는 견본: " + name, nameof(name));
            }
        }

        private StartView Start(bool hasRun, SaveNotice notice) => new StartView
        {
            Summary = hasRun ? "스테이지 2 · 방 3 · HP 640/1000" : null,
            Place = "스테이지 2 · 방 3",
            Notice = notice,
            Character = _art.Get("knight_m_idle_anim_f0"),
            Pets = new[] { _art.Get("imp_idle_anim_f0"), _art.Get("angel_idle_anim_f0") }
        };

        /// <summary>도전 단계가 더하는 조건(challenges.json 의 예시값과 같은 글).</summary>
        private static readonly string[] ChallengeAdded =
        {
            "조건 없음", "적 Atk +10%", "전투와 스테이지 뒤의 회복이 절반", "첫 스테이지의 엘리트도 특성을 가진다 · 적 Hp +10%", "적 Hp +15%", "보스가 처음부터 두 번째 단계의 행동으로 싸운다 · 적 Atk +5%"
        };

        /// <summary>시작 화면에 도전 단계 자리를 단다. cleared 는 깬 가장 높은 단계(null 은 깬 적 없음), runChallenge 는 이어할 모험의 단계다.</summary>
        private static StartView Challenged(StartView view, int? cleared, int runChallenge)
        {
            var open = cleared.HasValue ? Math.Min(ChallengeAdded.Length - 1, cleared.Value + 1) : 0;
            view.Challenges = ChallengeAdded.Select((added, level) => new ChallengeRowView
            {
                Level = level, Name = AdventureViewBuilder.ChallengeName(level), Added = added, Open = level <= open
            }).ToList();
            view.OpenUpTo = open;
            view.LockedText = AdventureViewBuilder.ChallengeLockedText;
            view.RunChallenge = view.HasRun ? runChallenge : 0;
            return view;
        }

        private static readonly Dictionary<string, string> MonsterNames = new Dictionary<string, string>
        {
            ["mon_slime_01"] = "슬라임", ["mon_goblin"] = "고블린", ["mon_skeleton"] = "해골", ["mon_masked_orc"] = "가면 오크",
            ["mon_orc_warrior"] = "오크 전사", ["mon_slime_king"] = "슬라임 킹"
        };

        public static DoorView Door(DoorKind kind, params string[] monsters) => new DoorView
        {
            Kind = kind,
            Foes = monsters.Select(id => new FoeView { MonsterId = id, Name = MonsterNames[id] }).ToList()
        };

        private CrossroadView Crossroad(params DoorView[] doors) => new CrossroadView
        {
            Bar = Bar(),
            Doors = doors,
            Path = new[]
            {
                new PathStep { Kind = DoorKind.Battle, State = PathState.Done },
                new PathStep { Kind = DoorKind.Event, State = PathState.Done },
                new PathStep { State = PathState.Now },
                new PathStep { State = PathState.Todo },
                new PathStep { Kind = DoorKind.Elite, State = PathState.Todo }
            }
        };

        private static ChoiceView Option(string label, params ChipPiece[] chips) => new ChoiceView { Label = label, Chips = chips };

        private static ChoiceView Off(string label, string reason) => new ChoiceView { Label = label, Enabled = false, Reason = reason };

        private EventView Box(bool result, bool three)
        {
            var view = new EventView { Bar = result ? Bar(coins: 85) : Bar(), Scene = SceneArt.Mimic, Title = "수상한 상자", Body = "낡은 상자가 놓여 있다. 뚜껑 틈으로 숨소리가 들린다." };
            if (result)
            {
                view.Result = new EventResultView { Headline = "상자를 열었다", Change = "코인 +50", Chips = new[] { ChipPiece.Plain("코인"), ChipPiece.Gold("35 → 85") } };
                return view;
            }

            var options = new List<ChoiceView>
            {
                Option("연다", ChipPiece.Gold("60%"), ChipPiece.Plain("코인 +50"), ChipPiece.Dim("/"), ChipPiece.Gold("40%"), ChipPiece.Warning("일반 전투")),
                Option("지나간다", ChipPiece.Plain("변화 없음"))
            };
            if (three)
                options.Add(Option("발로 찬다 (자리 확인용 예시)", ChipPiece.Gold("50%"), ChipPiece.Plain("코인 +20"), ChipPiece.Dim("/"), ChipPiece.Gold("50%"), ChipPiece.Warning("HP -50")));
            view.Options = options;
            return view;
        }

        private EventView Altar(int hp) => new EventView
        {
            Bar = Bar(hp),
            Scene = SceneArt.BloodAltar,
            Title = "피의 제단",
            Body = "붉은 샘이 끓어오른다. 피를 바치면 힘을 준다고 한다.",
            Options = new[]
            {
                hp > 200
                    ? Option("피를 바친다", ChipPiece.Warning("HP -200 (20%)"), ChipPiece.Gold("Atk +15%"), ChipPiece.Plain("이번 모험"))
                    : Off("피를 바친다", "HP 가 모자라다 · HP -200 (20%)"),
                Option("지나간다", ChipPiece.Plain("변화 없음"))
            }
        };

        private CampView Rest(bool canTrain, int count = 5)
        {
            var rows = new[]
            {
                new TrainRowView { Icon = Icon("icon_skill_venom"), Name = "독침", Level = "Lv1 → Lv2", Chips = new[] { ChipPiece.Gold("피해 80% → 104%") } },
                new TrainRowView { Icon = Icon("icon_skill_shield_bash"), Name = "방패 치기", Level = "Lv2 → 진화", Chips = new[] { ChipPiece.Gold("철벽 치기") } },
                new TrainRowView { Icon = Icon("icon_passive_counter"), Name = "반격", Level = "Lv1 → Lv2", Chips = new[] { ChipPiece.Gold("피해 60% → 78%") } },
                new TrainRowView { Icon = Icon("icon_evo_kill_energy"), Name = "피의 수확", Enabled = false, Reason = "이미 진화했다" },
                new TrainRowView { Icon = Icon("icon_stat_atk"), Name = "공격 단련", Enabled = false, Reason = "스탯 카드는 단련할 수 없다" },
                new TrainRowView { Icon = Icon("icon_skill_cleave"), Name = "전체 베기", Level = "Lv1 → Lv2", Chips = new[] { ChipPiece.Gold("피해 160% → 192%") } },
                new TrainRowView { Icon = Icon("icon_skill_war_cry"), Name = "함성", Level = "Lv1 → Lv2", Chips = new[] { ChipPiece.Gold("보호막 120% → 144%") } },
                new TrainRowView { Icon = Icon("icon_stat_def"), Name = "방어 단련", Enabled = false, Reason = "스탯 카드는 단련할 수 없다" }
            }.Take(count).ToArray();
            var trainable = rows.Count(row => row.Enabled);
            return new CampView
            {
                Bar = Bar(),
                Scene = SceneArt.Campfire,
                Title = "쉼터",
                Body = "모닥불 곁에서 숨을 돌린다. 둘 중 하나만 할 수 있다.",
                First = new BigChoiceView
                {
                    Icon = BigIcon.Potion, Name = "쉬기", Description = "HP 를 최대의 30% 회복",
                    Chips = new[] { ChipPiece.Plain("HP"), ChipPiece.Gold("640 → 940"), ChipPiece.Plain("/ 1000") }
                },
                Second = canTrain
                    ? new BigChoiceView { Icon = BigIcon.Train, Name = "단련", Description = "카드 한 장 레벨 +1", Chips = new[] { ChipPiece.Plain("고를 수 있는 카드"), ChipPiece.Gold($"{trainable}장") } }
                    : new BigChoiceView { Icon = BigIcon.Train, Name = "단련", Description = "카드 한 장 레벨 +1", Enabled = false, Reason = "단련할 카드가 없다" },
                TrainRows = canTrain ? rows : new TrainRowView[0]
            };
        }

        private RelicPickView RelicPick(params RelicOfferView[] offers) => new RelicPickView
        {
            Where = "2-5",
            Offers = offers,
            Owned = new[] { Relic("heart"), Relic("fang") }
        };

        private AdventureResultView Result(bool won)
        {
            var cards = new (string Icon, string Label, string Name)[]
            {
                ("icon_evo_venom", "진화", "맹독침"), ("icon_skill_shield_bash", "Lv2", "방패 치기"), ("icon_passive_counter", "Lv1", "반격"),
                ("icon_passive_kill_energy", "Lv2", "피의 수확"), ("icon_stat_atk", "2개", "공격 단련"), ("icon_stat_hp", "1개", "체력 단련"),
                ("icon_passive_toxic_touch", "Lv1", "독 손길"), ("flask_big_red", "Lv1", "회복약")
            };
            return new AdventureResultView
            {
                Won = won,
                Line = won ? "슬라임 킹을 쓰러뜨렸다" : "스테이지 3 · 방 3 에서 재빠른 오크 전사에게 쓰러졌다",
                RoomsGone = won ? 15 : 13,
                Cards = cards.Select(card => new ResultCardView
                {
                    Icon = Icon(card.Icon), Label = card.Label, Evolved = card.Label == "진화", Name = card.Name, Description = "견본 카드 설명"
                }).ToList(),
                Relics = new[] { Relic("heart"), Relic("fang"), Relic("glass") }
            };
        }
    }

    internal static class DoorViewExtensions
    {
        public static DoorView With(this DoorView door, string trait, RelicBadge relic)
        {
            door.Trait = trait;
            door.Relic = relic;
            return door;
        }
    }
}
