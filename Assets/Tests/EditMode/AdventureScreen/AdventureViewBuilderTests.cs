using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.AdventureScreen;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.CardScreen;
using DungeonGO2.Run;
using DungeonGO2.Tests.EditMode.Adventure;
using NUnit.Framework;
using UnityEngine;

namespace DungeonGO2.Tests.EditMode.AdventureScreen
{
    /// <summary>모험 세션을 화면 값으로 옮기는 쪽. 숫자는 세션의 창구가 준 것 그대로인지, 글자는 맞게 고르는지 본다.</summary>
    public sealed class AdventureViewBuilderTests
    {
        private const int Seed = 918273;
        private static AdventureData Data => AdventureFixture.Data;
        private AdventureScreenArt _art;
        private AdventureViewBuilder _views;

        [SetUp]
        public void SetUp()
        {
            _art = UnityEditor.AssetDatabase.LoadAssetAtPath<AdventureScreenArt>("Assets/Data/AdventureScreen/AdventureScreenArt.asset");
            Assert.IsNotNull(_art);
            var texts = AugmentTexts.Read(AdventureFixture.Bytes("Run", "augment-texts.json"), Data.Catalog);
            _views = new AdventureViewBuilder(_art, texts);
        }

        private static AdventureSession New() => new AdventureSession(Data, AdventureFixture.Start, Seed);

        private static AdventureSession Until(System.Func<AdventureSession, bool> stop, params RoomKind[] prefer) =>
            AdventurePilot.Until(New(), stop, AdventurePilot.Prefer(prefer), AdventurePilot.FakeWin());

        [Test]
        public void Where_and_path_follow_the_room()
        {
            var a = New();
            Assert.AreEqual("1-1", AdventureViewBuilder.Where(a));
            a = Until(s => s.Phase == AdventurePhase.Crossroad);
            Assert.AreEqual("1-2", AdventureViewBuilder.Where(a), "갈림길은 고를 방의 자리다");
            var path = AdventureViewBuilder.Path(a);
            Assert.AreEqual(5, path.Count);
            Assert.AreEqual(PathState.Done, path[0].State);
            Assert.AreEqual(DoorKind.Battle, path[0].Kind);
            Assert.AreEqual(PathState.Now, path[1].State);
            Assert.IsNull(path[1].Kind, "고르기 전의 갈림길은 모른다");
            Assert.IsNull(path[2].Kind);
            Assert.AreEqual(DoorKind.Elite, path[4].Kind, "스테이지 끝은 엘리트다");
            var bar = _views.Bar(a);
            Assert.AreEqual((1, 2, a.Hp, a.MaxHp, a.Coins), (bar.Stage, bar.Room, bar.Hp, bar.MaxHp, bar.Coins));
        }

        [Test]
        public void Doors_show_the_foes_the_session_previews()
        {
            var a = Until(s => s.Phase == AdventurePhase.Crossroad && s.Doors.Any(d => d.Kind == RoomKind.Battle || d.Kind == RoomKind.Elite));
            var view = _views.Crossroad(a);
            Assert.AreEqual(a.Doors.Count, view.Doors.Count);
            for (var i = 0; i < a.Doors.Count; i++)
            {
                var party = a.PreviewParty(i);
                CollectionAssert.AreEqual(party?.Foes.Select(f => f.Monster.Id).ToArray() ?? new string[0], view.Doors[i].Foes.Select(f => f.MonsterId).ToArray());
            }
        }

        [Test]
        public void Event_options_carry_the_session_numbers_and_blocked_reasons()
        {
            var a = Until(s => s.Phase == AdventurePhase.Event, RoomKind.Event);
            Assert.IsNotNull(a, "이벤트 방에 닿았다");
            var view = _views.Event(a);
            var options = a.EventOptions();
            Assert.AreEqual(options.Count, view.Options.Count);
            for (var i = 0; i < options.Count; i++)
            {
                Assert.AreEqual(options[i].Available, view.Options[i].Enabled);
                if (!options[i].Available) StringAssert.Contains("모자라다", view.Options[i].Reason);
                foreach (var branch in options[i].Branches)
                {
                    var coins = branch.CoinsAfter - branch.CoinsBefore;
                    if (coins != 0) Assert.IsTrue(view.Options[i].Chips.Any(c => c.Text == "코인 " + (coins > 0 ? "+" : "") + coins), $"선택지 {i} 에 코인 {coins} 칩이 있다");
                    if (branch.Fights) Assert.IsTrue(view.Options[i].Chips.Any(c => c.Text == "일반 전투"));
                }
            }

            Assert.IsTrue(a.Submit(AdventureChoice.EventOption(options.First(o => o.Available).Index)));
            var result = _views.Event(a).Result;
            Assert.IsNotNull(result, "굴린 뒤면 결과가 있다");
            Assert.AreEqual(a.EventOutcome.Fights, result.Fights);
        }

