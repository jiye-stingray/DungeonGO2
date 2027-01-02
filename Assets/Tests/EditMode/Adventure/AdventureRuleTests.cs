using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Run;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Adventure
{
    /// <summary>기획서 11 모험의 규칙 1 ~ 8. 전투는 대개 가짜 결과(최대 HP 의 일부를 잃고 이김)로 넣는다.</summary>
    public sealed class AdventureRuleTests
    {
        private static AdventureData Data => AdventureFixture.Data;

        private static AdventureSession New(int seed = 1, AdventureStart start = null, AdventureData data = null) =>
            new AdventureSession(data ?? Data, start ?? AdventureFixture.Start, seed);

        private static AdventureSession Reach(Func<AdventureSession, bool> stop, Func<AdventureSession, AdventureChoice> choose = null, int loss = 10,
            AdventureStart start = null, AdventureData data = null, int seeds = 300)
        {
            for (var seed = 1; seed <= seeds; seed++)
            {
                var found = AdventurePilot.Until(New(seed, start, data), stop, choose ?? AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(loss));
                if (found != null) return found;
            }

            Assert.Fail("no seed reached the situation");
            return null;
        }

        // ---- 규칙 1: 챕터·스테이지·방 ----

        [Test]
        public void Start_IsTheFirstBattleWithFullHp()
        {
            var adventure = New();
            Assert.AreEqual(AdventurePhase.Battle, adventure.Phase);
            Assert.AreEqual(0, adventure.Depth);
            Assert.AreEqual(0, adventure.Stage);
            Assert.AreEqual(adventure.MaxHp, adventure.Hp);
            Assert.AreEqual(0, adventure.Coins);
            Assert.AreEqual(RoomKind.Battle, adventure.Room.Kind);
            CollectionAssert.IsEmpty(adventure.Choices());
        }

        /// <summary>15 방: 스테이지 첫 방은 전투, 마지막 방은 엘리트, 챕터의 마지막 방만 보스, 그 사이는 갈림길에서 고른다(규칙 1).</summary>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void WonAdventure_Has15RoomsInTheirSlots(int seed)
        {
            var adventure = AdventurePilot.Play(New(seed), AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(5));
            Assert.AreEqual(AdventurePhase.Won, adventure.Phase);
            Assert.AreEqual(15, adventure.Rooms.Count);
            CollectionAssert.AreEqual(Enumerable.Range(0, 15), adventure.Rooms.Select(room => room.Depth));
            foreach (var depth in new[] { 0, 5, 10 }) Assert.AreEqual(RoomKind.Battle, adventure.Rooms[depth].Kind);
            foreach (var depth in new[] { 4, 9 }) Assert.AreEqual(RoomKind.Elite, adventure.Rooms[depth].Kind);
            Assert.AreEqual(RoomKind.Boss, adventure.Rooms[14].Kind);
            Assert.IsTrue(adventure.Rooms.Take(14).All(room => room.Kind != RoomKind.Boss));
            Assert.AreEqual(2, adventure.Stage);
            Assert.AreEqual(4, adventure.RoomInStage);
        }

        [Test]
        public void StageAndRoom_FollowTheDepth()
        {
            var chapter = Data.Chapter;
            Assert.AreEqual(15, chapter.RoomCount);
            Assert.AreEqual(1, chapter.StageOf(7));
            Assert.AreEqual(2, chapter.RoomInStage(7));
            Assert.AreEqual(RoomSlot.StageStart, chapter.SlotAt(10));
            Assert.AreEqual(RoomSlot.Crossroad, chapter.SlotAt(11));
            Assert.AreEqual(RoomSlot.StageEnd, chapter.SlotAt(9));
            Assert.AreEqual(RoomSlot.ChapterEnd, chapter.SlotAt(14));
        }

        // ---- 규칙 2: 갈림길 ----

        /// <summary>시드 300 개의 모든 갈림길이 규칙 2 를 지킨다. 시드 5000 개는 .NET 전수 시험이 본다.</summary>
        [Test]
        public void EveryCrossroad_FollowsRule2()
        {
            for (var seed = 1; seed <= 300; seed++)
            {
                AdventurePilot.Play(New(seed), AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(5), adventure =>
                {
                    if (adventure.Phase != AdventurePhase.Crossroad) return;
                    Assert.DoesNotThrow(() => Doors.Check(Data, new AdventureSpot(seed, 0, adventure.Rooms), adventure.Doors), "seed " + seed);
                    Assert.That(adventure.Doors.Count, Is.InRange(Data.Chapter.MinDoors, Data.Chapter.MaxDoors), "seed " + seed);
                });
            }
        }

        private static IReadOnlyList<Room> RoomsBefore(int depth, RoomKind last = RoomKind.Battle)
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad && a.Depth == depth && a.Rooms[depth - 1].Kind == last);
            return adventure.Rooms;
        }

        private static string Battle(int depth, string previous = null) =>
            Data.Monsters.Candidates(Data.Chapter.EncounterTableId, EncounterNode.Battle, depth).First(encounter => encounter.Id != previous).Id;

        private static string CheckProblem(IReadOnlyList<Room> rooms, int depth, params Door[] doors) =>
            Assert.Throws<ArgumentException>(() => Doors.Check(Data, new AdventureSpot(1, 0, rooms.Take(depth).ToList()), doors)).Message;

        [Test]
        public void Check_RejectsACrossroadWithoutABattle()
        {
            var rooms = RoomsBefore(1);
            StringAssert.Contains("battle door", CheckProblem(rooms, 1, new Door(RoomKind.Treasure), new Door(RoomKind.Rest)));
        }

        [Test]
        public void Check_RejectsTheSameKindTwiceAndThreeBattles()
        {
            var rooms = RoomsBefore(6);
            var battles = Data.Monsters.Candidates(Data.Chapter.EncounterTableId, EncounterNode.Battle, 6).Select(encounter => encounter.Id).ToList();
            StringAssert.Contains("one door of each kind", CheckProblem(rooms, 6, new Door(RoomKind.Battle, battles[0]), new Door(RoomKind.Treasure), new Door(RoomKind.Treasure)));
            StringAssert.Contains("at most 2 battle doors", CheckProblem(rooms, 6, new Door(RoomKind.Battle, battles[0]), new Door(RoomKind.Battle, battles[0])));
            StringAssert.Contains("at most 2 battle doors",
                CheckProblem(rooms, 6, new Door(RoomKind.Battle, battles[0]), new Door(RoomKind.Battle, battles[1]), new Door(RoomKind.Battle, battles[2])));
        }

        [Test]
        public void Check_RejectsAnEliteInTheFirstStageAndABossOrShop()
        {
            var rooms = RoomsBefore(1);
            StringAssert.Contains("first stage has no elite", CheckProblem(rooms, 1, new Door(RoomKind.Battle, Battle(1)), new Door(RoomKind.Elite, "enc_orc_warrior")));
            StringAssert.Contains("no boss or shop", CheckProblem(rooms, 1, new Door(RoomKind.Battle, Battle(1)), new Door(RoomKind.Shop)));
        }

        /// <summary>바로 앞에서 지난 이벤트·보물·쉼터와 같은 종류는 다음 갈림길에 나오지 않는다(규칙 2-6).</summary>
        [Test]
        public void Check_RejectsTheKindJustPassed()
        {
            var rooms = RoomsBefore(3, RoomKind.Treasure);
            StringAssert.Contains("right after Treasure", CheckProblem(rooms, 3, new Door(RoomKind.Battle, Battle(3)), new Door(RoomKind.Treasure)));
        }

        /// <summary>보스 바로 앞 갈림길에는 쉼터가 반드시, 그 앞 갈림길에는 쉼터가 없다(규칙 2-8).</summary>
        [Test]
        public void Check_NeedsARestBeforeTheBossAndNoneTwoBefore()
        {
            var at13 = RoomsBefore(13);
            StringAssert.Contains("before the boss has a rest", CheckProblem(at13, 13, new Door(RoomKind.Battle, Battle(13)), new Door(RoomKind.Treasure)));
            var at12 = RoomsBefore(12);
            StringAssert.Contains("two before the boss has no rest", CheckProblem(at12, 12, new Door(RoomKind.Battle, Battle(12)), new Door(RoomKind.Rest)));
        }

        [Test]
        public void Check_RejectsAnEncounterOutsideItsDepthAndAMissingTrait()
        {
            var rooms = RoomsBefore(1);
            var late = Data.Monsters.Encounters.First(encounter => encounter.Node == EncounterNode.Battle && !encounter.Depths.Contains(1)).Id;
            StringAssert.Contains("is not a Battle encounter at depth 1", CheckProblem(rooms, 1, new Door(RoomKind.Battle, late), new Door(RoomKind.Treasure)));
            var stage2 = RoomsBefore(6);
            StringAssert.Contains("needs a trait", CheckProblem(stage2, 6, new Door(RoomKind.Battle, Battle(6)), new Door(RoomKind.Elite, "enc_orc_warrior")));
        }

        /// <summary>엘리트는 첫 스테이지 갈림길에 나오지 않는다. 시드 300 개의 모든 첫 스테이지 갈림길을 본다(규칙 2-5).</summary>
        /// <summary>문 수가 최소보다 적은 묶음은 규칙 2 를 어긴다. 데이터로 최소 문 수를 채울 수 없으면 뽑기가 데이터 오류로 멈춘다.</summary>
        [Test]
        public void DoorsBelowTheMinimum_AreRejected()
        {
            StringAssert.Contains("2 to 3 doors", CheckProblem(RoomsBefore(1), 1, new Door(RoomKind.Battle, Battle(1))));

            var chapter = AdventureFixture.Text("Adventure", "chapter-1.json");
            chapter = AdventureFixture.Replace(chapter, "\"min\": 2", "\"min\": 3");
            chapter = AdventureFixture.Replace(chapter, "\"Event\": 20", "\"Event\": 0");
            chapter = AdventureFixture.Replace(chapter, "\"Treasure\": 10", "\"Treasure\": 0");
            var data = new AdventureFixture { Chapter = chapter }.Read();
            var error = Assert.Throws<ArgumentException>(() =>
            {
                for (var seed = 1; seed <= 50; seed++) AdventurePilot.Play(New(seed, data: data), AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin());
            });
            StringAssert.Contains("cannot fill 3 doors", error.Message);
        }

        [Test]
        public void FirstStage_NeverDrawsAnEliteDoor()
        {
            for (var seed = 1; seed <= 300; seed++)
            {
                AdventurePilot.Until(New(seed), a =>
                {
                    if (a.Phase == AdventurePhase.Crossroad) Assert.IsTrue(a.Doors.All(door => door.Kind != RoomKind.Elite), "seed " + seed);
                    return a.Depth >= 4;
                }, AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin());
            }
        }

        /// <summary>전투 문이 둘이면 구성이 다르다(규칙 2-3).</summary>
        [Test]
        public void TwoBattleDoors_HaveDifferentEncounters()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad && a.Doors.Count(door => door.Kind == RoomKind.Battle) == 2);
            var battles = adventure.Doors.Where(door => door.Kind == RoomKind.Battle).ToList();
            Assert.AreNotEqual(battles[0].EncounterId, battles[1].EncounterId);
        }

        /// <summary>엘리트 문은 둘째 스테이지부터 특성이 붙고, 바로 앞 엘리트와 다른 특성이다(12 규칙 7).</summary>
        [Test]
        public void EliteDoor_HasATraitDifferentFromThePreviousElite()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad && a.Doors.Any(door => door.Kind == RoomKind.Elite) && a.Rooms.Any(room => room.TraitId != null));
            var elite = adventure.Doors.Single(door => door.Kind == RoomKind.Elite);
            Assert.IsNotNull(elite.TraitId);
            Assert.AreNotEqual(adventure.Rooms.Last(room => room.TraitId != null).TraitId, elite.TraitId);
            Assert.IsNull(adventure.Rooms[4].TraitId, "the first stage elite has no trait");
        }

        /// <summary>문 안의 적은 미리 보인다. 그 적이 전투의 적이다.</summary>
        [Test]
        public void PreviewParty_IsTheBattleBehindTheDoor()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad);
            var door = adventure.Doors.ToList().FindIndex(d => d.Kind == RoomKind.Battle);
            var party = adventure.PreviewParty(door);
            Assert.AreEqual(adventure.Doors[door].EncounterId, party.Encounter.Id);
            adventure.Submit(AdventureChoice.Door(door));
            CollectionAssert.AreEqual(party.Foes.Select(foe => foe.Monster.Id), adventure.PrepareBattle().Enemies.Select(enemy => enemy.SourceId));
        }

        // ---- 규칙 3: HP 와 에너지 ----

        /// <summary>HP 는 방을 건너 이어지고, 판마다 에너지는 처음 값이다.</summary>
        [Test]
        public void Hp_CarriesOverAndEnergyStartsFresh()
        {
            var adventure = New(5);
            var first = adventure.PrepareBattle();
            Assert.AreEqual(adventure.MaxHp, first.Player.StartHp);
            adventure.FinishBattle(Result.Win, 400);
            var healed = Math.Min(adventure.MaxHp, 400 + adventure.MaxHp * Data.Chapter.Heal.WinPercent / 100);
            Assert.AreEqual(healed, adventure.Hp);
            AdventurePilot.Until(adventure, a => a.Phase == AdventurePhase.Battle, AdventurePilot.Prefer(RoomKind.Battle), AdventurePilot.FakeWin());
            var next = adventure.PrepareBattle();
            Assert.AreEqual(adventure.Hp, next.Player.StartHp);
            Assert.AreEqual(first.Player.InitialEnergy, next.Player.InitialEnergy);
        }

        /// <summary>스테이지 마지막 방(엘리트)을 이기면 보통 승리 회복 대신 스테이지 끝 회복을 받는다(규칙 3-4).</summary>
        [Test]
        public void StageEndWin_HealsTheStageEndPercent()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Battle && a.Depth == 4);
            var max = adventure.MaxHp;
            adventure.FinishBattle(Result.Win, 100);
            Assert.AreEqual(Math.Min(max, 100 + max * Data.Chapter.Heal.StageEndPercent / 100), adventure.Hp);
        }

        /// <summary>최대 HP 가 늘면 늘어난 만큼 지금 HP 도 오르고, 유물로 줄면 줄어든 최대치로 잘린다(규칙 3-5, 12-1 규칙 2-4).</summary>
        [Test]
        public void MaxHpChange_MovesHp()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Relic && a.RelicOffer.Any(relic => relic.Id == "relic_glass_sword"));
            var at = adventure.RelicOffer.ToList().FindIndex(relic => relic.Id == "relic_glass_sword");
            var preview = adventure.Preview(AdventureChoice.Relic(at));
            var max = adventure.MaxHp;
            adventure.Submit(AdventureChoice.Relic(at));
            Assert.Less(adventure.MaxHp, max);
            Assert.AreEqual(preview.MaxHpAfter, adventure.MaxHp);
            Assert.AreEqual(preview.HpAfter, adventure.Hp);
            Assert.LessOrEqual(adventure.Hp, adventure.MaxHp);
        }

        /// <summary>최대 HP 를 올리는 카드를 얻으면 늘어난 만큼 지금 HP 도 오른다(규칙 3-5).</summary>
        [Test]
        public void MaxHpGain_RaisesHpByTheSameAmount()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Offer && a.Offer.AugmentIds.Contains("aug_hp_training") && a.Hp < a.MaxHp, loss: 30);
            var slot = adventure.Offer.AugmentIds.ToList().IndexOf("aug_hp_training");
            var (hp, max) = (adventure.Hp, adventure.MaxHp);
            adventure.Submit(AdventureChoice.Pick(slot));
            Assert.Greater(adventure.MaxHp, max);
            Assert.AreEqual(Math.Min(adventure.MaxHp, hp + (adventure.MaxHp - max)), adventure.Hp);
            Assert.Greater(adventure.Hp, hp);
        }

        // ---- 규칙 4: 보상 순서 ----

        [Test]
        public void BattleWin_HealsThenCoinsThenOffer()
        {
            var adventure = New(8);
            adventure.FinishBattle(Result.Win, adventure.MaxHp);
            Assert.AreEqual(AdventurePhase.Offer, adventure.Phase);
            Assert.AreEqual(Data.Chapter.Coins.Battle, adventure.Coins);
            Assert.IsFalse(adventure.Offer.GuaranteeRare);
            Assert.AreEqual(0, adventure.Offer.OfferIndex);
        }

        /// <summary>엘리트를 이기면 회복 → 코인 → 유물 → 희귀 보장 3택이다. 유물은 문에서 미리 본 것과 같다(12-1).</summary>
        [Test]
        public void EliteWin_GivesTheRelicsSeenOnTheDoorThenARareOffer()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad && a.Doors.Any(door => door.Kind == RoomKind.Elite));
            var door = adventure.Doors.ToList().FindIndex(d => d.Kind == RoomKind.Elite);
            var seen = adventure.PreviewRelics(door).Select(relic => relic.Id).ToList();
            var coins = adventure.Coins;
            adventure.Submit(AdventureChoice.Door(door));
            adventure.FinishBattle(Result.Win, adventure.Hp);
            Assert.AreEqual(AdventurePhase.Relic, adventure.Phase);
            CollectionAssert.AreEqual(seen, adventure.RelicOffer.Select(relic => relic.Id));
            Assert.AreEqual(Data.Relics.OfferCount, seen.Count);
            Assert.AreEqual(coins + Data.Chapter.Coins.Elite, adventure.Coins);
            adventure.Submit(AdventureChoice.SkipRelic);
            Assert.AreEqual(AdventurePhase.Offer, adventure.Phase);
            Assert.IsTrue(adventure.Offer.GuaranteeRare);
            Assert.AreEqual(0, adventure.Relics.Count);
        }

        [Test]
        public void PreviewRelics_IsEmptyForADoorThatIsNotAnElite()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad);
            var door = adventure.Doors.ToList().FindIndex(d => d.Kind == RoomKind.Battle);
            CollectionAssert.IsEmpty(adventure.PreviewRelics(door));
        }

        /// <summary>고를 유물이 없으면 대신 코인을 받고 3택으로 간다(12-1 규칙 1-2).</summary>
        [Test]
        public void NoRelicLeft_GivesCoinsInstead()
        {
            var data = new AdventureFixture { Relics = AdventureFixture.Text("Relic", "relics.json").Replace("\"unlockedByDefault\": true", "\"unlockedByDefault\": false") }.Read();
            var adventure = Reach(a => a.Phase == AdventurePhase.Battle && a.Depth == 4, data: data);
            var coins = adventure.Coins;
            adventure.FinishBattle(Result.Win, adventure.Hp);
            Assert.AreEqual(AdventurePhase.Offer, adventure.Phase);
            Assert.AreEqual(coins + data.Chapter.Coins.Elite + data.Chapter.Coins.RelicFallback, adventure.Coins);
        }

        /// <summary>보스를 이기면 3택 없이 끝난다. 지면 그 자리에서 끝나고 부활은 없다.</summary>
        [Test]
        public void BossWinEndsAndLossEnds()
        {
            var boss = Reach(a => a.Phase == AdventurePhase.Battle && a.Depth == 14, loss: 3);
            var coins = boss.Coins;
            boss.FinishBattle(Result.Win, 1);
            Assert.AreEqual(AdventurePhase.Won, boss.Phase);
            Assert.AreEqual(coins + Data.Chapter.Coins.Boss, boss.Coins);
            Assert.IsNull(boss.Offer);
            CollectionAssert.IsEmpty(boss.Choices());

            var lost = New(3);
            lost.FinishBattle(Result.Lose, 0);
            Assert.AreEqual(AdventurePhase.Lost, lost.Phase);
            Assert.AreEqual(0, lost.Hp);
            Assert.IsTrue(lost.IsOver);
        }

        /// <summary>유물 건너뛰기와 카드 건너뛰기는 다른 선택이다. 유물을 건너뛴 입력이 카드까지 건너뛰지 않는다.</summary>
        [Test]
        public void SkipRelic_DoesNotSkipTheOffer()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Relic);
            Assert.IsFalse(adventure.Submit(AdventureChoice.Skip));
            Assert.IsTrue(adventure.Submit(AdventureChoice.SkipRelic));
            Assert.IsFalse(adventure.Submit(AdventureChoice.SkipRelic));
            Assert.AreEqual(AdventurePhase.Offer, adventure.Phase);
        }

        /// <summary>얻은 기록마다 얻은 방의 depth 가 붙는다.</summary>
        [Test]
        public void Gains_CarryTheirRoom()
        {
            var adventure = AdventurePilot.Play(New(4), AdventurePilot.RandomChoice(4), AdventurePilot.FakeWin(5));
            foreach (var gain in adventure.Gains)
            {
                var room = adventure.Rooms[gain.Depth];
                if (gain.Kind == AdventureGainKind.Relic) Assert.AreEqual(RoomKind.Elite, room.Kind);
                if (gain.Kind == AdventureGainKind.Train) Assert.AreEqual(RoomKind.Rest, room.Kind);
                if (gain.Kind == AdventureGainKind.Modifier) Assert.AreEqual(RoomKind.Event, room.Kind);
                if (gain.Kind == AdventureGainKind.Card) Assert.IsNotNull(room.Node);
            }
        }

        [Test]
        public void Abandon_EndsLostAndKeepsTheGains()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad && a.Gains.Count > 2);
            var gains = adventure.Gains.Count;
            Assert.IsTrue(adventure.Abandon());
            Assert.AreEqual(AdventurePhase.Lost, adventure.Phase);
            CollectionAssert.IsEmpty(adventure.Doors);
            Assert.AreEqual(gains, adventure.Gains.Count);
            Assert.IsFalse(adventure.Abandon());
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, adventure.State));
        }

        // ---- 규칙 5: 이벤트 ----

        private static AdventureSession ReachEvent(string eventId, int loss = 10) =>
            Reach(a => a.Phase == AdventurePhase.Event && a.CurrentEvent.Id == eventId, AdventurePilot.Prefer(RoomKind.Event, RoomKind.Battle), loss);

        [Test]
        public void OldSpring_HealsOrGivesCoins()
        {
            var adventure = ReachEvent("evt_old_spring", 30);
            var options = adventure.EventOptions();
            var heal = options[0].Branches.Single();
            var spring = Data.Event("evt_old_spring").Options;
            int Value(int option, EventEffectKind kind) => spring[option].Branches.Single().Effects.Single(effect => effect.Kind == kind).Value;
            Assert.AreEqual(Math.Min(adventure.MaxHp, adventure.Hp + adventure.MaxHp * Value(0, EventEffectKind.HpPercent) / 100), heal.HpAfter);
            Assert.AreEqual(adventure.Coins + Value(1, EventEffectKind.Coins), options[1].Branches.Single().CoinsAfter);

            adventure.Submit(AdventureChoice.EventOption(0));
            Assert.AreEqual(AdventurePhase.EventResult, adventure.Phase);
            Assert.AreEqual(heal.HpAfter, adventure.EventOutcome.View.HpAfter);
            adventure.Submit(AdventureChoice.Continue);
            Assert.AreEqual(heal.HpAfter, adventure.Hp);
        }

        /// <summary>피의 제단: 최대 HP 의 일부를 잃고 공격력 보정을 얻는다. 그 보정이 다음 판의 플레이어에 든다. 잃는 비율은 데이터에서 읽는다.</summary>
        [Test]
        public void BloodAltar_CostsHpAndGivesAnAtkModifier()
        {
            var adventure = ReachEvent("evt_blood_altar", 0);
            var hp = adventure.Hp;
            var view = adventure.EventOptions()[0].Branches.Single();
            var loss = Data.Event("evt_blood_altar").Options[0].Branches.Single().Effects.Single(effect => effect.Kind == EventEffectKind.HpPercent).Value;
            Assert.Less(loss, 0);
            Assert.AreEqual(hp + adventure.MaxHp * loss / 100, view.HpAfter);
            Assert.AreEqual(StatType.Atk, view.Modifiers.Single().Stat);
            adventure.Submit(AdventureChoice.EventOption(0));
            adventure.Submit(AdventureChoice.Continue);
            Assert.AreEqual(view.HpAfter, adventure.Hp);
            Assert.AreEqual(1, adventure.EventModifiers.Count);
            var modifier = adventure.EventModifiers.Single();
            AdventurePilot.Until(adventure, a => a.Phase == AdventurePhase.Battle, AdventurePilot.Prefer(RoomKind.Battle), AdventurePilot.FakeWin());
            Assert.IsTrue(adventure.PrepareBattle().Player.Modifiers.Any(m => m.Stat == StatType.Atk && m.Source.Kind == StatSourceKind.Run && m.Source.Id == modifier.Order));
        }

        /// <summary>HP 를 잃어 0 이하가 되는 선택지는 고를 수 없다(규칙 5-3).</summary>
        [Test]
        public void LosingHpToZero_BlocksTheOption()
        {
            // 가짜 전투로 HP 1 이 된 뒤 이긴 회복만 받았다. 잃는 HP 가 지금 HP 이상이다.
            var adventure = ReachEvent("evt_blood_altar", 100);
            var loss = Data.Event("evt_blood_altar").Options[0].Branches.Single().Effects.Single(effect => effect.Kind == EventEffectKind.HpPercent).Value;
            Assert.LessOrEqual(adventure.Hp, adventure.MaxHp * -loss / 100);
            var options = adventure.EventOptions();
            Assert.AreEqual(EventBlock.NotEnoughHp, options[0].Block);
            Assert.IsTrue(options[1].Available);
            CollectionAssert.AreEqual(new[] { AdventureChoice.EventOption(1) }, adventure.Choices());
        }

        /// <summary>코인이 모자란 선택지는 고를 수 없다(시안 명세, AI 결정).</summary>
        [Test]
        public void MissingCoins_BlocksTheOption()
        {
            var cost = Data.Event("evt_wandering_smith").Options[0].Cost;
            var adventure = Reach(a => a.Phase == AdventurePhase.Event && a.CurrentEvent.Id == "evt_wandering_smith" && a.Coins < cost,
                AdventurePilot.Prefer(RoomKind.Event, RoomKind.Battle));
            Assert.AreEqual(EventBlock.NotEnoughCoins, adventure.EventOptions()[0].Block);
            Assert.IsFalse(adventure.Submit(AdventureChoice.EventOption(0)));
        }

        /// <summary>수상한 상자의 전투 갈래는 그 depth 의 일반 전투다. 이기면 일반 전투의 보상이다.</summary>
        [Test]
        public void SuspiciousChestFight_IsAnOrdinaryBattle()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.EventResult && a.EventOutcome.Fights, a =>
            {
                if (a.Phase == AdventurePhase.Event && a.CurrentEvent.Id == "evt_suspicious_chest") return AdventureChoice.EventOption(0);
                return AdventurePilot.Prefer(RoomKind.Event, RoomKind.Battle)(a);
            });
            var encounter = adventure.EventOutcome.EncounterId;
            Assert.IsTrue(Data.Monsters.Candidates(Data.Chapter.EncounterTableId, EncounterNode.Battle, adventure.Depth).Any(e => e.Id == encounter));
            adventure.Submit(AdventureChoice.Continue);
            Assert.AreEqual(AdventurePhase.Battle, adventure.Phase);
            var coins = adventure.Coins;
            adventure.FinishBattle(Result.Win, adventure.Hp);
            Assert.AreEqual(coins + Data.Chapter.Coins.Battle, adventure.Coins);
            Assert.AreEqual(AdventurePhase.Offer, adventure.Phase);
            Assert.IsFalse(adventure.Offer.GuaranteeRare);
        }

        /// <summary>같은 이벤트는 한 모험에 다시 나오지 않고, 남은 이벤트가 없으면 이벤트 문이 나오지 않는다(규칙 5-5).</summary>
        [Test]
        public void UsedEvents_DoNotComeBack()
        {
            var one = new AdventureFixture
            {
                Chapter = AdventureFixture.Replace(AdventureFixture.Text("Adventure", "chapter-1.json"),
                    "\"evt_old_spring\",\n        \"evt_blood_altar\",\n        \"evt_suspicious_chest\",\n        \"evt_wandering_smith\"", "\"evt_old_spring\"")
            }.Read();
            for (var seed = 1; seed <= 40; seed++)
            {
                var adventure = AdventurePilot.Play(New(seed, data: one), AdventurePilot.Prefer(RoomKind.Event, RoomKind.Battle), AdventurePilot.FakeWin(5));
                var events = adventure.Rooms.Where(room => room.Kind == RoomKind.Event).ToList();
                Assert.LessOrEqual(events.Count, 1, "seed " + seed);
            }
        }

        /// <summary>선택지의 비용 문구는 갈래의 코인에서 온다. 코인을 바꾸면 문구도 따라 바뀐다.</summary>
        [Test]
        public void EventCostText_FollowsTheCoins()
        {
            var pay = Data.Event("evt_wandering_smith").Options[0];
            var cost = pay.Cost;
            Assert.Greater(cost, 0);
            Assert.AreEqual($"코인 {cost} 을 낸다", pay.Text);
            Assert.AreEqual(0, Data.Event("evt_wandering_smith").Options[1].Cost);
            var text = AdventureFixture.Text("Adventure", "events.json");
            var changed = new AdventureFixture { Events = AdventureFixture.Replace(text, $"\"coins\": -{cost}", $"\"coins\": -{cost + 10}") }.Read();
            Assert.AreEqual($"코인 {cost + 10} 을 낸다", changed.Event("evt_wandering_smith").Options[0].Text);
        }

        [Test]
        public void EventData_IsChecked()
        {
            string Problem(string events) => Assert.Throws<ArgumentException>(() => new AdventureFixture { Events = events }.Read()).Message;
            var text = AdventureFixture.Text("Adventure", "events.json");
            StringAssert.Contains("must add up to 100", Problem(AdventureFixture.ReplaceFirst(text, "\"chance\": [0-9]+", "\"chance\": 1")));
            StringAssert.Contains("an option that loses nothing",
                Problem(AdventureFixture.ReplaceFirst(text,
                    "(\"text\": \"이야기만 나눈다\",\\s*\"branches\": \\[\\s*\\{\\s*\"chance\": 100,\\s*\"effects\": \\[\\s*\\{\\s*\"hpPercent\": )([0-9]+)", "${1}-${2}")));
            StringAssert.Contains("unknown key", Problem(AdventureFixture.ReplaceFirst(text, "\"coins\": ", "\"gold\": ")));
            StringAssert.Contains(EventOption.CostToken, Problem(AdventureFixture.Replace(text, "코인 {cost} 을 낸다", "코인 30 을 낸다")));
            StringAssert.Contains(EventOption.CostToken, Problem(AdventureFixture.Replace(text, "이야기만 나눈다", "이야기만 나눈다 {cost}")));
            StringAssert.Contains("unknown event evt_missing",
                Assert.Throws<ArgumentException>(() => new AdventureFixture { Chapter = AdventureFixture.Replace(AdventureFixture.Text("Adventure", "chapter-1.json"), "\"evt_old_spring\"", "\"evt_missing\"") }.Read()).Message);
        }

        [Test]
        public void ChapterData_IsChecked()
        {
            string Problem(Func<AdventureFixture, AdventureFixture> change) => Assert.Throws<ArgumentException>(() => change(new AdventureFixture()).Read()).Message;
            var chapter = AdventureFixture.Text("Adventure", "chapter-1.json");
            StringAssert.Contains("roomWeights.Battle must be a number", Problem(f => { f.Chapter = AdventureFixture.ReplaceFirst(chapter, "\"Battle\": [0-9]+", "\"Battle\": \"45\""); return f; }));
            StringAssert.Contains("roomWeights has no Shop", Problem(f => { f.Chapter = AdventureFixture.ReplaceFirst(chapter, ",\\s*\"Shop\": [0-9]+", ""); return f; }));
            StringAssert.Contains("has enemies", Problem(f => { f.Frame = AdventureFixture.Replace(f.Frame, "\"enemies\": []", "\"enemies\": [" + TrialEnemy() + "]"); return f; }));
            // 구성표에 깊이 0 의 일반 전투가 없으면 첫 방을 만들 수 없다.
            StringAssert.Contains("no Battle encounter at depth",
                Problem(f => { f.Chapter = AdventureFixture.Replace(chapter, "\"stageCount\": 3", "\"stageCount\": 4"); return f; }));
        }

        private static string TrialEnemy()
        {
            var battle = AdventureFixture.Text("Run", "trial-1-battle.json");
            var start = battle.IndexOf("{", battle.IndexOf("\"enemies\"", StringComparison.Ordinal), StringComparison.Ordinal);
            var depth = 0;
            for (var i = start; ; i++)
            {
                if (battle[i] == '{') depth++;
                if (battle[i] == '}' && --depth == 0) return battle.Substring(start, i - start + 1);
            }
        }

        // ---- 규칙 6-1: 시작 구성 고정 ----

        [Test]
        public void Start_IsCopiedIntoTheStateAndBuildsTheParty()
        {
            var start = AdventureFixture.Start;
            var adventure = New(2, start);
            Assert.AreEqual(start, adventure.State.Start);
            var setup = adventure.PrepareBattle();
            Assert.AreEqual("char_knight", setup.Player.SourceId);
            CollectionAssert.AreEqual(start.Pets.Select(pet => pet.PetId), setup.Companions.Select(pet => pet.PetId));
            var noPets = New(2, AdventureFixture.NoPets);
            Assert.AreEqual(0, noPets.PrepareBattle().Companions.Count);
            Assert.Less(noPets.MaxHp, adventure.MaxHp);
        }

        [Test]
        public void UnknownStart_IsRejected()
        {
            Assert.Throws<ArgumentException>(() => New(1, new AdventureStart("char_missing", 1, null, null)));
            Assert.Throws<ArgumentException>(() => New(1, new AdventureStart("char_knight", 1, null, new[] { new StartPet("pet_missing", 1) })));
        }

        // ---- 규칙 7: 시드 ----

        /// <summary>같은 시드와 같은 선택이면 모험 전체가 같다. 실제 전투로 본다.</summary>
        [Test]
        public void SameSeedAndChoices_GiveTheSameAdventure()
        {
            string Run()
            {
                var log = new List<string>();
                var adventure = AdventurePilot.Play(New(12), AdventurePilot.RandomChoice(12), AdventurePilot.RealFight, a => log.Add(AdventurePilot.Describe(a)));
                return string.Join("\n", log) + adventure.Phase;
            }

            Assert.AreEqual(Run(), Run());
        }

        /// <summary>줄기는 따로다. 3택에서 다른 것을 골라도 다음 갈림길의 문은 같다.</summary>
        [Test]
        public void CardChoice_DoesNotChangeTheNextDoors()
        {
            var pick = New(21);
            pick.FinishBattle(Result.Win, pick.Hp);
            var skip = New(21);
            skip.FinishBattle(Result.Win, skip.Hp);
            pick.Submit(AdventureChoice.Pick(0));
            skip.Submit(AdventureChoice.Skip);
            CollectionAssert.AreEqual(skip.Doors, pick.Doors);
        }

        [Test]
        public void SeedStreams_AreSeparate()
        {
            var values = new[] { RunSeeds.Map(5, 3), RunSeeds.Event(5, 3), RunSeeds.EventRoll(5, 3), RunSeeds.Relic(5, 3), RunSeeds.Offer(5, 3) }
                .Select(random => random.Range(0, int.MaxValue - 1)).ToList();
            Assert.AreEqual(values.Count, values.Distinct().Count());
            Assert.AreEqual(RunSeeds.Map(5, 3).Range(0, 1000), RunSeeds.Map(5, 3).Range(0, 1000));
        }

        // ---- 규칙 8: 쉼터 ----

        [Test]
        public void RestHeal_HealsTheRestPercent()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Rest, AdventurePilot.Prefer(RoomKind.Rest, RoomKind.Battle), 40);
            var preview = adventure.Preview(AdventureChoice.RestHeal);
            Assert.AreEqual(Math.Min(adventure.MaxHp, adventure.Hp + adventure.MaxHp * Data.Chapter.Heal.RestPercent / 100), preview.HpAfter);
            adventure.Submit(AdventureChoice.RestHeal);
            Assert.AreEqual(preview.HpAfter, adventure.Hp);
        }

        /// <summary>단련은 런 카드 한 장의 레벨을 올리고, 마지막 레벨이면 진화한다. 스탯 카드와 진화한 카드는 고를 수 없다(규칙 8-2).</summary>
        [Test]
        public void Train_LevelsUpAndEvolvesButNotStatOrEvolvedCards()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Rest && a.TrainOptions().Any(o => o.Available && o.Level == 2) && a.TrainOptions().Any(o => o.Block == TrainBlock.StatCard),
                AdventurePilot.Prefer(RoomKind.Rest, RoomKind.Battle), seeds: 600);
            var options = adventure.TrainOptions();
            foreach (var option in options.Where(o => !o.Available)) CollectionAssert.DoesNotContain(adventure.Choices(), AdventureChoice.Train(option.Order));
            var two = options.First(o => o.Available && o.Level == 2);
            var preview = adventure.PreviewTrain(two.Order);
            Assert.AreEqual(2, preview.LevelBefore);
            Assert.AreEqual(3, preview.LevelAfter);
            Assert.IsTrue(preview.Evolves);
            adventure.Submit(AdventureChoice.Train(two.Order));
            var card = adventure.Hand.Single(c => c.Order == two.Order);
            Assert.AreEqual(3, card.Level);
            Assert.IsTrue(adventure.IsEvolved(card));
            Assert.AreEqual(TrainBlock.Evolved, adventure.TrainOptions().Single(o => o.Order == two.Order).Block);
        }

        [Test]
        public void NothingToTrain_LeavesOnlyRest()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Rest && a.Hand.Count == 0, a =>
            {
                if (a.Phase == AdventurePhase.Offer) return AdventureChoice.Skip;
                if (a.Phase == AdventurePhase.Relic) return AdventureChoice.SkipRelic;
                return AdventurePilot.Prefer(RoomKind.Rest, RoomKind.Battle)(a);
            });
            CollectionAssert.AreEqual(new[] { AdventureChoice.RestHeal }, adventure.Choices());
        }

        // ---- 창구 ----

        /// <summary>낼 수 없는 선택은 아무것도 바꾸지 않는다.</summary>
        [Test]
        public void ChoiceNotOffered_ChangesNothing()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad);
            var before = AdventurePilot.Describe(adventure);
            Assert.IsFalse(adventure.Submit(AdventureChoice.Door(9)));
            Assert.IsFalse(adventure.Submit(AdventureChoice.RestHeal));
            Assert.AreEqual(before, AdventurePilot.Describe(adventure));
            Assert.Throws<InvalidOperationException>(() => adventure.PrepareBattle());
        }

        /// <summary>미리보기는 고른 결과와 같고 모험을 바꾸지 않는다.</summary>
        [Test]
        public void Preview_MatchesTheChoiceAndChangesNothing()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Treasure, AdventurePilot.Prefer(RoomKind.Treasure, RoomKind.Battle), 30);
            var before = AdventurePilot.Describe(adventure);
            var coins = adventure.Preview(AdventureChoice.TakeCoins);
            var heal = adventure.Preview(AdventureChoice.TakeHeal);
            Assert.AreEqual(before, AdventurePilot.Describe(adventure));
            Assert.AreEqual(adventure.Coins + Data.Chapter.Coins.Treasure, coins.CoinsAfter);
            Assert.AreEqual(Math.Min(adventure.MaxHp, adventure.Hp + adventure.MaxHp * Data.Chapter.Heal.TreasurePercent / 100), heal.HpAfter);
            adventure.Submit(AdventureChoice.TakeHeal);
            Assert.AreEqual(heal.HpAfter, adventure.Hp);
        }

        /// <summary>교체: 런 칸이 찬 채 새 능동 스킬을 고르면 버릴 칸을 고르고, 취소하면 3택으로 돌아간다(10 규칙 6).</summary>
        [Test]
        public void Replace_AndCancel()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Replace);
            Assert.IsTrue(adventure.Submit(AdventureChoice.Cancel));
            Assert.AreEqual(AdventurePhase.Offer, adventure.Phase);
            var pick = Enumerable.Range(0, adventure.Offer.AugmentIds.Count).First(i => adventure.PreviewOffer(i).NeedsReplace);
            adventure.Submit(AdventureChoice.Pick(pick));
            var slot = adventure.Rules.RunSlots.First();
            var dropped = adventure.Hand.Single(card => card.SlotIndex == slot).AugmentId;
            var taken = adventure.Offer.AugmentIds[pick];
            adventure.Submit(AdventureChoice.Replace(slot));
            Assert.IsTrue(adventure.Hand.Any(card => card.AugmentId == taken && card.SlotIndex == slot));
            Assert.IsFalse(adventure.Hand.Any(card => card.AugmentId == dropped));
        }

        /// <summary>저장한 상태가 시드와 맞지 않으면 잇지 않는다.</summary>
        [Test]
        public void Restore_RejectsAStateThatDoesNotMatchTheSeed()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Crossroad && a.Depth == 2);
            var s = adventure.State;
            var other = new AdventureState(s.RunSeed + 1, s.ChapterId, s.Challenge, s.Start, s.Phase, s.Hp, s.Coins, s.Rooms, s.Doors, s.Gains, s.Offer, s.PendingPick, s.RelicOffer);
            Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, other));
            var rich = new AdventureState(s.RunSeed, s.ChapterId, s.Challenge, s.Start, s.Phase, s.Hp + 100000, s.Coins, s.Rooms, s.Doors, s.Gains, s.Offer, s.PendingPick, s.RelicOffer);
            Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, rich));
            var lost = new AdventureState(s.RunSeed, s.ChapterId, s.Challenge, s.Start, s.Phase, s.Hp, s.Coins, s.Rooms, s.Doors, s.Gains.Take(s.Gains.Count - 1), s.Offer, s.PendingPick, s.RelicOffer);
            Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, lost));
        }

        private static AdventureState Copy(AdventureState s, int? hp = null, int? coins = null, IEnumerable<AdventureGain> gains = null) =>
            new AdventureState(s.RunSeed, s.ChapterId, s.Challenge, s.Start, s.Phase, hp ?? s.Hp, coins ?? s.Coins, s.Rooms, s.Doors, gains ?? s.Gains, s.Offer, s.PendingPick, s.RelicOffer);

        /// <summary>결과 차례에서 포기하면 결과를 얹기 전에 끝난다. 그 모험도 잇는다.</summary>
        [Test]
        public void AbandonAtAnEventResult_CanBeRestored()
        {
            var adventure = ReachEvent("evt_blood_altar", 0);
            adventure.Submit(AdventureChoice.EventOption(0));
            Assert.IsTrue(adventure.Abandon());
            CollectionAssert.IsEmpty(adventure.EventModifiers);
            Assert.AreEqual(AdventurePhase.Lost, AdventureSession.Restore(Data, adventure.State).Phase);
        }

        /// <summary>결과 차례의 선택지가 그 HP 로는 고를 수 없는 것이었으면 잇지 않는다(규칙 5-3). 이으면 결과를 얹어 HP 가 0 아래로 간다.</summary>
        [Test]
        public void Restore_RejectsAnEventResultTheHpCouldNotPay()
        {
            var adventure = ReachEvent("evt_blood_altar", 0);
            adventure.Submit(AdventureChoice.EventOption(0));
            var s = adventure.State;
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, s));
            var error = Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(s, hp: 1)));
            StringAssert.Contains("blocked", error.Message);
        }

        /// <summary>얻은 카드는 그때 뜬 3택에 있던 것이어야 한다. 후보이기만 한 카드는 잇지 않는다.</summary>
        [Test]
        public void Restore_RejectsACardThatWasNotOffered()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Offer && a.Hand.Count == 0);
            var other = adventure.Rules.Candidates(adventure.Hand).Select(card => card.Id).First(id => !adventure.Offer.AugmentIds.Contains(id));
            adventure.Submit(AdventureChoice.Pick(0));
            var s = adventure.State;
            var card = s.Gains.Last();
            Assert.AreEqual(AdventureGainKind.Card, card.Kind);
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, s));
            var swapped = s.Gains.Take(s.Gains.Count - 1).Append(AdventureGain.Card(card.Depth, other, null));
            var error = Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(s, gains: swapped)));
            StringAssert.Contains("was not in offer", error.Message);
        }

        /// <summary>얻은 유물은 그 엘리트 방의 유물 고르기에 있던 것이어야 한다.</summary>
        [Test]
        public void Restore_RejectsARelicThatWasNotOffered()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Relic && a.Relics.Count == 0, AdventurePilot.Prefer(RoomKind.Elite, RoomKind.Battle));
            var offered = adventure.RelicOffer.Select(relic => relic.Id).ToList();
            var other = Data.Relics.Relics.Select(relic => relic.Id).First(id => !offered.Contains(id));
            adventure.Submit(AdventureChoice.Relic(0));
            var s = adventure.State;
            var relic = s.Gains.Last();
            Assert.AreEqual(AdventureGainKind.Relic, relic.Kind);
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, s));
            var swapped = s.Gains.Take(s.Gains.Count - 1).Append(AdventureGain.Relic(relic.Depth, other));
            var error = Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(s, gains: swapped)));
            StringAssert.Contains("was not offered", error.Message);
        }

        /// <summary>코인은 들어간 방과 기록으로 정해진다(보물만 코인 또는 회복). 맞지 않는 코인은 잇지 않는다.</summary>
        [Test]
        public void Restore_RejectsCoinsTheRoomsDidNotGive()
        {
            var start = New().State;
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, start));
            StringAssert.Contains("coins", Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(start, coins: 100))).Message);
            StringAssert.Contains("coins", Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(start, coins: int.MaxValue))).Message);

            var won = Reach(a => a.Phase == AdventurePhase.Offer && a.Depth == 0).State;
            Assert.AreEqual(Data.Chapter.Coins.Battle, won.Coins);
            Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(won, coins: 0)));
        }

        /// <summary>
        /// 이벤트 선택지는 그 방에 들어갈 때의 코인으로 고를 수 있던 것이어야 한다. 게임에서는 막히는 선택이므로 손으로 고친 저장만 이렇게 된다.
        /// </summary>
        [Test]
        public void Restore_RejectsAnEventOptionTheCoinsCouldNotPay()
        {
            var smith = Data.Event("evt_wandering_smith");
            var change = smith.Options[0].Branches[0].Modifiers.Single();
            AdventureState Paid(AdventureState at) => new AdventureState(at.RunSeed, at.ChapterId, at.Challenge, at.Start, AdventurePhase.Lost, 0, at.Coins - (int)smith.Options[0].Cost,
                at.Rooms.Take(at.Rooms.Count - 1).Append(new Room(at.Rooms.Last().Depth, RoomKind.Event, eventId: smith.Id, option: 0, branch: 0)),
                Array.Empty<Door>(), at.Gains.Append(AdventureGain.Modifier(at.Rooms.Last().Depth, change)), null, null, Array.Empty<string>());

            var rich = Reach(a => a.Phase == AdventurePhase.Event && a.CurrentEvent.Id == smith.Id && a.Coins >= smith.Options[0].Cost,
                AdventurePilot.Prefer(RoomKind.Event, RoomKind.Battle)).State;
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, Paid(rich)));

            var poor = Reach(a => a.Phase == AdventurePhase.Event && a.CurrentEvent.Id == smith.Id && a.Coins < smith.Options[0].Cost,
                AdventurePilot.Prefer(RoomKind.Event, RoomKind.Battle)).State;
            StringAssert.Contains("coins", Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Paid(poor))).Message);
        }

        /// <summary>포기한 마지막 방에 카드 기록이 있으면 그 전투를 이기고 코인을 받은 것이다. 코인을 받기 전 값은 잇지 않는다.</summary>
        [Test]
        public void Restore_RejectsALostRoomWithACardButNoBattleCoins()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Offer && a.Depth == 0);
            adventure.Submit(AdventureChoice.Skip);
            Assert.IsTrue(adventure.Abandon());
            var s = adventure.State;
            Assert.AreEqual(Data.Chapter.Coins.Battle, s.Coins);
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, s));
            StringAssert.Contains("coins", Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(s, coins: 0))).Message);
        }

        /// <summary>첫 전투는 가득 찬 HP 로 시작한다. HP 는 전투 결과를 적지 않아 그 밖에는 범위만 본다.</summary>
        [Test]
        public void Restore_RejectsAFirstBattleWithoutFullHp()
        {
            var start = New().State;
            StringAssert.Contains("full hp", Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(start, hp: 1))).Message);
        }

        /// <summary>보스 방은 카드를 주지 않는다. 보스에게 진 모험에 그 방의 카드 기록이 있으면 잇지 않는다.</summary>
        [Test]
        public void Restore_RejectsACardFromTheBossRoom()
        {
            var adventure = Reach(a => a.Phase == AdventurePhase.Battle && a.Room.Kind == RoomKind.Boss, AdventurePilot.Prefer(RoomKind.Battle));
            adventure.FinishBattle(Result.Lose, 0);
            var s = adventure.State;
            Assert.DoesNotThrow(() => AdventureSession.Restore(Data, s));
            var card = AdventureGain.Card(s.Rooms.Count - 1, null, null);
            Assert.Throws<ArgumentException>(() => AdventureSession.Restore(Data, Copy(s, gains: s.Gains.Append(card))));
        }

        /// <summary>쉼터에서 단련할 수 있다고 보인 카드와 실제로 단련되는 카드가 같다.</summary>
        [Test]
        public void TrainOptions_MatchWhatTrainAccepts()
        {
            var checkedCards = 0;
            for (var seed = 1; seed <= 60; seed++)
            {
                var adventure = AdventurePilot.Until(New(seed), a => a.Phase == AdventurePhase.Rest && a.Hand.Count > 2,
                    AdventurePilot.Prefer(RoomKind.Rest, RoomKind.Battle), AdventurePilot.FakeWin());
                if (adventure == null) continue;
                foreach (var option in adventure.TrainOptions())
                {
                    bool accepted;
                    try
                    {
                        adventure.Rules.Train(adventure.Hand, option.Order);
                        accepted = true;
                    }
                    catch (ArgumentException)
                    {
                        accepted = false;
                    }

                    Assert.AreEqual(accepted, option.Available, option.Augment.AugmentId);
                    checkedCards++;
                }
            }

            Assert.Greater(checkedCards, 20);
        }
    }
}
