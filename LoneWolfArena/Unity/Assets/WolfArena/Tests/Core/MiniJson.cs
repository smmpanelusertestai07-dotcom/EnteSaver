// A small strict JSON reader for the golden files only, so the golden tests never read their expectations with
// the code they test (GodotJson). Objects become Dictionary<string, object>, arrays List<object>, numbers long
// (the goldens hold only whole numbers: floats and int64 values are strings there), plus string, bool and null.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WolfArena.Core.Tests
{
    public static class MiniJson
    {
        public static object Parse(string text)
        {
            int at = 0;
            object value = ReadValue(text, ref at, 0);
            SkipBlanks(text, ref at);
            if (at != text.Length) throw Bad(text, at, "text after the value");
            return value;
        }

        static object ReadValue(string s, ref int at, int depth)
        {
            if (depth > 4000) throw Bad(s, at, "nested too deep");
            SkipBlanks(s, ref at);
            if (at >= s.Length) throw Bad(s, at, "a value is missing");
            char c = s[at];
            switch (c)
            {
                case '{':
                {
                    at++;
                    var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                    SkipBlanks(s, ref at);
                    if (Peek(s, at) == '}')
                    {
                        at++;
                        return obj;
                    }
                    while (true)
                    {
                        SkipBlanks(s, ref at);
                        if (Peek(s, at) != '"') throw Bad(s, at, "a key");
                        string key = ReadString(s, ref at);
                        SkipBlanks(s, ref at);
                        if (Peek(s, at) != ':') throw Bad(s, at, "':'");
                        at++;
                        if (obj.ContainsKey(key)) throw Bad(s, at, "the key \"" + key + "\" twice");
                        obj[key] = ReadValue(s, ref at, depth + 1);
                        SkipBlanks(s, ref at);
                        char next = Peek(s, at);
                        at++;
                        if (next == '}') return obj;
                        if (next != ',') throw Bad(s, at - 1, "',' or '}'");
                    }
                }
                case '[':
                {
                    at++;
                    var list = new List<object>();
                    SkipBlanks(s, ref at);
                    if (Peek(s, at) == ']')
                    {
                        at++;
                        return list;
                    }
                    while (true)
                    {
                        list.Add(ReadValue(s, ref at, depth + 1));
                        SkipBlanks(s, ref at);
                        char next = Peek(s, at);
                        at++;
                        if (next == ']') return list;
                        if (next != ',') throw Bad(s, at - 1, "',' or ']'");
                    }
                }
                case '"':
                    return ReadString(s, ref at);
                case 't':
                    Word(s, ref at, "true");
                    return true;
                case 'f':
                    Word(s, ref at, "false");
                    return false;
                case 'n':
                    Word(s, ref at, "null");
                    return null;
                default:
                {
                    int from = at;
                    if (c == '-') at++;
                    while (at < s.Length && s[at] >= '0' && s[at] <= '9') at++;
                    if (at == from || (at == from + 1 && c == '-')) throw Bad(s, from, "a value");
                    if (at < s.Length && (s[at] == '.' || s[at] == 'e' || s[at] == 'E')) throw Bad(s, at, "a whole number");
                    return long.Parse(s.Substring(from, at - from), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                }
            }
        }

        static string ReadString(string s, ref int at)
        {
            at++;   // the opening quote
            var sb = new StringBuilder();
            while (true)
            {
                if (at >= s.Length) throw Bad(s, at, "the end of the string");
                char c = s[at++];
                if (c == '"') return sb.ToString();
                if (c < 0x20) throw Bad(s, at - 1, "no raw control character");
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (at >= s.Length) throw Bad(s, at, "an escape");
                char e = s[at++];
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
                        if (at + 4 > s.Length) throw Bad(s, at, "4 hex digits");
                        sb.Append((char)int.Parse(s.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                        at += 4;
                        break;
                    default: throw Bad(s, at - 1, "a JSON escape");
                }
            }
        }

        static void Word(string s, ref int at, string word)
        {
            if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0) throw Bad(s, at, word);
            at += word.Length;
        }

        static void SkipBlanks(string s, ref int at)
        {
            while (at < s.Length && (s[at] == ' ' || s[at] == '\n' || s[at] == '\r' || s[at] == '\t')) at++;
        }

        static char Peek(string s, int at) => at < s.Length ? s[at] : '\0';

        static FormatException Bad(string s, int at, string wanted)
        {
            int line = 1;
            for (int i = 0; i < at && i < s.Length; i++)
            {
                if (s[i] == '\n') line++;
            }
            return new FormatException("golden JSON: expected " + wanted + " at line " +
                                       line.ToString(CultureInfo.InvariantCulture));
        }
    }
}