        [Test]
        public void Rest_rows_put_the_trainable_cards_first_and_map_to_their_order()
        {
            var a = Until(s => s.Phase == AdventurePhase.Rest, RoomKind.Rest);
            Assert.IsNotNull(a, "쉼터에 닿았다");
            var rows = AdventureViewBuilder.TrainOrder(a);
            var view = _views.Camp(a);
            Assert.AreEqual(rows.Count, view.TrainRows.Count);
            var firstBlocked = rows.ToList().FindIndex(r => !r.Available);
            if (firstBlocked >= 0) Assert.IsTrue(rows.Skip(firstBlocked).All(r => !r.Available), "고를 수 있는 줄이 앞이다");
            for (var i = 0; i < rows.Count; i++)
            {
                Assert.AreEqual(rows[i].Available, view.TrainRows[i].Enabled);
                if (!rows[i].Available) continue;
                var preview = a.PreviewTrain(rows[i].Order);
                StringAssert.StartsWith("Lv" + preview.LevelBefore + " → ", view.TrainRows[i].Level);
            }

            var heal = a.Preview(AdventureChoice.RestHeal);
            Assert.AreEqual($"{heal.HpBefore} → {heal.HpAfter}", view.First.Chips[1].Text, "쉬기 칩은 세션이 미리 본 숫자다");
        }

        [Test]
        public void Result_line_names_the_boss_with_the_right_particle()
        {
            var a = AdventurePilot.Play(New(), AdventurePilot.Prefer(), AdventurePilot.FakeWin(1));
            Assert.AreEqual(AdventurePhase.Won, a.Phase);
            var result = _views.Result(a);
            var boss = a.PartyOf(a.Rooms.Last()).Foes[0].Name;
            var last = boss[boss.Length - 1];
            var particle = (last - '가') % 28 == 0 ? "를" : "을";
            Assert.AreEqual(boss + particle + " 쓰러뜨렸다", result.Line);
            Assert.AreEqual(15, result.RoomsGone);
            Assert.AreEqual(a.Hand.Count, result.Cards.Count);
        }

        [Test]
        public void Card_screen_reads_the_loadout_after_a_pick_and_leaves_relic_passives_out()
        {
            var a = Until(s => s.Phase == AdventurePhase.Offer && s.Relics.Any(r => r.Relic.Passives.Count > 0), RoomKind.Elite);
            Assume.That(a, Is.Not.Null, "패시브 유물을 가진 채 3택에 닿았다");
            var run = new AdventureCardRun(a, Data.Loadout(a.State.Start).Pets.Where(p => p != null).ToDictionary(p => p.Def.Id, p => p.Def));
            var before = Loadout.Of(run);
            var relicPassives = a.Relics.SelectMany(r => r.Relic.Passives).Select(s => s.Id).ToList();
            Assert.IsFalse(before.Passives.Any(cell => relicPassives.Contains(cell.Skill.Id)), "유물 패시브는 카드 화면의 패시브 줄에 없다");
            Assert.IsTrue(run.Skip());
            Assert.AreNotEqual(AdventurePhase.Offer, a.Phase);
            Assert.DoesNotThrow(() => Loadout.Of(run), "고른 뒤 다음 차례로 넘어가도 칸을 읽는다");
        }

        [Test]
        public void Card_run_marks_elite_offers_and_the_place()
        {
            var a = Until(s => s.Phase == AdventurePhase.Offer && s.Room.Node == EncounterNode.Elite, RoomKind.Elite);
            Assert.IsNotNull(a);
            var run = new AdventureCardRun(a, new System.Collections.Generic.Dictionary<string, DungeonGO2.Hero.PetDef>());
            Assert.IsTrue(run.Elite);
            Assert.AreEqual("스테이지", run.PlaceLabel);
            Assert.AreEqual(AdventureViewBuilder.Where(a), run.PlaceValue);
        }
    }
}
