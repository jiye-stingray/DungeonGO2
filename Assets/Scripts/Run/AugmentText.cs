using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonGO2.Battle;

namespace DungeonGO2.Run
{
    /// <summary>
    /// 카드 한 장의 문구 틀. 숫자는 적지 않고 자리표(<c>{coef}</c> 등)로 두어, 그 레벨의 스킬 정의나 보정에서 채운다.
    /// 그래서 스킬 수치가 바뀌어도 카드 문구를 고칠 일이 없다.
    /// </summary>
    public sealed class AugmentTextDef
    {
        public AugmentTextDef(string augmentId, string line, string changeLabel, string changeValue, string evolvedLine, string newChip = null)
        {
            if (newChip != null && newChip.Length == 0) throw new ArgumentException("newChip is empty");
            if (string.IsNullOrEmpty(augmentId)) throw new ArgumentException("augmentId is empty");
            if (string.IsNullOrEmpty(line)) throw new ArgumentException("line is empty");
            if (string.IsNullOrEmpty(changeValue)) throw new ArgumentException("change.value is empty");
            AugmentId = augmentId;
            Line = line;
            ChangeLabel = changeLabel ?? "";
            ChangeValue = changeValue;
            EvolvedLine = evolvedLine;
            NewChip = newChip;
        }

        public string AugmentId { get; }
        /// <summary>카드의 한 줄 설명. 얻게 될 레벨(스탯은 한 벌)의 값으로 채운다.</summary>
        public string Line { get; }
        /// <summary>레벨이 오를 때 바뀌는 값의 이름("피해"). 없으면 빈 글이다.</summary>
        public string ChangeLabel { get; }
        /// <summary>레벨이 오를 때 바뀌는 값("{coef}%"). 지금 레벨과 다음 레벨로 한 번씩 채워 "80% → 96%" 가 된다.</summary>
        public string ChangeValue { get; }
        /// <summary>진화하면 더해지는 것. 진화한 스킬로 채운다. 스탯 카드는 null 이다.</summary>
        public string EvolvedLine { get; }
        /// <summary>처음 얻는 카드의 빈 칩 자리에 적는 것(한 줄에 다 못 쓴 효과). 레벨 1 의 값으로 채운다. 없으면 null 이다.</summary>
        public string NewChip { get; }
    }

    /// <summary>
    /// 카드 문구 전부. 읽을 때 카드 묶음의 카드마다 문구가 하나씩 있는지, 모든 자리표가 그 카드의 모든 레벨에서 채워지는지 본다.
    /// 자리표 (효과 번호 N 은 0 부터, 생략하면 그 값을 가진 효과가 하나일 때 그것):
    /// <c>{coef}</c> 피해·회복·쉴드 계수, <c>{maxhp}</c> 최대 HP 비율, <c>{chance.N}</c> 상태를 거는 확률, <c>{stacks.N}</c> 거는 스택,
    /// <c>{turns.N}</c> 상태의 지속 턴, <c>{energy}</c> 에너지 양, <c>{skillchance}</c> 패시브 발동 확률, <c>{hpbelow}</c> 발동하는 HP 비율,
    /// <c>{bonus}</c> 조건부 피해 값, <c>{minstacks}</c> 조건부 피해의 최소 스택, <c>{value}</c> 스탯 카드의 보정 합(쌓인 수만큼).
    /// </summary>
    public sealed class AugmentTexts
    {
        private readonly Dictionary<string, AugmentTextDef> _byId;
        private readonly AugmentCatalog _catalog;

