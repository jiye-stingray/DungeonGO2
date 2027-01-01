using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using DungeonGO2.Run;
using static DungeonGO2.Save.SaveJsonReader;

namespace DungeonGO2.Save
{
    /// <summary>저장 파일을 읽지 못한 이유.</summary>
    public enum SaveProblem
    {
        /// <summary>0 바이트 파일.</summary>
        Empty,
        /// <summary>JSON 으로 읽히지 않는다. 쓰다 끊긴 파일이 대개 여기다.</summary>
        NotJson,
        /// <summary>JSON 이지만 맨 위의 형식 이름이 저장 파일의 것이 아니다.</summary>
        NotASave,
        /// <summary>이 게임이 아는 것보다 새 버전의 파일이다.</summary>
        NewerVersion,
        /// <summary>옮길 길이 없는 옛 버전이다.</summary>
        UnsupportedVersion,
        /// <summary>칸이 모자라거나, 모르는 칸이 있거나, 값이 규칙 밖이다.</summary>
        BadShape,
        /// <summary>읽혔지만 그 런을 지금 데이터로 잇지 못한다. 저장소가 읽을 때만 붙인다. 그 칸은 건드리지 않는다.</summary>
        RunDoesNotFit,
        /// <summary>저장소가 파일을 읽지 못했다(권한, 입출력 오류). 파일의 내용은 모른다.</summary>
        CannotRead,
        /// <summary>모양은 맞지만 내용 검사합이 맞지 않는다. 값이 깨졌거나 손으로 고친 파일이다.</summary>
        ChecksumMismatch
    }

    /// <summary>저장 칸 하나에 든 것: 순번과 저장 자료.</summary>
    public sealed class SavedFile
    {
        public SavedFile(int seq, SaveData data)
        {
            if (seq < 0) throw new ArgumentException("seq must be 0 or more");
            Seq = seq;
            Data = data ?? throw new ArgumentException("data is null");
        }

        /// <summary>저장할 때마다 늘어나는 순번. 칸 셋 중 가장 큰 것이 가장 새 저장이다.</summary>
        public int Seq { get; }
        public SaveData Data { get; }
    }

    public sealed class SaveFormatException : Exception
    {
        public SaveFormatException(SaveProblem problem, string message) : base(message) => Problem = problem;

        public SaveProblem Problem { get; }
    }

    /// <summary>옛 버전의 저장 하나를 한 버전 위의 모양으로 바꾼다. 받은 JSON(XML 로 읽은 것)을 바꾸거나 새것을 돌려준다.</summary>
    public sealed class SaveMigration
    {
        public SaveMigration(int from, Func<XElement, XElement> apply)
        {
            From = from;
            Apply = apply ?? throw new ArgumentException("apply is null");
        }

        /// <summary>이 단계가 받는 버전. 결과는 From + 1 버전의 모양이다.</summary>
        public int From { get; }
        public Func<XElement, XElement> Apply { get; }
    }

    /// <summary>
    /// 저장 파일의 모양(형식 이름과 버전)과 쓰기·읽기. 엔진을 쓰지 않는다.
    /// 쓸 때는 늘 지금 버전으로, 읽을 때는 옛 버전을 옮기기 단계로 차례로 올린 뒤 지금 모양으로 엄격하게 읽는다.
    /// </summary>
    public sealed class SaveFormat
    {
        public const string FormatName = "dungeongo2-save";
        /// <summary>지금 형식 버전. 모양을 바꾸면 올리고 <see cref="Migrations"/> 에 옛 버전에서 오는 단계를 더한다.</summary>
        public const int LatestVersion = 1;

        /// <summary>게임이 쓰는 형식. 지금은 버전 1 뿐이라 옮기기 단계가 없다.</summary>
        public static SaveFormat Current { get; } = new SaveFormat(LatestVersion, System.Array.Empty<SaveMigration>());

        private readonly Dictionary<int, SaveMigration> _migrations;

        /// <summary>버전과 옮기기 단계를 정한 형식. 게임은 <see cref="Current"/> 를 쓰고, 테스트는 옮기기를 보려고 따로 만든다.</summary>
        public SaveFormat(int version, IEnumerable<SaveMigration> migrations)
        {
            if (version < 1) throw new ArgumentException("version must be 1 or more");
            Version = version;
            _migrations = (migrations ?? throw new ArgumentException("migrations is null")).ToDictionary(step => step.From);
            if (_migrations.Keys.Any(from => from >= version)) throw new ArgumentException("a migration starts at or after the current version");
        }

        public int Version { get; }
        public IEnumerable<SaveMigration> Migrations => _migrations.Values.OrderBy(step => step.From);

