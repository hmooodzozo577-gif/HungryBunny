using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Tiny JSON parser. Objects become Dictionary&lt;string,object&gt;, arrays List&lt;object&gt;,
    /// numbers double, plus string / bool / null. Used to read the design package (data/*.json).
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var p = new Parser(json);
            return p.ParseValue();
        }

        sealed class Parser
        {
            readonly string s;
            int i;

            public Parser(string text)
            {
                s = text;
                i = 0;
                if (s.Length > 0 && s[0] == '﻿') i = 1;
            }

            void Ws()
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }

            public object ParseValue()
            {
                Ws();
                char c = s[i];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') { i += 4; return true; }
                if (c == 'f') { i += 5; return false; }
                if (c == 'n') { i += 4; return null; }
                return ParseNumber();
            }

            Dictionary<string, object> ParseObject()
            {
                var d = new Dictionary<string, object>();
                i++;
                Ws();
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws();
                    string k = ParseString();
                    Ws();
                    i++; // colon
                    d[k] = ParseValue();
                    Ws();
                    if (s[i] == ',') { i++; continue; }
                    i++; // closing brace
                    break;
                }
                return d;
            }

            List<object> ParseArray()
            {
                var l = new List<object>();
                i++;
                Ws();
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(ParseValue());
                    Ws();
                    if (s[i] == ',') { i++; continue; }
                    i++; // closing bracket
                    break;
                }
                return l;
            }

            string ParseString()
            {
                var sb = new StringBuilder();
                i++; // opening quote
                while (true)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\')
                    {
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
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            object ParseNumber()
            {
                int st = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                return double.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>Convenience accessors over the loosely typed JSON tree.</summary>
    public static class J
    {
        public static Dictionary<string, object> D(this object o) { return o as Dictionary<string, object>; }
        public static List<object> L(this object o) { return o as List<object>; }

        public static object Get(this Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        public static bool Has(this Dictionary<string, object> d, string key)
        {
            return d != null && d.ContainsKey(key) && d[key] != null;
        }

        public static string Str(this Dictionary<string, object> d, string key, string def = null)
        {
            var v = d.Get(key) as string;
            return v ?? def;
        }

        public static float Num(this Dictionary<string, object> d, string key, float def = 0f)
        {
            var v = d.Get(key);
            return v is double ? (float)(double)v : def;
        }

        public static int Int(this Dictionary<string, object> d, string key, int def = 0)
        {
            var v = d.Get(key);
            return v is double ? (int)Math.Round((double)v) : def;
        }

        public static bool Bool(this Dictionary<string, object> d, string key, bool def = false)
        {
            var v = d.Get(key);
            return v is bool ? (bool)v : def;
        }

        public static Dictionary<string, object> Obj(this Dictionary<string, object> d, string key)
        {
            return d.Get(key) as Dictionary<string, object>;
        }

        public static List<object> Arr(this Dictionary<string, object> d, string key)
        {
            return d.Get(key) as List<object>;
        }

        public static float ToF(this object o, float def = 0f)
        {
            if (o is double) return (float)(double)o;
            if (o is bool) return ((bool)o) ? 1f : 0f;
            return def;
        }

        public static float[] FloatArray(this object o)
        {
            var l = o as List<object>;
            if (l != null)
            {
                var r = new float[l.Count];
                for (int k = 0; k < l.Count; k++) r[k] = l[k].ToF();
                return r;
            }
            if (o is double || o is bool) return new[] { o.ToF() };
            return null;
        }

        public static Vector3 V3(this object o, Vector3 def)
        {
            var a = o.FloatArray();
            if (a == null || a.Length < 3) return def;
            return new Vector3(a[0], a[1], a[2]);
        }

        public static Vector2 V2(this object o, Vector2 def)
        {
            var a = o.FloatArray();
            if (a == null || a.Length < 2) return def;
            return new Vector2(a[0], a[1]);
        }

        public static Color Hex(string hex)
        {
            Color c;
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out c)) return c;
            return Color.white;
        }
    }
}