        public AugmentTexts(AugmentCatalog catalog, IEnumerable<AugmentTextDef> texts)
        {
            _catalog = catalog ?? throw new ArgumentException("catalog is null");
            _byId = new Dictionary<string, AugmentTextDef>();
            foreach (var text in texts ?? throw new ArgumentException("texts is null"))
            {
                if (text == null) throw new ArgumentException("texts has a null value");
                if (!catalog.Contains(text.AugmentId)) throw new ArgumentException("text for an unknown augment: " + text.AugmentId);
                if (_byId.ContainsKey(text.AugmentId)) throw new ArgumentException("augment " + text.AugmentId + " has two texts");
                _byId.Add(text.AugmentId, text);
            }

            foreach (var card in catalog.Augments)
            {
                if (!_byId.TryGetValue(card.Id, out var text)) throw new ArgumentException("augment " + card.Id + " has no text");
                if (card.IsSkill != (text.EvolvedLine != null)) throw new ArgumentException("augment " + card.Id + ": evolved is " + (card.IsSkill ? "required for a skill card" : "only for a skill card"));
                try
                {
                    // 카드가 보일 수 있는 모든 레벨에서 채워 본다. 스탯은 쌓인 수의 끝이 없으니 한 벌과 두 벌만 본다.
                    var top = card.IsSkill ? catalog.Config.MaxLevel - 1 : 2;
                    for (var level = 1; level <= top; level++)
                    {
                        Change(card, level);
                        if (card.IsSkill) Line(card, level);
                    }

                    if (!card.IsSkill) Line(card);
                    NewChip(card);
                    if (card.IsSkill) Evolved(card);
                }
                catch (ArgumentException e)
                {
                    throw new ArgumentException("augment " + card.Id + ": " + e.Message);
                }
            }
        }

        /// <summary>augment-texts.json 의 내용을 읽는다. 잘못된 내용은 ArgumentException 이다.</summary>
        public static AugmentTexts Read(byte[] json, AugmentCatalog catalog)
        {
            if (json == null) throw new ArgumentException("json is null");
            return RunDataReader.Texts(json, catalog ?? throw new ArgumentException("catalog is null"));
        }

        public AugmentTextDef this[string augmentId] => _byId.TryGetValue(augmentId ?? "", out var text) ? text : throw new ArgumentException("unknown augment: " + augmentId);

        /// <summary>카드 이름. 진화 카드는 진화한 스킬의 이름이다.</summary>
        public string Name(AugmentDef card, bool evolved = false) => evolved ? Need(card).EvolvedSkill.Name : card.Name;

        /// <summary>한 줄 설명. 스킬 카드는 그 레벨의 값이고(레벨업 카드는 얻게 될 레벨), 스탯 카드는 한 벌의 값이다.</summary>
        public string Line(AugmentDef card, int level = 1) => Fill(this[card.Id].Line, card, card.IsSkill ? level : 1, false);

        /// <summary>처음 얻는 카드의 칩 글. 문구 파일에 없으면 null 이다.</summary>
        public string NewChip(AugmentDef card)
        {
            var template = this[card.Id].NewChip;
            return template == null ? null : Fill(template, card, 1, false);
        }

        /// <summary>진화하면 더해지는 것("+ 독을 한 스택 더").</summary>
        public string Evolved(AugmentDef card) => Fill(this[Need(card).Id].EvolvedLine, card, 0, true);

        /// <summary>그 레벨(스탯은 쌓인 수)에서 바뀌는 값 하나. 레벨업 칩에 지금 것과 다음 것을 나란히 적는다.</summary>
        public string Change(AugmentDef card, int level) => Fill(this[card.Id].ChangeValue, card, level, false);

        private AugmentDef Need(AugmentDef card) => card.IsSkill ? card : throw new ArgumentException(card.Id + " is a Stat card and does not evolve");

        private string Fill(string template, AugmentDef card, int level, bool evolved)
        {
            var skill = card.IsSkill ? (evolved ? card.EvolvedSkill : card.Skill.AtLevel(level)) : null;
            var result = new StringBuilder();
            var at = 0;
            while (at < template.Length)
            {
                var open = template.IndexOf('{', at);
                if (open < 0)
                {
                    result.Append(template, at, template.Length - at);
                    break;
                }

                var close = template.IndexOf('}', open);
                if (close < 0) throw new ArgumentException("\"" + template + "\" has an unclosed {");
                result.Append(template, at, open - at);
                result.Append(Value(template.Substring(open + 1, close - open - 1), card, skill, level));
                at = close + 1;
            }

            if (result.ToString().IndexOf('}') >= 0) throw new ArgumentException("\"" + template + "\" has a } without {");
            return result.ToString();
        }

