// Combat lane, tests only: Goldens/Combat/combat.json, which Goldens/Combat/make_combat.gd wrote with the Godot game's
// own weapons.gd, weapon_state.gd, fighter.gd and player.gd on main (041233d, Godot 4.7.2), and grenade.json
// (make_grenade.gd: grenade.gd and the throw). The folder is found by walking up from the working directory (the
// project folder in Unity, the test binaries' folder under dotnet) to the first folder holding Goldens/Combat; each
// file is read with the foundation's GodotJson (an object is a GDict, an array a List of object, a number a double)
// once per test run.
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
        public const string GrenadeFile = "grenade.json";
        public const string ZonesFile = "zones.json";      // (lane sp-zones: make_zones.gd, the zones on the bones)

        static readonly Dictionary<string, GDict> loaded = new Dictionary<string, GDict>();

        /// combat.json.
        public static GDict Load() => Load(FileName);

        /// The golden file `fileName` of Goldens/Combat.
        public static GDict Load(string fileName) => Load(fileName, true);

        /// The golden file `fileName` of Goldens/Combat; `pinned`: made on main at Main (a golden of its own pin, as
        /// zones.json, names its sources' commits itself).
        public static GDict Load(string fileName, bool pinned)
        {
            if (loaded.TryGetValue(fileName, out GDict done))
                return done;
            string path = Find(Directory.GetCurrentDirectory(), fileName) ?? Find(TestContext.CurrentContext.TestDirectory, fileName);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Combat/" + fileName + " above " + Directory.GetCurrentDirectory());
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, fileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            var golden = Obj(data);
            if (pinned)
                Assert.That(golden["main"], Is.EqualTo(Main), fileName + " was made on main at " + Main);
            loaded[fileName] = golden;
            return golden;
        }

        /// A section of the golden (an object).
        public static GDict Section(string name) => Obj(Load()[name]);

        static string Find(string start, string fileName)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Combat", fileName);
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
