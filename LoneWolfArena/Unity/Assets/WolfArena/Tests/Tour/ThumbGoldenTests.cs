// The qa lane (STEP 3): the thumb model's port (ThumbCore, ThumbPress, GodotVariant) and AIM LAB's seeds and order
// (AimLabRules) beside Godot 4.7.2's own numbers: Goldens/Tour/thumb.json, made by Goldens/Tour/make_tour.gd from
// tests/thumb.gd as it is (pin 0f78631) on the stand-in player FakeThumb copies. Each section's rows say what Godot
// did and what came of it (the golden's "about" says how): the plans make() makes and their fingerprints, the
// gestures, the strokes, head_drag(), whole presses played tick by tick (every call to the player, to the bit),
// turn_to(), hash() of the lab's seed arrays, a cell's shuffled order and var_to_str's float spelling. A golden suite:
// it reads Goldens/ (outside Assets: never imported or shipped), found by walking up from the current folder (Unity:
// the project folder; dotnet: the bin folder). Engine-free: dotnet runs it (Dotnet/WolfArena.Tour.Tests), Unity too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    [Category("Golden")]
    public class ThumbGoldenTests
    {
        static GDict golden;

        static GDict Golden()
        {
            if (golden != null)
                return golden;
            string path = Find(Path.Combine("Goldens", "Tour", "thumb.json"));
            Assert.That(path, Is.Not.Null, "Goldens/Tour/thumb.json not found above " + Directory.GetCurrentDirectory());
            object data = GodotJson.ParseString(File.ReadAllText(path));
            Assert.That(data, Is.InstanceOf<GDict>(), "thumb.json is not a JSON object");
            golden = (GDict)data;
            return golden;
        }

        /// <summary>The first `relative` file above the current folder (or the test assembly's).</summary>
        static string Find(string relative)
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                for (DirectoryInfo dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    string candidate = Path.Combine(dir.FullName, relative);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }
            return null;
        }

        static List<object> Rows(string section)
        {
            object rows = Golden().Get(section, null);
            Assert.That(rows, Is.InstanceOf<List<object>>(), "thumb.json has no " + section);
            var list = (List<object>)rows;
            Assert.That(list, Is.Not.Empty, section + " is empty");
            return list;
        }

        static List<object> L(object v) => (List<object>)v;
        static string S(object v) => (string)v;
        static long I(object v) => (long)(double)v;
        static bool B(object v) => (bool)v;
        static double F(object v) => FakeThumb.FromBits((string)v);
        static long Int64(object v) => long.Parse((string)v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        static double Vh() => F(Golden()["vh"]);

        static FakeThumb Thumb(long seed, long gun)
        {
            List<object> g = L(L(Golden()["guns"])[(int)gun]);
            return new FakeThumb(new Pcg32((ulong)seed), Vh()).WithGun(B(g[0]), (double)g[1], S(g[2]), B(g[3]));
        }

        static void SetCamera(FakeThumb thumb, object xf)
        {
            List<object> rows = L(xf);
            GVec3 V(int i) => new GVec3((float)F(L(rows[i])[0]), (float)F(L(rows[i])[1]), (float)F(L(rows[i])[2]));
            thumb.Origin = V(0);
            thumb.BasisX = V(1);
            thumb.BasisY = V(2);
            thumb.BasisZ = V(3);
        }

        static string StateText(Pcg32 rng) => ((long)rng.State).ToString(CultureInfo.InvariantCulture);

        static List<string> Strings(object v)
        {
            var output = new List<string>();
            foreach (object item in L(v))
                output.Add(S(item));
            return output;
        }

        // ------------------------------------------------------------------ the file

        [Test]
        public void TheGoldenIsGodotsAndItsPinIsTheGamesFiles()
        {
            GDict g = Golden();
            Assert.That(S(g["godot"]), Does.StartWith("4.7.2"));
            Assert.That(S(g["pin"]), Is.EqualTo("0f78631"));
            Assert.That(Vh(), Is.EqualTo(1280.0), "Godot's headless canvas is 1280 x 1280 (a square window, canvas_items, expand)");
            Assert.That(I(g["step_ticks"]), Is.GreaterThan(0));
            Assert.That(L(g["guns"]).Count, Is.EqualTo(4));
        }

        // ------------------------------------------------------------------ tests/thumb.gd

        [Test]
        public void PlansAreGodotsToTheBit()
        {
            int n = 0;
            foreach (object r in Rows("plans"))
            {
                List<object> row = L(r);
                long gun = I(row[0]);
                string family = S(row[1]);
                long seed = I(row[2]);
                FakeThumb thumb = Thumb(seed, gun);
                ThumbPress plan = thumb.Make(family);
                string where = "gun " + gun + " " + family + " seed " + seed;
                Assert.That(plan.Text(), Is.EqualTo(S(row[3])), where + ": var_to_str(plan)");
                Assert.That(plan.Hash(), Is.EqualTo(Int64(row[4])), where + ": var_to_str(plan).hash()");
                Assert.That(StateText(thumb.Rng), Is.EqualTo(S(row[5])), where + ": the numbers drawn");
                n++;
            }
            Assert.That(n, Is.EqualTo(4 * (ThumbCore.FAMILIES.Count + ThumbCore.KILL_FAMILIES.Count) * 5));
        }

        [Test]
        public void GesturesAreGodots()
        {
            var names = new List<string>();
            foreach (object r in Rows("gestures"))
            {
                List<object> row = L(r);
                names.Add(S(row[0]));
                Assert.That(ThumbCore.GesturePress(S(row[0])).Text(), Is.EqualTo(S(row[1])), S(row[0]));
            }
            Assert.That(names, Is.EqualTo(ThumbCore.GESTURES), "GESTURES in Godot's order");
        }

        [Test]
        public void StrokesAreGodotsToTheBit()
        {
            foreach (object r in Rows("strokes"))
            {
                List<object> row = L(r);
                string kind = S(row[0]);
                long seed = I(row[1]);
                FakeThumb thumb = Thumb(seed, 0);
                double size = F(row[2]);
                double slant = F(row[3]);
                long ticks = I(row[4]);
                List<GVec2> moves = kind == "stroke" ? thumb.Stroke(size, slant, ticks) : thumb.SloppyStroke(size, slant, ticks);
                string where = kind + " seed " + seed + " size " + size.ToString("R", CultureInfo.InvariantCulture) + " ticks " + ticks;
                List<object> want = L(row[5]);
                Assert.That(moves.Count, Is.EqualTo(want.Count), where + ": moves");
                for (int i = 0; i < want.Count; i++)
                {
                    Assert.That(FakeThumb.Bits(moves[i].x), Is.EqualTo(S(L(want[i])[0])), where + ": move " + i + " x");
                    Assert.That(FakeThumb.Bits(moves[i].y), Is.EqualTo(S(L(want[i])[1])), where + ": move " + i + " y");
                }
                Assert.That(StateText(thumb.Rng), Is.EqualTo(S(row[6])), where + ": the numbers drawn");
            }
        }

        [Test]
        public void HeadDragIsGodotsToTheBit()
        {
            FakeThumb thumb = Thumb(1, 0);
            foreach (object r in Rows("head_drag"))
            {
                List<object> row = L(r);
                thumb.Assist = B(row[0]);
                thumb.Strength = F(row[1]);
                thumb.DegPerPxValue = F(row[2]);
                thumb.Sens = I(row[3]);
                thumb.TargetPos = new GVec3(0f, (float)F(row[4]), -12f);
                string where = "assist " + thumb.Assist + " k " + thumb.Strength.ToString("R", CultureInfo.InvariantCulture) +
                               " dpp " + thumb.DegPerPxValue.ToString("R", CultureInfo.InvariantCulture) + " sens " + thumb.Sens +
                               " dy " + F(row[4]).ToString("R", CultureInfo.InvariantCulture);
                Assert.That(FakeThumb.Bits(thumb.HeadDrag()), Is.EqualTo(S(row[5])), where);
            }
        }

        [Test]
        public void PressesPlayAsGodotsTickByTick()
        {
            long stepTicks = I(Golden()["step_ticks"]);
            foreach (object r in Rows("steps"))
            {
                List<object> row = L(r);
                long gun = I(row[0]);
                string family = S(row[1]);
                long seed = I(row[2]);
                FakeThumb thumb = Thumb(seed, gun);
                thumb.Assist = B(row[3]);
                thumb.DegPerPxValue = F(row[4]);
                SetCamera(thumb, row[5]);
                ThumbPress plan = thumb.Make(family);
                thumb.Start(plan);
                long steps = 0;
                for (long t = 0; t < stepTicks; t++)
                {
                    thumb.TargetPos = new GVec3((float)(Math.Sin(t * 0.13) * 1.5), 0f, -12f);
                    steps++;
                    if (!thumb.Step())
                        break;
                }
                string where = "gun " + gun + " " + family + " seed " + seed;
                Assert.That(steps, Is.EqualTo(I(row[6])), where + ": steps played");
                Assert.That(thumb.Calls, Is.EqualTo(Strings(row[7])), where + ": the calls to the player");
                Assert.That(plan.Text(), Is.EqualTo(S(row[8])), where + ": the plan after (a flick sized as it starts)");
                Assert.That(thumb.Tick, Is.EqualTo(I(row[9])), where + ": tick");
                Assert.That(StateText(thumb.Rng), Is.EqualTo(S(row[10])), where + ": the numbers drawn");
            }
        }

        [Test]
        public void TurnsAreGodotsToTheBit()
        {
            foreach (object r in Rows("turns"))
            {
                List<object> row = L(r);
                long seed = I(row[0]);
                FakeThumb thumb = Thumb(seed, 0);
                SetCamera(thumb, row[1]);
                List<object> pt = L(row[2]);
                var point = new GVec3((float)F(pt[0]), (float)F(pt[1]), (float)F(pt[2]));
                double maxRate = F(row[3]);
                long delay = I(row[4]);
                List<object> left = L(row[5]);
                thumb.Reset();
                for (int i = 0; i < left.Count; i++)
                    Assert.That(FakeThumb.Bits(thumb.TurnTo(point, maxRate, delay)), Is.EqualTo(S(left[i])), "turn " + seed + " tick " + i);
                thumb.Stop();
                Assert.That(thumb.Calls, Is.EqualTo(Strings(row[6])), "turn " + seed + ": the calls to the player");
                Assert.That(StateText(thumb.Rng), Is.EqualTo(S(row[7])), "turn " + seed + ": the numbers drawn");
            }
        }

        // ------------------------------------------------------------------ tests/aim_lab.gd

        [Test]
        public void SeedArraysHashAsGodots()
        {
            int cells = 0;
            foreach (object r in Rows("seeds"))
            {
                List<object> row = L(r);
                List<object> a = L(row[0]);
                long want = Int64(row[1]);
                long got;
                if (a.Count == 5)
                {
                    got = AimLabRules.CellSeed(Int64(a[0]), S(a[1]), S(a[2]), S(a[3]), S(a[4]));
                    cells++;
                }
                else if (a.Count == 2)
                    got = AimLabRules.PressSeed(Int64(a[0]), Int64(a[1]));
                else
                {
                    long cell = Int64(a[0]);
                    long n = Int64(a[1]);
                    switch (S(a[2]))
                    {
                        case "strafe":
                            got = AimLabRules.StrafeSeed(cell, n);
                            break;
                        case "run":
                            got = AimLabRules.RunSeed(cell, n);
                            break;
                        case "spread":
                            got = AimLabRules.SpreadSeed(cell, n);
                            break;
                        default:
                            Assert.Fail("an unknown seed array " + S(a[2]));
                            return;
                    }
                }
                Assert.That(got, Is.EqualTo(want), GodotJson.Stringify(a));
            }
            Assert.That(cells, Is.GreaterThan(0));
        }

        [Test]
        public void ACellsPressesAreShuffledAsGodots()
        {
            foreach (object r in Rows("orders"))
            {
                List<object> row = L(r);
                long cellSeed = Int64(row[0]);
                var rng = new Pcg32((ulong)cellSeed);
                List<string> order = AimLabRules.Order(rng, B(row[1]), I(row[2]));
                Assert.That(order, Is.EqualTo(Strings(row[3])), "cell seed " + cellSeed + " gestures " + B(row[1]) + " reps " + I(row[2]));
            }
        }

        // ------------------------------------------------------------------ var_to_str

        [Test]
        public void FloatsAndVectorsAreSpelledAsGodots()
        {
            foreach (object r in Rows("texts"))
            {
                List<object> row = L(r);
                List<object> value = L(row[0]);
                string want = S(row[1]);
                if (S(value[0]) == "f")
                    Assert.That(GodotVariant.VarToStr(F(value[1])), Is.EqualTo(want), "float " + S(value[1]));
                else
                    Assert.That(GodotVariant.VarToStr(new GVec2((float)F(value[1]), (float)F(value[2]))), Is.EqualTo(want),
                        "Vector2 " + S(value[1]) + " " + S(value[2]));
            }
        }
    }
}