        private string Value(string key, AugmentDef card, SkillDef skill, int level)
        {
            var dot = key.IndexOf('.');
            var name = dot < 0 ? key : key.Substring(0, dot);
            int? index = null;
            if (dot >= 0)
            {
                if (!int.TryParse(key.Substring(dot + 1), out var parsed) || parsed < 0) throw new ArgumentException("{" + key + "} has a bad effect number");
                index = parsed;
            }

            if (name == "value")
            {
                if (card.IsSkill) throw new ArgumentException("{value} is only for a Stat card");
                if (index.HasValue || card.Modifiers.Count != 1) throw new ArgumentException("{value} needs a Stat card with one modifier");
                return StatNumber.FromTenths(card.Modifiers[0].Value.Tenths * level).ToString();
            }

            if (skill == null) throw new ArgumentException("{" + key + "} is only for a skill card");
            switch (name)
            {
                case "skillchance": return NoIndex(key, index, skill.Chance.ToString());
                case "hpbelow": return NoIndex(key, index, (skill.TriggerParam ?? throw new ArgumentException("{hpbelow} needs a triggerParam")).ToString());
                case "bonus": return NoIndex(key, index, Conditional(skill, key).BonusPercent.ToString());
                case "minstacks": return NoIndex(key, index, Conditional(skill, key).MinStacks.ToString());
                case "coef": return Effect<EffectDef>(skill, key, index, effect => CoefOf(effect)).ToString();
                case "maxhp": return Effect<AmountEffect>(skill, key, index, effect => effect.MaxHpPercent).ToString();
                case "chance": return Effect<ApplyStatusEffect>(skill, key, index, effect => (int?)effect.Chance).ToString();
                case "stacks": return Effect<ApplyStatusEffect>(skill, key, index, effect => (int?)effect.Grant.Stacks).ToString();
                case "turns": return Effect<ApplyStatusEffect>(skill, key, index, effect => effect.Grant.DurationTurns).ToString();
                case "energy": return Effect<EnergyEffect>(skill, key, index, effect => (int?)effect.Amount).ToString();
                default: throw new ArgumentException("{" + key + "} is unknown");
            }
        }

        private static StatNumber? CoefOf(EffectDef effect)
        {
            if (effect is DamageEffect damage) return damage.CoefPercent;
            return (effect as AmountEffect)?.CoefPercent;
        }

        private static string NoIndex(string key, int? index, string value) => index.HasValue ? throw new ArgumentException("{" + key + "} takes no effect number") : value;

        private static ConditionalDamage Conditional(SkillDef skill, string key) => skill.ConditionalDamage ?? throw new ArgumentException("{" + key + "} needs conditionalDamage");

        /// <summary>효과 번호의 값. 번호가 없으면 그 값을 가진 효과가 하나여야 한다.</summary>
        private static object Effect<T>(SkillDef skill, string key, int? index, Func<T, object> read) where T : EffectDef
        {
            if (index.HasValue)
            {
                if (index.Value >= skill.Effects.Count) throw new ArgumentException("{" + key + "}: " + skill.Id + " has no effect " + index.Value);
                var value = skill.Effects[index.Value] is T typed ? read(typed) : null;
                return value ?? throw new ArgumentException("{" + key + "}: effect " + index.Value + " of " + skill.Id + " has no such value");
            }

            var values = skill.Effects.OfType<T>().Select(read).Where(value => value != null).ToList();
            if (values.Count != 1) throw new ArgumentException("{" + key + "}: " + skill.Id + " has " + values.Count + " effects with the value, give an effect number");
            return values[0];
        }
    }
}
