using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The arena lane's goldens (Goldens/Arena, written by Godot 4.7.2 at the pin with Goldens/Arena/make_motion.gd),
    /// read for the tests. The folder is found by walking up from the working directory (the project folder in Unity)
    /// to the first folder that has Goldens/ (AGENTS.txt); a small JSON reader turns the text into Dictionary, List,
    /// double, string, bool and null (numbers invariant). Godot-space values convert with GodotSpace like the code's.
    /// </summary>
    static class Golden
    {
        public const string Pin = "19eeff1";

        public static Dictionary<string, object> Load(string fileName)
        {
            string start = Directory.GetCurrentDirectory();
            string dir = start;
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            if (dir == null)
                throw new FileNotFoundException("no folder with Goldens/ above " + start);
            string path = Path.Combine(dir, "Goldens", "Arena", fileName);
            var golden = Obj(new Reader(File.ReadAllText(path, Encoding.UTF8)).Document());
            Assert.That(golden["pin"], Is.EqualTo(Pin), fileName + " was made at the pin");
            return golden;
        }

        public static Dictionary<string, object> Obj(object o) => (Dictionary<string, object>)o;
        public static List<object> List(object o) => (List<object>)o;
        public static float F(object o) => (float)(double)o;
        public static string S(object o) => (string)o;

        /// <summary>A Godot [x, y, z] as Godot's own float vector.</summary>
        public static GVec3 G(object o)
        {
            var l = List(o);
            return new GVec3(F(l[0]), F(l[1]), F(l[2]));
        }

        /// <summary>A Godot-space [x, y, z] point or direction in Unity space.</summary>
        public static Vector3 U(object o) => GodotSpace.ToUnity(G(o));

        /// <summary>The element of a list of objects whose "name" is `name`.</summary>
        public static Dictionary<string, object> Named(object list, string name)
        {
            foreach (var item in List(list))
                if (S(Obj(item)["name"]) == name)
                    return Obj(item);
            throw new KeyNotFoundException("no \"" + name + "\" in the golden's list");
        }

        public static void Near(Vector3 actual, Vector3 expected, float within, string what)
        {
            Assert.That((actual - expected).magnitude, Is.LessThanOrEqualTo(within),
                what + ": " + actual.ToString("F6") + ", Godot's " + expected.ToString("F6"));
        }

        public static void Near(GVec3 actual, GVec3 expected, float within, string what)
        {
            Near(new Vector3(actual.x, actual.y, actual.z), new Vector3(expected.x, expected.y, expected.z), within, what);
        }

        sealed class Reader
        {
            readonly string text;
            int at;

            public Reader(string text) => this.text = text;

            public object Document()
            {
                object value = Value();
                Space();
                if (at != text.Length)
                    throw Bad("text after the document");
                return value;
            }

            object Value()
            {
                Space();
                if (at >= text.Length)
                    throw Bad("the text ends");
                char c = text[at];
                if (c == '{')
                    return Object();
                if (c == '[')
                    return Array();
                if (c == '"')
                    return String();
                if (Word("true"))
                    return true;
                if (Word("false"))
                    return false;
                if (Word("null"))
                    return null;
                return Number();
            }

            Dictionary<string, object> Object()
            {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                at++;
                Space();
                if (Take('}'))
                    return o;
                do
                {
                    Space();
                    string key = String();
                    Space();
                    if (!Take(':'))
                        throw Bad("':' after a key");
                    o[key] = Value();
                    Space();
                } while (Take(','));
                if (!Take('}'))
                    throw Bad("'}'");
                return o;
            }

            List<object> Array()
            {
                var l = new List<object>();
                at++;
                Space();
                if (Take(']'))
                    return l;
                do
                {
                    l.Add(Value());
                    Space();
                } while (Take(','));
                if (!Take(']'))
                    throw Bad("']'");
                return l;
            }

            string String()
            {
                if (!Take('"'))
                    throw Bad("a string");
                var sb = new StringBuilder();
                while (at < text.Length && text[at] != '"')
                {
                    char c = text[at++];
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    char e = text[at++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            sb.Append((char)int.Parse(text.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            at += 4;
                            break;
                        default: sb.Append(e); break;
                    }
                }
                if (!Take('"'))
                    throw Bad("the string's end");
                return sb.ToString();
            }

            double Number()
            {
                int from = at;
                while (at < text.Length && "+-0123456789.eE".IndexOf(text[at]) >= 0)
                    at++;
                if (from == at)
                    throw Bad("a value");
                return double.Parse(text.Substring(from, at - from), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            bool Word(string word)
            {
                if (string.CompareOrdinal(text, at, word, 0, word.Length) != 0)
                    return false;
                at += word.Length;
                return true;
            }

            bool Take(char c)
            {
                if (at < text.Length && text[at] == c)
                {
                    at++;
                    return true;
                }
                return false;
            }

            void Space()
            {
                while (at < text.Length && char.IsWhiteSpace(text[at]))
                    at++;
            }

            FormatException Bad(string what) => new FormatException("golden JSON: expected " + what + " at " + at);
        }
    }
}
