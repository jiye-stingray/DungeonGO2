using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Run;

namespace DungeonGO2.BattleLab
{
    /// <summary>모험 방식에서 무엇을 몇 번 어떻게 돌릴지. 스레드 수는 결과를 바꾸지 않는다.</summary>
    internal sealed class AdventureOptions
    {
        /// <summary>챕터 파일. 이벤트(events.json)와 판의 틀(adventure-battle.json)은 같은 폴더에서 찾는다.</summary>
        public string Chapter { get; set; }
        public string Config { get; set; } = Path.Combine(AppContext.BaseDirectory, "battle-config.json");
        public string Statuses { get; set; } = Path.Combine(AppContext.BaseDirectory, "statuses.json");
        public string Characters { get; set; } = Path.Combine(AppContext.BaseDirectory, "characters.json");
        public string Pets { get; set; } = Path.Combine(AppContext.BaseDirectory, "pets.json");
        public IReadOnlyList<string> Skills { get; set; } = new[] { Path.Combine(AppContext.BaseDirectory, "skills.json") };
        public string Augments { get; set; } = Path.Combine(AppContext.BaseDirectory, "Run", "augments.json");
        /// <summary>몬스터 파일 넷(monsters, patterns, encounters, elite-traits)이 있는 폴더. 적 세기를 바꾼 판은 이 폴더를 바꿔 돌린다.</summary>
        public string Monsters { get; set; } = Path.Combine(AppContext.BaseDirectory, "Monster");
        public string Relics { get; set; } = Path.Combine(AppContext.BaseDirectory, "Relic", "relics.json");
        /// <summary>시작 구성을 꺼낼 런 순서 파일. 그 파일의 start(캐릭터, 레벨, 무기, 펫)를 레벨 1 펫으로 쓴다.</summary>
        public string Start { get; set; } = Path.Combine(AppContext.BaseDirectory, "Run", "trial-run.json");
        public int Games { get; set; } = 1000;
        public int Seed { get; set; } = 1;
        /// <summary>갈림길 고르는 방법. 같은 시드 묶음을 방법마다 돌린다.</summary>
        public List<(string Name, AdventureRoute Route)> Routes { get; } = new List<(string, AdventureRoute)>();
        public int Threads { get; set; } = Environment.ProcessorCount;
        public int StepLimit { get; set; } = 100000;
        /// <summary>카드 고르는 방법. 기본은 무작위이고 방법(route)마다 같다.</summary>
        public CardPicks Cards { get; } = new CardPicks();
        /// <summary>도전 단계 파일. null 이면 챕터 파일과 같은 폴더의 challenges.json 이다.</summary>
        public string Challenges { get; set; }
        /// <summary>돌릴 도전 단계. 비어 있으면 0 단계 하나이고, 표의 이름에 단계를 붙이지 않는다(단계를 주기 전의 표와 글자까지 같다).</summary>
        public List<int> ChallengeLevels { get; } = new List<int>();
    }

    /// <summary>카드 고르기 방식. 회복 카드를 지키는 플레이어처럼 고르기 버릇이 승률을 얼마나 바꾸는지 잰다.</summary>
    internal enum CardStyle
    {
        /// <summary>나온 카드 중 무작위로 고르고, 칸이 차면 무작위 칸을 버린다.</summary>
        Random,
        /// <summary>칸이 차서 하나를 버려야 들어오는 카드는 고르지 않는다. 고를 것이 없으면 건너뛴다.</summary>
        NoReplace
    }

    /// <summary>카드 고르기: 방식 하나와 카드 id 묶음 셋. Take 는 Keep 을 포함한다.</summary>
    internal sealed class CardPicks
    {
        public static IReadOnlyDictionary<string, CardStyle> Styles { get; } = new Dictionary<string, CardStyle> { ["random"] = CardStyle.Random, ["noreplace"] = CardStyle.NoReplace };

