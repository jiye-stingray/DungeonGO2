using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>기본값과 보정에서 최종 스탯과 내역이 나오는 규칙. 전투는 돌리지 않는다.</summary>
    public class BattleStatTests
    {
        private static StatBreakdown Calculate(StatType stat, string baseValue, IEnumerable<StatModifier> modifiers, StatLimits limits = null)
        {
            return new StatSheet(Stats(changes: (stat, Number(baseValue))), modifiers, limits ?? Limits()).Breakdown(stat);
        }

        [TestCase(StatType.Atk, "100", "+30 Equipment, +20 Pet, +10% Equipment, +20% Buff", "195")]
        [TestCase(StatType.Atk, "100", "+15% Equipment", "115")]
        [TestCase(StatType.Def, "25", "+16% Equipment", "29")]
        [TestCase(StatType.Def, "50", "+12.5% Equipment", "56")]
        [TestCase(StatType.Atk, "101", "-20% Buff", "80")]
        [TestCase(StatType.Atk, "7", "+0.5 Equipment, +33.3% Talent", "9")]
        [TestCase(StatType.Atk, "100.5", "", "100")]
        [TestCase(StatType.Atk, "7", "+0.5 Equipment, +34% Talent", "10")]
        [TestCase(StatType.Atk, "100.5", "+100% Equipment", "201")]
        [TestCase(StatType.EnergyMax, "3", "+50% Talent", "4")]
        [TestCase(StatType.EnergyGainPerTurn, "0", "+1 Equipment", "1")]
        [TestCase(StatType.EnergyGainPerBasic, "1", "+100% Pet", "2")]
        [TestCase(StatType.Hp, "1000", "+10% Run", "1100")]
        [TestCase(StatType.Spd, "10", "+10 Equipment, -10 Equipment", "10")]
        [TestCase(StatType.CritRate, "5", "+12.5 Equipment, +7.5 Talent", "25")]
        [TestCase(StatType.CritRate, "5", "+0.3 Equipment", "5.3")]
        [TestCase(StatType.CritDmg, "150", "+350 Equipment", "500")]
        [TestCase(StatType.Dodge, "5", "+70 Equipment, -20 Buff", "55")]
        [TestCase(StatType.DmgTaken, "0", "+50 Buff", "50")]
        [TestCase(StatType.DmgTaken, "0", "-0.5 Equipment", "-0.5")]
        [TestCase(StatType.HealPower, "0", "+15.5 Run", "15.5")]
        public void Final_AddsWithinALayerAndMultipliesOnce(StatType stat, string baseValue, string modifiers, string final)
        {
            var result = Calculate(stat, baseValue, Modifiers(stat, modifiers));

            Assert.AreEqual(final, result.Final.ToString());
            Assert.IsFalse(result.Clamped);
        }

        [TestCase(StatType.Atk, "100", "-150 Buff", "1")]
        [TestCase(StatType.Atk, "100", "-150 Buff, -200% Buff", "1")]
        [TestCase(StatType.Atk, "100", "-100% Buff", "1")]
        [TestCase(StatType.Def, "50", "-60 Buff", "1")]
        [TestCase(StatType.Spd, "10", "-10 Buff", "1")]
        [TestCase(StatType.Hp, "2147483647", "+100% Equipment", "2147483647")]
        [TestCase(StatType.DmgDealt, "2147483647", "+1 Equipment", "2147483647")]
        [TestCase(StatType.Atk, "2147483647", "+2147483647% Equipment", "2147483647")]
        [TestCase(StatType.EnergyMax, "3", "-5 Buff", "0")]
        [TestCase(StatType.EnergyMax, "3", "-3.1 Buff", "0")]
        [TestCase(StatType.EnergyGainPerTurn, "0", "-1 Buff", "0")]
        [TestCase(StatType.EnergyGainPerBasic, "1", "-2 Buff", "0")]
        [TestCase(StatType.CritRate, "5", "+200 Equipment", "100")]
        [TestCase(StatType.CritRate, "5", "-10 Buff", "0")]
        [TestCase(StatType.CritDmg, "150", "-20 Buff", "150")]
        [TestCase(StatType.CritDmg, "150", "+400 Equipment", "500")]
        [TestCase(StatType.Dodge, "5", "+70 Equipment", "60")]
        [TestCase(StatType.Dodge, "5", "-5.1 Buff", "0")]
        [TestCase(StatType.Accuracy, "100", "+10 Equipment", "100")]
        [TestCase(StatType.Accuracy, "100", "-100.1 Buff", "0")]
        [TestCase(StatType.DmgDealt, "0", "-1 Buff", "0")]
        [TestCase(StatType.DmgTaken, "0", "-50 Equipment, -30 Pet", "-70")]
        [TestCase(StatType.SkillDmg, "0", "-1 Buff", "0")]
        [TestCase(StatType.BasicDmg, "0", "-1 Buff", "0")]
        [TestCase(StatType.HealPower, "0", "-1 Buff", "0")]
        [TestCase(StatType.ShieldPower, "0", "-1 Buff", "0")]
        public void Final_OutOfRange_IsClamped(StatType stat, string baseValue, string modifiers, string final)
        {
            var result = Calculate(stat, baseValue, Modifiers(stat, modifiers));

            Assert.AreEqual(final, result.Final.ToString());
            Assert.IsTrue(result.Clamped);
        }

        [Test]
        public void Limits_ComeFromData()
        {
            var limits = Limits((StatType.Dodge, new StatRange(0, 70)));

            Assert.AreEqual(70, Calculate(StatType.Dodge, "5", Modifiers(StatType.Dodge, "+70 Equipment"), limits).Final.Whole);
            Assert.AreEqual(60, Limits((StatType.Dodge, new StatRange(60, 60)))[StatType.Dodge].Max.Whole);
        }

        [Test]
        public void Percent_FloorsLikeWholeNumberDivision()
        {
            for (var baseValue = 1; baseValue <= 1000; baseValue += 7)
            {
                for (var tenths = 1; tenths <= 1000; tenths += 13)
                {
                    var sheet = new StatSheet(Stats(atk: baseValue), new[] { Percent(StatType.Atk, Tenths(tenths)) }, Limits());
                    Assert.AreEqual(baseValue * (1000 + tenths) / 1000, sheet.Final[StatType.Atk].Whole, baseValue + " +" + tenths);
                }
            }
        }

        [Test]
        public void Breakdown_SumsBySource()
        {
            var modifiers = Modifiers(StatType.Atk, "+30 Equipment, +20 Pet, +10% Equipment, +20% Buff");

            Assert.AreEqual("195 = 100 [Equipment:30,Pet:20] [Equipment:10,Buff:20] False", Text(Calculate(StatType.Atk, "100", modifiers)));
        }

        [TestCase("+20% Buff, +10% Equipment, +20 Pet, +30 Equipment")]
        [TestCase("+25 Equipment, +4% Equipment, +20 Pet, +5 Equipment, +20% Buff, +6% Equipment")]
        public void OrderAndSplit_DoNotChangeTheResult(string modifiers)
        {
            Assert.AreEqual("195 = 100 [Equipment:30,Pet:20] [Equipment:10,Buff:20] False",
                Text(Calculate(StatType.Atk, "100", Modifiers(StatType.Atk, modifiers))));
        }

        [TestCase("+2147483647 Equipment, +2147483647 Equipment, -2147483647 Equipment")]
        [TestCase("-2147483647 Equipment, +2147483647 Equipment, +2147483647 Equipment")]
        public void LargeSums_AreNotCutBeforeTheEnd(string modifiers)
        {
            Assert.AreEqual("2147483647 = 100 [Equipment:2147483647] [] True", Text(Calculate(StatType.Atk, "100", Modifiers(StatType.Atk, modifiers))));
        }

        [Test]
        public void EveryStat_HasABreakdownWithTheFinalValue()
        {
            var modifiers = Modifiers(StatType.Atk, "+30 Equipment").Concat(Modifiers(StatType.Dodge, "+70 Pet"));
            var sheet = new StatSheet(Stats(hp: 500, atk: 40, spd: 8), modifiers, Limits());

            Assert.AreEqual(17, StatTypes.All.Count);
            foreach (var stat in StatTypes.All)
            {
                var breakdown = sheet.Breakdown(stat);
                Assert.AreEqual(stat, breakdown.Stat);
                Assert.AreEqual(sheet.Final[stat], breakdown.Final);
                if (stat != StatType.Atk && stat != StatType.Dodge) Assert.AreEqual(breakdown.Base + " = " + breakdown.Base + " [] [] False", Text(breakdown));
            }

            Assert.AreEqual("70 = 40 [Equipment:30] [] False", Text(sheet.Breakdown(StatType.Atk)));
            Assert.AreEqual("60 = 0 [Pet:70] [] True", Text(sheet.Breakdown(StatType.Dodge)));
        }

        [Test]
        public void PercentStats_AreTheTenListedOnes()
        {
            CollectionAssert.AreEqual(new[]
            {
                StatType.CritRate, StatType.CritDmg, StatType.Dodge, StatType.Accuracy, StatType.DmgDealt, StatType.DmgTaken,
                StatType.SkillDmg, StatType.BasicDmg, StatType.HealPower, StatType.ShieldPower
            }, StatTypes.All.Where(stat => stat.IsPercent()));
        }

        [Test]
        public void SheetKeepsItsModifiers_WhenTheListChanges()
        {
            var modifiers = Modifiers(StatType.Atk, "+30 Equipment").ToList();
            var sheet = new StatSheet(Stats(), modifiers, Limits());

            modifiers.Clear();

            Assert.AreEqual("130 = 100 [Equipment:30] [] False", Text(sheet.Breakdown(StatType.Atk)));
        }

        [TestCase(typeof(StatBlock))]
        [TestCase(typeof(StatSheet))]
        [TestCase(typeof(StatBreakdown))]
        [TestCase(typeof(StatModifier))]
        [TestCase(typeof(StatSource))]
        [TestCase(typeof(StatNumber))]
        [TestCase(typeof(StatRange))]
        [TestCase(typeof(StatLimits))]
        [TestCase(typeof(BattleUnit))]
        public void PublicMembers_CannotBeWritten(Type type)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

            Assert.IsEmpty(type.GetProperties(all).Where(property => property.GetSetMethod() != null).Select(property => property.Name));
            Assert.IsEmpty(type.GetFields(all).Where(field => !field.IsInitOnly).Select(field => field.Name));
        }

        [Test]
        public void ReadOnlyLists_DoNotGiveTheOriginal()
        {
            var kit = new BattleTestKit(Setup(Player(skills: Skill(1)), Enemy(0)));
            IReadOnlyList<BattleUnit> given = null;
            kit.Rules.Filter = candidates =>
            {
                given = candidates;
                return candidates;
            };
            kit.Step();
            var state = kit.Battle.State;
            var sums = Calculate(StatType.Atk, "100", Modifiers(StatType.Atk, "+30 Equipment, +10% Pet"));

            // ICollection 이면 SyncRoot 로, 그 밖의 쓰기 형식이면 바로 원본을 바꿀 수 있다.
            foreach (var list in new object[]
            {
                state.Units, state.Companions, state.Events, state.TurnQueue, state.Units[0].Skills, given, StatTypes.All,
                sums.FlatBySource, sums.FlatBySource.Keys, sums.FlatBySource.Values, sums.PercentBySource
            })
            {
                Assert.IsNotNull(list);
                Assert.IsNotInstanceOf<System.Collections.ICollection>(list);
                Assert.IsNotInstanceOf<ICollection<BattleUnit>>(list);
                Assert.IsNotInstanceOf<ICollection<KeyValuePair<StatSourceKind, StatNumber>>>(list);
            }
        }

        [Test]
        public void SumOverTheRange_CannotBeUsedAsOneValue()
        {
            var sum = Calculate(StatType.Atk, "100", Modifiers(StatType.Atk, "+2147483647 Equipment, +1 Equipment")).FlatBySource[StatSourceKind.Equipment];

            Assert.AreEqual("2147483648", sum.ToString());
            Assert.Throws<ArgumentException>(() => Flat(StatType.Atk, sum));
            Assert.Throws<ArgumentException>(() => Stats(changes: (StatType.EnergyMax, sum)));
            Assert.Throws<ArgumentException>(() => new StatRange(0, sum));
            Assert.Throws<ArgumentException>(() => new StatRange(sum, null));
        }

        [TestCase(StatType.Hp, "0")]
        [TestCase(StatType.Atk, "0")]
        [TestCase(StatType.Def, "0")]
        [TestCase(StatType.Spd, "0")]
        [TestCase(StatType.CritRate, "100.1")]
        [TestCase(StatType.CritDmg, "149.9")]
        [TestCase(StatType.Dodge, "60.1")]
        [TestCase(StatType.DmgTaken, "-70.1")]
        [TestCase(StatType.EnergyMax, "-1")]
        public void BaseOutOfRange_Throws(StatType stat, string baseValue)
        {
            var exception = Assert.Throws<ArgumentException>(() => Calculate(stat, baseValue, new StatModifier[0]));
            StringAssert.Contains(stat + " is out of range: " + baseValue, exception.Message);
        }

        [TestCase(StatType.CritRate)]
        [TestCase(StatType.DmgTaken)]
        public void PercentOfPercentStat_Throws(StatType stat)
        {
            var exception = Assert.Throws<ArgumentException>(() => Percent(stat, 10));
            StringAssert.Contains(stat.ToString(), exception.Message);
        }

        [Test]
        public void UnknownNames_Throw()
        {
            Assert.Throws<ArgumentException>(() => Flat((StatType)(-1), 1));
            Assert.Throws<ArgumentException>(() => new StatModifier(StatType.Atk, (ModifierKind)2, 1, new StatSource(StatSourceKind.Buff, 0)));
            Assert.Throws<ArgumentException>(() => new StatSource((StatSourceKind)5, 0));
        }

        [Test]
        public void MissingParts_Throw()
        {
            Assert.Throws<ArgumentException>(() => new StatSheet(null, new StatModifier[0], Limits()));
            Assert.Throws<ArgumentException>(() => new StatSheet(Stats(), null, Limits()));
            Assert.Throws<ArgumentException>(() => new StatSheet(Stats(), new StatModifier[] { null }, Limits()));
            Assert.Throws<ArgumentException>(() => new StatSheet(Stats(), new StatModifier[0], null));
        }

        [TestCase(StatType.Dodge, "60", "0", "Dodge")]
        [TestCase(StatType.Atk, "-1", "10", "Atk")]
        [TestCase(StatType.EnergyMax, "-1", "10", "EnergyMax")]
        [TestCase(StatType.Hp, "0", "10", "Hp")]
        [TestCase(StatType.Atk, "0", "10", "Atk")]
        [TestCase(StatType.Def, "0", "10", "Def")]
        [TestCase(StatType.Spd, "0", "10", "Spd")]
        [TestCase(StatType.Spd, "0.5", "10", "Spd")]
        [TestCase(StatType.EnergyMax, "0.5", "10", "EnergyMax")]
        [TestCase(StatType.Spd, "1", "10.5", "Spd")]
        public void InvalidLimits_Throw(StatType stat, string min, string max, string name)
        {
            var exception = Assert.Throws<ArgumentException>(() => Limits((stat, new StatRange(Number(min), Number(max)))));
            StringAssert.Contains(name, exception.Message);
        }

        [TestCase(255, "25.5", 25)]
        [TestCase(250, "25", 25)]
        [TestCase(-5, "-0.5", -1)]
        [TestCase(-10, "-1", -1)]
        [TestCase(-15, "-1.5", -2)]
        [TestCase(0, "0", 0)]
        public void StatNumber_ReadsAsTextAndWhole(int tenths, string text, int whole)
        {
            Assert.AreEqual(text, Tenths(tenths).ToString());
            Assert.AreEqual(whole, Tenths(tenths).Whole);
        }

        [Test]
        public void StatNumber_TooLarge_Throws()
        {
            Assert.AreEqual(int.MaxValue, Tenths(21474836470).Whole);
            Assert.Throws<ArgumentException>(() => Tenths(21474836471));
            Assert.Throws<ArgumentException>(() => Tenths(-21474836471));
            Assert.Throws<ArgumentException>(() => Flat(StatType.Atk, int.MinValue));
        }
    }
}
