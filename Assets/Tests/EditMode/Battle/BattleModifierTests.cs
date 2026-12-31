using System;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>전투를 시작할 때 스탯을 확정하고, 전투 중 보정이 붙고 떨어지는 규칙.</summary>
    public class BattleModifierTests
    {
        private const string Gear = "+30 Equipment, +20 Pet, +10% Equipment";

        private static BattleSetup Geared()
        {
            var setup = Setup(Player(atk: 100), Enemy(0), Enemy(1));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.Atk, Gear));
            return setup;
        }

        /// <summary>전투가 시작될 때 action 을 하고 첫 유닛 턴까지 돌린다.</summary>
        private static BattleTestKit AtStart(BattleSetup setup, Action<BattleTestKit> action)
        {
            var kit = new BattleTestKit(setup);
            var called = false;
            kit.Battle.Subscribe(TriggerType.BattleStart, (type, unit, source) =>
            {
                action(kit);
                called = true;
            });
            kit.Step();
            Assert.IsTrue(called);
            return kit;
        }

        private static string[] Changes(BattleTestKit kit)
        {
            return BattleLogText.Write(kit.Battle.State).Split('\n')
                .Where(line => line.Contains(" StatChanged ") || line.Contains(" EnergyChanged "))
                .Select(line => line.Substring(line.IndexOf(' ') + 1))
                .ToArray();
        }

        private static int Atk(BattleTestKit kit) => kit.Unit(0).Stats[StatType.Atk].Whole;

        [Test]
        public void Start_FixesStatsHpAndEnergy()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 1)), Enemy(0));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.Hp, "+200 Equipment"));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.EnergyMax, "-2 Run"));
            setup.Enemies[0].BaseStats = Stats(atk: 100);
            setup.Enemies[0].Modifiers.AddRange(Modifiers(StatType.Atk, Gear));

            var kit = new BattleTestKit(setup);

            Assert.IsEmpty(kit.Battle.State.Events);
            Assert.AreEqual(1200, kit.Unit(0).CurrentHp);
            Assert.AreEqual(1200, kit.Unit(0).MaxHp);
            Assert.AreEqual(1, kit.Unit(0).Energy);
            Assert.AreEqual(1, kit.Unit(0).InitialEnergy);
            Assert.AreEqual(1, kit.Unit(0).MaxEnergy);
            Assert.AreEqual(165, kit.Unit(1).Stats[StatType.Atk].Whole);
            Assert.AreSame(kit.Unit(1).StartStats, kit.Unit(1).CurrentStats);
        }

        [Test]
        public void Boss_CalculatesLikeThePlayer()
        {
            var energy = new EnergySetup(3, 2, 0, 1);
            var setup = Setup(Player(energy: energy), Enemy(0, unitType: UnitType.Boss, energy: energy));
            foreach (var unit in new[] { setup.Player, setup.Enemies[0] })
            {
                unit.BaseStats = Stats(1000, 100, 10, energy, (StatType.Dodge, 5));
                unit.Modifiers.AddRange(Modifiers(StatType.Atk, Gear));
                unit.Modifiers.AddRange(Modifiers(StatType.Dodge, "+70 Run"));
            }

            var kit = new BattleTestKit(setup);

            foreach (var stat in StatTypes.All)
            {
                Assert.AreEqual(Text(kit.Unit(0).StartStats.Breakdown(stat)), Text(kit.Unit(1).StartStats.Breakdown(stat)));
            }

            Assert.AreEqual("165 60", kit.Unit(1).Stats[StatType.Atk] + " " + kit.Unit(1).Stats[StatType.Dodge]);
        }

        [Test]
        public void BuffLeftAtTheEnd_DoesNotReachTheNextBattle()
        {
            var setup = Geared();
            var kit = AtStart(setup, k => k.Battle.AddModifier(k.Unit(0), Percent(StatType.Atk, 20)));
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(195, Atk(kit));
            Assert.AreEqual(165, Atk(new BattleTestKit(setup)));
        }

        [Test]
        public void Log_KeepsStartStatsAndRestoresHpAndEnergy()
        {
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 1)), Enemy(0, hp: 100, atk: 10));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.Atk, Gear));
            var kit = AtStart(setup, k =>
            {
                k.Battle.AddModifier(k.Unit(0), Percent(StatType.Atk, 20));
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.Hp, -300));
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.EnergyMax, -2));
            });
            while (kit.Step() != StepResult.Ended) { }

            var lines = BattleLogText.Write(kit.Battle.State).Split('\n');
            StringAssert.Contains(" hp=1000 atk=165 ", lines[1]);
            StringAssert.Contains(" energy=3/3 ", lines[1]);
            Assert.AreEqual("stat 0 Atk final=165 base=100 flat=Equipment:30,Pet:20 percent=Equipment:10", lines[2]);

            string Last(string key) => lines.Where(line => line.Contains(" target=0 ") && line.Contains(" " + key + "="))
                .Last().Split(' ').Single(word => word.StartsWith(key + "=")).Substring(key.Length + 1);
            Assert.AreEqual("700 1", kit.Unit(0).CurrentHp + " " + kit.Unit(0).Energy);
            Assert.AreEqual("700 1", Last("hp") + " " + Last("energy"));
        }

        [Test]
        public void SetupChangedAfterStart_DoesNotReachTheBattle()
        {
            var setup = Geared();
            var kit = new BattleTestKit(setup);

            setup.Player.Modifiers.Clear();
            setup.Player.BaseStats = Stats(atk: 1);
            kit.Battle.Subscribe(TriggerType.BattleStart, (type, unit, source) => kit.Battle.AddModifier(kit.Unit(0), Percent(StatType.Atk, 20)));
            Assert.AreEqual(165, Atk(kit));
            kit.Step();

            Assert.AreEqual(195, Atk(kit));
            Assert.AreEqual(1000 - 195, kit.Unit(1).CurrentHp);
        }

        [Test]
        public void Buff_JoinsTheSameLayerAsGear()
        {
            var id = 0;
            var kit = AtStart(Geared(), k =>
            {
                Assert.AreEqual(165, Atk(k));
                id = k.Battle.AddModifier(k.Unit(0), Percent(StatType.Atk, 20)).Value;
                Assert.AreEqual(195, Atk(k));
            });

            Assert.AreEqual(1000 - 195, kit.Unit(1).CurrentHp);
            Assert.AreEqual(165, kit.Unit(0).StartStats.Final[StatType.Atk].Whole);
            Assert.AreEqual(20, kit.Unit(0).CurrentStats.Breakdown(StatType.Atk).PercentBySource[StatSourceKind.Buff].Whole);

            var removed = AtStart(Geared(), k =>
            {
                var added = k.Battle.AddModifier(k.Unit(0), Percent(StatType.Atk, 20)).Value;
                Assert.IsTrue(k.Battle.RemoveModifier(k.Unit(0), added));
                Assert.AreEqual(165, Atk(k));
                Assert.AreEqual(id, added);
            });
            CollectionAssert.AreEqual(new[]
            {
                "StatChanged target=0 stat=Atk before=165 after=195",
                "StatChanged target=0 stat=Atk before=195 after=165"
            }, Changes(removed));
        }

        [Test]
        public void SameModifier_StacksAndComesOffOneByOne()
        {
            AtStart(Geared(), k =>
            {
                var buff = Percent(StatType.Atk, 20);
                var ids = Enumerable.Range(0, 3).Select(i => k.Battle.AddModifier(k.Unit(0), buff).Value).ToArray();
                Assert.AreEqual(255, Atk(k));
                Assert.IsTrue(k.Battle.RemoveModifier(k.Unit(0), ids[1]));
                Assert.AreEqual(225, Atk(k));
                Assert.IsFalse(k.Battle.RemoveModifier(k.Unit(0), ids[1]));
                Assert.AreEqual(225, Atk(k));
            });
        }

        [Test]
        public void ClampedDebuff_ComesOffToTheOldValue()
        {
            AtStart(Geared(), k =>
            {
                var id = k.Battle.AddModifier(k.Unit(0), Flat(StatType.Atk, -99999)).Value;
                Assert.AreEqual(1, Atk(k));
                k.Battle.RemoveModifier(k.Unit(0), id);
                Assert.AreEqual(165, Atk(k));
            });
        }

        [Test]
        public void UnchangedStat_LeavesNoEvent()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.Dodge, "+70 Equipment"));

            var kit = AtStart(setup, k =>
            {
                var id = k.Battle.AddModifier(k.Unit(0), Flat(StatType.Dodge, 10));
                Assert.IsNotNull(id);
                Assert.IsTrue(k.Battle.RemoveModifier(k.Unit(0), id.Value));
            });

            Assert.IsEmpty(Changes(kit));
        }

        [Test]
        public void ModifierHiddenByTheLimit_StillCounts()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.Dodge, "+60 Equipment"));

            AtStart(setup, k =>
            {
                string Dodge() => k.Unit(0).Stats[StatType.Dodge].ToString();
                var hidden = k.Battle.AddModifier(k.Unit(0), Flat(StatType.Dodge, 10)).Value;
                Assert.AreEqual("60", Dodge());
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.Dodge, -20));
                Assert.AreEqual("50", Dodge());
                k.Battle.RemoveModifier(k.Unit(0), hidden);
                Assert.AreEqual("40", Dodge());
            });
        }

        [Test]
        public void RemoveModifier_OfOtherUnitOrUnknown_IsFalse()
        {
            AtStart(Geared(), k =>
            {
                var id = k.Battle.AddModifier(k.Unit(0), Percent(StatType.Atk, 20)).Value;
                Assert.IsFalse(k.Battle.RemoveModifier(k.Unit(1), id));
                Assert.IsFalse(k.Battle.RemoveModifier(k.Unit(0), id + 1));
                Assert.IsFalse(k.Battle.RemoveModifier(k.Unit(0), -1));
                Assert.AreEqual(195, Atk(k));
            });
        }

        [Test]
        public void StatChanged_KeepsOwnerAndSource()
        {
            var kit = AtStart(Geared(), k =>
                k.Battle.AddModifier(k.Unit(1), Flat(StatType.Atk, 1), k.Unit(0), new SourceRef(SourceKind.Companion, 2)));

            var changed = kit.Battle.State.Events.Single(e => e.Type == EventType.StatChanged);
            Assert.AreEqual(0, changed.ActorId);
            Assert.AreEqual(1, changed.TargetId);
            Assert.AreEqual(SourceKind.Companion, changed.SourceRef.Value.Kind);
            Assert.AreEqual(2, changed.SourceRef.Value.Id);
        }

        [Test]
        public void RemovalAndEnergyCut_KeepOwnerAndSource()
        {
            var by = new SourceRef(SourceKind.Companion, 2);
            var kit = AtStart(Setup(Player(energy: new EnergySetup(3, 2, 0, 0)), Enemy(0)), k =>
            {
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.EnergyMax, -2), k.Unit(1), by);
                var id = k.Battle.AddModifier(k.Unit(0), Flat(StatType.Atk, 1)).Value;
                k.Battle.RemoveModifier(k.Unit(0), id, k.Unit(1), by);
            });

            var changes = kit.Battle.State.Events;
            foreach (var change in new[] { changes.Single(e => e.Type == EventType.EnergyChanged), changes.Last(e => e.Type == EventType.StatChanged) })
            {
                Assert.AreEqual(1, change.ActorId);
                Assert.AreEqual(2, change.SourceRef.Value.Id);
            }
        }

        [Test]
        public void SmallChange_LeavesAnEvent()
        {
            var kit = AtStart(Setup(Player(), Enemy(0)), k => k.Battle.AddModifier(k.Unit(0), Flat(StatType.CritRate, Number("0.3"))));

            CollectionAssert.AreEqual(new[] { "StatChanged target=0 stat=CritRate before=0 after=0.3" }, Changes(kit));
        }

        [Test]
        public void LogStats_AreSortedStartValuesAndShowZeroSums()
        {
            var setup = Setup(Player(atk: 100), Enemy(0));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.Atk, "+20 Pet, +30 Equipment"));
            setup.Player.Modifiers.AddRange(Modifiers(StatType.Spd, "+10 Equipment, -10 Equipment"));
            var kit = AtStart(setup, k => k.Battle.AddModifier(k.Unit(0), Percent(StatType.Atk, 20)));

            foreach (var text in new[] { BattleLogText.Write(kit.Battle.State), BattleLogText.WriteStats(kit.Unit(0)) })
            {
                StringAssert.Contains("stat 0 Atk final=150 base=100 flat=Equipment:30,Pet:20\n", text);
                StringAssert.Contains("stat 0 Spd final=10 base=10 flat=Equipment:0\n", text);
            }
        }

        [Test]
        public void BrokenBattle_RejectsModifiers()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0)));
            var asked = false;
            kit.On(TriggerType.UnitDied, 1, () => throw new NotSupportedException());
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                Assert.Throws<NotSupportedException>(() => kit.Kill(1));
                AssertRejected<InvalidOperationException>(kit, () => kit.Battle.AddModifier(kit.Unit(0), Flat(StatType.Atk, 1)));
                AssertRejected<InvalidOperationException>(kit, () => kit.Battle.RemoveModifier(kit.Unit(0), 0));
                asked = true;
            });

            Assert.Throws<InvalidOperationException>(() => kit.Step());
            Assert.IsTrue(asked);
        }

        [Test]
        public void MaxHpDown_CutsCurrentHpAndUpKeepsIt()
        {
            var kit = AtStart(Setup(Player(), Enemy(0)), k =>
            {
                var player = k.Unit(0);
                var down = k.Battle.AddModifier(player, Flat(StatType.Hp, -300)).Value;
                Assert.AreEqual("700/700", player.CurrentHp + "/" + player.MaxHp);
                k.Battle.RemoveModifier(player, down);
                Assert.AreEqual("700/1000", player.CurrentHp + "/" + player.MaxHp);
                k.DealPiercing(0, 200, 1);
                down = k.Battle.AddModifier(player, Flat(StatType.Hp, -300)).Value;
                Assert.AreEqual("500/700", player.CurrentHp + "/" + player.MaxHp);
                k.Battle.RemoveModifier(player, down);
                k.Battle.AddModifier(player, Flat(StatType.Hp, 200));
                Assert.AreEqual("500/1200", player.CurrentHp + "/" + player.MaxHp);
            });

            CollectionAssert.AreEqual(new[]
            {
                "StatChanged target=0 stat=Hp before=1000 after=700 hp=700",
                "StatChanged target=0 stat=Hp before=700 after=1000 hp=700",
                "StatChanged target=0 stat=Hp before=1000 after=700 hp=500",
                "StatChanged target=0 stat=Hp before=700 after=1000 hp=500",
                "StatChanged target=0 stat=Hp before=1000 after=1200 hp=500"
            }, Changes(kit));
        }

        [Test]
        public void MaxHpDown_NeverKills()
        {
            var kit = AtStart(Setup(Player(), Enemy(0)), k =>
            {
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.Hp, -99999));
                k.Battle.AddModifier(k.Unit(1), Percent(StatType.Hp, -100));

                foreach (var unit in k.Battle.State.Units) Assert.AreEqual("1/1 True", unit.CurrentHp + "/" + unit.MaxHp + " " + unit.IsAlive);
                CollectionAssert.DoesNotContain(k.EventTypes(), EventType.UnitDied);
                CollectionAssert.DoesNotContain(k.EventTypes(), EventType.Damaged);
            });

            Assert.AreEqual(1, kit.Count("UnitDied 1"));
        }

        [Test]
        public void EnergyMaxDown_CutsEnergyAndUpKeepsIt()
        {
            var kit = AtStart(Setup(Player(energy: new EnergySetup(3, 2, 0, 0)), Enemy(0)), k =>
            {
                var player = k.Unit(0);
                var small = k.Battle.AddModifier(player, Flat(StatType.EnergyMax, -1)).Value;
                Assert.AreEqual("2/2", player.Energy + "/" + player.MaxEnergy);
                k.Battle.RemoveModifier(player, small);
                var large = k.Battle.AddModifier(player, Flat(StatType.EnergyMax, -2)).Value;
                Assert.AreEqual("1/1", player.Energy + "/" + player.MaxEnergy);
                k.Battle.RemoveModifier(player, large);
                Assert.AreEqual("1/3", player.Energy + "/" + player.MaxEnergy);
            });

            CollectionAssert.AreEqual(new[]
            {
                "StatChanged target=0 stat=EnergyMax before=3 after=2",
                "StatChanged target=0 stat=EnergyMax before=2 after=3",
                "StatChanged target=0 stat=EnergyMax before=3 after=1",
                "EnergyChanged target=0 amount=-1 energy=1",
                "StatChanged target=0 stat=EnergyMax before=1 after=3"
            }, Changes(kit));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EnergyMaxDown_MakesASkillUnaffordable(bool auto)
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 0), skills: Skill(2)), Enemy(0));
            setup.AutoBattle = auto;
            var kit = AtStart(setup, k => k.Battle.AddModifier(k.Unit(0), Flat(StatType.EnergyMax, -2)));

            if (!auto)
            {
                Assert.IsFalse(kit.Battle.SubmitAction(ActionType.Skill, 0));
                Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
                Assert.IsTrue(kit.Battle.SubmitAction(ActionType.BasicAttack));
                kit.Step();
            }

            Assert.AreEqual(ActionType.BasicAttack, kit.PlayerChoices().Single().Action);
            Assert.AreEqual(1, kit.Unit(0).Energy);
        }

        [Test]
        public void EnergyBuffOnUnitWithoutEnergy_GivesNoEnergy()
        {
            var kit = AtStart(Setup(Player(spd: 1), Enemy(0, spd: 9)), k =>
            {
                foreach (var stat in new[] { StatType.EnergyMax, StatType.EnergyGainPerTurn, StatType.EnergyGainPerBasic })
                {
                    k.Battle.AddModifier(k.Unit(1), Flat(stat, 1));
                    Assert.AreEqual(1, k.Unit(1).Stats[stat].Whole);
                }
            });

            Assert.IsNull(kit.Unit(1).Energy);
            CollectionAssert.DoesNotContain(kit.EventTypes(), EventType.EnergyChanged);
            Assert.IsNull(kit.Choices(1).Single().ChosenBy);
        }

        [Test]
        public void EnergyGainBuffs_ChangeTheNextCharge()
        {
            var kit = AtStart(Setup(Player(energy: new EnergySetup(9, 0, 0, 1)), Enemy(0)), k =>
            {
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.EnergyGainPerBasic, 1));
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.EnergyGainPerTurn, 3));
            });

            CollectionAssert.AreEqual(new[]
            {
                "EnergyChanged actor=0 target=0 amount=3 energy=3",
                "EnergyChanged actor=0 target=0 amount=2 energy=5"
            }, Changes(kit).Skip(2));
        }

        [TestCase(0, ActionType.BasicAttack)]
        [TestCase(200, ActionType.Skill)]
        public void AutoHeal_LooksAtTheCurrentMaxHp(int moreHp, ActionType expected)
        {
            var player = Player(energy: new EnergySetup(3, 1, 0, 0), skills: Skill(1, TargetType.Self));
            var kit = AtStart(Setup(player, Enemy(0)), k =>
            {
                k.DealPiercing(0, 450, 0);
                k.Battle.AddModifier(k.Unit(0), Flat(StatType.Hp, moreHp));
            });

            Assert.AreEqual(expected, kit.PlayerChoices().Single().Action);
            Assert.AreEqual(expected == ActionType.Skill ? 551 : 550, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void WhileChoosing_ModifiersCannotChange()
        {
            void Check(BattleTestKit kit)
            {
                AssertRejected<InvalidOperationException>(kit, () => kit.Battle.AddModifier(kit.Unit(0), Flat(StatType.Atk, 1)));
                AssertRejected<InvalidOperationException>(kit, () => kit.Battle.RemoveModifier(kit.Unit(0), 0));
            }

            var setup = Setup(Player(spd: 1), Enemy(0, spd: 9, unitType: UnitType.Boss, energy: new EnergySetup(3, 0, 0, 0)));
            var kitUnderTest = new BattleTestKit(setup);
            var asked = 0;
            kitUnderTest.Battle.Subscribe(TriggerType.BattleStart, (type, unit, source) =>
                kitUnderTest.Battle.AddModifier(kitUnderTest.Unit(0), Flat(StatType.Atk, 1)));
            kitUnderTest.Rules.OnFilterTargets = (battle, actor) => { asked++; Check(kitUnderTest); };
            kitUnderTest.Rules.Pattern = unit => { asked++; Check(kitUnderTest); return null; };

            kitUnderTest.Step();

            Assert.AreEqual(2, asked);
        }

        [Test]
        public void OutsideStep_Throws()
        {
            var kit = AtStart(Geared(), k => k.Battle.AddModifier(k.Unit(0), Percent(StatType.Atk, 20)));

            AssertRejected<InvalidOperationException>(kit, () => kit.Battle.AddModifier(kit.Unit(0), Flat(StatType.Atk, 1)));
            AssertRejected<InvalidOperationException>(kit, () => kit.Battle.RemoveModifier(kit.Unit(0), 0));
        }

        [Test]
        public void InvalidArguments_Throw()
        {
            var other = new BattleTestKit(Geared());
            AtStart(Geared(), k =>
            {
                var buff = Flat(StatType.Atk, 1);
                AssertRejected<ArgumentException>(k, () => k.Battle.AddModifier(other.Unit(0), buff));
                AssertRejected<ArgumentException>(k, () => k.Battle.AddModifier(k.Unit(0), buff, other.Unit(0)));
                AssertRejected<ArgumentException>(k, () => k.Battle.RemoveModifier(other.Unit(0), 0));
                AssertRejected<ArgumentNullException>(k, () => k.Battle.AddModifier(k.Unit(0), null));
                foreach (var source in new[] { StatSourceKind.Equipment, StatSourceKind.Pet, StatSourceKind.Talent, StatSourceKind.Run })
                {
                    AssertRejected<ArgumentException>(k, () => k.Battle.AddModifier(k.Unit(0), Flat(StatType.Atk, 1, source)));
                }
            });
        }

        [Test]
        public void DeadUnitAndEndedBattle_ChangeNothing()
        {
            var ended = false;
            var kit = new BattleTestKit(Setup(Player(atk: 1000), Enemy(0), Enemy(1)));
            var ids = new int[2];
            void Check(BattleUnit unit, int id)
            {
                var before = kit.Snapshot();
                Assert.IsNull(kit.Battle.AddModifier(unit, Flat(StatType.Hp, -10)));
                Assert.IsFalse(kit.Battle.RemoveModifier(unit, id));
                Assert.AreEqual(before, kit.Snapshot());
            }

            kit.Battle.Subscribe(TriggerType.BattleStart, (type, unit, source) =>
            {
                ids[0] = kit.Battle.AddModifier(kit.Unit(0), Flat(StatType.Atk, 1)).Value;
                ids[1] = kit.Battle.AddModifier(kit.Unit(1), Flat(StatType.Atk, 1)).Value;
            });
            kit.On(TriggerType.UnitDied, 1, () => Check(kit.Unit(1), ids[1]));
            kit.Battle.Subscribe(TriggerType.BattleEnd, (type, unit, source) =>
            {
                Check(kit.Unit(0), ids[0]);
                ended = true;
            });
            while (kit.Step() != StepResult.Ended) { }

            Assert.IsTrue(ended);
        }

        [Test]
        public void BuffBeforeTheBattle_Throws()
        {
            var setup = Geared();
            setup.Player.Modifiers.Add(Percent(StatType.Atk, 20));

            AssertRejected(setup, "Buff");
        }

        [Test]
        public void MissingSetupParts_Throw()
        {
            var setup = Geared();
            setup.Player.Modifiers = null;
            AssertRejected(setup, "modifiers");

            setup = Geared();
            setup.Enemies[0].Modifiers.Add(null);
            AssertRejected(setup, "modifiers");

            setup = Geared();
            setup.Enemies[0].BaseStats = null;
            AssertRejected(setup, "base stats");

            setup = Geared();
            setup.Enemies[0].BaseStats = Stats(changes: (StatType.EnergyMax, Number("0.5")));
            AssertRejected(setup, "EnergyMax");

            setup = Geared();
            setup.Config.StatLimits = null;
            AssertRejected(setup, "statLimits");
        }
    }
}