        public CardStyle Style { get; set; } = CardStyle.Random;
        /// <summary>나오면 늘 고르고 버리지 않는 카드.</summary>
        public HashSet<string> Take { get; } = new HashSet<string>();
        /// <summary>칸을 바꿀 때 버리지 않는 카드.</summary>
        public HashSet<string> Keep { get; } = new HashSet<string>();
        /// <summary>고르지 않는 카드. 고를 것이 없으면 건너뛴다.</summary>
        public HashSet<string> Avoid { get; } = new HashSet<string>();

        public bool Keeps(string id) => Keep.Contains(id) || Take.Contains(id);

        /// <summary>무작위로 고르고 지키거나 피하는 카드가 없다.</summary>
        public bool IsDefault => Style == CardStyle.Random && Take.Count == 0 && Keep.Count == 0 && Avoid.Count == 0;

        /// <summary>카드 id 가 카드 목록에 있는지, 같은 카드를 고르고 피하라고 하지 않았는지 본다.</summary>
        public void Check(AugmentCatalog catalog)
        {
            foreach (var (name, ids) in new[] { ("--take", Take), ("--keep", Keep), ("--avoid", Avoid) })
            {
                foreach (var id in ids.Where(id => !catalog.Contains(id)).Take(1))
                    throw new ArgumentException(name + " has an unknown card: " + id);
            }

            foreach (var id in Avoid.Where(Keeps).Take(1)) throw new ArgumentException(id + " is both avoided and taken or kept");
        }

        /// <summary>표와 JSON 머리에 적는 이름. 기본은 random 이다.</summary>
        public string Describe()
        {
            var name = Styles.Single(style => style.Value == Style).Key;
            foreach (var (key, ids) in new[] { ("take", Take), ("keep", Keep), ("avoid", Avoid) })
            {
                if (ids.Count > 0) name += " " + key + "=" + string.Join(",", ids.OrderBy(id => id, StringComparer.Ordinal));
            }

            return name;
        }
    }

    /// <summary>갈림길에서 문 하나를 고른다. 나머지 선택(카드, 유물, 이벤트, 보물, 쉼터)은 방법마다 같다.</summary>
    internal delegate int AdventureRoute(AdventureSession adventure, BattleRandom random);

    internal static class AdventureRoutes
    {
        private static readonly Dictionary<string, AdventureRoute> Registry = new Dictionary<string, AdventureRoute>
        {
            ["random"] = (adventure, random) => random.Range(0, adventure.Doors.Count - 1),
            // HP 가 절반 이하면 쉼터 → 보물 → 전투, 아니면 엘리트를 피해 전투 → 이벤트 → 보물 → 쉼터 순이다.
            ["safe"] = (adventure, random) => adventure.Hp * 2 <= adventure.MaxHp
                ? First(adventure, RoomKind.Rest, RoomKind.Treasure, RoomKind.Battle)
                : First(adventure, RoomKind.Battle, RoomKind.Event, RoomKind.Treasure, RoomKind.Rest),
            // 엘리트 → 전투 순으로 찾아간다. HP 가 30% 이하면 쉼터가 먼저다.
            ["elite"] = (adventure, random) => adventure.Hp * 10 <= adventure.MaxHp * 3
                ? First(adventure, RoomKind.Rest, RoomKind.Elite, RoomKind.Battle)
                : First(adventure, RoomKind.Elite, RoomKind.Battle)
        };

        public static IReadOnlyList<string> Names { get; } = Registry.Keys.ToList();

        public static bool TryGet(string name, out AdventureRoute route) => Registry.TryGetValue(name, out route);

        /// <summary>kinds 의 앞에 있는 종류의 첫 문. 없으면 첫 문이다.</summary>
        private static int First(AdventureSession adventure, params RoomKind[] kinds)
        {
            foreach (var kind in kinds)
            {
                for (var door = 0; door < adventure.Doors.Count; door++)
                {
                    if (adventure.Doors[door].Kind == kind) return door;
                }
            }

            return 0;
        }
    }

