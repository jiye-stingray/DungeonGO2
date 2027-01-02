using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Relics;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using DungeonGO2.Hero;
using DungeonGO2.Run;
using UnityEngine;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>
    /// 모험 세션의 값을 화면의 보기 값으로 옮긴다. 숫자는 모두 세션의 창구(Preview, EventOptions, PreviewTrain 등)가 준 것이고,
    /// 여기서는 글자와 그림만 고른다. 규칙을 다시 계산하지 않는다.
    /// </summary>
    public sealed class AdventureViewBuilder
    {
        private readonly AdventureScreenArt _art;
        private readonly AugmentTexts _texts;

        public AdventureViewBuilder(AdventureScreenArt art, AugmentTexts texts)
        {
            _art = art ? art : throw new ArgumentNullException(nameof(art));
            _texts = texts ?? throw new ArgumentNullException(nameof(texts));
        }

        /// <summary>지금 방의 "스테이지-방"("2-3"). 둘 다 1 부터다.</summary>
        public static string Where(AdventureSession adventure)
        {
            var depth = Math.Min(adventure.Depth, adventure.Chapter.LastDepth);
            return $"{adventure.Chapter.StageOf(depth) + 1}-{adventure.Chapter.RoomInStage(depth) + 1}";
        }

        /// <summary>"스테이지 2 · 방 3"</summary>
        public static string Place(AdventureSession adventure)
        {
            var depth = Math.Min(adventure.Depth, adventure.Chapter.LastDepth);
            return $"스테이지 {adventure.Chapter.StageOf(depth) + 1} · 방 {adventure.Chapter.RoomInStage(depth) + 1}";
        }

        // ---------------------------------------------------------------- 공통

        public RunBarView Bar(AdventureSession a)
        {
            var depth = Math.Min(a.Depth, a.Chapter.LastDepth);
            return new RunBarView
            {
                Stage = a.Chapter.StageOf(depth) + 1,
                Room = a.Chapter.RoomInStage(depth) + 1,
                RoomCount = a.Chapter.RoomsPerStage,
                BossStage = a.Chapter.StageOf(depth) == a.Chapter.StageCount - 1,
                Coins = a.Coins,
                Hp = a.Hp,
                MaxHp = a.MaxHp,
                Relics = Relics(a),
                Challenge = a.State.Challenge
            };
        }

        /// <summary>도전 단계의 이름. 0 은 "보통", 나머지는 "3단계".</summary>
        public static string ChallengeName(int level) => level == 0 ? "보통" : level + "단계";

        /// <summary>런 막대의 단계 표시. 0 은 "보통", 나머지는 "도전 3".</summary>
        public static string ChallengeBadge(int level) => level == 0 ? "보통" : "도전 " + level;

        /// <summary>결과 창 위 판의 단계 표시. 0 은 "보통", 나머지는 "도전 3단계".</summary>
        public static string ChallengeTitle(int level) => level == 0 ? "보통" : $"도전 {level}단계";

        public IReadOnlyList<RelicBadge> Relics(AdventureSession a) => a.Relics.Select(owned => Badge(owned.Relic, Origin(a, owned.Depth))).ToList();

        public RelicBadge Badge(RelicDef relic, string origin) => new RelicBadge
        {
            Id = relic.Id,
            Icon = _art.Get(relic.IconKey),
            Name = relic.Name,
            Description = relic.Description,
            Origin = origin,
            PassiveSkillIds = relic.Passives.Select(skill => skill.Id).ToList()
        };

        private static string Origin(AdventureSession a, int depth)
        {
            var room = a.Rooms.FirstOrDefault(r => r.Depth == depth);
            var kind = room == null ? "" : " " + KindName(room.Kind);
            return $"얻은 곳: 스테이지 {a.Chapter.StageOf(depth) + 1}{kind}";
        }

        private static string KindName(RoomKind kind)
        {
            switch (kind)
            {
                case RoomKind.Elite: return "엘리트";
                case RoomKind.Boss: return "보스";
                case RoomKind.Event: return "이벤트";
                case RoomKind.Treasure: return "보물";
                case RoomKind.Rest: return "쉼터";
                default: return "전투";
            }
        }

        public static DoorKind DoorKindOf(RoomKind kind)
        {
            switch (kind)
            {
                case RoomKind.Elite: return DoorKind.Elite;
                case RoomKind.Boss: return DoorKind.Boss;
                case RoomKind.Event: return DoorKind.Event;
                case RoomKind.Treasure: return DoorKind.Treasure;
                case RoomKind.Rest: return DoorKind.Rest;
                case RoomKind.Battle: return DoorKind.Battle;
                default: throw new ArgumentException("the screen has no door for " + kind);
            }
        }

        // ---------------------------------------------------------------- 갈림길

        public CrossroadView Crossroad(AdventureSession a)
        {
            var doors = new List<DoorView>();
            for (var i = 0; i < a.Doors.Count; i++)
            {
                var door = a.Doors[i];
                var party = a.PreviewParty(i);
                var relics = a.PreviewRelics(i);
                doors.Add(new DoorView
                {
                    Kind = DoorKindOf(door.Kind),
                    Foes = party == null ? new FoeView[0] : party.Foes.Select(foe => new FoeView { MonsterId = foe.Monster.Id, Name = foe.Monster.Name }).ToArray(),
                    Trait = party?.Foes.Select(foe => foe.Trait?.Name).FirstOrDefault(name => name != null),
                    Relic = relics.Count > 0 ? Badge(relics[0], null) : null
                });
            }

            return new CrossroadView { Bar = Bar(a), Doors = doors, Path = Path(a) };
        }

        /// <summary>이번 스테이지의 방 다섯. 지난 방은 그 종류, 고정 방(첫 방, 엘리트, 보스)은 미리 안다. 갈림길은 들어가기 전에 모른다.</summary>
        public static IReadOnlyList<PathStep> Path(AdventureSession a)
        {
            var chapter = a.Chapter;
            var depth = Math.Min(a.Depth, chapter.LastDepth);
            var first = chapter.StageOf(depth) * chapter.RoomsPerStage;
            var steps = new List<PathStep>();
            for (var d = first; d < first + chapter.RoomsPerStage; d++)
            {
                var room = a.Rooms.FirstOrDefault(r => r.Depth == d);
                DoorKind? kind = room != null ? DoorKindOf(room.Kind) : chapter.SlotAt(d) == RoomSlot.Crossroad ? (DoorKind?)null : DoorKindOf(chapter.FixedKind(d));
                var state = d < depth ? PathState.Done : d == depth ? PathState.Now : PathState.Todo;
                steps.Add(new PathStep { Kind = state == PathState.Now && a.Phase == AdventurePhase.Crossroad ? null : kind, State = state });
            }

            return steps;
        }

        // ---------------------------------------------------------------- 이벤트

        private static readonly Dictionary<string, SceneArt> EventScenes = new Dictionary<string, SceneArt>
        {
            ["evt_suspicious_chest"] = SceneArt.Mimic,
            ["evt_blood_altar"] = SceneArt.BloodAltar,
            ["evt_old_spring"] = SceneArt.Spring,
            ["evt_wandering_smith"] = SceneArt.Smith
        };

        public EventView Event(AdventureSession a)
        {
            var def = a.CurrentEvent;
            var view = new EventView
            {
                Bar = Bar(a),
                Scene = EventScenes.TryGetValue(def.Id, out var scene) ? scene : SceneArt.Mimic,
                Title = def.Title,
                Body = def.Body
            };
            var outcome = a.EventOutcome;
            if (outcome != null)
            {
                var option = def.Options[outcome.OptionIndex];
                view.Result = new EventResultView
                {
                    Headline = option.Text,
                    Change = ResultLine(outcome.View),
                    Chips = ResultChips(outcome.View),
                    Fights = outcome.Fights
                };
                return view;
            }

            view.Options = a.EventOptions().Select(option =>
            {
                var label = option.Option.Text;
                if (option.Available) return new ChoiceView { Label = label, Chips = OptionChips(option) };
                var reason = option.Block == EventBlock.NotEnoughHp ? "HP 가 모자라다" : "코인이 모자라다";
                var loss = option.Branches.SelectMany(BranchPieces).Where(piece => piece.Tone == PieceTone.Warning).Select(piece => piece.Text).FirstOrDefault();
                return new ChoiceView { Label = label, Enabled = false, Reason = loss == null ? reason : reason + " · " + loss };
            }).ToList();
            return view;
        }

        private static IReadOnlyList<ChipPiece> OptionChips(EventOptionView option)
        {
            if (option.Branches.Count == 1) return BranchPieces(option.Branches[0]).ToList();
            var pieces = new List<ChipPiece>();
            foreach (var branch in option.Branches)
            {
                if (pieces.Count > 0) pieces.Add(ChipPiece.Dim("/"));
                pieces.Add(ChipPiece.Gold(branch.Chance + "%"));
                pieces.AddRange(BranchPieces(branch));
            }

            return pieces;
        }

        /// <summary>갈래 하나를 고르면 바뀌는 것. 숫자는 세션이 미리 얹어 본 전후 값의 차이다.</summary>
        private static IEnumerable<ChipPiece> BranchPieces(EventBranchView branch)
        {
            var any = false;
            var hp = branch.HpAfter - branch.HpBefore;
            var hpPercent = branch.Branch.Effects.Where(effect => effect.Kind == EventEffectKind.HpPercent).Sum(effect => effect.Value);
            if (hp != 0 || hpPercent != 0)
            {
                any = true;
                var amount = hp == 0 && hpPercent > 0 ? "+0" : Signed(hp);
                var text = $"HP {amount}" + (hpPercent != 0 ? $" ({Math.Abs(hpPercent)}%)" : "");
                yield return hp < 0 ? ChipPiece.Warning(text) : ChipPiece.Gold(text);
            }

            var coins = branch.CoinsAfter - branch.CoinsBefore;
            if (coins != 0)
            {
                any = true;
                yield return coins < 0 ? ChipPiece.Warning($"코인 {Signed(coins)}") : ChipPiece.Gold($"코인 {Signed(coins)}");
            }

            if (branch.Modifiers.Count > 0)
            {
                any = true;
                foreach (var change in branch.Modifiers) yield return ChipPiece.Gold(StatText(change));
                yield return ChipPiece.Plain("이번 모험");
            }

            if (branch.Fights)
            {
                any = true;
                yield return ChipPiece.Warning("일반 전투");
            }

            if (!any) yield return ChipPiece.Plain("변화 없음");
        }

        private static string ResultLine(EventBranchView branch)
        {
            if (branch.Fights) return "싸움이 붙었다";
            var pieces = BranchPieces(branch).Where(piece => piece.Text != "이번 모험" && piece.Tone != PieceTone.Dim).Select(piece => piece.Text).ToList();
            return pieces.Count == 1 && pieces[0] == "변화 없음" ? "아무 일도 없었다" : string.Join(" · ", pieces);
        }

        private static IReadOnlyList<ChipPiece> ResultChips(EventBranchView branch)
        {
            if (branch.CoinsAfter != branch.CoinsBefore) return new[] { ChipPiece.Plain("코인"), ChipPiece.Gold($"{branch.CoinsBefore} → {branch.CoinsAfter}") };
            if (branch.HpAfter != branch.HpBefore || branch.MaxHpAfter != branch.MaxHpBefore)
                return new[] { ChipPiece.Plain("HP"), ChipPiece.Gold($"{branch.HpBefore} → {branch.HpAfter}"), ChipPiece.Plain($"/ {branch.MaxHpAfter}") };
            return new ChipPiece[0];
        }

        private static string Signed(long value) => value > 0 ? "+" + value : value.ToString();

        private static string StatText(StatChange change)
        {
            var name = change.Stat == StatType.Hp ? "최대 HP" : change.Stat.ToString();
            var unit = change.Kind == ModifierKind.Percent ? "%" : "";
            var value = change.Value.Tenths > 0 ? "+" + change.Value : change.Value.ToString();
            return $"{name} {value}{unit}";
        }

        // ---------------------------------------------------------------- 쉼터·보물

        /// <summary>쉼터의 단련 목록 차례(줄마다 그 카드의 얻은 순서). 고를 수 있는 것이 앞이고, 능동 칸 순, 그다음 얻은 순서다.</summary>
        public static IReadOnlyList<TrainOption> TrainOrder(AdventureSession a) =>
            a.TrainOptions().OrderBy(option => option.Available ? 0 : 1).ThenBy(option => option.Augment.SlotIndex ?? int.MaxValue).ThenBy(option => option.Order).ToList();

        public CampView Camp(AdventureSession a)
        {
            var rest = a.Phase == AdventurePhase.Rest;
            var heal = a.Preview(rest ? AdventureChoice.RestHeal : AdventureChoice.TakeHeal);
            var healChoice = new BigChoiceView
            {
                Icon = BigIcon.Potion,
                Name = rest ? "쉬기" : "회복",
                Description = $"HP 를 최대의 {(rest ? a.Chapter.Heal.RestPercent : a.Chapter.Heal.TreasurePercent)}% 회복",
                Chips = new[] { ChipPiece.Plain("HP"), ChipPiece.Gold($"{heal.HpBefore} → {heal.HpAfter}"), ChipPiece.Plain($"/ {heal.MaxHpAfter}") }
            };
            if (!rest)
            {
                var coins = a.Preview(AdventureChoice.TakeCoins);
                return new CampView
                {
                    Bar = Bar(a), Scene = SceneArt.OpenChest, Title = "보물 상자", Body = "상자 안에 코인과 물약이 있다. 하나만 챙길 수 있다.",
                    First = new BigChoiceView
                    {
                        Icon = BigIcon.Coins, Name = "코인", Description = $"코인 {Signed(coins.CoinsAfter - coins.CoinsBefore)}",
                        Chips = new[] { ChipPiece.Plain("코인"), ChipPiece.Gold($"{coins.CoinsBefore} → {coins.CoinsAfter}") }
                    },
                    Second = healChoice
                };
            }

            var rows = TrainOrder(a);
            var trainable = rows.Count(row => row.Available);
            return new CampView
            {
                Bar = Bar(a), Scene = SceneArt.Campfire, Title = "쉼터", Body = "모닥불 곁에서 숨을 돌린다. 둘 중 하나만 할 수 있다.",
                First = healChoice,
                Second = trainable > 0
                    ? new BigChoiceView { Icon = BigIcon.Train, Name = "단련", Description = "카드 한 장 레벨 +1", Chips = new[] { ChipPiece.Plain("고를 수 있는 카드"), ChipPiece.Gold($"{trainable}장") } }
                    : new BigChoiceView { Icon = BigIcon.Train, Name = "단련", Description = "카드 한 장 레벨 +1", Enabled = false, Reason = "단련할 카드가 없다" },
                TrainRows = rows.Select(row => TrainRow(a, row)).ToList()
            };
        }

        private TrainRowView TrainRow(AdventureSession a, TrainOption option)
        {
            var card = a.Rules.Catalog[option.Augment.AugmentId];
            var evolved = a.IsEvolved(option.Augment);
            var row = new TrainRowView { Icon = _art.card.CardIcon(card, evolved), Name = _texts.Name(card, evolved) };
            if (!option.Available)
            {
                row.Enabled = false;
                row.Reason = option.Block == TrainBlock.Evolved ? "이미 진화했다" : "스탯 카드는 단련할 수 없다";
                return row;
            }

            var preview = a.PreviewTrain(option.Order);
            if (preview.Evolves)
            {
                row.Level = $"Lv{preview.LevelBefore} → 진화";
                row.Chips = new[] { ChipPiece.Gold(_texts.Name(card, evolved: true)) };
                return row;
            }

            var label = _texts[card.Id].ChangeLabel;
            var change = _texts.Change(card, preview.LevelBefore) + " → " + _texts.Change(card, preview.LevelAfter);
            row.Level = $"Lv{preview.LevelBefore} → Lv{preview.LevelAfter}";
            row.Chips = new[] { ChipPiece.Gold(label.Length > 0 ? label + " " + change : change) };
            return row;
        }

        // ---------------------------------------------------------------- 유물 고르기

        public RelicPickView RelicPick(AdventureSession a)
        {
            var offers = a.RelicOffer.Select((relic, i) =>
            {
                var preview = a.Preview(AdventureChoice.Relic(i));
                var chips = preview.MaxHpAfter != preview.MaxHpBefore
                    ? new[] { ChipPiece.Plain("최대 HP"), preview.MaxHpAfter < preview.MaxHpBefore ? ChipPiece.Warning($"{preview.MaxHpBefore} → {preview.MaxHpAfter}") : ChipPiece.Gold($"{preview.MaxHpBefore} → {preview.MaxHpAfter}") }
                    : new ChipPiece[0];
                return new RelicOfferView { Relic = Badge(relic, Origin(a, a.Depth)), Chips = chips };
            }).ToList();
            return new RelicPickView { Where = Where(a), Offers = offers, Owned = Relics(a) };
        }

        // ---------------------------------------------------------------- 결과

        /// <param name="raisedRecord">이 승리가 챕터의 깬 단계를 올렸다(저장이 기록한 것). 그러면 새로 열린 단계를 알린다.</param>
        public AdventureResultView Result(AdventureSession a, bool raisedRecord = false)
        {
            var won = a.Phase == AdventurePhase.Won;
            var last = a.Rooms.LastOrDefault();
            var foe = a.PartyOf(last)?.Foes.FirstOrDefault();
            string line;
            if (won) line = foe == null ? "모험을 끝냈다" : $"{foe.Name}{Object(foe.Name)} 쓰러뜨렸다";
            else if (last == null) line = "모험을 포기했다";
            else line = $"스테이지 {a.Chapter.StageOf(last.Depth) + 1} · 방 {a.Chapter.RoomInStage(last.Depth) + 1} 에서 " + (foe == null ? "쓰러졌다" : $"{foe.Name}에게 쓰러졌다");
            return new AdventureResultView
            {
                Won = won,
                Line = line,
                RoomsGone = won ? a.Chapter.RoomCount : Math.Max(1, a.Rooms.Count),
                RoomsPerStage = a.Chapter.RoomsPerStage,
                Stages = a.Chapter.StageCount,
                Cards = a.Hand.Select(owned =>
                {
                    var card = a.Rules.Catalog[owned.AugmentId];
                    var evolved = a.IsEvolved(owned);
                    return new ResultCardView
                    {
                        Icon = _art.card.CardIcon(card, evolved),
                        Label = evolved ? "진화" : card.IsSkill ? "Lv" + owned.Level : owned.Level + "개",
                        Evolved = evolved,
                        Name = _texts.Name(card, evolved),
                        Description = evolved ? _texts.Evolved(card) : _texts.Line(card, owned.Level)
                    };
                }).ToList(),
                Relics = Relics(a),
                Challenge = a.State.Challenge,
                Opened = won && raisedRecord ? OpenedText(a.Data.Challenges, a.State.Challenge) : null
            };
        }

        /// <summary>그 단계로 처음 이겼을 때의 알림. 다음 단계가 있으면 그 단계가 열렸다고, 가장 높은 단계면 모두 깼다고 적는다.</summary>
        public static string OpenedText(ChallengeBook book, int wonAt) =>
            wonAt < book.MaxLevel ? $"도전 {wonAt + 1}단계가 열렸다!" : $"도전 {book.MaxLevel}단계까지 모두 깼다!";

        /// <summary>받침 없는 말 뒤면 "를", 있으면 "을".</summary>
        private static string Object(string word)
        {
            var last = word.Length == 0 ? ' ' : word[word.Length - 1];
            if (last < '가' || last > '힣') return "을";
            return (last - '가') % 28 == 0 ? "를" : "을";
        }

        // ---------------------------------------------------------------- 시작

        /// <summary>잠긴 고르는 자리의 글.</summary>
        public const string ChallengeLockedText = "챕터를 깨면 도전 단계가 열린다";

        /// <summary>시작 화면. adventure 가 null 이면 이어할 모험이 없다.</summary>
        /// <param name="challenges">도전 단계 정의. null 이면 고르는 자리를 그리지 않는다.</param>
        /// <param name="cleared">이 챕터에서 깬 가장 높은 단계(런 밖 기록). 깬 적이 없으면 null.</param>
        public StartView Start(AdventureSession adventure, SaveNotice notice, string characterId, IEnumerable<PetDef> pets, ChallengeBook challenges = null, int? cleared = null)
        {
            var units = _art.card.units;
            var open = challenges?.OpenUpTo(cleared) ?? 0;
            return new StartView
            {
                Challenges = challenges == null ? new ChallengeRowView[0] : Enumerable.Range(0, challenges.MaxLevel + 1).Select(level => new ChallengeRowView
                {
                    Level = level,
                    Name = ChallengeName(level),
                    Added = level == 0 ? "조건 없음" : string.Join(" · ", challenges.Added[level - 1].Select(condition => condition.Text)),
                    Open = level <= open
                }).ToList(),
                OpenUpTo = open,
                LockedText = ChallengeLockedText,
                RunChallenge = adventure?.State.Challenge ?? 0,
                Summary = adventure == null ? null : $"{Place(adventure)} · HP {adventure.Hp}/{adventure.MaxHp}",
                Place = adventure == null ? null : Place(adventure),
                Notice = notice,
                Character = units == null ? null : units.For(characterId, Side.Ally).idle.FirstOrDefault(),
                Pets = units == null ? new Sprite[0] : pets.Select(pet => units.For(pet.SpriteKey ?? pet.Id, Side.Ally).idle.FirstOrDefault()).ToList()
            };
        }
    }
}
