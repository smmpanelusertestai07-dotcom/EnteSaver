// Godot 4.7.2's JSON class (core/io/json.cpp), byte for byte: JSON.stringify's text (Godot's number spelling,
// escapes, indents, key order, limits and errors) and JSON.parse / JSON.parse_string's reader (Godot's tokens,
// error lines and messages, every number a double). Goldens/Core/json_stringify.json, json_parse.json,
// float_text.json and text_number.json are Godot's own answers.
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace WolfArena.Core
{
    /// Godot's JSON class, byte for byte (sorted keys by default, whole floats as "1.0", Godot's escapes and
    /// number spelling; parse gives a double for every number, GDict for objects, List<object> for arrays).
    public static class GodotJson
    {
        /// Variant::MAX_RECURSION_DEPTH: JSON.stringify writes "..." past it, the reader stops at it.
        const int MaxRecursionDepth = 1024;

        /// JSON.stringify(data, indent, sort_keys, full_precision). Floats: 0.0 and -0.0 as "0.0", NaN as null
        /// (with Godot's warning, once), the infinities as 1e99999 / -1e99999, else 14 significant digits
        /// (full_precision: the shortest digits that read back exactly). Strings: \" \\ \b \f \n \r \t and \v
        /// escaped, nothing else (Godot's reader then rejects its own "\v"). A non-empty indent puts each item on
        /// its own line and ": " after keys. sort_keys sorts each dictionary's keys by Unicode code point.
        /// A container inside itself is written "[...]" / "{...}" (a string) with "Converting circular structure
        /// to JSON."; past 1024 levels Godot writes ... with "JSON structure is too deep. Bailing.".
        public static string Stringify(object data, string indent = "", bool sortKeys = true, bool fullPrecision = false)
        {
            var writer = new Writer(indent ?? "", sortKeys, fullPrecision);
            writer.Write(data, 0);
            return writer.Text.ToString();
        }

        /// JSON.parse_string: null when the text is not JSON.
        public static object ParseString(string text)
        {
            if (TryParse(text, out object data, out int line, out string message)) return data;
            GodotLog.Error("Parse JSON failed. Error at line " + GodotNumbers.Itos(line) + ": " + message);
            return null;
        }

        /// JSON.new().parse(text): false with Godot's line and message on an error.
        public static bool TryParse(string text, out object data, out int errorLine, out string errorMessage)
        {
            var reader = new Reader(text ?? "");
            if (reader.ParseAll(out data))
            {
                errorLine = 0;
                errorMessage = "";
                return true;
            }
            data = null;
            errorLine = reader.Line;
            errorMessage = reader.Error;
            return false;
        }

        /// String::json_escape(): \\ \b \f \n \r \t \v \" (other control characters stay as they are).
        internal static void JsonEscape(StringBuilder sb, string s)
        {
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\v': sb.Append("\\v"); break;
                    case '"': sb.Append("\\\""); break;
                    default: sb.Append(c); break;
                }
            }
        }

        /// Godot's String < String: code point by code point. A C# string is UTF-16, where a character past
        /// U+FFFF (two surrogates, 0xD800-0xDFFF) would sort before U+E000-U+FFFF; moving the surrogates above
        /// that block gives code point order.
        internal static int CompareCodePoints(string a, string b)
        {
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                char x = a[i], y = b[i];
                if (x == y) continue;
                if (x >= 0xD800 && y >= 0xD800)
                {
                    x = (char)(x >= 0xE000 ? x - 0x800 : x + 0x2000);
                    y = (char)(y >= 0xE000 ? y - 0x800 : y + 0x2000);
                }
                return x < y ? -1 : 1;
            }
            return a.Length.CompareTo(b.Length);
        }

        // sort_keys: Godot's sort (GodotSort) by code point; a dictionary's keys differ, so any sort would agree.
        static readonly Func<string, string, bool> KeyLess = (x, y) => CompareCodePoints(x, y) < 0;

        // --- JSON.stringify ----------------------------------------------------------------------------------------

        sealed class Writer
        {
            public readonly StringBuilder Text = new StringBuilder();
            readonly string indent;
            readonly bool sortKeys;
            readonly bool fullPrecision;
            readonly string colon;
            readonly string endStatement;
            // The arrays and dictionaries being written (Godot's p_markers), by reference.
            readonly HashSet<object> markers = new HashSet<object>(SameObject.Instance);

            public Writer(string indent, bool sortKeys, bool fullPrecision)
            {
                this.indent = indent;
                this.sortKeys = sortKeys;
                this.fullPrecision = fullPrecision;
                colon = indent.Length == 0 ? ":" : ": ";
                endStatement = indent.Length == 0 ? "" : "\n";
            }

            // JSON::_stringify(v, indent, cur_indent, sort_keys, markers, full_precision).
            public void Write(object v, int curIndent)
            {
                if (curIndent > MaxRecursionDepth)
                {
                    GodotLog.Error("JSON structure is too deep. Bailing.");
                    Text.Append("...");
                    return;
                }
                switch (GV.TypeOf(v))
                {
                    case GV.T.Nil:
                        Text.Append("null");
                        return;
                    case GV.T.Bool:
                        Text.Append((bool)v ? "true" : "false");
                        return;
                    case GV.T.Int:
                        Text.Append(GodotNumbers.Itos(GV.Int(v)));
                        return;
                    case GV.T.Float:
                        Text.Append(GodotNumbers.JsonNumber(GV.Float(v), fullPrecision));
                        return;
                    case GV.T.Array:
                        WriteArray((IList)v, curIndent);
                        return;
                    case GV.T.Dictionary:
                        WriteDict((GDict)v, curIndent);
                        return;
                    default:
                        // Strings and every other type: "\"" + String(v).json_escape() + "\"".
                        Text.Append('"');
                        JsonEscape(Text, GV.Str(v));
                        Text.Append('"');
                        return;
                }
            }

            void WriteArray(IList a, int curIndent)
            {
                if (a.Count == 0)
                {
                    Text.Append("[]");
                    return;
                }
                if (markers.Contains(a))
                {
                    GodotLog.Error("Converting circular structure to JSON.");
                    Text.Append("\"[...]\"");
                    return;
                }
                markers.Add(a);
                Text.Append('[').Append(endStatement);
                for (int i = 0; i < a.Count; i++)
                {
                    if (i > 0) Text.Append(',').Append(endStatement);
                    Indent(curIndent + 1);
                    Write(a[i], curIndent + 1);
                }
                Text.Append(endStatement);
                Indent(curIndent);
                Text.Append(']');
                markers.Remove(a);
            }

            void WriteDict(GDict d, int curIndent)
            {
                if (d.Count == 0)
                {
                    Text.Append("{}");
                    return;
                }
                if (markers.Contains(d))
                {
                    GodotLog.Error("Converting circular structure to JSON.");
                    Text.Append("\"{...}\"");
                    return;
                }
                markers.Add(d);
                Text.Append('{').Append(endStatement);
                List<string> keys = d.Keys();
                if (sortKeys) GodotSort.Sort(keys, KeyLess);
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) Text.Append(',').Append(endStatement);
                    Indent(curIndent + 1);
                    Write(keys[i], curIndent + 1);
                    Text.Append(colon);
                    Write(d[keys[i]], curIndent + 1);
                }
                Text.Append(endStatement);
                Indent(curIndent);
                Text.Append('}');
                markers.Remove(d);
            }

            // _make_indent: the indent text cur times (nothing without an indent).
            void Indent(int cur)
            {
                if (indent.Length == 0) return;
                for (int i = 0; i < cur; i++) Text.Append(indent);
            }
        }

        sealed class SameObject : IEqualityComparer<object>
        {
            public static readonly SameObject Instance = new SameObject();
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }

        // --- JSON.parse ----------------------------------------------------------------------------------------

        enum Tk { CurlyOpen, CurlyClose, BracketOpen, BracketClose, Identifier, String, Number, Colon, Comma, Eof }

        static readonly string[] TkName = { "'{'", "'}'", "'['", "']'", "identifier", "string", "number", "':'", "','", "EOF" };

        const string UnpairedLead = "Invalid UTF-16 sequence in string, unpaired lead surrogate";
        const string UnpairedTrail = "Invalid UTF-16 sequence in string, unpaired trail surrogate";

        // JSON::_parse_string and its helpers over the text's UTF-16 units: the same tokens, lines and errors as
        // Godot's walk over code points (every character the grammar names is ASCII; a character past U+FFFF can
        // only be text inside a string, or the first unit of an "Unexpected character").
        sealed class Reader
        {
            readonly string s;
            readonly int len;
            int index;
            public int Line;
            public string Error = "";
            Tk tk;
            object tkValue;

            public Reader(string text)
            {
                s = text;
                len = text.Length;
            }

            // The character at i; NUL past the end, where Godot's string ends.
            char At(int i) => i < len ? s[i] : '\0';

            public bool ParseAll(out object value)
            {
                value = null;
                if (!NextToken()) return false;
                if (!ParseValue(out value, 0)) return false;
                // Check if EOF is reached or it's a type of the next token (Godot's comment).
                if (index < len && (!NextToken() || tk != Tk.Eof))
                {
                    Error = "Expected 'EOF'";
                    value = null;
                    return false;
                }
                return true;
            }

            // JSON::_get_token.
            bool NextToken()
            {
                while (len > 0 && index <= len)
                {
                    char c = At(index);
                    switch (c)
                    {
                        case '\n':
                            Line++;
                            index++;
                            break;
                        case '\0':
                            tk = Tk.Eof;
                            return true;
                        case '{':
                            tk = Tk.CurlyOpen;
                            index++;
                            return true;
                        case '}':
                            tk = Tk.CurlyClose;
                            index++;
                            return true;
                        case '[':
                            tk = Tk.BracketOpen;
                            index++;
                            return true;
                        case ']':
                            tk = Tk.BracketClose;
                            index++;
                            return true;
                        case ':':
                            tk = Tk.Colon;
                            index++;
                            return true;
                        case ',':
                            tk = Tk.Comma;
                            index++;
                            return true;
                        case '"':
                            return ReadString();
                        default:
                            if (c <= 32)
                            {
                                index++;
                                break;
                            }
                            if (c == '-' || (c >= '0' && c <= '9'))
                            {
                                // A number: Godot's built_in_strtod from here (which may read nothing: "-").
                                tkValue = GodotNumbers.Strtod(s, index, out int end);
                                index = end;
                                tk = Tk.Number;
                                return true;
                            }
                            if (IsAsciiLetter(c))
                            {
                                int from = index;
                                while (IsAsciiLetter(At(index))) index++;
                                tkValue = s.Substring(from, index - from);
                                tk = Tk.Identifier;
                                return true;
                            }
                            Error = "Unexpected character";
                            return false;
                    }
                }
                Error = "Unknown error getting token";
                return false;
            }

            bool ReadString()
            {
                index++;
                var text = new StringBuilder();
                int lead = 0;   // a \u lead surrogate waiting for its trail
                while (true)
                {
                    char c = At(index);
                    if (lead != 0 && !(c == '\\' && At(index + 1) == 'u'))
                    {
                        Error = UnpairedLead;
                        return false;
                    }
                    if (c == '\0')
                    {
                        Error = "Unterminated string";
                        return false;
                    }
                    if (c == '"')
                    {
                        index++;
                        break;
                    }
                    if (c == '\\')
                    {
                        // Escaped characters.
                        index++;
                        char next = At(index);
                        if (next == '\0')
                        {
                            Error = "Unterminated string";
                            return false;
                        }
                        int res;
                        switch (next)
                        {
                            case 'b': res = 8; break;
                            case 't': res = 9; break;
                            case 'n': res = 10; break;
                            case 'f': res = 12; break;
                            case 'r': res = 13; break;
                            case 'u':
                            {
                                res = 0;
                                for (int j = 0; j < 4; j++)
                                {
                                    char h = At(index + j + 1);
                                    if (h == '\0')
                                    {
                                        Error = "Unterminated string";
                                        return false;
                                    }
                                    int v = HexValue(h);
                                    if (v < 0)
                                    {
                                        Error = "Malformed hex constant in string";
                                        return false;
                                    }
                                    res = (res << 4) | v;
                                }
                                index += 4;
                                if ((res & 0xFC00) == 0xD800)
                                {
                                    if (lead != 0)
                                    {
                                        Error = UnpairedLead;
                                        return false;
                                    }
                                    lead = res;
                                    index++;
                                    continue;
                                }
                                if ((res & 0xFC00) == 0xDC00)
                                {
                                    if (lead == 0)
                                    {
                                        Error = UnpairedTrail;
                                        return false;
                                    }
                                    res = 0x10000 + ((lead - 0xD800) << 10) + (res - 0xDC00);
                                    lead = 0;
                                }
                                else if (lead != 0)
                                {
                                    Error = UnpairedLead;
                                    return false;
                                }
                                break;
                            }
                            case '"':
                            case '\\':
                            case '/':
                                res = next;
                                break;
                            default:
                                Error = "Invalid escape sequence";
                                return false;
                        }
                        if (res == 0)
                        {
                            // Godot's strings hold no NUL: "\u0000" becomes U+FFFD, and Godot says so.
                            GodotLog.Error("Unicode parsing error, some characters were replaced with � (U+FFFD): Unexpected NUL character");
                            text.Append('�');
                        }
                        else if (res > 0xFFFF)
                        {
                            text.Append(char.ConvertFromUtf32(res));
                        }
                        else text.Append((char)res);
                    }
                    else
                    {
                        if (c == '\n') Line++;
                        text.Append(c);
                    }
                    index++;
                }
                tk = Tk.String;
                tkValue = text.ToString();
                return true;
            }

            // JSON::_parse_value: the value that starts with the current token.
            bool ParseValue(out object value, int depth)
            {
                value = null;
                if (depth > MaxRecursionDepth)
                {
                    Error = "JSON structure is too deep";
                    return false;
                }
                switch (tk)
                {
                    case Tk.CurlyOpen:
                    {
                        var d = new GDict();
                        if (!ParseObject(d, depth + 1)) return false;
                        value = d;
                        return true;
                    }
                    case Tk.BracketOpen:
                    {
                        var a = new List<object>();
                        if (!ParseArray(a, depth + 1)) return false;
                        value = a;
                        return true;
                    }
                    case Tk.Identifier:
                    {
                        string id = (string)tkValue;
                        if (id == "true") value = true;
                        else if (id == "false") value = false;
                        else if (id != "null")
                        {
                            Error = "Expected 'true', 'false', or 'null', got '" + id + "'";
                            return false;
                        }
                        return true;
                    }
                    case Tk.Number:
                    case Tk.String:
                        value = tkValue;
                        return true;
                    default:
                        Error = "Expected value, got '" + TkName[(int)tk] + "'";
                        return false;
                }
            }

            // JSON::_parse_array: values with commas between (a comma before the "]" is fine).
            bool ParseArray(List<object> array, int depth)
            {
                bool needComma = false;
                while (index < len)
                {
                    if (!NextToken()) return false;
                    if (tk == Tk.BracketClose) return true;
                    if (needComma)
                    {
                        if (tk != Tk.Comma)
                        {
                            Error = "Expected ','";
                            return false;
                        }
                        needComma = false;
                        continue;
                    }
                    if (!ParseValue(out object v, depth)) return false;
                    array.Add(v);
                    needComma = true;
                }
                Error = "Expected ']'";
                return false;
            }

            // JSON::_parse_object: "key": value pairs with commas between; a key twice keeps the first place and
            // the last value.
            bool ParseObject(GDict obj, int depth)
            {
                bool atKey = true;
                string key = null;
                bool needComma = false;
                while (index < len)
                {
                    if (atKey)
                    {
                        if (!NextToken()) return false;
                        if (tk == Tk.CurlyClose) return true;
                        if (needComma)
                        {
                            if (tk != Tk.Comma)
                            {
                                Error = "Expected '}' or ','";
                                return false;
                            }
                            needComma = false;
                            continue;
                        }
                        if (tk != Tk.String)
                        {
                            Error = "Expected key";
                            return false;
                        }
                        key = (string)tkValue;
                        if (!NextToken()) return false;
                        if (tk != Tk.Colon)
                        {
                            Error = "Expected ':'";
                            return false;
                        }
                        atKey = false;
                    }
                    else
                    {
                        if (!NextToken()) return false;
                        if (!ParseValue(out object v, depth)) return false;
                        obj[key] = v;
                        needComma = true;
                        atKey = true;
                    }
                }
                Error = "Expected '}'";
                return false;
            }

            static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

            static int HexValue(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }
        }
    }
}