    /// <summary>모험 안의 방 하나: 들어갈 때와 나올 때의 HP(최대 HP 에 대한 비율)와 갈림길에서 골랐는지.</summary>
    internal sealed class RoomRecord
    {
        public int Depth { get; set; }
        public RoomKind Kind { get; set; }
        public bool FromDoor { get; set; }
        public double HpIn { get; set; }
        public double HpOut { get; set; }
    }

    /// <summary>모험 안의 판 하나: 어느 방에서 어느 구성과 싸워 몇 라운드에 어떻게 끝났는지.</summary>
    internal sealed class FightRecord
    {
        public int Depth { get; set; }
        public RoomKind Kind { get; set; }
        public string EncounterId { get; set; }
        public int Rounds { get; set; }
        public Outcome Outcome { get; set; }
        public EndReason Reason { get; set; }
    }

    /// <summary>모험 하나가 끝난 모습. Outcome 이 Unfinished 나 Error 면 기록은 멈춘 때까지다.</summary>
    internal sealed class AdventureResult
    {
        public int Seed { get; set; }
        public Outcome Outcome { get; set; }
        /// <summary>진 방의 depth. 지지 않았으면 null 이다.</summary>
        public int? LostAt { get; set; }
        public List<RoomRecord> Rooms { get; } = new List<RoomRecord>();
        /// <summary>갈림길에 나온 문의 종류(문마다 하나).</summary>
        public List<RoomKind> DoorsShown { get; } = new List<RoomKind>();
        public List<string> RelicsOffered { get; } = new List<string>();
        public List<string> RelicsPicked { get; } = new List<string>();
        public List<string> CardsOffered { get; } = new List<string>();
        /// <summary>카드 제시마다 나온 카드(CardsOffered 를 제시별로 나눈 것).</summary>
        public List<IReadOnlyList<string>> Offers { get; } = new List<IReadOnlyList<string>>();
        public List<string> CardsPicked { get; } = new List<string>();
        /// <summary>CardsPicked 의 카드마다 고른 방의 depth.</summary>
        public List<int> PickDepths { get; } = new List<int>();
        /// <summary>칸이 차서 버린 카드(교체마다 하나).</summary>
        public List<string> Replaced { get; } = new List<string>();
        public int Coins { get; set; }
        public List<FightRecord> Fights { get; } = new List<FightRecord>();
        public string Error { get; set; }
    }

    /// <summary>시드 하나로 모험 하나를 끝까지 돌린다. 전투는 게임의 자동전투다.</summary>
    internal static class AdventureRunner
    {
        /// <summary>AI 가 쓰는 난수 줄기의 번호. 방법이 달라도 같은 줄기에서 시작한다.</summary>
        private const int PlayerSalt = 2;

        public static AdventureResult Play(AdventureData data, AdventureStart start, AdventureRoute route, int seed, int stepLimit, CardPicks cards, int challenge = 0)
        {
            var result = new AdventureResult { Seed = seed };
            var random = RunSeeds.Player(seed, PlayerSalt);
            try
            {
                var adventure = new AdventureSession(data, start, seed, challenge);
                var seenRooms = 0;
                var steps = 0;
                while (!adventure.IsOver)
                {
                    if (++steps > 10000) throw new InvalidOperationException("the adventure took more than 10000 steps");
                    if (adventure.Rooms.Count > seenRooms && adventure.Phase != AdventurePhase.Crossroad)
                    {
                        Close(result, adventure);
                        var room = adventure.Room;
                        result.Rooms.Add(new RoomRecord { Depth = room.Depth, Kind = room.Kind, FromDoor = data.Chapter.SlotAt(room.Depth) == RoomSlot.Crossroad, HpIn = Share(adventure) });
                        seenRooms = adventure.Rooms.Count;
                    }

                    if (adventure.Phase == AdventurePhase.Battle)
                    {
                        if (!Fight(adventure, result, stepLimit))
                        {
                            result.Coins = adventure.Coins;
                            return result;
                        }
                        continue;
                    }

                    var choice = Choose(adventure, route, random, result, cards);
                    if (!adventure.Submit(choice)) throw new InvalidOperationException("the adventure did not accept " + choice + " in " + adventure.Phase);
                }

                Close(result, adventure);
                result.Outcome = adventure.Phase == AdventurePhase.Won ? Outcome.Win : Outcome.Lose;
                result.Coins = adventure.Coins;
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                result.Outcome = Outcome.Error;
                result.Error = e.GetType().Name + ": " + e.Message.ReplaceLineEndings(" ");
            }

            return result;
        }

