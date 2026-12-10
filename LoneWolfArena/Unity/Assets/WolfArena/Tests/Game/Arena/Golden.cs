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
    /// to the first folder that has Goldens/ (AGENTS.txt); the text is read with the foundation's GodotJson (an object
    /// is a GDict, an array a List of object, a number a double). Godot-space values convert with GodotSpace like the
    /// code's.
    /// </summary>
    static class Golden
    {
        public const string Pin = "19eeff1";

        public static GDict Load(string fileName)
        {
            string start = Directory.GetCurrentDirectory();
            string dir = start;
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                dir = Path.GetDirectoryName(dir);
            if (dir == null)
                throw new FileNotFoundException("no folder with Goldens/ above " + start);
            string text = File.ReadAllText(Path.Combine(dir, "Goldens", "Arena", fileName), Encoding.UTF8);
            bool parsed = GodotJson.TryParse(text, out object data, out int line, out string error);
            Assert.That(parsed, Is.True, fileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            var golden = Obj(data);
            Assert.That(golden["pin"], Is.EqualTo(Pin), fileName + " was made at the pin");
            return golden;
        }

        public static GDict Obj(object o) => (GDict)o;
        public static List<object> List(object o) => (List<object>)o;
        public static float F(object o) => (float)(double)o;

        public static double D(object o) => (double)o;
        public static string S(object o) => (string)o;

        /// <summary>
        /// A double written as its IEEE-754 bits, 16 hex digits, most significant first ("3ff8000000000000" is 1.5), as
        /// the goldens write the doubles compared to the bit: GodotJson reads numbers as Godot does (built_in_strtod),
        /// which reads a 17-digit decimal back up to a few ulps off.
        /// </summary>
        public static double Bits(object o)
        {
            string hex = S(o);
            Assert.That(hex.Length, Is.EqualTo(16), "a double's bits: 16 hex digits, not \"" + hex + "\"");
            ulong bits = ulong.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            return BitConverter.Int64BitsToDouble(unchecked((long)bits));
        }

        /// <summary>A Godot [x, y, z] as Godot's own float vector.</summary>
        public static GVec3 G(object o)
        {
            var l = List(o);
            return new GVec3(F(l[0]), F(l[1]), F(l[2]));
        }

        /// <summary>A Godot-space [x, y, z] point or direction in Unity space.</summary>
        public static Vector3 U(object o) => GodotSpace.ToUnity(G(o));

        /// <summary>The element of a list of objects whose "name" is `name`.</summary>
        public static GDict Named(object list, string name)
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
    }
}
