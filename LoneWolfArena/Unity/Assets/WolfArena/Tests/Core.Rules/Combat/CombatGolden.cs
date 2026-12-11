// Combat lane, tests only: Goldens/Combat/combat.json, which Goldens/Combat/make_combat.gd wrote with the Godot game's
// own weapons.gd, weapon_state.gd, fighter.gd and player.gd on main (041233d, Godot 4.7.2). The folder is found by
// walking up from the working directory (the project folder in Unity, the test binaries' folder under dotnet) to the
// first folder holding Goldens/Combat; the text is read with the foundation's GodotJson (an object is a GDict, an
// array a List of object, a number a double) once per test run.
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    static class CombatGolden
    {
        public const string Main = "041233d";
        public const string FileName = "combat.json";

        static GDict loaded;

        public static GDict Load()
        {
            if (loaded != null)
                return loaded;
            string path = Find(Directory.GetCurrentDirectory()) ?? Find(TestContext.CurrentContext.TestDirectory);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Combat/" + FileName + " above " + Directory.GetCurrentDirectory());
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, FileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            var golden = Obj(data);
            Assert.That(golden["main"], Is.EqualTo(Main), FileName + " was made on main at " + Main);
            loaded = golden;
            return golden;
        }

        /// A section of the golden (an object).
        public static GDict Section(string name) => Obj(Load()[name]);

        static string Find(string start)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Combat", FileName);
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        public static GDict Obj(object o) => (GDict)o;
        public static List<object> List(object o) => (List<object>)o;
        public static double D(object o) => (double)o;
        public static float F(object o) => (float)(double)o;
        public static int I(object o) => (int)(double)o;
        public static string S(object o) => (string)o;
        public static bool B(object o) => (bool)o;

        public static GVec3 V3(object o)
        {
            var l = List(o);
            return new GVec3(F(l[0]), F(l[1]), F(l[2]));
        }

        public static List<string> Strings(object o)
        {
            var out_ = new List<string>();
            foreach (object s in List(o))
                out_.Add(S(s));
            return out_;
        }
    }
}