        /// <summary>교체 때 버려도 되는 런 칸: 지키는 카드가 없는 칸.</summary>
        private static List<int> OpenSlots(AdventureSession adventure, CardPicks cards) =>
            adventure.Rules.RunSlots.Where(slot => !adventure.Hand.Any(card => card.SlotIndex == slot && cards.Keeps(card.AugmentId))).ToList();

        private static double Share(AdventureSession adventure) => (double)adventure.Hp / adventure.MaxHp;

        /// <summary>지난 방의 나올 때 HP 를 적는다.</summary>
        private static void Close(AdventureResult result, AdventureSession adventure)
        {
            if (result.Rooms.Count > 0) result.Rooms[result.Rooms.Count - 1].HpOut = Share(adventure);
        }

        /// <summary>
        /// 문은 방법이, 나머지는 모두 같은 규칙으로 고른다. 카드는 cards 대로(기본은 무작위, 건너뛰지 않음, 교체는 무작위 칸), 유물은 무작위, 이벤트는 고를 수 있는 것 중 무작위,
        /// 보물은 HP 50% 이하면 회복 아니면 코인, 쉼터는 HP 70% 이하면 쉬기 아니면 가장 먼저 얻은 카드를 단련(없으면 쉬기).
        /// </summary>
        private static AdventureChoice Choose(AdventureSession adventure, AdventureRoute route, BattleRandom random, AdventureResult result, CardPicks cards)
        {
            switch (adventure.Phase)
            {
                case AdventurePhase.Crossroad:
                    result.DoorsShown.AddRange(adventure.Doors.Select(door => door.Kind));
                    return AdventureChoice.Door(route(adventure, random));
                case AdventurePhase.Relic:
                {
                    var relics = adventure.RelicOffer;
                    result.RelicsOffered.AddRange(relics.Select(relic => relic.Id));
                    var at = random.Range(0, relics.Count - 1);
                    result.RelicsPicked.Add(relics[at].Id);
                    return AdventureChoice.Relic(at);
                }
                case AdventurePhase.Offer:
                {
                    var ids = adventure.Offer.AugmentIds;
                    result.CardsOffered.AddRange(ids);
                    result.Offers.Add(ids.ToList());
                    var canReplace = OpenSlots(adventure, cards).Count > 0;
                    bool Fits(int i) => canReplace || !adventure.Rules.Outcome(adventure.Hand, ids[i]).NeedsReplace;
                    // Take 는 방식보다 앞선다: noreplace 여도 지키는 카드는 칸을 바꿔 받는다.
                    var taken = Enumerable.Range(0, ids.Count).Where(i => cards.Take.Contains(ids[i]) && Fits(i)).ToList();
                    var choices = Enumerable.Range(0, ids.Count).Where(i => !cards.Avoid.Contains(ids[i]) && Fits(i)
                        && (cards.Style != CardStyle.NoReplace || !adventure.Rules.Outcome(adventure.Hand, ids[i]).NeedsReplace)).ToList();
                    if (choices.Count == 0 && taken.Count == 0) return AdventureChoice.Skip;
                    // 무작위로 고를 후보가 있으면 Take 가 있든 없든 무작위 수를 한 번 뽑는다. 후보가 Take 카드뿐이면 뽑지 않는다.
                    var at = choices.Count > 0 ? choices[random.Range(0, choices.Count - 1)] : -1;
                    if (taken.Count > 0) at = taken[0];
                    result.CardsPicked.Add(ids[at]);
                    result.PickDepths.Add(adventure.Depth);
                    return AdventureChoice.Pick(at);
                }
                case AdventurePhase.Replace:
                {
                    var open = OpenSlots(adventure, cards);
                    var chosen = open[random.Range(0, open.Count - 1)];
                    result.Replaced.Add(adventure.Hand.Single(card => card.SlotIndex == chosen).AugmentId);
                    return AdventureChoice.Replace(chosen);
                }
                case AdventurePhase.Event:
                {
                    var options = adventure.Choices();
                    return options[random.Range(0, options.Count - 1)];
                }
                case AdventurePhase.Treasure:
                    return adventure.Hp * 2 <= adventure.MaxHp ? AdventureChoice.TakeHeal : AdventureChoice.TakeCoins;
                case AdventurePhase.Rest:
                {
                    if (adventure.Hp * 10 <= adventure.MaxHp * 7) return AdventureChoice.RestHeal;
                    var train = adventure.TrainOptions().Where(option => option.Available).OrderBy(option => option.Order).FirstOrDefault();
                    return train == null ? AdventureChoice.RestHeal : AdventureChoice.Train(train.Order);
                }
                default:
                    return AdventureChoice.Continue;
            }
        }

