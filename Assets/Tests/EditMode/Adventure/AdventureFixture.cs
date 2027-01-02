using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using DungeonGO2.Tests.EditMode.Run;

namespace DungeonGO2.Tests.EditMode.Adventure
{
    /// <summary>
    /// 모험 테스트가 쓰는 데이터. 기본은 저장소의 파일이고, 규칙 하나를 보려는 테스트는 챕터·이벤트·구성 파일을 글로 바꿔 넣는다.
    /// </summary>
    internal sealed class AdventureFixture
    {
        public string Chapter { get; set; } = Text("Adventure", "chapter-1.json");
        public string Events { get; set; } = Text("Adventure", "events.json");
        public string Frame { get; set; } = Text("Adventure", "adventure-battle.json");
        public string Encounters { get; set; } = Text("Monster", "encounters.json");
        public string Monsters { get; set; } = Text("Monster", "monsters.json");
        public string Relics { get; set; } = Text("Relic", "relics.json");
        public string Augments { get; set; } = Text("Run", "augments.json");
        public string Challenges { get; set; } = Text("Adventure", "challenges.json");
        public string Traits { get; set; } = Text("Monster", "elite-traits.json");
        public string Patterns { get; set; } = Text("Monster", "patterns.json");

        public AdventureData Read() => AdventureData.Read(Files());

        public AdventureFiles Files() => new AdventureFiles
        {
            Config = Bytes("Battle", "battle-config.json"),
            Statuses = Bytes("Battle", "statuses.json"),
            Characters = Bytes("Battle", "characters.json"),
            Pets = Bytes("Battle", "pets.json"),
            Skills = new[] { Bytes("Battle", "skills.json") },
            Augments = Encoding.UTF8.GetBytes(Augments),
            Monsters = Encoding.UTF8.GetBytes(Monsters),
            Patterns = Encoding.UTF8.GetBytes(Patterns),
            Encounters = Encoding.UTF8.GetBytes(Encounters),
            Traits = Encoding.UTF8.GetBytes(Traits),
            Relics = Encoding.UTF8.GetBytes(Relics),
            Chapter = Encoding.UTF8.GetBytes(Chapter),
            Events = Encoding.UTF8.GetBytes(Events),
            Battle = Encoding.UTF8.GetBytes(Frame),
            Challenges = Encoding.UTF8.GetBytes(Challenges)
        };

        private static AdventureData _data;

        /// <summary>저장소의 챕터 1 그대로. 바뀌지 않으므로 한 번만 읽는다.</summary>
        public static AdventureData Data => _data ?? (_data = new AdventureFixture().Read());

        /// <summary>시험 런과 같은 시작 구성(기사, 레벨 1, 화염구, 펫 셋 레벨 1).</summary>
        public static AdventureStart Start => AdventureStart.Of(RunPlan.Read(Bytes("Run", "trial-run.json")).Start);

        /// <summary>펫이 없는 시작 구성. 최대 HP 를 기사의 값으로 손으로 셀 때 쓴다.</summary>
        public static AdventureStart NoPets => new AdventureStart("char_knight", 1, "skill_fireball", null);

        public static string Text(string folder, string name) => File.ReadAllText(Find("Data", folder, name), Encoding.UTF8);

        public static byte[] Bytes(string folder, string name) => File.ReadAllBytes(Find("Data", folder, name));

        /// <summary>글에서 from 을 to 로 바꾼다. 바뀐 것이 없으면 시험이 잘못된 것이라 멈춘다.</summary>
        public static string Replace(string text, string from, string to)
        {
            if (!text.Contains(from)) throw new InvalidOperationException("the text has no " + from);
            return text.Replace(from, to);
        }

        /// <summary>text 에서 pattern(정규식)에 처음 맞는 곳 하나를 to 로 바꾼다. 데이터의 지금 수치를 몰라도 된다. 없으면 예외다.</summary>
        public static string ReplaceFirst(string text, string pattern, string to)
        {
            var regex = new System.Text.RegularExpressions.Regex(pattern);
            if (!regex.IsMatch(text)) throw new InvalidOperationException("the text has no match for " + pattern);
            return regex.Replace(text, to, 1);
        }

        internal static string Find(params string[] path) => RunFixture.Find(path);
    }

    /// <summary>모험을 자동으로 진행하는 도우미. 선택은 고르는 함수가, 전투는 싸우는 함수가 정한다.</summary>
    internal static class AdventurePilot
    {
        /// <summary>전투 없이 이긴 것으로 친다. 최대 HP 의 loss% 를 잃고 이긴다(HP 가 모자라면 1 로 남는다).</summary>
        public static Func<AdventureSession, (Result, int)> FakeWin(int loss = 10) => session =>
        {
            session.PrepareBattle();
            return (Result.Win, Math.Max(1, session.Hp - session.MaxHp * loss / 100));
        };

