using System;
using System.Collections.Generic;
using DungeonGO2.Run;

namespace DungeonGO2.CardScreen
{
    /// <summary>레벨 칩 글자의 색 구분. 칠하는 색은 화면이 정한다.</summary>
    public enum ChipTone { Plain, Number, Warning }

    /// <summary>레벨 칩의 글자 한 조각.</summary>
    public readonly struct ChipPart
    {
        public ChipPart(string text, ChipTone tone)
        {
            Text = text;
            Tone = tone;
        }

        public string Text { get; }
        public ChipTone Tone { get; }
    }

    /// <summary>
    /// 3택 카드 한 장에 적는 것: 이름, 한 줄 설명, 레벨 칩. 고르면 무엇이 되는지는 런(<see cref="OfferCard"/>)이 정하고,
    /// 문구와 숫자는 카드 문구 데이터(<see cref="AugmentTexts"/>)에서 온다. 명세 6-3 의 칩 표를 따른다.
    /// </summary>
    public sealed class CardFace
    {
        private CardFace(OfferCard offer, string name, string line, IReadOnlyList<ChipPart> chip)
        {
            Offer = offer;
            Name = name;
            Line = line;
            Chip = chip;
        }

        public OfferCard Offer { get; }
        public AugmentDef Card => Offer.Card;
        public bool Evolves => Offer.Evolves;
        public bool IsActive => Card.Kind == AugmentKind.ActiveSkill;
        /// <summary>진화 카드는 진화한 이름이다.</summary>
        public string Name { get; }
        /// <summary>진화 카드는 더해지는 효과다.</summary>
        public string Line { get; }
        /// <summary>비어 있으면 칩이 없다.</summary>
        public IReadOnlyList<ChipPart> Chip { get; }

        public static CardFace Of(OfferCard offer, AugmentTexts texts)
        {
            if (offer == null) throw new ArgumentNullException(nameof(offer));
            if (texts == null) throw new ArgumentNullException(nameof(texts));
            var card = offer.Card;
            var chip = new List<ChipPart>();
            if (offer.Evolves)
            {
                chip.Add(new ChipPart($"Lv{offer.Level} → 진화", ChipTone.Number));
                chip.Add(new ChipPart("원래 " + card.Name, ChipTone.Plain));
                return new CardFace(offer, texts.Name(card, evolved: true), texts.Evolved(card), chip);
            }

            if (offer.NeedsReplace)
            {
                chip.Add(new ChipPart("칸이 가득 · 교체", ChipTone.Warning));
            }
            else if (!offer.IsNew)
            {
                var label = texts[card.Id].ChangeLabel;
                var change = texts.Change(card, offer.Level) + " → " + texts.Change(card, offer.NextLevel);
                chip.Add(new ChipPart(card.IsSkill ? $"Lv{offer.NextLevel}" : $"{offer.NextLevel}개째", ChipTone.Plain));
                chip.Add(new ChipPart(label.Length > 0 ? label + " " + change : change, ChipTone.Number));
            }
            else
            {
                var newChip = texts.NewChip(card);
                if (newChip != null) chip.Add(new ChipPart(newChip, ChipTone.Plain));
            }

            return new CardFace(offer, card.Name, texts.Line(card, offer.NextLevel), chip);
        }

        /// <summary>고른 직후 위 막대의 제목(명세 4). 처음이면 "획득!", 레벨업이면 "Lv2!", 진화면 "진화!" 다. 스탯은 쌓여도 "획득!" 이다.</summary>
        public string PickedTitle => Evolves ? Name + " 진화!" : !Offer.IsNew && Card.IsSkill ? $"{Name} Lv{Offer.NextLevel}!" : Name + " 획득!";

        /// <summary>고른 카드에 붙는 띠(명세 6-2 의 13).</summary>
        public string PickedRibbon => Evolves ? "진화!" : !Offer.IsNew && Card.IsSkill ? $"Lv{Offer.NextLevel}!" : "획득!";
    }
}