        /// <summary>판 하나를 싸우고 결과를 넣는다. 멈추거나 예외가 난 판이면 모험을 그 결과로 끝내고 false 다.</summary>
        private static bool Fight(AdventureSession adventure, AdventureResult result, int stepLimit)
        {
            var setup = adventure.PrepareBattle();
            var battle = BattleFiles.Start(setup);
            var game = GameRunner.Play(_ => battle, new AutoStyle(), setup.Seed, stepLimit);
            var room = adventure.Room;
            result.Fights.Add(new FightRecord { Depth = room.Depth, Kind = room.Kind, EncounterId = room.EncounterId, Rounds = game.Rounds, Outcome = game.Outcome, Reason = game.Reason });
            if (!game.Finished)
            {
                result.Outcome = game.Outcome;
                result.Error = game.Error;
                return false;
            }

            if (game.Outcome == Outcome.Lose) result.LostAt = adventure.Depth;
            adventure.FinishBattle(game.Outcome == Outcome.Win ? Result.Win : Result.Lose, game.Outcome == Outcome.Win ? game.PlayerHp : 0);
            return true;
        }
    }

    /// <summary>한 방법의 모험 묶음을 모은 숫자.</summary>
    internal sealed class AdventureSummary
    {
        public AdventureSummary(string route, AdventureData data, IReadOnlyList<AdventureResult> runs)
        {
            Route = route;
            Runs = runs;
            Wins = runs.Count(run => run.Outcome == Outcome.Win);
            Losses = runs.Count(run => run.Outcome == Outcome.Lose);
            Unfinished = runs.Count(run => run.Outcome == Outcome.Unfinished);
            Errors = runs.Count(run => run.Outcome == Outcome.Error);
            var finished = Wins + Losses;
            WinRate = finished == 0 ? (double?)null : (double)Wins / finished;
            if (finished > 0) (WinLow, WinHigh) = Summary.Wilson(Wins, finished);
            LostAt = Enumerable.Range(0, data.Chapter.RoomCount).Select(depth => runs.Count(run => run.LostAt == depth)).ToList();
            FirstError = runs.FirstOrDefault(run => run.Error != null)?.Error;
            var done = runs.Where(run => run.Outcome == Outcome.Win || run.Outcome == Outcome.Lose).ToList();
            CoinsMean = done.Count == 0 ? (double?)null : done.Average(run => run.Coins);
            var fights = done.SelectMany(run => run.Fights).ToList();
            BattleRoundsMean = fights.Count == 0 ? (double?)null : fights.Average(fight => fight.Rounds);
            BattleRoundsMax = fights.Count == 0 ? 0 : fights.Max(fight => fight.Rounds);
            AdventureRoundsMean = done.Count == 0 ? (double?)null : done.Average(run => run.Fights.Sum(fight => fight.Rounds));
            RoundLimitLosses = done.Count(run => run.Outcome == Outcome.Lose && run.Fights.Count > 0 && run.Fights[run.Fights.Count - 1].Reason == EndReason.RoundLimit);

            RoomKinds = new[] { RoomKind.Battle, RoomKind.Elite, RoomKind.Event, RoomKind.Treasure, RoomKind.Rest, RoomKind.Boss }.Select(kind =>
            {
                var entered = done.SelectMany(run => run.Rooms).Where(room => room.Kind == kind).ToList();
                var chosen = done.Sum(run => run.Rooms.Count(room => room.FromDoor && room.Kind == kind));
                var shown = done.Sum(run => run.DoorsShown.Count(door => door == kind));
                var took = done.Where(run => run.Rooms.Any(room => room.FromDoor && room.Kind == kind)).ToList();
                return new RoomKindRow
                {
                    Kind = kind,
                    Shown = shown,
                    Chosen = chosen,
                    ChooseRate = shown == 0 ? (double?)null : (double)chosen / shown,
                    Entered = entered.Count,
                    HpChangeMean = entered.Count == 0 ? (double?)null : entered.Average(room => room.HpOut - room.HpIn),
                    RunsTook = took.Count,
                    WinIfTook = WinRateOf(took),
                    WinIfNotTook = WinRateOf(done.Where(run => !run.Rooms.Any(room => room.FromDoor && room.Kind == kind)).ToList())
                };
            }).ToList();

            Encounters = data.Monsters.Encounters.Select(encounter =>
            {
                var met = fights.Where(fight => fight.EncounterId == encounter.Id).ToList();
                var metRuns = done.Where(run => run.Fights.Any(fight => fight.EncounterId == encounter.Id)).ToList();
                return new AdventureEncounterRow
                {
                    Id = encounter.Id,
                    Node = encounter.Node.ToString(),
                    Fights = met.Count,
                    Lost = met.Count(fight => fight.Outcome == Outcome.Lose),
                    RoundsMean = met.Count == 0 ? (double?)null : met.Average(fight => fight.Rounds),
                    RunsMet = metRuns.Count,
                    WinIfMet = WinRateOf(metRuns),
                    WinIfNotMet = WinRateOf(done.Where(run => run.Fights.All(fight => fight.EncounterId != encounter.Id)).ToList())
                };
            }).ToList();

            Relics = data.Relics.Relics.Select(relic => Row(relic.Id, done, run => run.RelicsOffered, run => run.RelicsPicked)).ToList();
            Cards = data.Catalog.Augments.Select(card => Row(card.Id, done, run => run.CardsOffered, run => run.CardsPicked)).ToList();
        }

