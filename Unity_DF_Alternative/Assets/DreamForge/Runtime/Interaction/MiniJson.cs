// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: shared helper for the data loaders (ItemCatalog, DialogueLibrary).
    ///
    /// A small JSON reader. Unity's built-in JsonUtility can't read a file whose top level is a list, and it
    /// drops fields it doesn't know about ("...extra stats" in items.json), so this turns JSON text into plain
    /// C# objects instead:
    ///   object -> Dictionary&lt;string, object&gt;   list -> List&lt;object&gt;   string -> string
    ///   number -> double   true/false -> bool   null -> null
    /// Parse throws FormatException with the character position when the text isn't valid JSON.
    ///
    /// To extend: nothing should be needed. To read a value, use the helpers at the bottom (Str, List, Obj),
    /// which return null or a default instead of throwing when a field is missing or has another type.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string text)
        {
            var r = new Reader(text ?? "");
            r.SkipSpace();
            object v = r.Value();
            r.SkipSpace();
            if (!r.AtEnd) throw r.Error("unexpected text after the end");
            return v;
        }

        sealed class Reader
        {
            readonly string s;
            int i;
            public Reader(string text) { s = text; i = text.Length > 0 && text[0] == '﻿' ? 1 : 0; }   // skip a UTF-8 BOM
            public bool AtEnd => i >= s.Length;
            public FormatException Error(string what) => new FormatException($"JSON: {what} at character {i}");

            public void SkipSpace() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

            public object Value()
            {
                if (AtEnd) throw Error("unexpected end");
                char c = s[i];
                if (c == '{') return Object();
                if (c == '[') return Array();
                if (c == '"') return String();
                if (c == '-' || (c >= '0' && c <= '9')) return Number();
                if (Word("true")) return true;
                if (Word("false")) return false;
                if (Word("null")) return null;
                throw Error($"unexpected '{c}'");
            }

            bool Word(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
                i += w.Length;
                return true;
            }

            void Expect(char c)
            {
                SkipSpace();
                if (AtEnd || s[i] != c) throw Error($"expected '{c}'");
                i++;
            }

            Dictionary<string, object> Object()
            {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                i++;   // {
                SkipSpace();
                if (!AtEnd && s[i] == '}') { i++; return o; }
                while (true)
                {
                    SkipSpace();
                    if (AtEnd || s[i] != '"') throw Error("expected a field name");
                    string key = String();
                    Expect(':');
                    SkipSpace();
                    o[key] = Value();
                    SkipSpace();
                    if (AtEnd) throw Error("unexpected end inside an object");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return o; }
                    throw Error("expected ',' or '}'");
                }
            }

            List<object> Array()
            {
                var a = new List<object>();
                i++;   // [
                SkipSpace();
                if (!AtEnd && s[i] == ']') { i++; return a; }
                while (true)
                {
                    SkipSpace();
                    a.Add(Value());
                    SkipSpace();
                    if (AtEnd) throw Error("unexpected end inside a list");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return a; }
                    throw Error("expected ',' or ']'");
                }
            }

            string String()
            {
                var b = new StringBuilder();
                i++;   // opening quote
                while (true)
                {
                    if (AtEnd) throw Error("unterminated string");
                    char c = s[i++];
                    if (c == '"') return b.ToString();
                    if (c != '\\') { b.Append(c); continue; }
                    if (AtEnd) throw Error("unterminated string");
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': b.Append('"'); break;
                        case '\\': b.Append('\\'); break;
                        case '/': b.Append('/'); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'n': b.Append('\n'); break;
                        case 'r': b.Append('\r'); break;
                        case 't': b.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length) throw Error("short \\u escape");
                            b.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            i += 4;
                            break;
                        default: throw Error($"unknown escape '\\{e}'");
                    }
                }
            }

            double Number()
            {
                int start = i;
                if (s[i] == '-') i++;
                while (!AtEnd && "0123456789.eE+-".IndexOf(s[i]) >= 0) i++;
                string n = s.Substring(start, i - start);
                if (!double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) throw Error($"bad number '{n}'");
                return d;
            }
        }

        // ---- reading helpers ----

        /// <summary>A value as text: strings as they are, whole numbers without ".0", true/false, null for null.</summary>
        public static string Text(object v)
        {
            switch (v)
            {
                case null: return null;
                case string str: return str;
                case bool b: return b ? "true" : "false";
                case double d: return d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture);
                case List<object> l: return "[" + string.Join(", ", l.ConvertAll(Text)) + "]";
                case Dictionary<string, object> o:
                    var parts = new List<string>();
                    foreach (var kv in o) parts.Add($"{kv.Key}: {Text(kv.Value)}");
                    return "{" + string.Join(", ", parts) + "}";
            }
            return v.ToString();
        }

        /// <summary>Field <paramref name="key"/> of an object as text (see <see cref="Text"/>), or null.</summary>
        public static string Str(Dictionary<string, object> o, string key) =>
            o != null && o.TryGetValue(key, out object v) ? Text(v) : null;

        /// <summary>Field <paramref name="key"/> as a list, or an empty list.</summary>
        public static List<object> List(Dictionary<string, object> o, string key) =>
            o != null && o.TryGetValue(key, out object v) && v is List<object> l ? l : new List<object>();

        /// <summary>A value as an object, or null.</summary>
        public static Dictionary<string, object> Obj(object v) => v as Dictionary<string, object>;
    }
}
