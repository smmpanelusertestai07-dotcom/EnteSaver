// Data lane, tests only (STEP 1f): what the ported Godot test functions share (RunTestsSettingsTests,
// RunTestsProfileTests, MenusUnitTests): Autoload, the Game and Guard autoloads as tests/run_tests.gd runs with them,
// and Gd, GDScript's literals, == and typeof in C#.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    /// The Game and Guard autoloads as tests/run_tests.gd runs with them: game.gd's _ready has read the test run's
    /// own user folder, a new one (a new install's settings and profile), and the tests that save set
    /// Game.autotest = "unit", so nothing they save reaches user://. Here the folder is an in-memory store (Files),
    /// empty at the start, that takes what GameState saves; no test reads it back unless it says so. Guard has the
    /// test key (Goldens/Save/manifest.json's id and "dev"); the clock stands at 1780000000.5. settings: load the
    /// settings too, as _ready does (their sanitizer needs GMath: Runtime.Need); a test of the profile alone leaves
    /// them empty, or gives them DEFAULT_SETTINGS (Gd.SetDefaults).
    internal sealed class Autoload
    {
        public readonly MemoryFiles Files = new MemoryFiles();
        public readonly FakeClock Clock = ProfileTests.Clock();
        public readonly Guard Guard = ProfileTests.TestGuard(null);
        public readonly GameState Game;

        public Autoload(bool settings = false)
        {
            Game = new GameState(Files, Clock, Guard, null);
            if (settings)
                Game.LoadSettings();
            Game.LoadProfile();
        }

        /// run_tests.gd _as_saved(p): a profile as profile.json holds it: signed, then through JSON (numbers come back
        /// as floats).
        public GDict AsSaved(GDict p) => (GDict)GodotJson.ParseString(GodotJson.Stringify(Guard.SignDict(p), "\t"));
    }

    /// GDScript's literals, == and typeof in C#, for the ported Godot test functions.
    internal static class Gd
    {
        /// A dictionary literal, its keys in order (ints are long, floats double, as GDict holds Godot's).
        public static GDict Dict(params object[] keysAndValues) => ProfileTests.Dict(keysAndValues);

        /// An array literal.
        public static List<object> List(params object[] items) => new List<object>(items);

        /// a == b as Godot compares them (GV.Equal: dictionaries and arrays deep, int and float in them apart).
        public static bool Eq(object a, object b) => GV.Equal(a, b);

        /// v == want and typeof(v) == TYPE_INT.
        public static bool Int(object v, long want) => v is long l && l == want;

        /// v == want and typeof(v) == TYPE_STRING.
        public static bool Text(object v, string want) => v is string s && string.Equals(s, want, StringComparison.Ordinal);

        /// v == want and typeof(v) == TYPE_BOOL.
        public static bool Bool(object v, bool want) => v is bool b && b == want;

        /// An int equal to want, as a constraint (NUnit's own EqualTo takes 2, 2L and 2.0 alike; Godot's typeof does
        /// not).
        public static IResolveConstraint IsInt(long want) => Is.TypeOf<long>().And.EqualTo(want);

        public static GDict D(object v) => (GDict)v;

        public static List<object> A(object v) => (List<object>)v;

        /// {"matches": m, "wins": w, "kills": k}: a mode's numbers in the profile.
        public static GDict Counts(long matches, long wins, long kills) => Dict("matches", matches, "wins", wins, "kills", kills);

        /// profile.modes[m].
        public static GDict ModeOf(GDict profile, string m) => (GDict)((GDict)profile["modes"])[m];

        /// seed.sha256_text().left(32): a player id as the Godot tests make one.
        public static string Id(string seed) => ProfileTests.Id(seed);

        /// "%d" % n.
        public static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

        /// str(v), for a check's words.
        public static string Str(object v) => GV.Str(v);

        /// Game.settings = Game.DEFAULT_SETTINGS.duplicate(true). GameState keeps its settings dictionary (Settings has
        /// no setter), so it is emptied and filled with DEFAULT_SETTINGS in its order: the same keys, values and order.
        public static void SetDefaults(GameState game)
        {
            GDict s = game.Settings;
            s.Clear();
            foreach (KeyValuePair<string, object> e in GameState.DEFAULT_SETTINGS)
                s[e.Key] = e.Value;
        }

        /// JSON.parse_string(JSON.stringify(d)): a dictionary as a file gives it back (every number a float).
        public static GDict ThroughJson(GDict d) => (GDict)GodotJson.ParseString(GodotJson.Stringify(d));
    }
}
