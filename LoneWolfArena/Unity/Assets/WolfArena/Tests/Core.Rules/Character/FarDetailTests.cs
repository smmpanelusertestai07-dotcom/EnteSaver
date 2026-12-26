// Looks lane, tests only: how simple a far fighter's mesh may be (FarDetail), against Goldens/Chars/detail.json, which
// Goldens/Chars/make_detail.gd writes with the Godot game: its lod_bias_for, and the triangles its renderer drew of a
// body by the distance, the window's width, the field of view and the bias. Then what Godot has not: no level changes
// back and forth at a border.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class FarDetailTests
    {
        const string Pin = "c75d998";
        static GDict golden;

        static GDict Golden()
        {
            if (golden != null)
                return golden;
            string path = Find(Directory.GetCurrentDirectory()) ?? Find(TestContext.CurrentContext.TestDirectory);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Chars/detail.json above " + Directory.GetCurrentDirectory());
            golden = (GDict)GodotJson.ParseString(File.ReadAllText(path, Encoding.UTF8));
            Assert.That(golden["pin"], Is.EqualTo(Pin), "detail.json was made at the pin");
            return golden;
        }

        static string Find(string start)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Chars", "detail.json");
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        static double[] Numbers(object list) => ((List<object>)list).Select(o => GV.Float(o)).ToArray();

        /// A body's triangles and its levels' edge lengths and triangles.
        static (int full, float[] edges, int[] triangles) Body(string name)
        {
            var surface = (GDict)((List<object>)((GDict)Golden()["meshes"])[name])[0];
            var levels = ((List<object>)surface["levels"]).Select(Numbers).ToList();
            return ((int)GV.Int(surface["triangles"]), levels.Select(l => (float)l[0]).ToArray(), levels.Select(l => (int)l[1]).ToArray());
        }

        [Test, Category("Golden")]
        public void TheBiasIsLodBiasFor()
        {
            var bias = (GDict)Golden()["bias"];
            Assert.That((double)FarDetail.FAR_LOD_BIAS, Is.EqualTo(GV.Float(bias["far"])).Within(1e-6));
            double[] bot = Numbers(bias["bot"]);
            for (int g = 0; g < bot.Length; g++)
            {
                Assert.That((double)FarDetail.Bias(true, g), Is.EqualTo(bot[g]).Within(1e-6), "another fighter's body at graphics " + g);
                Assert.That(FarDetail.Bias(false, g), Is.EqualTo(1f), "another fighter's outfit without a body at graphics " + g);
            }
            // (the player's own and a model that is no fighter's: 1 at every level, which here draw the full mesh at once)
            Assert.That(Numbers(bias["player"]).Concat(Numbers(bias["nobody"])), Is.All.EqualTo(1.0));
        }

        [Test, Category("Golden")]
        public void ABodyHasTheTrianglesTheRendererDrewAtEveryDistance()
        {
            var drawn = (GDict)Golden()["drawn"];
            (int full, float[] edges, int[] triangles) = Body((string)drawn["mesh"]);
            double[] box = Numbers(drawn["box"]), distances = Numbers(drawn["distances"]);
            int compared = 0;
            foreach (GDict run in (List<object>)drawn["runs"])
            {
                double[] want = Numbers(run["triangles"]);
                int width = (int)GV.Int(run["width"]);
                double at1 = FarDetail.WidthAtOne(GV.Float(run["fov"]), width / GV.Float(run["height"]));
                for (int i = 0; i < distances.Length; i++)
                {
                    float allowed = FarDetail.Allowed(Math.Max(0.0, distances[i] - box[5] / 2), at1, width, (float)GV.Float(run["bias"]));
                    int level = FarDetail.Level(edges, allowed);
                    Assert.That(level == 0 ? full : triangles[level - 1], Is.EqualTo((int)want[i]),
                        distances[i] + " m, " + width + " px, " + run["fov"] + " degrees, bias " + run["bias"]);
                    compared++;
                }
            }
            Assert.That(compared, Is.EqualTo(112));
        }

        [Test, Category("Golden")]
        public void AStandingFighterHasTheGamesTrianglesByItsBox()
        {
            var fighter = (GDict)Golden()["fighter"];
            (int full, float[] edges, int[] triangles) = Body("Char_hero_75");
            double[] distances = Numbers(((GDict)Golden()["drawn"])["distances"]);
            int width = (int)GV.Int(fighter["width"]), compared = 0;
            double at1 = FarDetail.WidthAtOne(GV.Float(fighter["fov"]), width / GV.Float(fighter["height"]));
            foreach (GDict run in (List<object>)fighter["runs"])
            {
                if ((string)run["outfit"] != "wolf")
                    continue;
                double[] want = Numbers(run["triangles"]);
                for (int i = 0; i < distances.Length; i++)
                {
                    // (the golden's camera stands behind it: a fighter looks along Godot's -z)
                    double d = FarDetail.Distance(0.0, GV.Float(fighter["eye"]), -distances[i]);
                    int level = FarDetail.Level(edges, FarDetail.Allowed(d, at1, width, FarDetail.Bias(true, (int)GV.Int(run["graphics"]))));
                    Assert.That(level == 0 ? full : triangles[level - 1], Is.EqualTo((int)want[i]), distances[i] + " m, graphics " + run["graphics"]);
                    compared++;
                }
            }
            Assert.That(compared, Is.EqualTo(28));
        }

        [Test, Category("Golden")]
        public void TheBoxReachesAsFarAsTheGamesFromEveryDirection()
        {
            var fighter = (GDict)Golden()["fighter"];
            const double Away = 8.0;
            foreach (string hands in new[] { "none", "gun" })
            {
                double[] reach = Numbers(((GDict)fighter["reach"])[hands]);
                Assert.That(reach, Has.Length.EqualTo(8));
                for (int k = 0; k < 8; k++)
                {
                    // the fighter turned by an eighth of a turn each, the camera on Godot's +z
                    double turn = Math.PI * 2.0 * k / 8.0;
                    double d = FarDetail.Distance(-Math.Sin(turn) * Away, GV.Float(fighter["eye"]), -Math.Cos(turn) * Away);
                    Assert.That(Away - d, Is.EqualTo(reach[k]).Within(0.01), hands + ", turned by " + k + " eighths");
                }
                double top = GV.Float(((GDict)fighter["top"])[hands]);
                Assert.That(Away - FarDetail.Distance(0.0, Away, 0.0), Is.EqualTo(top).Within(0.01), hands + ", from above");
            }
        }

        [Test]
        public void TheDistanceIsToTheFightersBoxAndNoneInsideIt()
        {
            Assert.That(FarDetail.Distance(0.0, 1.0, 0.0), Is.Zero, "the eye in the fighter");
            Assert.That(FarDetail.Distance(FarDetail.RIGHT, FarDetail.HEIGHT, -FarDetail.BACK), Is.Zero);
            Assert.That(FarDetail.Distance(3.0 + FarDetail.RIGHT, 1.0, -4.0 - FarDetail.BACK), Is.EqualTo(5.0).Within(1e-6));
            Assert.That(FarDetail.Distance(-3.0 - FarDetail.LEFT, 1.0, 4.0 + FarDetail.FRONT), Is.EqualTo(5.0).Within(1e-6));
            Assert.That(FarDetail.Distance(0.0, -2.0, 0.0), Is.EqualTo(2.0).Within(1e-6), "from below");
            Assert.That(FarDetail.Level(new[] { 0.01f }, FarDetail.Allowed(0.0, 2.0, 1280, 0.4f)), Is.Zero, "at no distance the full mesh");
        }

        [Test]
        public void ALevelTakenIsKeptUntilTheFighterIsATenthNearer()
        {
            float[] edges = { 0.01f, 0.02f, 0.04f };
            // going away: at the border itself, as Godot
            Assert.That(FarDetail.Next(edges, 0.0099f, 0), Is.EqualTo(0));
            Assert.That(FarDetail.Next(edges, 0.01f, 0), Is.EqualTo(1));
            Assert.That(FarDetail.Next(edges, 0.05f, 0), Is.EqualTo(3), "a jump away takes the level at once");
            // coming back: kept until a tenth inside the border
            Assert.That(FarDetail.Next(edges, 0.0095f, 1), Is.EqualTo(1));
            Assert.That(FarDetail.Next(edges, 0.0089f, 1), Is.EqualTo(0));
            Assert.That(FarDetail.Next(edges, 0.0375f, 3), Is.EqualTo(3));
            Assert.That(FarDetail.Next(edges, 0.0355f, 3), Is.EqualTo(2));
            Assert.That(FarDetail.Next(edges, 0.0001f, 3), Is.EqualTo(0), "a jump near takes the full mesh at once");
            // a fighter swaying 4 % round a border changes once
            int level = 0, changes = 0;
            for (int i = 0; i < 600; i++)
            {
                int next = FarDetail.Next(edges, 0.02f * (1f + 0.04f * (float)Math.Sin(i * 0.7)), level);
                if (next != level)
                    changes++;
                level = next;
            }
            Assert.That(changes, Is.LessThanOrEqualTo(2), "it went to level 1, then to level 2, and stayed");
            Assert.That(level, Is.EqualTo(2));
        }

        [Test]
        public void OnLowAFarFightersPointsFollowTwoBones()
        {
            double wide = FarDetail.WidthAtOne(60.0, 1600.0 / 720.0), scope = FarDetail.WidthAtOne(8.0, 1600.0 / 720.0);
            // a phone of 1600 by 720: from about ten metres on
            double border = FarDetail.TWO_BONES_OFF * FarDetail.FAR_LOD_BIAS * 1600.0 / wide;
            Assert.That(border, Is.InRange(9.0, 11.0), "metres");
            Assert.That(FarDetail.TwoBones(border * 0.99, wide, 1600, 0, false), Is.False);
            Assert.That(FarDetail.TwoBones(border * 1.01, wide, 1600, 0, false), Is.True);
            Assert.That(FarDetail.TwoBones(0.0, wide, 1600, 0, false), Is.False, "the eye in the fighter's box");
            // all four again a tenth nearer: nobody flickers at the border
            Assert.That(FarDetail.TwoBones(border * 0.92, wide, 1600, 0, true), Is.True);
            Assert.That(FarDetail.TwoBones(border * 0.88, wide, 1600, 0, true), Is.False);
            Assert.That(FarDetail.TwoBones(border * 1.5, scope, 1600, 0, true), Is.False, "a scope brings the fighter near");
            foreach (int graphics in new[] { 1, 2, 3 })
                Assert.That(FarDetail.TwoBones(500.0, wide, 1600, graphics, true), Is.False, "never from MEDIUM on");
        }

        [Test]
        public void TheOutfitsStepsGrowAndEveryOneTakesALevelAPieceHas()
        {
            float[] steps = FarDetail.OutfitSteps;
            for (int i = 1; i < steps.Length; i++)
                Assert.That(steps[i], Is.GreaterThan(steps[i - 1] * 1.4f));
            // a piece shows its coarsest level that is no further off than the step
            float[] edges = { 0.0034f, 0.0084f, 0.0141f, 0.0251f };
            Assert.That(steps.Select(s => FarDetail.Level(edges, s)), Is.EqualTo(new[] { 1, 2, 3, 4 }));
        }

        [Test]
        public void ItAllocatesNothing()
        {
            float[] edges = { 0.01f, 0.02f, 0.04f };
            int level = 0;
            Allocations.AssertNone("a fighter's detail", () =>
            {
                double d = FarDetail.Distance(1.0, 1.2, 9.0);
                level = FarDetail.Next(edges, FarDetail.Allowed(d, FarDetail.WidthAtOne(60.0, 2.0), 1280, FarDetail.Bias(true, 1)), level);
            });
        }
    }
}
