// Chars lane, tests only: Goldens/Chars/tree.json, which Goldens/Chars/make_tree.gd writes with the Godot game's own
// scripts/character_model.gd at the pin (Godot 4.7.2 evaluates the tree it builds from the character's GLBs): each
// run's phases are replayed on the engine-free CharacterAnimTree (its clip lengths the golden's, as the GLBs give
// them), and after every frame every clip's time must be the tree node's current_position and every one-shot's
// active, internal_active, fade_in_remaining and fade_out_remaining Godot's (its fades set its blend).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class CharacterTreeGoldenTests
    {
        const string Pin = "041233d";
        // the golden's times have 10 decimals
        const double Tolerance = 2e-10;

        static readonly string[] ShotNames =
            { "jump_land", "prone_up", "reload", "throw", "pump", "swap", "punch_r", "punch_l", "hit_react" };

        static GDict golden;

        static GDict Golden()
        {
            if (golden != null)
                return golden;
            string path = Find(Directory.GetCurrentDirectory()) ?? Find(TestContext.CurrentContext.TestDirectory);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Chars/tree.json above " + Directory.GetCurrentDirectory());
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, "tree.json: not JSON at line " + GStr.Num(line) + ": " + error);
            golden = (GDict)data;
            Assert.That(golden["pin"], Is.EqualTo(Pin), "tree.json was made at the pin");
            return golden;
        }

        static string Find(string start)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Chars", "tree.json");
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        static List<object> L(object o) => (List<object>)o;
        static double D(object o) => (double)o;

        /// The tree with the golden's clip lengths (and the loop modes checked against the port's).
        static T NewTree(GDict g)
        {
            var tree = new T();
            List<object> lengths = L(g["lengths"]), loops = L(g["loops"]);
            Assert.That(lengths.Count, Is.EqualTo(T.ClipCount), "a length for each clip");
            for (int c = 0; c < T.ClipCount; c++)
            {
                tree.SetClipLength(c, D(lengths[c]));
                Assert.That(tree.Loops(c), Is.EqualTo(D(loops[c]) == 1.0), T.ClipNames[c] + " loops as in Godot");
            }
            return tree;
        }

        static int Shot(string name)
        {
            int i = Array.IndexOf(ShotNames, name);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), "a one-shot of the tree: " + name);
            return i;
        }

        /// A phase's "set": the Godot parameter (its path under parameters/) to the port's field.
        static void Set(T tree, string key, object value)
        {
            switch (key)
            {
                case "loco/blend_position": tree.LocoPosition = Vec(value); return;
                case "crouch/blend_position": tree.CrouchPosition = Vec(value); return;
                case "prone/blend_position": tree.PronePosition = D(value); return;
                case "crouch_blend/blend_amount": tree.CrouchBlend = D(value); return;
                case "prone_blend/blend_amount": tree.ProneBlend = D(value); return;
                case "air_blend/blend_amount": tree.AirBlend = D(value); return;
                case "loco/idle/carry/blend_amount": tree.IdleCarry = D(value); return;
                case "sprint_blend/blend_amount": tree.SprintBlend = D(value); return;
                case "carry_blend/blend_amount": tree.CarryBlend = D(value); return;
                case "carry_swing/blend_amount": tree.CarrySwing = D(value); return;
                case "fists_blend/blend_amount": tree.FistsBlend = D(value); return;
                case "fists_move/blend_amount": tree.FistsMove = D(value); return;
                case "fists_swing/blend_amount": tree.FistsSwing = D(value); return;
                case "heal_blend/blend_amount": tree.HealBlend = D(value); return;
                case "loco_ts/scale": tree.LocoScale = D(value); return;
                case "crouch_ts/scale": tree.CrouchScale = D(value); return;
                case "prone_ts/scale": tree.ProneScale = D(value); return;
                case "sprint_ts/scale": tree.SprintScale = D(value); return;
            }
            if (key.EndsWith("_ts/scale", StringComparison.Ordinal))
            {
                tree.ShotScale[Shot(key.Substring(0, key.Length - "_ts/scale".Length))] = D(value);
                return;
            }
            Assert.Fail("a parameter the port does not have: " + key);
        }

        // Godot's Vector2 holds floats
        static GVec2 Vec(object value) => new GVec2((float)D(L(value)[0]), (float)D(L(value)[1]));

        static IEnumerable<TestCaseData> Runs()
        {
            List<object> runs = L(Golden()["runs"]);
            for (int r = 0; r < runs.Count; r++)
                yield return new TestCaseData(r).SetName("TheTreeIsGodots_Run" + GStr.Num(r));
        }

        [TestCaseSource(nameof(Runs))]
        public void TheTreeIsGodots(int r)
        {
            GDict g = Golden();
            Assert.That(D(g["dt"]), Is.EqualTo(1.0 / 60.0).Within(1e-15), "the golden's frames are 1/60 s");
            var run = (GDict)L(g["runs"])[r];
            List<object> frames = L(run["frames"]);
            Assert.That(L(frames[0]).Count, Is.EqualTo(T.ClipCount + 4 * T.ShotCount), "a frame's row: the times, then "
                + "the shots' active, internal_active, fade_in_remaining and fade_out_remaining");
            T tree = NewTree(g);
            int frame = 0;
            var wrong = new List<string>();
            foreach (object p in L(run["phases"]))
            {
                var phase = (GDict)p;
                if (phase.TryGetValue("set", out object sets))
                    foreach (KeyValuePair<string, object> kv in (GDict)sets)
                        Set(tree, kv.Key, kv.Value);
                if (phase.TryGetValue("fire", out object fire))
                    foreach (object s in L(fire))
                        tree.Fire(Shot((string)s));
                if (phase.TryGetValue("fade_out", out object fade))
                    foreach (object s in L(fade))
                        tree.FadeOut(Shot((string)s));
                if (phase.TryGetValue("jump_seek", out object seek))
                    tree.SeekJump(D(seek));
                int n = (int)D(phase["frames"]);
                for (int k = 0; k < n; k++, frame++)
                {
                    tree.Process(1.0 / 60.0);
                    List<object> row = L(frames[frame]);
                    for (int c = 0; c < T.ClipCount; c++)
                    {
                        double want = D(row[c]);
                        if (Math.Abs(tree.ClipTime(c) - want) > Tolerance && wrong.Count < 12)
                            wrong.Add("frame " + GStr.Num(frame) + " " + T.ClipNames[c] + ": time " + GStr.Num(tree.ClipTime(c))
                                + ", Godot " + GStr.Num(want));
                    }
                    for (int s = 0; s < T.ShotCount; s++)
                    {
                        string at = "frame " + GStr.Num(frame) + " " + ShotNames[s] + "_shot: ";
                        bool active = D(row[T.ClipCount + s]) == 1.0;
                        bool internalActive = D(row[T.ClipCount + T.ShotCount + s]) == 1.0;
                        double fadeIn = D(row[T.ClipCount + 2 * T.ShotCount + s]);
                        double fadeOut = D(row[T.ClipCount + 3 * T.ShotCount + s]);
                        if (tree.ShotActive(s) != active && wrong.Count < 12)
                            wrong.Add(at + "active " + tree.ShotActive(s) + ", Godot " + active);
                        if (tree.ShotInternalActive(s) != internalActive && wrong.Count < 12)
                            wrong.Add(at + "internal_active " + tree.ShotInternalActive(s) + ", Godot " + internalActive);
                        if (Math.Abs(tree.ShotFadeInRemaining(s) - fadeIn) > Tolerance && wrong.Count < 12)
                            wrong.Add(at + "fade_in_remaining " + GStr.Num(tree.ShotFadeInRemaining(s)) + ", Godot " + GStr.Num(fadeIn));
                        if (Math.Abs(tree.ShotFadeOutRemaining(s) - fadeOut) > Tolerance && wrong.Count < 12)
                            wrong.Add(at + "fade_out_remaining " + GStr.Num(tree.ShotFadeOutRemaining(s)) + ", Godot " + GStr.Num(fadeOut));
                    }
                }
            }
            Assert.That(frame, Is.EqualTo(frames.Count), "every frame of the run replayed");
            Assert.IsEmpty(wrong, (string)run["name"] + ":\n" + string.Join("\n", wrong));
        }
    }
}
