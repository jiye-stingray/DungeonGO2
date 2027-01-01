using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>플레이어의 스킬 슬롯과 펫이 주는 스킬.</summary>
    public class BattleSkillSlotTests
    {
        private static BattleSetup With(params (string Id, SkillSource Source)[] actives)
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 0, 0, 1)), Enemy(0));
            foreach (var (id, source) in actives) setup.Player.Skills.Add(new SkillSetup(Skill(1, id: id), source));
            return setup;
        }

        private static string[] Slots(BattleTestKit kit)
        {
            return kit.Battle.State.Slots.InstanceIds.Select(id => id == null ? "-" : kit.Unit(0).Skills.Single(skill => skill.InstanceId == id).Def.Id).ToArray();
        }

        private static void AssertRejected(BattleSetup setup, string word)
        {
            StringAssert.Contains(word, Assert.Throws<ArgumentException>(() => new BattleTestKit(setup)).Message);
        }

        [Test]
        public void Slots_FollowTheSourceOrder()
        {
            var setup = With(("r1", SkillSource.Run), ("w", SkillSource.Weapon), ("r2", SkillSource.Run), ("c", SkillSource.Character));
            setup.Player.Skills.Insert(0, new SkillSetup(Passive("p", SkillTrigger.OnKill, TargetType.Self, new EnergyEffect(1)), SkillSource.Character));
            var kit = new BattleTestKit(setup);

            CollectionAssert.AreEqual(new[] { "c", "w", "r1", "r2" }, Slots(kit));
            Assert.AreEqual(2, kit.Battle.State.Slots.LockedCount);
            // 번호도 같은 순서이고, 패시브는 번호만 있고 슬롯이 없다.
            CollectionAssert.AreEqual(new[] { "0 p - True", "1 c 0 True", "2 w 1 True", "3 r1 2 False", "4 r2 3 False" },
                kit.Unit(0).Skills.Select(skill => string.Join(" ", skill.InstanceId, skill.Def.Id, skill.SlotIndex?.ToString() ?? "-", skill.Locked)));
        }

        [Test]
        public void EmptySlots_StayEmpty()
        {
            var one = new BattleTestKit(With(("w", SkillSource.Weapon)));
            CollectionAssert.AreEqual(new[] { "w", "-", "-", "-" }, Slots(one));
            Assert.AreEqual(1, one.Battle.State.Slots.LockedCount);

            var none = new BattleTestKit(With());
            CollectionAssert.AreEqual(new[] { "-", "-", "-", "-" }, Slots(none));
            Assert.AreEqual(0, none.Battle.State.Slots.LockedCount);
        }

        [Test]
        public void TwoCharacterSkillsAndAWeapon_LockThree()
        {
            var kit = new BattleTestKit(With(("c1", SkillSource.Character), ("c2", SkillSource.Character), ("w", SkillSource.Weapon), ("r", SkillSource.Run)));

            Assert.AreEqual(3, kit.Battle.State.Slots.LockedCount);
        }

        [Test]
        public void RunSkills_MayFillEverySlot()
        {
            CollectionAssert.AreEqual(new[] { "a", "b", "c", "d" },
                Slots(new BattleTestKit(With(("a", SkillSource.Run), ("b", SkillSource.Run), ("c", SkillSource.Run), ("d", SkillSource.Run)))));
        }

        [TestCase("3 active skills from Character", SkillSource.Character, SkillSource.Character, SkillSource.Character)]
        [TestCase("2 active skills from Weapon", SkillSource.Weapon, SkillSource.Weapon)]
        [TestCase("5 active skills from all sources", SkillSource.Run, SkillSource.Run, SkillSource.Run, SkillSource.Run, SkillSource.Run)]
        [TestCase("source cannot be Talent", SkillSource.Talent)]
        [TestCase("cannot be Pet", SkillSource.Pet)]
        [TestCase("cannot be Monster", SkillSource.Monster)]
        public void SkillsThatDoNotFit_AreRejected(string word, params SkillSource[] sources)
        {
            AssertRejected(With(sources.Select(source => ("s", source)).ToArray()), word);
        }

        [Test]
        public void Passives_TakeNoSlot()
        {
            var setup = With(("r", SkillSource.Run));
            for (var i = 0; i < 6; i++) setup.Player.Skills.Add(new SkillSetup(Passive("p" + i, SkillTrigger.OnKill, TargetType.Self, new EnergyEffect(1)), SkillSource.Talent));

            var kit = new BattleTestKit(setup);

            CollectionAssert.AreEqual(new[] { "r", "-", "-", "-" }, Slots(kit));
            Assert.AreEqual(7, kit.Unit(0).Skills.Count);
        }

        [Test]
        public void MonsterSkills_HaveNoSlotOrLock()
        {
            var setup = Setup(Player(), Enemy(0, unitType: UnitType.Boss, energy: new EnergySetup(3, 0, 0, 1), skills: Skill(1)));
            var skill = new BattleTestKit(setup).Unit(1).Skills.Single();

            Assert.IsNull(skill.SlotIndex);
            Assert.IsFalse(skill.Locked);
            Assert.AreEqual(SkillSource.Monster, skill.Source);
        }

        [TestCase(SkillSource.Run)]
        [TestCase(SkillSource.Character)]
        public void MonsterWithAPlayerSource_IsRejected(SkillSource source)
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Enemies[0].Skills.Add(new SkillSetup(Passive(SkillTrigger.OnKill, TargetType.Self, new EnergyEffect(1)), source));

            AssertRejected(setup, "cannot be " + source);
        }

        // ---- 펫

        /// <summary>펫은 매 라운드 끝에 적 하나를 때리고 주인에게 쉴드를 준다.</summary>
        private static BattleSetup WithPet(params UnitSetup[] enemies)
        {
            var setup = Setup(Player(atk: 100), enemies);
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.SkillDmg, 49));
            setup.Companions.Add(new CompanionSetup { Slot = 1, PetId = "pet_none" });
            setup.Companions.Add(new CompanionSetup
            {
                Slot = 0,
                PetId = "pet_a",
                Skills = { Passive("bite", SkillTrigger.OnEveryNRounds, TargetType.SingleEnemy, new DamageEffect(50), new ShieldEffect(20, targetType: TargetType.Self)) }
            });
            return setup;
        }

        [Test]
        public void Pets_FireInSlotOrder_WhateverTheListOrder()
        {
            var setup = Setup(Player(atk: 100), Enemy(0, hp: 100000));
            SkillDef Bite(string id) => Passive(id, SkillTrigger.OnEveryNRounds, TargetType.SingleEnemy, new DamageEffect(10));
            setup.Companions.Add(new CompanionSetup { Slot = 2, PetId = "pet_c", Skills = { Bite("bite_c") } });
            setup.Companions.Add(new CompanionSetup { Slot = 0, PetId = "pet_a", Skills = { Bite("bite_a") } });
            setup.Companions.Add(new CompanionSetup { Slot = 1, PetId = "pet_b", Skills = { Bite("bite_b") } });
            var kit = new BattleTestKit(setup);
            kit.Step(6);

            var fired = kit.Battle.State.Events.Where(e => e.Type == EventType.PassiveTriggered && ByPet(e))
                .Select(e => kit.Unit(0).Skills.Single(skill => skill.InstanceId == e.Origin.SkillInstanceId).Def.Id).Take(3);
            CollectionAssert.AreEqual(new[] { "bite_a", "bite_b", "bite_c" }, fired);
            CollectionAssert.AreEqual(new[] { "0 pet_a", "1 pet_b", "2 pet_c" }, kit.Battle.State.Companions.Select(companion => companion.Slot + " " + companion.PetId));
        }

        [TestCase(3, "companion slot must be between 0 and 2")]
        [TestCase(-1, "companion slot must be between 0 and 2")]
        [TestCase(0, "companion slot 0 is duplicated")]
        public void CompanionSlots_AreZeroToTwoAndUnique(int slot, string word)
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Companions.Add(new CompanionSetup { Slot = 0, PetId = "pet_a" });
            setup.Companions.Add(new CompanionSetup { Slot = slot, PetId = "pet_b" });
            StringAssert.Contains(word, Assert.Catch<ArgumentException>(() => new BattleTestKit(setup)).Message);
        }

        [Test]
        public void ThePetCannotBeInTwoSlots()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Companions.Add(new CompanionSetup { Slot = 0, PetId = "pet_a" });
            setup.Companions.Add(new CompanionSetup { Slot = 1, PetId = "pet_a" });
            StringAssert.Contains("pet pet_a is in two companion slots", Assert.Catch<ArgumentException>(() => new BattleTestKit(setup)).Message);
        }

        private static bool ByPet(BattleEvent e) => e.SourceRef.HasValue && e.SourceRef.Value.Kind == SourceKind.Companion;

        [Test]
        public void PetSkill_UsesTheOwnersStatsAndNamesThePet()
        {
            var kit = new BattleTestKit(WithPet(Enemy(0)));
            kit.Step(3);

            var skill = kit.Unit(0).Skills.Single();
            Assert.AreEqual("0 Pet Companion 0", string.Join(" ", skill.OwnerUnitId, skill.Source, skill.SourceRef.Kind, skill.SourceRef.Id));
            CollectionAssert.AreEqual(new[] { 1, 0 }, kit.Battle.State.Companions.Select(companion => companion.SkillInstanceIds.Count));

            var events = kit.Battle.State.Events.Where(ByPet).ToArray();
            CollectionAssert.AreEqual(
                new[] { EventType.PassiveTriggered, EventType.TargetsResolved, EventType.Damaged, EventType.TargetsResolved, EventType.ShieldChanged },
                events.Select(e => e.Type));
            Assert.IsTrue(events.All(e => e.ActorId == 0 && e.SourceRef.Value.Id == 0));
            // 공격력 100 의 50% 에 SkillDmg 49 와 DmgDealt 1 이 붙고 방어가 100/101 을 곱한다: 74.25…
            // 일반 공격은 두 라운드째까지 두 번이다.
            Assert.AreEqual(1000 - 100 - 74 - 100, kit.Unit(1).CurrentHp);
            Assert.AreEqual(20, kit.Unit(0).Shield);
        }

        [TestCase(false, 2)]
        [TestCase(true, 1)]
        public void PetTarget_IsTheFocusOnlyInManualBattle(bool auto, int target)
        {
            var kit = Waiting(WithPet(Enemy(0), Enemy(1)));
            kit.Battle.SetFocus(2);
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();
            kit.Battle.SetAutoBattle(auto);
            kit.Step(3);

            Assert.AreEqual(target, kit.Battle.State.Events.First(e => e.Type == EventType.Damaged && ByPet(e)).TargetId);
        }

        [Test]
        public void PetThatKillsTheLastEnemy_WinsAtOnce()
        {
            var kit = new BattleTestKit(WithPet(Enemy(0, hp: 150)));
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(1, kit.Battle.State.Round);
            // 이긴 뒤의 효과는 실행하지 않는다.
            Assert.AreEqual(0, kit.Unit(0).Shield);
        }

        [Test]
        public void PetEnergy_IsRecordedForTheOwnerAndThePet()
        {
            var energy = new EnergySetup(3, 1, 0, 0);
            var setup = Setup(Player(energy: energy), Enemy(0, unitType: UnitType.Boss, energy: energy));
            setup.Companions.Add(new CompanionSetup { PetId = "p", Skills = { Passive(SkillTrigger.OnEveryNRounds, TargetType.SingleEnemy, new EnergyEffect(1)) } });
            var kit = new BattleTestKit(setup);
            kit.Step(3);

            CollectionAssert.AreEqual(new[] { "EnergyChanged actor=0 target=1 source=Companion:0 amount=1 energy=2" }, kit.Lines(EventType.EnergyChanged));
        }

        [Test]
        public void Log_ListsTheSkillsOfEachPet()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Companions.Add(new CompanionSetup { PetId = "none" });
            foreach (var id in new[] { "a", "b" })
            {
                setup.Companions.Add(new CompanionSetup { Slot = setup.Companions.Count, PetId = "pet_" + id, Skills = { Passive(id, SkillTrigger.OnEveryNRounds, TargetType.Self, new ShieldEffect(1)) } });
            }

            CollectionAssert.AreEqual(
                new[] { "companion 0 none slot=0 owner=0 skills=-", "companion 1 pet_a slot=1 owner=0 skills=0:a", "companion 2 pet_b slot=2 owner=0 skills=1:b" },
                BattleLogText.Write(new BattleTestKit(setup).Battle.State).Split('\n').Where(line => line.StartsWith("companion")));
        }

        [Test]
        public void PetSkillOfAnotherTrigger_IsRejected()
        {
            var setup = WithPet(Enemy(0));
            setup.Companions[1].Skills[0] = Passive("p", SkillTrigger.OnBattleStart, TargetType.Self, new ShieldEffect(20));
            AssertRejected(setup, "the trigger of p must be OnEveryNRounds");

            setup.Companions[1].Skills[0] = Skill(1, id: "a");
            AssertRejected(setup, "the trigger of a must be OnEveryNRounds");

            setup.Companions[1].Skills[0] = Passive("ok", SkillTrigger.OnEveryNRounds, TargetType.Self, new ShieldEffect(20));
            setup.Companions[1].Skills.Add(Passive("second", SkillTrigger.OnKill, TargetType.Self, new ShieldEffect(20)));
            AssertRejected(setup, "the trigger of second must be OnEveryNRounds");
        }

        [Test]
        public void NullPetSkills_AreRejected()
        {
            var setup = WithPet(Enemy(0));
            setup.Companions[1].Skills = new List<SkillDef> { null };
            AssertRejected(setup, "companion skills has a null value");

            setup.Companions[1].Skills = null;
            AssertRejected(setup, "companion skills has a null value");
        }
    }
}
