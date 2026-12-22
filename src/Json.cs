// JSON values exchanged with pages. Byte arrays travel as {"$bytes": base64}, which pages see as Uint8Array.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Yurba.Embed
{
    public enum JsonKind
    {
        Undefined,
        Null,
        Bool,
        Number,
        String,
        Array,
        Object,
    }

    // Immutable. Reading a missing index or key gives Undefined, so args[0]["name"].AsString() never throws.
    public sealed class Json : IEnumerable<Json>
    {
        public static readonly Json Undefined = new Json(JsonKind.Undefined);
        public static readonly Json Null = new Json(JsonKind.Null);

        readonly JsonKind kind;
        readonly bool boolean;
        readonly double number;
        readonly string text;
        readonly List<Json> items;
        readonly List<KeyValuePair<string, Json>> fields;

        Json(JsonKind kind) { this.kind = kind; }

        Json(bool b)
        {
            kind = JsonKind.Bool;
            boolean = b;
        }

        Json(double n)
        {
            kind = JsonKind.Number;
            number = n;
        }

        Json(string s)
        {
            kind = JsonKind.String;
            text = s;
        }

        Json(List<Json> a)
        {
            kind = JsonKind.Array;
            items = a;
        }

        Json(List<KeyValuePair<string, Json>> o)
        {
            kind = JsonKind.Object;
            fields = o;
        }

        public JsonKind Kind => kind;
        public bool IsUndefined => kind == JsonKind.Undefined;
        // null or undefined
        public bool IsNull => kind == JsonKind.Null || kind == JsonKind.Undefined;
        public bool IsBytes => kind == JsonKind.Object && fields.Count == 1 && fields[0].Key == "$bytes" &&
                               fields[0].Value.kind == JsonKind.String;

        public int Count => items != null ? items.Count : fields != null ? fields.Count : 0;

        public Json this[int index] => items != null && index >= 0 && index < items.Count ? items[index] : Undefined;

        public Json this[string key]
        {
            get
            {
                if (fields != null)
                    foreach (var f in fields)
                        if (f.Key == key) return f.Value;

                return Undefined;
            }
        }

        public bool Has(string key)
        {
            if (fields != null)
                foreach (var f in fields)
                    if (f.Key == key) return true;

            return false;
        }

        public IEnumerable<string> Keys
        {
            get
            {
                if (fields != null)
                    foreach (var f in fields) yield return f.Key;
            }
        }

        // array items, or object values
        public IEnumerator<Json> GetEnumerator()
        {
            if (items != null)
                foreach (var x in items) yield return x;
            else if (fields != null)
                foreach (var f in fields) yield return f.Value;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public string AsString(string fallback = null)
        {
            switch (kind)
            {
                case JsonKind.String: return text;
                case JsonKind.Number: return FormatNumber(number);
                case JsonKind.Bool: return boolean ? "true" : "false";
                default: return fallback;
            }
        }

        public double AsNumber(double fallback = 0)
        {
            if (kind == JsonKind.Number) return number;
            if (kind == JsonKind.Bool) return boolean ? 1 : 0;

            double d;
            if (kind == JsonKind.String && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;

            return fallback;
        }

        public int AsInt(int fallback = 0) => kind == JsonKind.Number || kind == JsonKind.String || kind == JsonKind.Bool ? (int)AsNumber(fallback) : fallback;
        public long AsLong(long fallback = 0) => kind == JsonKind.Number || kind == JsonKind.String || kind == JsonKind.Bool ? (long)AsNumber(fallback) : fallback;

        public bool AsBool(bool fallback = false)
        {
            switch (kind)
            {
                case JsonKind.Bool: return boolean;
                case JsonKind.Number: return number != 0;
                case JsonKind.String: return text.Length != 0;
                case JsonKind.Null: return false;
                case JsonKind.Undefined: return fallback;
                default: return true;
            }
        }

        // {"$bytes": base64} from a page's Uint8Array or ArrayBuffer, or an array of numbers
        public byte[] AsBytes()
        {
            if (IsBytes)
            {
                try { return Convert.FromBase64String(fields[0].Value.text); }
                catch (FormatException) { return null; }
            }

            if (items != null)
            {
                var b = new byte[items.Count];
                for (int i = 0; i < b.Length; i++) b[i] = (byte)items[i].AsInt();
                return b;
            }

            return null;
        }

        // JSON text; undefined writes as null
        public override string ToString()
        {
            var sb = new StringBuilder();
            Write(sb);
            return sb.ToString();
        }

        void Write(StringBuilder sb)
        {
            switch (kind)
            {
                case JsonKind.Bool: sb.Append(boolean ? "true" : "false"); break;
                case JsonKind.Number: sb.Append(FormatNumber(number)); break;
                case JsonKind.String: QuoteTo(sb, text); break;
                case JsonKind.Array:
                    sb.Append('[');
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        items[i].Write(sb);
                    }
                    sb.Append(']');
                    break;
                case JsonKind.Object:
                    sb.Append('{');
                    for (int i = 0; i < fields.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        QuoteTo(sb, fields[i].Key);
                        sb.Append(':');
                        fields[i].Value.Write(sb);
                    }
                    sb.Append('}');
                    break;
                default: sb.Append("null"); break;
            }
        }

        public static Json Of(bool b) => new Json(b);
        public static Json Of(double n) => new Json(n);
        public static Json Of(string s) => s == null ? Null : new Json(s);

        // Any .NET value: see Serialize.
        public static Json From(object value) => Parse(Serialize(value));

        // An empty string is Undefined; invalid JSON throws FormatException.
        public static Json Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return Undefined;

            var p = new Parser(json);
            p.Space();
            Json v = p.Value(0);
            p.Space();

            if (p.pos != json.Length) throw new FormatException("JSON: unexpected text at " + p.pos);
            return v;
        }

        sealed class Parser
        {
            readonly string s;
            public int pos;

            public Parser(string s) { this.s = s; }

            public void Space()
            {
                while (pos < s.Length && (s[pos] == ' ' || s[pos] == '\t' || s[pos] == '\n' || s[pos] == '\r')) pos++;
            }

            Exception Error(string what) => new FormatException("JSON: " + what + " at " + pos);

            public Json Value(int depth)
            {
                if (depth > 512) throw Error("too deep");
                if (pos >= s.Length) throw Error("unexpected end");

                char c = s[pos];
                if (c == '{') return Obj(depth);
                if (c == '[') return Arr(depth);
                if (c == '"') return new Json(Str());
                if (c == 't' && Word("true")) return new Json(true);
                if (c == 'f' && Word("false")) return new Json(false);
                if (c == 'n' && Word("null")) return Null;
                if (c == '-' || (c >= '0' && c <= '9')) return Num();
                throw Error("unexpected '" + c + "'");
            }

            bool Word(string w)
            {
                if (string.CompareOrdinal(s, pos, w, 0, w.Length) != 0) return false;
                pos += w.Length;
                return true;
            }

            Json Num()
            {
                int start = pos;
                if (s[pos] == '-') pos++;
                while (pos < s.Length && "0123456789.eE+-".IndexOf(s[pos]) >= 0) pos++;

                double d;
                if (!double.TryParse(s.Substring(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    throw Error("bad number");

                return new Json(d);
            }

            string Str()
            {
                pos++;
                var sb = new StringBuilder();
                while (true)
                {
                    if (pos >= s.Length) throw Error("unterminated string");
                    char c = s[pos++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }

                    if (pos >= s.Length) throw Error("unterminated string");
                    char e = s[pos++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 > s.Length) throw Error("bad escape");
                            sb.Append((char)int.Parse(s.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            pos += 4;
                            break;
                        default: throw Error("bad escape");
                    }
                }
            }

            Json Arr(int depth)
            {
                pos++;
                var list = new List<Json>();
                Space();
                if (pos < s.Length && s[pos] == ']')
                {
                    pos++;
                    return new Json(list);
                }

                while (true)
                {
                    Space();
                    list.Add(Value(depth + 1));
                    Space();

                    if (pos >= s.Length) throw Error("unterminated array");
                    char c = s[pos++];
                    if (c == ']') return new Json(list);
                    if (c != ',') throw Error("expected ',' or ']'");
                }
            }

            Json Obj(int depth)
            {
                pos++;
                var list = new List<KeyValuePair<string, Json>>();
                Space();
                if (pos < s.Length && s[pos] == '}')
                {
                    pos++;
                    return new Json(list);
                }

                while (true)
                {
                    Space();
                    if (pos >= s.Length || s[pos] != '"') throw Error("expected a key");
                    string key = Str();

                    Space();
                    if (pos >= s.Length || s[pos++] != ':') throw Error("expected ':'");
                    Space();
                    Json v = Value(depth + 1);

                    // a repeated key keeps the last value, as JSON.parse does
                    int at = list.FindIndex(f => f.Key == key);
                    if (at >= 0) list[at] = new KeyValuePair<string, Json>(key, v);
                    else list.Add(new KeyValuePair<string, Json>(key, v));

                    Space();

                    if (pos >= s.Length) throw Error("unterminated object");
                    char c = s[pos++];
                    if (c == '}') return new Json(list);
                    if (c != ',') throw Error("expected ',' or '}'");
                }
            }
        }

        // null, bool, numbers, strings, chars, enums (as numbers), DateTime (ISO 8601), Json, byte[] ({"$bytes"}),
        // dictionaries (keys as strings), other enumerables (arrays), and other objects by their public fields and
        // properties. NaN and infinities become null.
        public static string Serialize(object value)
        {
            var sb = new StringBuilder();
            SerializeTo(sb, value, 0);
            return sb.ToString();
        }

        static void SerializeTo(StringBuilder sb, object v, int depth)
        {
            if (depth > 64) throw new InvalidOperationException("JSON: the value is nested too deep (a cycle?)");
            switch (v)
            {
                case null: sb.Append("null"); return;
                case Json j: j.Write(sb); return;
                case string s: QuoteTo(sb, s); return;
                case char c: QuoteTo(sb, c.ToString()); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case byte[] bytes:
                    sb.Append("{\"$bytes\":\"").Append(Convert.ToBase64String(bytes)).Append("\"}");
                    return;
                case ArraySegment<byte> seg:
                    sb.Append("{\"$bytes\":\"").Append(Convert.ToBase64String(seg.Array ?? new byte[0], seg.Offset, seg.Count)).Append("\"}");
                    return;
                case DateTime dt: QuoteTo(sb, dt.ToString("o", CultureInfo.InvariantCulture)); return;
                case DateTimeOffset dto: QuoteTo(sb, dto.ToString("o", CultureInfo.InvariantCulture)); return;
                case Enum e: sb.Append(Convert.ToInt64(e, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); return;
                case float f: sb.Append(FormatNumber(f)); return;
                case double d: sb.Append(FormatNumber(d)); return;
                case decimal m: sb.Append(m.ToString(CultureInfo.InvariantCulture)); return;
                case sbyte _: case byte _: case short _: case ushort _: case int _: case uint _: case long _: case ulong _:
                    sb.Append(((IFormattable)v).ToString(null, CultureInfo.InvariantCulture));
                    return;
                case IDictionary dict:
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (DictionaryEntry e in dict)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        QuoteTo(sb, Convert.ToString(e.Key, CultureInfo.InvariantCulture));
                        sb.Append(':');
                        SerializeTo(sb, e.Value, depth + 1);
                    }
                    sb.Append('}');
                    return;
                }
                case IEnumerable list:
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (object x in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        SerializeTo(sb, x, depth + 1);
                    }
                    sb.Append(']');
                    return;
                }
            }

            sb.Append('{');
            bool any = false;
            Type t = v.GetType();

            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (any) sb.Append(',');
                any = true;
                QuoteTo(sb, f.Name);
                sb.Append(':');
                SerializeTo(sb, f.GetValue(v), depth + 1);
            }

            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!p.CanRead || p.GetIndexParameters().Length != 0) continue;

                if (any) sb.Append(',');
                any = true;
                QuoteTo(sb, p.Name);
                sb.Append(':');
                SerializeTo(sb, p.GetValue(v, null), depth + 1);
            }
            sb.Append('}');
        }

        static string FormatNumber(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return "null";

            if (d == Math.Floor(d) && Math.Abs(d) < 1e15) return ((long)d).ToString(CultureInfo.InvariantCulture);
            return d.ToString("R", CultureInfo.InvariantCulture);
        }

        public static string Quote(string s)
        {
            if (s == null) return "null";

            var sb = new StringBuilder(s.Length + 2);
            QuoteTo(sb, s);
            return sb.ToString();
        }

        static void QuoteTo(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
