using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// The arena lane's goldens for its PlayMode tests (Goldens/Arena, written by Godot 4.7.2 at the pin with
    /// Goldens/Arena/make_motion.gd), read with the foundation's GodotJson (a number is a double, an object a GDict, an
    /// array a List of object); and make_motion.gd's inputs given to a player through IPlayerControls, as the HUD gives
    /// them. Godot-space values stay Godot's; GodotSpace converts where a Unity place is read or set.
    /// </summary>
    static class ArenaGolden
    {
        public const string Pin = "19eeff1";

        /// <summary>make_motion.gd SETTLE: the idle ticks at a run's start before its inputs.</summary>
        public const int Settle = 10;

        /// <summary>Godot's physics ticks a second (motion_vectors.json physics_ticks_per_second).</summary>
        public const int TicksPerSecond = 60;

        /// <summary>
        /// Whether this runtime keeps float intermediates wider than single precision (2^24 + 1 - 2^24 is 1): the
        /// Editor's Mono does, IL2CPP and .NET do not (Tests/Core.Rules/Motion/FighterMotionTests.cs says what it changes).
        /// </summary>
        public static readonly bool WideFloats = SumOf(16777216f, 1f) != 0f;

        /// <summary>How near Godot's place a tick must leave the body (m): FighterMotionTests' bound.</summary>
        public static readonly double PositionWithin = WideFloats ? 0.002 : 0.001;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static float SumOf(float a, float b) => a + b - a;

        /// <summary>
        /// Goldens/Arena/`fileName`: the folder is found by walking up from the working directory (the project folder
        /// in Unity) to the first folder that has Goldens/ (AGENTS.txt).
        /// </summary>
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
            var golden = (GDict)data;
            Assert.That(golden["pin"], Is.EqualTo(Pin), fileName + " was made at the pin");
            return golden;
        }

        /// <summary>The golden's run named `name` (motion_vectors.json "runs").</summary>
        public static GDict Run(GDict golden, string name)
        {
            foreach (object run in L(golden["runs"]))
            {
                var r = (GDict)run;
                if (string.Equals((string)r["name"], name, StringComparison.Ordinal))
                    return r;
            }
            throw new KeyNotFoundException("no run \"" + name + "\" in motion_vectors.json");
        }

        public static List<object> L(object o) => (List<object>)o;
        public static double D(object o) => (double)o;
        public static float F(object o) => (float)(double)o;

        /// <summary>A Godot [x, y, z] as Godot's own float vector.</summary>
        public static GVec3 G(object o)
        {
            var l = L(o);
            return new GVec3(F(l[0]), F(l[1]), F(l[2]));
        }

        /// <summary>make_motion.gd STAGE: the golden's boxes, on LAYER_WORLD and not turned, as a MotionWorld.</summary>
        public static MotionWorld Stage(GDict golden)
        {
            var world = new MotionWorld();
            foreach (object o in L(golden["stage"]))
            {
                var box = (GDict)o;
                GVec3 size = G(box["size"]);
                world.AddBox(G(box["center"]), new GVec3(size.x * 0.5f, size.y * 0.5f, size.z * 0.5f), 0f);
            }
            return world;
        }

        /// <summary>
        /// make_motion.gd _apply: the run's inputs for `tick` (given just before that physics tick), through the player's
        /// controls as the HUD gives them: the stick, sprint, jump, crouch and prone; "yaw" sets the aim the look drag
        /// turns (AddLook), at once.
        /// </summary>
        public static void Apply(GDict run, int tick, Player player)
        {
            IPlayerControls controls = player;
            foreach (object e in L(run["inputs"]))
            {
                var input = L(e);
                if ((int)D(input[0]) != tick)
                    continue;
                string kind = (string)input[1];
                switch (kind)
                {
                    case "move":
                        controls.MoveDir = new Vector2(F(input[2]), F(input[3]));
                        break;
                    case "sprint":
                        controls.SetSprint(D(input[2]) != 0.0);
                        break;
                    case "jump":
                        controls.DoJump();
                        break;
                    case "crouch":
                        controls.ToggleCrouch();
                        break;
                    case "prone":
                        controls.ToggleProne();
                        break;
                    case "yaw":
                        player.AimYaw = D(input[2]);
                        break;
                    default:
                        throw new ArgumentException("unknown input \"" + kind + "\" in motion_vectors.json");
                }
            }
        }

        /// <summary>The body's place (Godot space) against Godot's row [x, y, z, ...]: the distance in metres.</summary>
        public static double Off(GVec3 at, List<object> row) =>
            Distance(at.x - D(row[0]), at.y - D(row[1]), at.z - D(row[2]));

        public static double Distance(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

        /// <summary>Metres as millimetres for a message ("1.234 mm"; Godot's String.num, whatever the language).</summary>
        public static string Mm(double m) => GStr.Num(m * 1000.0, 3) + " mm";

        /// <summary>A number for a message, to 4 decimals (Godot's String.num).</summary>
        public static string Num(double x) => GStr.Num(x, 4);
    }
}