        private static PickRow Row(string id, IReadOnlyList<AdventureResult> done, Func<AdventureResult, List<string>> offered, Func<AdventureResult, List<string>> picked)
        {
            var offers = done.Sum(run => offered(run).Count(x => x == id));
            var picks = done.Sum(run => picked(run).Count(x => x == id));
            var runs = done.Where(run => picked(run).Contains(id)).ToList();
            var passed = done.Where(run => offered(run).Contains(id) && !picked(run).Contains(id)).ToList();
            return new PickRow
            {
                Id = id,
                Offered = offers,
                Picked = picks,
                PickRate = offers == 0 ? (double?)null : (double)picks / offers,
                Runs = runs.Count,
                WinIfPicked = WinRateOf(runs),
                RunsNotPicked = done.Count - runs.Count,
                WinIfNotPicked = WinRateOf(done.Where(run => !picked(run).Contains(id)).ToList()),
                RunsPassed = passed.Count,
                WinIfPassed = WinRateOf(passed)
            };
        }

        private static double? WinRateOf(IReadOnlyCollection<AdventureResult> runs) =>
            runs.Count == 0 ? (double?)null : (double)runs.Count(run => run.Outcome == Outcome.Win) / runs.Count;

        public string Route { get; }
        public IReadOnlyList<AdventureResult> Runs { get; }
        public int Wins { get; }
        public int Losses { get; }
        public int Unfinished { get; }
        public int Errors { get; }
        public double? WinRate { get; }
        public double WinLow { get; }
        public double WinHigh { get; }
        /// <summary>depth 마다 그 방에서 진 모험 수.</summary>
        public IReadOnlyList<int> LostAt { get; }
        public string FirstError { get; }
        public double? CoinsMean { get; }
        public IReadOnlyList<RoomKindRow> RoomKinds { get; }
        public IReadOnlyList<PickRow> Relics { get; }
        public IReadOnlyList<PickRow> Cards { get; }
        public IReadOnlyList<AdventureEncounterRow> Encounters { get; }
        /// <summary>끝난 모험의 판 하나의 평균 라운드.</summary>
        public double? BattleRoundsMean { get; }
        public int BattleRoundsMax { get; }
        /// <summary>끝난 모험 하나에서 싸운 라운드의 합의 평균.</summary>
        public double? AdventureRoundsMean { get; }
        /// <summary>라운드 제한에 걸려 진 모험 수.</summary>
        public int RoundLimitLosses { get; }
    }