        /// <summary>
        /// 저장 파일의 바이트. UTF-8(BOM 없음), 두 칸 들여쓰기의 JSON 이다.
        /// UTF-8 로 옮길 수 없는 글자(짝 없는 서로게이트)가 있으면 바꿔 적지 않고 <see cref="ArgumentException"/> 을 던진다.
        /// "checksum" 은 <see cref="Checksum"/> 이다.
        /// </summary>
        public byte[] Write(SaveData data, int seq = 0)
        {
            if (data == null) throw new ArgumentException("data is null");
            if (seq < 0) throw new ArgumentException("seq must be 0 or more");
            return Encode(data, seq, Checksum(data, seq));
        }

        /// <summary>
        /// 내용 검사합: 이 파일을 "checksum" 칸만 빈 글("")로 두고 이 형식대로 쓴 바이트(UTF-8)의 SHA-256 을 소문자 16진수 64글자로 적은 것.
        /// 읽을 때는 읽은 값으로 같은 바이트를 다시 만들어 견준다. 그래서 들여쓰기·줄바꿈만 다른 파일은 맞고, 값이 하나라도 바뀌면 맞지 않는다.
        /// </summary>
        public string Checksum(SaveData data, int seq)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encode(data, seq, ""));
                var text = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        private byte[] Encode(SaveData data, int seq, string checksum)
        {
            var root = new JsonObject()
                .Add("format", JsonNode.Of(FormatName))
                .Add("version", JsonNode.Of(Version))
                .Add("seq", JsonNode.Of(seq))
                .Add("checksum", JsonNode.Of(checksum))
                .Add("settings", new JsonObject()
                    .Add("speed", JsonNode.Of(data.Settings.Speed))
                    .Add("autoBattle", JsonNode.Of(data.Settings.AutoBattle)))
                .Add("characters", Characters(data.Characters))
                .Add("pets", Pets(data.Pets))
                .Add("run", data.Run == null ? JsonLiteral.Null : Run(data.Run));
            return new UTF8Encoding(false, true).GetBytes(root.ToJson());
        }

        /// <summary>바이트를 읽어 저장 자료만 돌려준다. 읽지 못하면 이유를 담은 <see cref="SaveFormatException"/> 이다.</summary>
        public SaveData Read(byte[] bytes) => ReadFile(bytes).Data;

        /// <summary>바이트를 읽어 순번과 저장 자료를 돌려준다. 읽지 못하면 이유를 담은 <see cref="SaveFormatException"/> 이다.</summary>
        public SavedFile ReadFile(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) throw new SaveFormatException(SaveProblem.Empty, "the file is empty");
            var root = Parse(bytes);
            if (Type(root) != "object") throw new SaveFormatException(SaveProblem.NotASave, "the file is not a save: the top is not an object");
            var format = root.Elements().FirstOrDefault(child => Name(child) == "format");
            if (format == null || Type(format) != "string" || format.Value != FormatName) throw new SaveFormatException(SaveProblem.NotASave, "the file is not a save: format is not " + FormatName);
            var versionField = root.Elements().FirstOrDefault(child => Name(child) == "version");
            if (versionField == null) throw Bad("version is missing");
            var version = Whole(versionField, "version");
            var migrated = version < Version;
            if (version > Version) throw new SaveFormatException(SaveProblem.NewerVersion, "the save is version " + version + ", newer than " + Version);

            while (version < Version)
            {
                if (!_migrations.TryGetValue(version, out var step)) throw new SaveFormatException(SaveProblem.UnsupportedVersion, "there is no migration from version " + version);
                try
                {
                    root = step.Apply(root);
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is FormatException || e is NullReferenceException)
                {
                    // 옛 파일이 그 버전의 모양이 아니면 옮기기가 실패한다. 손상된 파일로 본다.
                    throw Bad("the migration from version " + version + " failed: " + e.Message);
                }

                if (root == null) throw Bad("the migration from version " + version + " returned nothing");
                version++;
                var field = root.Elements().FirstOrDefault(child => Name(child) == "version") ?? throw Bad("the migration from version " + (version - 1) + " removed version");
                field.Value = version.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            SavedFile file;
            string checksum;
            try
            {
                file = ReadLatest(root, out checksum);
            }
            catch (ArgumentException e)
            {
                // 값의 규칙(레벨 1 이상, 같은 펫 두 칸 등)은 자료의 생성자가 본다. 읽기에서는 모양이 틀린 것과 같다.
                throw Bad(e.Message);
            }

            // 옛 버전에서 옮긴 파일은 지금 형식으로 다시 쓴 바이트가 원래 파일과 달라 견줄 수 없다. 옛 검사합은 그 버전의 옮기기가 본다.
            if (migrated) return file;
            string expected;
            try
            {
                expected = Checksum(file.Data, file.Seq);
            }
            catch (ArgumentException e)
            {
                // UTF-8 로 적을 수 없는 글자(짝 없는 서로게이트)는 이 형식이 쓴 적이 없는 글이다.
                throw Bad("the content cannot be written as UTF-8: " + e.Message);
            }
            catch (CryptographicException e)
            {
                // 검사값을 잴 수 없으면 이 칸이 온전한지 모른다. 저장소가 읽지 못한 칸과 같이 다룬다.
                throw new SaveFormatException(SaveProblem.CannotRead, "the checksum cannot be computed: " + e.Message);
            }

            if (checksum != expected) throw new SaveFormatException(SaveProblem.ChecksumMismatch, "the checksum does not match the content");
            return file;
        }

