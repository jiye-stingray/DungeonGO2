using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DungeonGO2.Save
{
    /// <summary>
    /// 저장 파일에 쓰는 JSON 한 칸. 객체는 칸 순서를 지키고, 글자는 그대로(한글 포함) 적는다.
    /// 사람이 열어 읽을 수 있게 두 칸 들여쓰기로 쓴다. 숫자·글자·참거짓으로만 된 목록은 한 줄에 적는다.
    /// </summary>
    internal abstract class JsonNode
    {
        public static JsonNode Of(string value) => value == null ? (JsonNode)JsonLiteral.Null : new JsonString(value);
        public static JsonNode Of(int value) => new JsonLiteral(value.ToString(CultureInfo.InvariantCulture));
        public static JsonNode Of(int? value) => value.HasValue ? Of(value.Value) : JsonLiteral.Null;
        public static JsonNode Of(long value) => new JsonLiteral(value.ToString(CultureInfo.InvariantCulture));
        public static JsonNode Of(bool value) => new JsonLiteral(value ? "true" : "false");

        public abstract void Write(StringBuilder text, int indent);
        public virtual bool IsScalar => true;

        public string ToJson()
        {
            var text = new StringBuilder();
            Write(text, 0);
            return text.Append('\n').ToString();
        }

        protected static void NewLine(StringBuilder text, int indent) => text.Append('\n').Append(' ', indent * 2);
    }

    internal sealed class JsonLiteral : JsonNode
    {
        public static readonly JsonLiteral Null = new JsonLiteral("null");
        private readonly string _text;

        public JsonLiteral(string text) => _text = text;

        public override void Write(StringBuilder text, int indent) => text.Append(_text);
    }

    internal sealed class JsonString : JsonNode
    {
        private readonly string _value;

        public JsonString(string value) => _value = value;

        public override void Write(StringBuilder text, int indent)
        {
            text.Append('"');
            foreach (var c in _value)
            {
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else text.Append(c);
                        break;
                }
            }

            text.Append('"');
        }
    }

    internal sealed class JsonArray : JsonNode
    {
        private readonly List<JsonNode> _items;

        public JsonArray(IEnumerable<JsonNode> items) => _items = items.ToList();

        public override bool IsScalar => false;

        public override void Write(StringBuilder text, int indent)
        {
            if (_items.Count == 0)
            {
                text.Append("[]");
                return;
            }

            if (_items.All(item => item.IsScalar))
            {
                text.Append('[');
                for (var i = 0; i < _items.Count; i++)
                {
                    if (i > 0) text.Append(", ");
                    _items[i].Write(text, indent);
                }

                text.Append(']');
                return;
            }

            text.Append('[');
            for (var i = 0; i < _items.Count; i++)
            {
                if (i > 0) text.Append(',');
                NewLine(text, indent + 1);
                _items[i].Write(text, indent + 1);
            }

            NewLine(text, indent);
            text.Append(']');
        }
    }

    internal sealed class JsonObject : JsonNode
    {
        private readonly List<KeyValuePair<string, JsonNode>> _fields = new List<KeyValuePair<string, JsonNode>>();

        public override bool IsScalar => false;

        public JsonObject Add(string key, JsonNode value)
        {
            _fields.Add(new KeyValuePair<string, JsonNode>(key, value));
            return this;
        }

        public override void Write(StringBuilder text, int indent)
        {
            if (_fields.Count == 0)
            {
                text.Append("{}");
                return;
            }

            text.Append('{');
            for (var i = 0; i < _fields.Count; i++)
            {
                if (i > 0) text.Append(',');
                NewLine(text, indent + 1);
                new JsonString(_fields[i].Key).Write(text, indent + 1);
                text.Append(": ");
                _fields[i].Value.Write(text, indent + 1);
            }

            NewLine(text, indent);
            text.Append('}');
        }
    }

    /// <summary>
    /// 저장 파일의 JSON 을 엄격하게 읽는다. 모르는 칸, 겹친 칸, 빠진 칸, 종류가 다른 값을 모두 거절한다.
    /// 전투·런 데이터 읽기와 같은 방식(DataContractJson 을 XML 로)이라 새 패키지가 필요 없다.
    /// </summary>
    internal static class SaveJsonReader
    {
        public static XElement Parse(byte[] json)
        {
            // UTF-8 BOM 으로 시작해도 읽는다. 쓸 때는 붙이지 않는다.
            if (json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF) json = json.Skip(3).ToArray();
            CheckWhole(json);
            try
            {
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max)) return XElement.Load(reader);
            }
            catch (Exception e) when (e is XmlException || e is FormatException || e is ArgumentException || e is InvalidOperationException || e is OverflowException)
            {
                throw new SaveFormatException(SaveProblem.NotJson, "the file is not JSON: " + e.Message);
            }
        }

        /// <summary>
        /// 괄호가 모두 닫히고 맨 바깥 값 뒤에 공백만 있는지 본다. DataContractJson 은 끝에서 끊긴 객체·목록을 닫힌 것처럼 읽으므로,
        /// 이것을 먼저 보지 않으면 칸 사이에서 끊긴 파일이 칸이 모자란 저장으로 읽힌다.
        /// 쉼표 바로 뒤(공백 건너)에 닫는 괄호가 오면({"a": 1,} 나 [1,]) DataContractJson 이 받아 주지만 JSON 이 아니므로 거절한다.
        /// </summary>
        private static void CheckWhole(byte[] json)
        {
            var depth = 0;
            var inString = false;
            var escaped = false;
            var closedAt = -1;
            var afterComma = -1;
            for (var i = 0; i < json.Length; i++)
            {
                var b = json[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (b == (byte)'\\') escaped = true;
                    else if (b == (byte)'"') inString = false;
                    continue;
                }

                if (closedAt >= 0)
                {
                    if (b == (byte)' ' || b == (byte)'\n' || b == (byte)'\r' || b == (byte)'\t') continue;
                    throw new SaveFormatException(SaveProblem.NotJson, "the file is not JSON: something follows the end at byte " + i);
                }

                if (b == (byte)' ' || b == (byte)'\n' || b == (byte)'\r' || b == (byte)'\t') continue;
                if ((b == (byte)'}' || b == (byte)']') && afterComma >= 0)
                    throw new SaveFormatException(SaveProblem.NotJson, "the file is not JSON: a comma at byte " + afterComma + " is followed by a closing bracket");
                afterComma = b == (byte)',' ? i : -1;

                if (b == (byte)'"') inString = true;
                else if (b == (byte)'{' || b == (byte)'[') depth++;
                else if (b == (byte)'}' || b == (byte)']')
                {
                    if (--depth < 0) throw new SaveFormatException(SaveProblem.NotJson, "the file is not JSON: a bracket closes twice at byte " + i);
                    if (depth == 0) closedAt = i;
                }
            }

            // 맨 바깥이 객체·목록이 아닌 값(42, "a")은 괄호가 없다. 그런 파일은 형식 이름이 없어 뒤에서 거절된다.
            if (inString || depth > 0) throw new SaveFormatException(SaveProblem.NotJson, "the file is not JSON: it ends before every bracket closes");
        }

        /// <summary>JSON 객체의 키. XML 이름이 될 수 없는 키는 item 속성에 온다.</summary>
        public static string Name(XElement element) => (string)element.Attribute("item") ?? element.Name.LocalName;

        public static string Type(XElement element) => (string)element.Attribute("type");

        /// <summary>객체이고, 키가 allowed 와 꼭 같으며(빠짐, 모름 없음) 겹치지 않는가.</summary>
        public static XElement Object(XElement element, string what, params string[] allowed)
        {
            if (Type(element) != "object") throw Bad(what + " must be an object");
            // 객체 첫 칸의 "__type" 은 형식 힌트로 읽혀 키가 아니라 속성에 온다. 모르는 키로 거절한다.
            if (element.Attribute("__type") != null) throw Bad(what + " has an unknown key: __type");
            var keys = element.Elements().Select(Name).ToList();
            var twice = keys.GroupBy(key => key).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw Bad(what + " has the key " + twice.Key + " twice");
            var unknown = keys.FirstOrDefault(key => !allowed.Contains(key));
            if (unknown != null) throw Bad(what + " has an unknown key: " + unknown);
            var missing = allowed.FirstOrDefault(key => !keys.Contains(key));
            if (missing != null) throw Bad(what + " needs the key " + missing);
            return element;
        }

        public static XElement Field(XElement parent, string key) => parent.Elements().First(child => Name(child) == key);

        public static bool IsNull(XElement element) => Type(element) == "null";

        public static IEnumerable<XElement> Array(XElement element, string what)
        {
            if (Type(element) != "array") throw Bad(what + " must be an array");
            return element.Elements();
        }

        public static string Text(XElement element, string what)
        {
            if (Type(element) != "string" || element.Value.Length == 0) throw Bad(what + " must be a non-empty string");
            return element.Value;
        }

        public static string TextOrNull(XElement element, string what) => IsNull(element) ? null : Text(element, what);

        public static int Whole(XElement element, string what)
        {
            if (Type(element) != "number") throw Bad(what + " must be a number");
            // JSON 에 없는 표기(03, -0, +3)는 읽기(DataContractJson)가 받아도 거절한다. 쓸 때의 표기와 글자까지 같아야 한다.
            if (!int.TryParse(element.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ||
                value.ToString(CultureInfo.InvariantCulture) != element.Value) throw Bad(what + " must be a whole number, not " + element.Value);
            return value;
        }

        public static int? WholeOrNull(XElement element, string what) => IsNull(element) ? (int?)null : Whole(element, what);

        /// <summary><see cref="Whole"/> 과 같고 long 범위까지 읽는다.</summary>
        public static long Long(XElement element, string what)
        {
            if (Type(element) != "number") throw Bad(what + " must be a number");
            if (!long.TryParse(element.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ||
                value.ToString(CultureInfo.InvariantCulture) != element.Value) throw Bad(what + " must be a whole number, not " + element.Value);
            return value;
        }

        public static bool Bool(XElement element, string what)
        {
            if (Type(element) != "boolean") throw Bad(what + " must be true or false");
            return element.Value == "true";
        }

        public static T Named<T>(XElement element, string what) where T : struct
        {
            var text = Text(element, what);
            // 숫자나 쉼표로 묶은 이름은 Enum.TryParse 가 받아들이므로 이름 목록과 그대로 맞춘다.
            if (!Enum.GetNames(typeof(T)).Contains(text)) throw Bad(what + " is unknown: " + text);
            return (T)Enum.Parse(typeof(T), text);
        }

        public static SaveFormatException Bad(string message) => new SaveFormatException(SaveProblem.BadShape, message);
    }
}