    /// <summary>적 구성 하나: 싸운 판 수와 진 판 수, 그 구성을 만난 모험과 만나지 않은 모험의 승률.</summary>
    internal sealed class AdventureEncounterRow
    {
        public string Id { get; set; }
        public string Node { get; set; }
        public int Fights { get; set; }
        public int Lost { get; set; }
        public double? RoundsMean { get; set; }
        public int RunsMet { get; set; }
        public double? WinIfMet { get; set; }
        public double? WinIfNotMet { get; set; }
    }

    internal sealed class RoomKindRow
    {
        public RoomKind Kind { get; set; }
        /// <summary>갈림길에 문으로 나온 수.</summary>
        public int Shown { get; set; }
        /// <summary>그 문을 고른 수.</summary>
        public int Chosen { get; set; }
        public double? ChooseRate { get; set; }
        /// <summary>그 종류의 방에 들어간 수(고정 방 포함).</summary>
        public int Entered { get; set; }
        /// <summary>그 방에 들어갈 때와 나올 때의 HP 차(최대 HP 에 대한 비율)의 평균.</summary>
        public double? HpChangeMean { get; set; }
        public int RunsTook { get; set; }
        /// <summary>그 종류의 문을 한 번 이상 고른 모험의 승률.</summary>
        public double? WinIfTook { get; set; }
        /// <summary>그 종류의 문을 한 번도 고르지 않은 모험의 승률.</summary>
        public double? WinIfNotTook { get; set; }
    }

    internal sealed class PickRow
    {
        public string Id { get; set; }
        public int Offered { get; set; }
        public int Picked { get; set; }
        public double? PickRate { get; set; }
        public int Runs { get; set; }
        public double? WinIfPicked { get; set; }
        /// <summary>한 번도 고르지 않은 모험(받아 보지 못한 모험 포함).</summary>
        public int RunsNotPicked { get; set; }
        public double? WinIfNotPicked { get; set; }
        /// <summary>받아 봤지만 한 번도 고르지 않은 모험. 고른 모험처럼 한 번은 받는 자리까지 살아 있었다. 받은 때와 횟수는 맞추지 않는다.</summary>
        public int RunsPassed { get; set; }
        public double? WinIfPassed { get; set; }
    }

