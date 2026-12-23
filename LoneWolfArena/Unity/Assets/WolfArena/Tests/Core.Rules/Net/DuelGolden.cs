// duelnet lane, tests only: Goldens/Duel/remote.json, which Goldens/Duel/make_remote.gd wrote with the Godot game's own
// remote_fighter.gd, net_smoother.gd and fighter.gd on main (b2353d6, Godot 4.7.2). The folder is found by walking up
// from the working directory (the project folder in Unity, the test binaries' folder under dotnet, the golden runner's
// own folder on a phone) to the first folder holding Goldens/Duel; the file is read with the foundation's GodotJson (an
// object is a GDict, an array a List of object, a number a double; every number but a whole one is written as its
// double's bits, D) once per test run.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    static class DuelGolden
    {
        public const string Main = "b2353d6";
        public const string FileName = "remote.json";

        static GDict loaded;

        /// <summary>remote.json.</summary>
        public static GDict Load()
        {
            if (loaded != null)
                return loaded;
            string path = Find(Directory.GetCurrentDirectory()) ?? Find(TestContext.CurrentContext.TestDirectory);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Duel/" + FileName + " above " + Directory.GetCurrentDirectory());
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, FileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            var golden = (GDict)data;
            Assert.That(golden["main"], Is.EqualTo(Main), FileName + " was made on main at " + Main);
            loaded = golden;
            return golden;
        }

        static string Find(string start)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Duel", FileName);
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        public static GDict Obj(object o) => (GDict)o;
        public static List<object> List(object o) => (List<object>)o;
        /// <summary>
        /// A number of the golden: a whole one as JSON has it, any other as make_remote.gd wrote it, its double's 64 bits
        /// in 16 hex digits (exactly what Godot had: a decimal read back may be a bit off in the last place);
        /// make_opponent.gd puts a "_" between their halves.
        /// </summary>
        public static double D(object o) =>
            o is string bits ? BitConverter.Int64BitsToDouble(Convert.ToInt64(bits.Replace("_", ""), 16)) : (double)o;
        public static float F(object o) => (float)D(o);
        public static long L(object o) => (long)(double)o;
        public static bool B(object o) => (bool)o;

        public static GVec3 V3(object o)
        {
            var l = List(o);
            return new GVec3(F(l[0]), F(l[1]), F(l[2]));
        }

        /// <summary>The bits of a double, for messages that name an exact mismatch.</summary>
        public static string Bits(double v) =>
            GStr.Num(v) + " (0x" + BitConverter.DoubleToInt64Bits(v).ToString("x16", System.Globalization.CultureInfo.InvariantCulture) + ")";
    }
}
