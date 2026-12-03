// Minimal strict JSON reader/writer with no dependencies (System.Text.Json is not available in Unity, and Newtonsoft
// would need a package). Values: null, bool, double, string, List<object>, Dictionary<string, object>.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DriveSim.Sim
{
    public sealed class JsonException : Exception
    {
        public JsonException(string message) : base(message) { }
    }

    public static class Json
    {
        public static object Parse(string text)
        {
            if (text == null) throw new JsonException("null input");
            var p = new Parser(text);
            p.SkipWs();
            var v = p.ReadValue(0);
            p.SkipWs();
            if (!p.End) throw p.Fail("unexpected trailing characters");
            return v;
        }

        sealed class Parser
        {
            readonly string s; int i;
            public Parser(string text) { s = text.Length > 0 && text[0] == '﻿' ? text.Substring(1) : text; }
            public bool End { get { return i >= s.Length; } }
            public JsonException Fail(string m) { return new JsonException(m + " at position " + i); }
            public void SkipWs() { while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++; }

            public object ReadValue(int depth)
            {
                if (depth > 64) throw Fail("nesting too deep");
                if (End) throw Fail("unexpected end");
                char c = s[i];
                if (c == '{') return ReadObject(depth);
                if (c == '[') return ReadArray(depth);
                if (c == '"') return ReadString();
                if (c == 't') { Expect("true"); return true; }
                if (c == 'f') { Expect("false"); return false; }
                if (c == 'n') { Expect("null"); return null; }
                return ReadNumber();
            }

            void Expect(string word)
            {
                if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw Fail("invalid literal");
                i += word.Length;
            }

            object ReadNumber()
            {
                int start = i;
                if (i < s.Length && s[i] == '-') i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
                double d;
                if (i == start || !double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw Fail("invalid number");
                return d;
            }

            string ReadString()
            {
                i++; // opening quote
                var sb = new StringBuilder();
                while (true)
                {
                    if (End) throw Fail("unterminated string");
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c < ' ') throw Fail("control character in string");
                    if (c != '\\') { sb.Append(c); continue; }
                    if (End) throw Fail("unterminated escape");
                    char e = s[i++];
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
                            if (i + 4 > s.Length) throw Fail("bad unicode escape");
                            int code;
                            if (!int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code)) throw Fail("bad unicode escape");
                            sb.Append((char)code); i += 4; break;
                        default: throw Fail("bad escape");
                    }
                }
            }

            List<object> ReadArray(int depth)
            {
                i++; var list = new List<object>();
                SkipWs();
                if (!End && s[i] == ']') { i++; return list; }
                while (true)
                {
                    SkipWs(); list.Add(ReadValue(depth + 1)); SkipWs();
                    if (End) throw Fail("unterminated array");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return list; }
                    throw Fail("expected , or ]");
                }
            }

            Dictionary<string, object> ReadObject(int depth)
            {
                i++; var d = new Dictionary<string, object>();
                SkipWs();
                if (!End && s[i] == '}') { i++; return d; }
                while (true)
                {
                    SkipWs();
                    if (End || s[i] != '"') throw Fail("expected string key");
                    string k = ReadString(); SkipWs();
                    if (End || s[i] != ':') throw Fail("expected :");
                    i++; SkipWs();
                    if (d.ContainsKey(k)) throw Fail("duplicate key " + k);
                    d[k] = ReadValue(depth + 1); SkipWs();
                    if (End) throw Fail("unterminated object");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw Fail("expected , or }");
                }
            }
        }

        // ---- typed access helpers used by the loaders
        public static Dictionary<string, object> Obj(object o, string what)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) throw new JsonException(what + " must be an object");
            return d;
        }
        public static List<object> Arr(object o, string what)
        {
            var l = o as List<object>;
            if (l == null) throw new JsonException(what + " must be an array");
            return l;
        }
        public static object Get(Dictionary<string, object> d, string key, string what)
        {
            object v;
            if (!d.TryGetValue(key, out v)) throw new JsonException(what + "." + key + " is missing");
            return v;
        }
        public static double Num(object o, string what)
        {
            if (!(o is double)) throw new JsonException(what + " must be a number");
            double v = (double)o;
            if (double.IsNaN(v) || double.IsInfinity(v)) throw new JsonException(what + " must be finite");
            return v;
        }
        public static string Str(object o, string what)
        {
            var s = o as string;
            if (s == null) throw new JsonException(what + " must be a string");
            return s;
        }
        public static bool Bool(object o, string what)
        {
            if (!(o is bool)) throw new JsonException(what + " must be true or false");
            return (bool)o;
        }

        // ---- writer (deterministic: keys in insertion order, numbers in round-trip format)
        public static string Write(object v)
        {
            var sb = new StringBuilder(); WriteValue(sb, v); return sb.ToString();
        }

        static void WriteValue(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is string) { WriteString(sb, (string)v); return; }
            if (v is int) { sb.Append(((int)v).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is long) { sb.Append(((long)v).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is double)
            {
                double d = (double)v;
                if (double.IsNaN(d) || double.IsInfinity(d)) throw new JsonException("cannot write NaN/Infinity");
                sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); return;
            }
            var list = v as System.Collections.IList;
            if (list != null)
            {
                sb.Append('[');
                for (int k = 0; k < list.Count; k++) { if (k > 0) sb.Append(','); WriteValue(sb, list[k]); }
                sb.Append(']'); return;
            }
            var dict = v as IEnumerable<KeyValuePair<string, object>>;
            if (dict != null)
            {
                sb.Append('{'); bool first = true;
                foreach (var kv in dict) { if (!first) sb.Append(','); first = false; WriteString(sb, kv.Key); sb.Append(':'); WriteValue(sb, kv.Value); }
                sb.Append('}'); return;
            }
            throw new JsonException("cannot write " + v.GetType().Name);
        }

        static void WriteString(StringBuilder sb, string s)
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
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
