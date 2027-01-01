using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Monsters
{
    /// <summary>
    /// 몬스터, 구성표, 구성, 엘리트 특성, 배율을 한데 묶고 서로 맞는지 본다(기획서 12).
    /// 구성의 몬스터와 구성표가 있는지, 노드와 몬스터 등급이 맞는지, 마릿수, 빠진 진행도를 만들 때 거절한다.
    /// </summary>
    public sealed class MonsterBook
    {
        private readonly Dictionary<string, MonsterDef> _monsters;

        public MonsterBook(MonsterScaling scaling, IEnumerable<MonsterDef> monsters, IEnumerable<EncounterTable> tables, IEnumerable<EncounterDef> encounters,
            EliteTraits traits, int maxEnemies, StatLimits limits)
        {
            Scaling = scaling ?? throw new ArgumentException("scaling is null");
            Traits = traits ?? throw new ArgumentException("traits is null");
            if (maxEnemies < 1) throw new ArgumentException("maxEnemies must be 1 or more");
            if (limits == null) throw new ArgumentException("limits is null");
            var monsterList = Unique(monsters, monster => monster.Id, "monster");
            var tableList = Unique(tables, table => table.Id, "encounter table");
            var encounterList = Unique(encounters, encounter => encounter.Id, "encounter");
            if (monsterList.Length == 0 || tableList.Length == 0 || encounterList.Length == 0) throw new ArgumentException("monsters, tables and encounters must not be empty");

            var sprite = monsterList.GroupBy(monster => monster.SpriteKey).FirstOrDefault(group => group.Count() > 1);
            if (sprite != null) throw new ArgumentException("monsters " + string.Join(", ", sprite.Select(monster => monster.Id)) + " share the sprite " + sprite.Key);

            _monsters = monsterList.ToDictionary(monster => monster.Id);
            Monsters = Array.AsReadOnly(monsterList);
            Tables = Array.AsReadOnly(tableList);
            Encounters = Array.AsReadOnly(encounterList);
            foreach (var encounter in encounterList) Check(encounter, maxEnemies);
            foreach (var table in tableList) CheckCovered(table);
            foreach (var encounter in encounterList)
            foreach (var monster in encounter.MonsterIds.Distinct().Select(id => _monsters[id]))
                CheckStats(monster, traits, limits, encounter.Depths.Max);
            foreach (var monster in monsterList.Where(monster => encounterList.All(encounter => !encounter.MonsterIds.Contains(monster.Id))))
                CheckStats(monster, traits, limits, 1);
            var heavy = tableList.FirstOrDefault(table => encounterList.Where(encounter => encounter.TableId == table.Id).Sum(encounter => (long)encounter.Weight) > int.MaxValue);
            if (heavy != null) throw new ArgumentException("encounter table " + heavy.Id + ": the weights add up past " + int.MaxValue);
        }

        /// <summary>
        /// 그 구성이 나오는 가장 깊은 진행도(챕터 1)에서 배율을 곱한 스탯(엘리트는 특성마다 더한 것까지)이 전투의 스탯 한도 안이어야 한다.
        /// 배율은 Hp·Atk 만 키우므로 가장 깊은 곳이 가장 크다. 챕터가 더 큰 곳은 조립할 때 거절된다.
        /// </summary>
        private void CheckStats(MonsterDef monster, EliteTraits traits, StatLimits limits, int depth)
        {
            var place = monster.Id + " at depth " + depth;
            StatBlock scaled;
            try
            {
                scaled = Scaling.Apply(monster.BaseStats, depth, 1);
            }
            catch (ArgumentException e)
            {
                throw new ArgumentException("monster " + place + ": " + e.Message);
            }

            var variants = monster.UnitType == UnitType.Elite
                ? traits.Traits.Select(trait => (Name: " with " + trait.Id, Stats: trait.ApplyTo(scaled))).Prepend(("", scaled))
                : new[] { (Name: "", Stats: scaled) };
            foreach (var (name, stats) in variants)
            {
                try
                {
                    _ = new StatSheet(stats, new StatModifier[0], limits);
                }
                catch (Exception e) when (e is ArgumentException || e is OverflowException)
                {
                    throw new ArgumentException("monster " + place + name + ": " + e.Message);
                }
            }
        }

        public MonsterScaling Scaling { get; }
        public EliteTraits Traits { get; }
        /// <summary>파일 순서다.</summary>
        public IReadOnlyList<MonsterDef> Monsters { get; }
        public IReadOnlyList<EncounterTable> Tables { get; }
        /// <summary>파일 순서다. 뽑기가 이 순서를 쓴다.</summary>
        public IReadOnlyList<EncounterDef> Encounters { get; }

        public MonsterDef Monster(string id) => _monsters.TryGetValue(id ?? "", out var monster) ? monster : throw new ArgumentException("unknown monster: " + id);

        public EncounterDef Encounter(string id) => Encounters.FirstOrDefault(encounter => encounter.Id == id) ?? throw new ArgumentException("unknown encounter: " + id);

        public EncounterTable Table(string id) => Tables.FirstOrDefault(table => table.Id == id) ?? throw new ArgumentException("unknown encounter table: " + id);

        /// <summary>구성표에서 그 노드와 진행도에 나올 수 있는 구성. 파일 순서다.</summary>
        public IReadOnlyList<EncounterDef> Candidates(string tableId, EncounterNode node, int depth)
        {
            Table(tableId);
            return Encounters.Where(encounter => encounter.TableId == tableId && encounter.Node == node && encounter.Depths.Contains(depth)).ToArray();
        }

        private void Check(EncounterDef encounter, int maxEnemies)
        {
            string Fail(string message) => "encounter " + encounter.Id + ": " + message;
            var table = Tables.FirstOrDefault(candidate => candidate.Id == encounter.TableId) ?? throw new ArgumentException(Fail("unknown table " + encounter.TableId));
            if (!table.Required.TryGetValue(encounter.Node, out var allowed)) throw new ArgumentException(Fail("table " + table.Id + " has no " + encounter.Node + " depths"));
            if (encounter.Depths.Min < allowed.Min || encounter.Depths.Max > allowed.Max)
            {
                throw new ArgumentException(Fail("depths " + encounter.Depths.Min + "~" + encounter.Depths.Max + " go outside " + encounter.Node + " depths " + allowed.Min + "~" + allowed.Max));
            }
            if (encounter.MonsterIds.Count > maxEnemies) throw new ArgumentException(Fail("has more than " + maxEnemies + " monsters"));
            var missing = encounter.MonsterIds.FirstOrDefault(id => !_monsters.ContainsKey(id));
            if (missing != null) throw new ArgumentException(Fail("unknown monster " + missing));

            var types = encounter.MonsterIds.Select(id => _monsters[id].UnitType).ToArray();
            var fits = encounter.Node == EncounterNode.Battle ? types.All(type => type == UnitType.Normal)
                : encounter.Node == EncounterNode.Elite ? types.Contains(UnitType.Elite) && !types.Contains(UnitType.Boss)
                : types.Contains(UnitType.Boss);
            if (!fits) throw new ArgumentException(Fail(encounter.Node + " cannot have " + string.Join(", ", types)));
        }

        /// <summary>맞는 구성이 하나도 없는 진행도가 있으면 데이터 오류다(12 규칙 2-5).</summary>
        private void CheckCovered(EncounterTable table)
        {
            foreach (var pair in table.Required)
            {
                for (var depth = pair.Value.Min; depth <= pair.Value.Max; depth++)
                {
                    if (Candidates(table.Id, pair.Key, depth).Count == 0)
                    {
                        throw new ArgumentException("encounter table " + table.Id + " has no " + pair.Key + " encounter at depth " + depth);
                    }
                }
            }
        }

        private static T[] Unique<T>(IEnumerable<T> items, Func<T, string> id, string what) where T : class
        {
            var all = items?.ToArray() ?? throw new ArgumentException(what + "s is null");
            if (all.Contains(null)) throw new ArgumentException(what + "s has a null value");
            var twice = all.GroupBy(id).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException(what + " " + twice.Key + " is defined twice");
            return all;
        }
    }
}
