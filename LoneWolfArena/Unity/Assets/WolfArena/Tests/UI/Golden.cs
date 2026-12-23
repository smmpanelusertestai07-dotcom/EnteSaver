using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The UI goldens (LoneWolfArena/Unity/Goldens/UI, made by Godot 4.7.2 from Goldens/UI/make_ui.gd): found by
    /// walking up from the working directory (the project folder in Unity) to the first folder with Goldens/,
    /// and read as plain JSON: objects as Dictionary&lt;string, object&gt;, arrays as List&lt;object&gt;, numbers as
    /// double (invariant), strings, bools and null. The two of the pictures (ui_art, pictures) are from a later pin.
    /// </summary>
    static class Golden
    {
        public static Dictionary<string, object> Load(string name, string pin = "19eeff1")
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "no Goldens folder above " + Directory.GetCurrentDirectory());
            string path = Path.Combine(dir, "Goldens", "UI", name);
            Assert.That(File.Exists(path), Is.True, "missing golden Goldens/UI/" + name);
            var golden = (Dictionary<string, object>)new Reader(File.ReadAllText(path, Encoding.UTF8)).Document();
            Assert.That(golden["pin"], Is.EqualTo(pin), "Goldens/UI/" + name + " is from the pin");
            return golden;
        }

        public static Dictionary<string, object> Obj(object o) => (Dictionary<string, object>)o;
        public static List<object> List(object o) => (List<object>)o;
        public static double Num(object o) => (double)o;
        public static float F(object o) => (float)(double)o;
        public static int I(object o) => (int)(double)o;

        sealed class Reader
        {
            readonly string s;
            int i;

            public Reader(string text) { s = text; }

            public object Document()
            {
                var v = Value();
                Space();
                if (i != s.Length) throw Fail("text after the document");
                return v;
            }

            object Value()
            {
                Space();
                if (i >= s.Length) throw Fail("unexpected end");
                char c = s[i];
                if (c == '{') return Object();
                if (c == '[') return Array();
                if (c == '"') return Text();
                if (Word("true")) return true;
                if (Word("false")) return false;
                if (Word("null")) return null;
                return Number();
            }

            Dictionary<string, object> Object()
            {
                var d = new Dictionary<string, object>(StringComparer.Ordinal);
                i++;
                Space();
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Space();
                    string key = Text();
                    Space();
                    if (s[i++] != ':') throw Fail("':' expected");
                    d[key] = Value();
                    Space();
                    char c = s[i++];
                    if (c == '}') return d;
                    if (c != ',') throw Fail("',' or '}' expected");
                }
            }

            List<object> Array()
            {
                var l = new List<object>();
                i++;
                Space();
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value());
                    Space();
                    char c = s[i++];
                    if (c == ']') return l;
                    if (c != ',') throw Fail("',' or ']' expected");
                }
            }

            string Text()
            {
                if (s[i] != '"') throw Fail("'\"' expected");
                i++;
                var b = new StringBuilder();
                while (true)
                {
                    char c = s[i++];
                    if (c == '"') return b.ToString();
                    if (c != '\\') { b.Append(c); continue; }
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': b.Append('\n'); break;
                        case 't': b.Append('\t'); break;
                        case 'r': b.Append('\r'); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'u': b.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                        default: b.Append(e); break;
                    }
                }
            }

            double Number()
            {
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                if (start == i) throw Fail("a value expected");
                return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            bool Word(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
                i += w.Length;
                return true;
            }

            void Space()
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }

            Exception Fail(string what) => new FormatException("golden JSON: " + what + " at " + i.ToString(CultureInfo.InvariantCulture));
        }
    }
}