        private static SavedFile ReadLatest(XElement root, out string checksum)
        {
            Object(root, "save", "format", "version", "seq", "checksum", "settings", "characters", "pets", "run");
            checksum = Text(Field(root, "checksum"), "checksum");
            var settings = Object(Field(root, "settings"), "settings", "speed", "autoBattle");
            var run = Field(root, "run");
            return new SavedFile(Whole(Field(root, "seq"), "seq"), new SaveData(
                new GameSettings(Whole(Field(settings, "speed"), "settings.speed"), Bool(Field(settings, "autoBattle"), "settings.autoBattle")),
                ReadCharacters(Field(root, "characters")),
                ReadPets(Field(root, "pets")),
                IsNull(run) ? null : ReadRun(run)));
        }

        /// <summary>
        /// 가진 캐릭터는 키 → 레벨(08 CharacterCollection)이지만 JSON 에서는 객체의 목록으로 적는다.
        /// 키를 JSON 객체의 칸 이름으로 쓰면 "__type" 같은 이름을 읽기(DataContractJson)가 형식 힌트로 가로챈다.
        /// </summary>
        private static JsonNode Characters(CharacterCollection characters)
        {
            var owned = new JsonArray(characters.Owned.Select(pair => new JsonObject()
                .Add("characterId", JsonNode.Of(pair.Key))
                .Add("level", JsonNode.Of(pair.Value))));
            return new JsonObject().Add("owned", owned).Add("selectedId", JsonNode.Of(characters.SelectedId));
        }

        private static CharacterCollection ReadCharacters(XElement element)
        {
            Object(element, "characters", "owned", "selectedId");
            var owned = Array(Field(element, "owned"), "characters.owned").Select((character, i) =>
            {
                var what = "characters.owned[" + i + "]";
                Object(character, what, "characterId", "level");
                return new KeyValuePair<string, int>(Text(Field(character, "characterId"), what + ".characterId"), Whole(Field(character, "level"), what + ".level"));
            }).ToList();
            return new CharacterCollection(owned, TextOrNull(Field(element, "selectedId"), "characters.selectedId"));
        }

        private static JsonNode Pets(PetCollection pets)
        {
            return new JsonObject()
                .Add("owned", new JsonArray(pets.Owned.Select(pet => new JsonObject()
                    .Add("petId", JsonNode.Of(pet.PetId))
                    .Add("level", JsonNode.Of(pet.Level))
                    .Add("evolution", JsonNode.Of(pet.Evolution)))))
                .Add("slots", new JsonArray(pets.Slots.Select(JsonNode.Of)));
        }

        private static PetCollection ReadPets(XElement element)
        {
            Object(element, "pets", "owned", "slots");
            var owned = Array(Field(element, "owned"), "pets.owned").Select((pet, i) =>
            {
                var what = "pets.owned[" + i + "]";
                Object(pet, what, "petId", "level", "evolution");
                return new OwnedPet(Text(Field(pet, "petId"), what + ".petId"), Whole(Field(pet, "level"), what + ".level"), Whole(Field(pet, "evolution"), what + ".evolution"));
            }).ToList();
            var slots = Array(Field(element, "slots"), "pets.slots").Select((slot, i) => TextOrNull(slot, "pets.slots[" + i + "]")).ToList();
            return new PetCollection(owned, slots);
        }