        /// <summary>실제 전투를 자동전투로 끝까지 돌린다.</summary>
        public static (Result, int) RealFight(AdventureSession session)
        {
            var battle = new BattleSimulation(session.PrepareBattle(), new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }
            return (battle.State.Result, battle.State.Units[0].CurrentHp);
        }

        /// <summary>낼 수 있는 선택 중 하나를 같은 확률로 고른다.</summary>
        public static Func<AdventureSession, AdventureChoice> RandomChoice(int seed)
        {
            var random = RunSeeds.Player(seed, 77);
            return session =>
            {
                var choices = session.Choices();
                return choices[random.Range(0, choices.Count - 1)];
            };
        }

        /// <summary>모험이 끝나거나 step 수를 넘을 때까지 진행한다. 차례마다 onStep 을 부른다.</summary>
        public static AdventureSession Play(AdventureSession session, Func<AdventureSession, AdventureChoice> choose, Func<AdventureSession, (Result, int)> fight,
            Action<AdventureSession> onStep = null, int maxSteps = 500)
        {
            for (var step = 0; !session.IsOver; step++)
            {
                if (step >= maxSteps) throw new InvalidOperationException("the adventure did not end in " + maxSteps + " steps");
                onStep?.Invoke(session);
                if (session.Phase == AdventurePhase.Battle)
                {
                    var (result, hp) = fight(session);
                    session.FinishBattle(result, result == Result.Win ? hp : 0);
                    continue;
                }

                var choice = choose(session);
                if (!session.Submit(choice)) throw new InvalidOperationException("the adventure refused " + choice + " in " + session.Phase);
            }

            onStep?.Invoke(session);
            return session;
        }

        /// <summary>stop 이 참이 될 때까지 진행한다. 모험이 끝나도 참이 되지 않으면 null 이다.</summary>
        public static AdventureSession Until(AdventureSession session, Func<AdventureSession, bool> stop, Func<AdventureSession, AdventureChoice> choose,
            Func<AdventureSession, (Result, int)> fight, int maxSteps = 500)
        {
            for (var step = 0; step < maxSteps; step++)
            {
                if (stop(session)) return session;
                if (session.IsOver) return null;
                if (session.Phase == AdventurePhase.Battle)
                {
                    var (result, hp) = fight(session);
                    session.FinishBattle(result, result == Result.Win ? hp : 0);
                }
                else if (!session.Submit(choose(session))) throw new InvalidOperationException("the adventure refused a choice in " + session.Phase);
            }

            throw new InvalidOperationException("the adventure did not stop in " + maxSteps + " steps");
        }

        /// <summary>
        /// 갈림길에서는 kinds 의 앞에 있는 종류의 문을 먼저 고르고, 없으면 첫 문이다. 3택은 첫 자리, 교체는 첫 칸, 이벤트는 고를 수 있는 첫 선택지,
        /// 보물은 코인, 쉼터는 쉬기, 유물은 첫 유물이다.
        /// </summary>
        public static Func<AdventureSession, AdventureChoice> Prefer(params RoomKind[] kinds) => session =>
        {
            if (session.Phase == AdventurePhase.Crossroad)
            {
                foreach (var kind in kinds)
                {
                    for (var i = 0; i < session.Doors.Count; i++)
                    {
                        if (session.Doors[i].Kind == kind) return AdventureChoice.Door(i);
                    }
                }
            }

            if (session.Phase == AdventurePhase.Rest) return AdventureChoice.RestHeal;
            return session.Choices()[0];
        };

        /// <summary>모험의 지금 모습을 한 줄로. 두 모험이 같은지 견줄 때 쓴다.</summary>
        public static string Describe(AdventureSession s) =>
            s.Phase + " d=" + s.Depth + " hp=" + s.Hp + "/" + s.MaxHp + " c=" + s.Coins + " rooms=" +
            string.Join(";", s.Rooms.Select(room => room.Depth + ":" + room.Kind + ":" + room.EncounterId + ":" + room.TraitId + ":" + room.EventId + ":" + room.Option + ":" + room.Branch)) +
            " doors=" + string.Join(";", s.Doors) + " gains=" + string.Join(";", s.Gains.Select(g => g.Kind + "@" + g.Depth + ":" + g.AugmentId + ":" + g.ReplacedId + ":" + g.Order + ":" + g.RelicId + ":" + g.Change?.Stat)) +
            " hand=" + string.Join(";", s.Hand.Select(card => card.AugmentId + ":" + card.Level + ":" + card.Order + ":" + card.SlotIndex)) +
            " offer=" + (s.Offer == null ? "" : s.Offer.OfferIndex + ":" + string.Join(",", s.Offer.AugmentIds) + ":" + s.Offer.GuaranteeRare) +
            " relics=" + string.Join(",", s.State.RelicOffer) + " choices=" + string.Join(",", s.Choices());
    }
}
