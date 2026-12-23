using System;
using System.Collections.Generic;
using System.Globalization;

namespace Handball.Core.Assets
{
    /// <summary>
    /// A very small JSON reader, enough for glTF documents. The engine ships without a JSON
    /// dependency (Unity's JsonUtility cannot express the shapes glTF uses), so the parser lives here
    /// and is exercised by the headless harness.
    /// </summary>
    public sealed class JsonValue
    {
        public enum Kind { Object, Array, String, Number, Bool, Null }

        public Kind Type;
        public Dictionary<string, JsonValue> Obj;
        public List<JsonValue> Arr;
        public string Str;
        public double Num;
        public bool Bool;

        public bool Has(string key) => Type == Kind.Object && Obj.ContainsKey(key);

        public JsonValue this[string key]
        {
            get
            {
                if (Type != Kind.Object) return null;
                Obj.TryGetValue(key, out JsonValue v);
                return v;
            }
        }

        public JsonValue this[int i]
        {
            get
            {
                if (Type != Kind.Array || i < 0 || i >= Arr.Count) return null;
                return Arr[i];
            }
        }

        public int Count => Type == Kind.Array ? Arr.Count : Type == Kind.Object ? Obj.Count : 0;

        public int AsInt(int fallback = 0) => Type == Kind.Number ? (int)Num : fallback;
        public float AsFloat(float fallback = 0f) => Type == Kind.Number ? (float)Num : fallback;
        public string AsString(string fallback = null) => Type == Kind.String ? Str : fallback;

        public static JsonValue Parse(string text)
        {
            int i = 0;
            JsonValue v = ParseValue(text, ref i);
            return v;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        private static JsonValue ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end of JSON");
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return new JsonValue { Type = Kind.String, Str = ParseString(s, ref i) };
            if (c == 't' || c == 'f')
            {
                bool b = c == 't';
                i += b ? 4 : 5;
                return new JsonValue { Type = Kind.Bool, Bool = b };
            }
            if (c == 'n')
            {
                i += 4;
                return new JsonValue { Type = Kind.Null };
            }
            return ParseNumber(s, ref i);
        }

        private static JsonValue ParseObject(string s, ref int i)
        {
            var v = new JsonValue { Type = Kind.Object, Obj = new Dictionary<string, JsonValue>() };
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("unterminated object");
                if (s[i] == '}') { i++; break; }
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (s[i] != ':') throw new FormatException("expected : at " + i);
                i++;
                v.Obj[key] = ParseValue(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; break; }
                throw new FormatException("bad object at " + i);
            }
            return v;
        }

        private static JsonValue ParseArray(string s, ref int i)
        {
            var v = new JsonValue { Type = Kind.Array, Arr = new List<JsonValue>() };
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("unterminated array");
                if (s[i] == ']') { i++; break; }
                v.Arr.Add(ParseValue(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; break; }
                throw new FormatException("bad array at " + i);
            }
            return v;
        }

        private static string ParseString(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (s[i] != '"') throw new FormatException("expected string at " + i);
            i++;
            var sb = new System.Text.StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            return sb.ToString();
        }

        private static JsonValue ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
            string t = s.Substring(start, i - start);
            double d = double.Parse(t, CultureInfo.InvariantCulture);
            return new JsonValue { Type = Kind.Number, Num = d };
        }
    }
}
