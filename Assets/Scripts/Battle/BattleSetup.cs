using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    public sealed class UnitSetup
    {
        public string SourceId { get; set; }
        /// <summary>적에게만 쓴다. 플레이어는 언제나 Player 다.</summary>
        public UnitType UnitType { get; set; }
        public int SlotIndex { get; set; }
        public StatBlock BaseStats { get; set; }
        /// <summary>전투 밖에서 붙은 보정. 전투를 만들 때 확정한다.</summary>
        public List<StatModifier> Modifiers { get; set; } = new List<StatModifier>();
        /// <summary>에너지가 없는 유닛은 null 이다. 상한과 충전량은 스탯이다.</summary>
        public int? InitialEnergy { get; set; }
        /// <summary>얻은 순서. 펫이 주는 스킬은 여기 적지 않는다.</summary>
        public List<SkillSetup> Skills { get; set; } = new List<SkillSetup>();
        /// <summary>붙지 않는 상태의 종류. Dot, Control, StatMod 만 적는다.</summary>
        public List<StatusCategory> ImmuneCategories { get; set; } = new List<StatusCategory>();
        /// <summary>플레이어만 쓴다. 앞 전투에서 남은 HP 처럼 시작 HP 를 준다. 1 이상, 보정까지 든 최대 HP 이하다. null 이면 최대 HP 다.</summary>
        public int? StartHp { get; set; }
        /// <summary>에너지가 있는 적만 쓴다. 행동 순서를 정하는 패턴이다(기획서 12 규칙 4). null 이면 02 규칙 7-3 으로 고른다.</summary>
        public PatternDef Pattern { get; set; }
    }

    public sealed class CompanionSetup
    {
        /// <summary>장착 칸 0 ~ 2. 같은 라운드에 발동하는 펫은 칸 번호가 작은 것부터 쓴다.</summary>
        public int Slot { get; set; }
        public string PetId { get; set; }
        /// <summary>플레이어에게 주는 패시브.</summary>
        public List<SkillDef> Skills { get; set; } = new List<SkillDef>();
    }

    public sealed class BattleSetup
    {
        /// <summary>펫 장착 칸 수(09 규칙 1-1). 칸 번호는 0 부터다.</summary>
        public const int MaxCompanions = 3;

        public string BattleId { get; set; }
        public int Seed { get; set; }
        public UnitSetup Player { get; set; }
        public List<UnitSetup> Enemies { get; set; } = new List<UnitSetup>();
        public List<CompanionSetup> Companions { get; set; } = new List<CompanionSetup>();
        public BattleConfig Config { get; set; } = new BattleConfig();
        public AutoBattlePolicy AutoBattlePolicy { get; set; }
        public int Speed { get; set; } = 1;
        public bool AutoBattle { get; set; }

        internal void Validate()
        {
            if (Config == null) throw new ArgumentException("config is null");
            Config.Validate();
            if (AutoBattlePolicy == null) throw new ArgumentException("autoBattlePolicy is null");

            if (Array.IndexOf(Config.SpeedOptions, Speed) < 0) throw new ArgumentException("speed is not in speedOptions");
            if (Player == null) throw new ArgumentException("player is null");
            ValidateUnit(Player, UnitType.Player);

            if (Enemies == null || Enemies.Count == 0 || Enemies.Count > Config.MaxEnemies)
            {
                throw new ArgumentException("enemies count must be between 1 and " + Config.MaxEnemies);
            }

            var slots = new HashSet<int>();
            foreach (var enemy in Enemies)
            {
                if (enemy == null) throw new ArgumentException("enemies has a null entry");
                if (enemy.UnitType == UnitType.Player || !Enum.IsDefined(typeof(UnitType), enemy.UnitType))
                {
                    throw new ArgumentException("unitType of an enemy cannot be " + enemy.UnitType);
                }

                ValidateUnit(enemy, enemy.UnitType);
                if (!slots.Add(enemy.SlotIndex)) throw new ArgumentException("slotIndex is duplicated");
            }

            if (Companions == null || Companions.Contains(null)) throw new ArgumentException("companions has a null value");
            var companionSlots = new HashSet<int>();
            var pets = new HashSet<string>();
            foreach (var companion in Companions)
            {
                if (companion.Slot < 0 || companion.Slot >= MaxCompanions) throw new ArgumentException("companion slot must be between 0 and " + (MaxCompanions - 1));
                if (!companionSlots.Add(companion.Slot)) throw new ArgumentException("companion slot " + companion.Slot + " is duplicated");
                if (companion.PetId != null && !pets.Add(companion.PetId)) throw new ArgumentException("pet " + companion.PetId + " is in two companion slots");
                if (companion.Skills == null || companion.Skills.Contains(null)) throw new ArgumentException("companion skills has a null value");
                var wrong = companion.Skills.FirstOrDefault(skill => skill.Trigger != SkillTrigger.OnEveryNRounds);
                if (wrong != null) throw new ArgumentException("companion skills: the trigger of " + wrong.Id + " must be OnEveryNRounds");
            }

            ValidateStatuses();
        }

        /// <summary>이름이 같은 상태는 하나로 합쳐지므로 정의도 하나여야 한다.</summary>
        private void ValidateStatuses()
        {
            var skills = Enemies.Prepend(Player).SelectMany(unit => unit.Skills.Select(skill => skill.Def)).Concat(Companions.SelectMany(companion => companion.Skills)).ToArray();
            var statuses = skills.SelectMany(skill => skill.Effects).OfType<ApplyStatusEffect>().Select(effect => effect.Grant.Status)
                .Concat(skills.Where(skill => skill.ConditionalDamage != null).Select(skill => skill.ConditionalDamage.Status)).Distinct();
            var twice = statuses.GroupBy(status => status.Id).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException("status " + twice.Key + " has two definitions");
        }

        /// <summary>패턴의 스킬은 그 유닛의 능동 스킬 하나를 가리킨다.</summary>
        private static void ValidatePattern(UnitSetup unit)
        {
            if (unit.Pattern == null) return;
            var id = unit.Pattern.Unresolved(unit.Skills.Select(skill => skill.Def));
            if (id != null) throw new ArgumentException("pattern " + unit.Pattern.Id + ": " + id + " must be one active skill of " + unit.SourceId);
        }

        private static void ValidateUnit(UnitSetup unit, UnitType unitType)
        {
            if (unit.BaseStats == null) throw new ArgumentException("base stats are null");
            if (unit.Modifiers == null || unit.Modifiers.Contains(null)) throw new ArgumentException("modifiers has a null value");
            if (unit.Modifiers.Any(modifier => modifier.Source.Kind == StatSourceKind.Buff))
            {
                throw new ArgumentException("modifier source cannot be Buff before the battle");
            }

            if (unit.ImmuneCategories == null) throw new ArgumentException("immuneCategories is null");
            if (unit.ImmuneCategories.Any(category => category < StatusCategory.Dot || category > StatusCategory.StatMod))
            {
                throw new ArgumentException("immuneCategories can only have Dot, Control and StatMod");
            }

            if (unit.ImmuneCategories.Distinct().Count() != unit.ImmuneCategories.Count) throw new ArgumentException("immuneCategories has a duplicate");
            if (unit.SlotIndex < 0) throw new ArgumentException("slotIndex is negative");
            if (unit.StartHp.HasValue && unitType != UnitType.Player) throw new ArgumentException("startHp is only for the player");

            if (unit.Skills == null || unit.Skills.Contains(null)) throw new ArgumentException("skills has a null value");
            var foreign = unit.Skills.FirstOrDefault(skill => skill.Source == SkillSource.Pet || (skill.Source == SkillSource.Monster) == (unitType == UnitType.Player));
            if (foreign != null) throw new ArgumentException("skills: the source of " + foreign.Def.Id + " cannot be " + foreign.Source + " for " + unitType);
            if (unitType == UnitType.Player) SkillSlots.Validate(unit.Skills);

            var hasActive = unit.Skills.Any(skill => skill.Def.Kind == SkillKind.Active);
            if (unitType == UnitType.Normal && hasActive) throw new ArgumentException("skills: an active skill is not allowed for a Normal unit");

            if (CheckEnergy(unitType, hasActive, unit.BaseStats, unit.InitialEnergy))
            {
                if (unitType != UnitType.Player) ValidatePattern(unit);
                else if (unit.Pattern != null) throw new ArgumentException("pattern is only for enemies");
                return;
            }

            if (unit.Pattern != null) throw new ArgumentException("pattern is only for units with energy");
        }

        /// <summary>
        /// 에너지를 가진 유닛(플레이어, 보스, 능동 스킬이 있는 엘리트)인지 돌려준다. 가지면 시작 에너지가 0 과 상한 사이에 있어야 하고,
        /// 없으면 시작 에너지가 없고 에너지 스탯이 모두 0 이어야 한다. 몬스터 정의도 같은 규칙을 쓴다.
        /// </summary>
        internal static bool CheckEnergy(UnitType unitType, bool hasActive, StatBlock stats, int? initialEnergy)
        {
            var needsEnergy = unitType == UnitType.Player || unitType == UnitType.Boss || (unitType == UnitType.Elite && hasActive);
            if (needsEnergy)
            {
                if (initialEnergy == null) throw new ArgumentException("initialEnergy is required for " + unitType);
                if (initialEnergy < 0) throw new ArgumentException("initialEnergy is negative");
                if (initialEnergy > stats[StatType.EnergyMax].Whole) throw new ArgumentException("initialEnergy is greater than EnergyMax");
                return true;
            }

            if (initialEnergy != null) throw new ArgumentException("initialEnergy is not allowed for " + unitType + " without active skills");
            foreach (var stat in EnergyStats)
            {
                if (stats[stat].Tenths != 0) throw new ArgumentException(stat + " must be 0 for " + unitType + " without active skills");
            }

            return false;
        }

        /// <summary>에너지의 상한과 충전량. 에너지가 없는 유닛은 모두 0 이다.</summary>
        internal static readonly StatType[] EnergyStats = { StatType.EnergyMax, StatType.EnergyGainPerTurn, StatType.EnergyGainPerBasic };
    }
}