        private static JsonNode Run(SavedRun run)
        {
            var s = run.State;
            var state = new JsonObject()
                .Add("runSeed", JsonNode.Of(s.RunSeed))
                .Add("phase", JsonNode.Of(s.Phase.ToString()))
                .Add("battleIndex", JsonNode.Of(s.BattleIndex))
                .Add("hp", JsonNode.Of(s.Hp))
                .Add("maxHp", JsonNode.Of(s.MaxHp))
                .Add("nextOrder", JsonNode.Of(s.NextOrder))
                .Add("owned", new JsonArray(s.Owned.Select(card => new JsonObject()
                    .Add("augmentId", JsonNode.Of(card.AugmentId))
                    .Add("level", JsonNode.Of(card.Level))
                    .Add("order", JsonNode.Of(card.Order))
                    .Add("slotIndex", JsonNode.Of(card.SlotIndex)))))
                .Add("offer", s.Offer == null ? JsonLiteral.Null : new JsonObject()
                    .Add("offerIndex", JsonNode.Of(s.Offer.OfferIndex))
                    .Add("augmentIds", new JsonArray(s.Offer.AugmentIds.Select(JsonNode.Of)))
                    .Add("guaranteeRare", JsonNode.Of(s.Offer.GuaranteeRare)))
                .Add("pendingPick", JsonNode.Of(s.PendingPick))
                .Add("picks", new JsonArray(s.Picks.Select(pick => new JsonObject()
                    .Add("offerIndex", JsonNode.Of(pick.OfferIndex))
                    .Add("augmentId", JsonNode.Of(pick.AugmentId))
                    .Add("level", JsonNode.Of(pick.Level))
                    .Add("replacedAugmentId", JsonNode.Of(pick.ReplacedAugmentId)))));
            // adventure 는 11 의 모험 상태(갈림길, 진행도, 코인 등)가 들어올 자리다. 버전 1 에서는 늘 null 이다.
            return new JsonObject().Add("runId", JsonNode.Of(run.RunId)).Add("state", state).Add("adventure", JsonLiteral.Null);
        }

        private static SavedRun ReadRun(XElement element)
        {
            Object(element, "run", "runId", "state", "adventure");
            if (!IsNull(Field(element, "adventure"))) throw Bad("run.adventure must be null in version " + LatestVersion);
            var s = Object(Field(element, "state"), "run.state", "runSeed", "phase", "battleIndex", "hp", "maxHp", "nextOrder", "owned", "offer", "pendingPick", "picks");
            var owned = Array(Field(s, "owned"), "run.state.owned").Select((card, i) =>
            {
                var what = "run.state.owned[" + i + "]";
                Object(card, what, "augmentId", "level", "order", "slotIndex");
                return new OwnedAugment(Text(Field(card, "augmentId"), what + ".augmentId"), Whole(Field(card, "level"), what + ".level"),
                    Whole(Field(card, "order"), what + ".order"), WholeOrNull(Field(card, "slotIndex"), what + ".slotIndex"));
            }).ToList();
            var offerField = Field(s, "offer");
            AugmentOffer offer = null;
            if (!IsNull(offerField))
            {
                Object(offerField, "run.state.offer", "offerIndex", "augmentIds", "guaranteeRare");
                offer = new AugmentOffer(Whole(Field(offerField, "offerIndex"), "run.state.offer.offerIndex"),
                    Array(Field(offerField, "augmentIds"), "run.state.offer.augmentIds").Select((id, i) => Text(id, "run.state.offer.augmentIds[" + i + "]")).ToList(),
                    Bool(Field(offerField, "guaranteeRare"), "run.state.offer.guaranteeRare"));
            }

            var picks = Array(Field(s, "picks"), "run.state.picks").Select((pick, i) =>
            {
                var what = "run.state.picks[" + i + "]";
                Object(pick, what, "offerIndex", "augmentId", "level", "replacedAugmentId");
                return new RunPick(Whole(Field(pick, "offerIndex"), what + ".offerIndex"), TextOrNull(Field(pick, "augmentId"), what + ".augmentId"),
                    Whole(Field(pick, "level"), what + ".level"), TextOrNull(Field(pick, "replacedAugmentId"), what + ".replacedAugmentId"));
            }).ToList();

            var state = new RunState(Whole(Field(s, "runSeed"), "run.state.runSeed"), Named<RunPhase>(Field(s, "phase"), "run.state.phase"),
                Whole(Field(s, "battleIndex"), "run.state.battleIndex"), Whole(Field(s, "hp"), "run.state.hp"), Whole(Field(s, "maxHp"), "run.state.maxHp"),
                Whole(Field(s, "nextOrder"), "run.state.nextOrder"), owned, offer, WholeOrNull(Field(s, "pendingPick"), "run.state.pendingPick"), picks);
            return new SavedRun(Text(Field(element, "runId"), "run.runId"), state);
        }
    }
}