    internal sealed class AdventureReport
    {
        public AdventureReport(AdventureOptions options, AdventureData data, IReadOnlyList<AdventureSummary> summaries)
        {
            Options = options;
            Data = data;
            Summaries = summaries;
        }

        public AdventureOptions Options { get; }
        public AdventureData Data { get; }
        public IReadOnlyList<AdventureSummary> Summaries { get; }
        public int TotalRuns => Summaries.Sum(summary => summary.Runs.Count);
    }

    internal static class AdventureExperiment
    {
        /// <summary>
        /// 도전 단계마다, 방법마다 같은 시드 묶음을 돌린다. 결과는 시드 순서의 자리에 넣으므로 병렬로 돌려도 같다. 파일은 먼저 한 번 읽고 그 바이트만 쓴다.
        /// 단계를 주면 표의 이름은 "방법@c단계"(random@c3) 다.
        /// </summary>
        public static AdventureReport Run(AdventureOptions options)
        {
            var (files, start) = ReadFiles(options);
            var data = AdventureData.Read(files);
            options.Cards.Check(data.Catalog);
            var named = options.ChallengeLevels.Count > 0;
            var levels = named ? options.ChallengeLevels : new List<int> { 0 };
            foreach (var level in levels)
            {
                if (level < 0 || level > data.Challenges.MaxLevel) throw new ArgumentException("--challenge " + level + " is outside 0.." + data.Challenges.MaxLevel);
            }

            var summaries = levels.SelectMany(level => options.Routes.Select(route =>
                new AdventureSummary(named ? route.Name + "@c" + level : route.Name, data, Play(options, files, start, route.Route, level)))).ToList();
            return new AdventureReport(options, data, summaries);
        }

        internal static (AdventureFiles Files, AdventureStart Start) ReadFiles(AdventureOptions options)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(options.Chapter));
            var files = new AdventureFiles
            {
                Config = Read(options.Config),
                Statuses = Read(options.Statuses),
                Characters = Read(options.Characters),
                Pets = Read(options.Pets),
                Skills = options.Skills.Select(Read).ToList(),
                Augments = Read(options.Augments),
                Monsters = Read(Path.Combine(options.Monsters, "monsters.json")),
                Patterns = Read(Path.Combine(options.Monsters, "patterns.json")),
                Encounters = Read(Path.Combine(options.Monsters, "encounters.json")),
                Traits = Read(Path.Combine(options.Monsters, "elite-traits.json")),
                Relics = Read(options.Relics),
                Chapter = Read(options.Chapter),
                Events = Read(Path.Combine(folder, "events.json")),
                Battle = Read(Path.Combine(folder, "adventure-battle.json")),
                Challenges = Read(options.Challenges ?? Path.Combine(folder, "challenges.json"))
            };
            AdventureStart start;
            try
            {
                start = AdventureStart.Of(RunPlan.Read(Read(options.Start)).Start);
                AdventureData.Read(files).CheckStart(start);
            }
            catch (ArgumentException e)
            {
                throw new ArgumentException(options.Chapter + ": " + e.Message);
            }

            return (files, start);
        }

        private static byte[] Read(string path)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                throw new ArgumentException(path + ": " + e.Message);
            }
        }

        private static AdventureResult[] Play(AdventureOptions options, AdventureFiles files, AdventureStart start, AdventureRoute route, int challenge)
        {
            var runs = new AdventureResult[options.Games];
            // 읽은 데이터는 스레드마다 따로 만든다. 판을 만들 때 읽기가 XML 트리를 읽는데, 그 트리는 여러 스레드가 함께 읽어도 된다고 약속하지 않는다.
            Parallel.For(0, options.Games, new ParallelOptions { MaxDegreeOfParallelism = options.Threads },
                () => AdventureData.Read(files),
                (i, _, data) =>
                {
                    runs[i] = AdventureRunner.Play(data, start, route, options.Seed + i, options.StepLimit, options.Cards, challenge);
                    return data;
                },
                _ => { });
            return runs;
        }
    }
}
