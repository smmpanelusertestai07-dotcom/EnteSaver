// Looks lane, EditMode: a far fighter's simpler mesh (CharacterModel.Detail.cs): whose model gets one, that it is the full
// mesh with fewer of its own vertices (places, normals, texture places, skin weights, bones, surfaces, the outline's
// hull), and which one is drawn at which distance on LOW and MEDIUM and from HIGH: the triangles the Godot game draws of
// its own bot (Goldens/Chars/detail.json, by make_detail.gd).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.Online;
using WolfArena.Save;
using Is = NUnit.Framework.Is;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class CharacterDetailTests
    {
        const int Width = 1280, Height = 720;

        readonly List<GameObject> made = new List<GameObject>();
        readonly List<CharacterModel> models = new List<CharacterModel>();
        RenderTexture view;
        Camera eye;
        GameState game;

        [SetUp]
        public void MakeTheEye()
        {
            Services.Reset();
            game = new GameState(new EmptyFiles(), null, null, null);
            Services.Register<GameState>(game);
            view = new RenderTexture(Width, Height, 0);
            eye = New("eye").AddComponent<Camera>();
            eye.targetTexture = view;
            eye.fieldOfView = 60f;
            eye.transform.position = new Vector3(0f, 1.2f, -200f);
            CharacterModel.DetailCamera = eye;
        }

        [TearDown]
        public void Remove()
        {
            CharacterModel.DetailCamera = null;
            CharacterModel.DetailEnabled = true;
            foreach (CharacterModel m in models)
                if (m != null)
                    m.ReleaseGraph();
            models.Clear();
            eye.targetTexture = null;
            foreach (GameObject g in made)
                Object.DestroyImmediate(g);
            made.Clear();
            Object.DestroyImmediate(view);
            Services.Reset();
        }

        GameObject New(string name)
        {
            var g = new GameObject(name);
            made.Add(g);
            return g;
        }

        /// The model of another fighter: an online one's place, under the game's own OnlineFighters.
        CharacterModel Another(string bundle)
        {
            GameObject fighters = New("fighters");
            fighters.AddComponent<OnlineFighters>();
            var place = new GameObject("Fighter 2");
            place.transform.SetParent(fighters.transform, false);
            return Made(place.transform, bundle);
        }

        CharacterModel Made(Transform parent, string bundle)
        {
            CharacterModel m = CharacterModel.Create(parent, bundle);
            Assert.That(m, Is.Not.Null);
            models.Add(m);
            return m;
        }

        /// The eye as far behind the fighter (Godot's +z, where the golden's camera stands), and the model's pick.
        int At(CharacterModel m, double away)
        {
            eye.transform.position = m.transform.position + new Vector3(0f, 1.2f, -(float)away);
            m.UpdateDetail();
            return m.Detail;
        }

        static int Drawn(CharacterModel m)
        {
            Mesh mesh = m.BodyRenderer.sharedMesh;
            int n = 0;
            for (int s = 0; s < Math.Max(1, mesh.subMeshCount - 1); s++)    // (an outfit's last is the outline's hull)
                n += (int)mesh.GetIndexCount(s) / 3;
            return n;
        }

        [Test]
        public void OnlyAnotherFightersModelIsSimplified()
        {
            CharacterModel far = Another("wolf");
            Assert.That(far.AnotherFighters(), Is.True, "an online fighter");
            Assert.That(At(far, 40.0), Is.GreaterThan(0));
            Assert.That(far.DetailLevels, Is.GreaterThanOrEqualTo(3));
            // the lobby's, the line-up's, the wardrobe's and the warm-up's models hang on plain objects
            CharacterModel shown = Made(New("stage").transform, "wolf");
            Assert.That(shown.AnotherFighters(), Is.False);
            Assert.That(At(shown, 40.0), Is.Zero, "a model that is no fighter's is never simplified");
            Assert.That(shown.BodyRenderer.sharedMesh, Is.Not.SameAs(far.BodyRenderer.sharedMesh));
            // the player's own
            CharacterModel own = Made(New("player").AddComponent<Player>().transform, "wolf");
            Assert.That(own.AnotherFighters(), Is.False, "the player's own");
            Assert.That(At(own, 40.0), Is.Zero);
            CharacterModel bot = Made(New("bot").AddComponent<Bot>().transform, "wolf");
            Assert.That(bot.AnotherFighters(), Is.True, "a bot's");
            Assert.That(At(bot, 40.0), Is.GreaterThan(0));
            Assert.That(bot.BodyRenderer.sharedMesh, Is.SameAs(far.BodyRenderer.sharedMesh), "made once, shared");
            // the switch
            CharacterModel.DetailEnabled = false;
            Assert.That(At(bot, 40.0), Is.Zero);
            Assert.That(bot.BodyRenderer.sharedMesh, Is.SameAs(shown.BodyRenderer.sharedMesh), "the full mesh again");
        }

        /// The triangles Godot draws of the bot's body at a distance, by the golden's levels (FarDetailTests: as its frames).
        static double Body(GDict golden, GDict fighter, GDict run, double away)
        {
            var surface = (GDict)((List<object>)((GDict)golden["meshes"])["Char_hero_75"])[0];
            double allowed = FarDetail.Allowed(FarDetail.Distance(0.0, 1.2, -away), FarDetail.WidthAtOne(60.0, (double)Width / Height), Width,
                FarDetail.Bias(true, (int)GV.Int(run["graphics"])));
            double n = GV.Float(surface["triangles"]);
            foreach (List<object> level in (List<object>)surface["levels"])
                if (GV.Float(level[0]) <= allowed)
                    n = GV.Float(level[1]);
            return n;
        }

        [Test, Category("Golden")]
        public void ItsTrianglesAreTheGamesByDistance()
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Goldens", "Chars", "detail.json");
            var golden = (GDict)GodotJson.ParseString(File.ReadAllText(path, Encoding.UTF8));
            var fighter = (GDict)golden["fighter"];
            double[] distances = ((List<object>)((GDict)golden["drawn"])["distances"]).Select(o => GV.Float(o)).ToArray();
            var rows = new StringBuilder();
            foreach (GDict run in (List<object>)fighter["runs"])
            {
                string outfit = (string)run["outfit"];
                CharacterModel m = Another(outfit);
                game.Settings["graphics"] = (double)GV.Int(run["graphics"]);
                double[] want = ((List<object>)run["triangles"]).Select(o => GV.Float(o)).ToArray();
                int before = int.MaxValue;
                for (int i = 0; i < distances.Length; i++)
                {
                    At(m, distances[i]);
                    int have = Drawn(m);
                    rows.Append(outfit).Append(" graphics ").Append(run["graphics"]).Append(", ").Append(distances[i]).Append(" m: ").Append(have)
                        .Append(" (Godot ").Append(want[i]).Append(")\n");
                    // (a level here begins up to a tenth nearer or farther than Godot's: BodyLodsTests)
                    if (outfit == "wolf")
                        Assert.That(have, Is.InRange(Body(golden, fighter, run, distances[i] * 1.1) * 0.99, Body(golden, fighter, run, distances[i] / 1.1) * 1.01),
                            "a body at " + distances[i] + " m, graphics " + run["graphics"] + " (Godot " + want[i] + ")");
                    // an outfit's pieces go down one by one there, in four steps all together here: never much simpler
                    // than Godot's, and where fighters fight not much more either
                    else
                    {
                        Assert.That(have, Is.GreaterThan(want[i] * 0.95), "an outfit at " + distances[i] + " m");
                        if (distances[i] >= 8.0 && distances[i] <= 30.0)
                            Assert.That(have, Is.LessThan(want[i] * 1.6), "an outfit at " + distances[i] + " m");
                    }
                    Assert.That(have, Is.LessThanOrEqualTo(before));
                    before = have;
                }
            }
            TestContext.WriteLine(rows.ToString());
        }

        /// Each vertex' bones and their shares (a mesh makes them add up to 1 when they are set: the last bits differ).
        static Dictionary<int, float>[] Weights(Mesh mesh)
        {
            var list = new Dictionary<int, float>[mesh.vertexCount];
            var counts = mesh.GetBonesPerVertex();
            var all = mesh.GetAllBoneWeights();
            for (int i = 0, at = 0; i < list.Length; i++)
            {
                list[i] = new Dictionary<int, float>();
                for (int k = 0; k < counts[i]; k++, at++)
                    list[i][all[at].boneIndex] = all[at].weight;
            }
            return list;
        }

        static bool Same(Dictionary<int, float> a, Dictionary<int, float> b) =>
            a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out float w) && Mathf.Abs(w - x.Value) < 1e-4f);

        [Test]
        public void ASimplerMeshIsTheFullOneWithFewerOfItsVertices()
        {
            foreach (string bundle in CharacterModel.BundleIds)
            {
                CharacterModel m = Another(bundle);
                Mesh full = m.BodyRenderer.sharedMesh;
                var places = new Dictionary<(Vector3, Vector3), List<int>>();
                Vector3[] v = full.vertices, n = full.normals;
                Vector2[] uv = full.uv;
                Dictionary<int, float>[] w = Weights(full);
                for (int i = 0; i < v.Length; i++)
                {
                    if (!places.TryGetValue((v[i], n[i]), out List<int> at))
                        places[(v[i], n[i])] = at = new List<int>();
                    at.Add(i);
                }
                int vertices = full.vertexCount;
                At(m, 40.0);
                for (int level = 1; level <= m.DetailLevels; level++)
                {
                    Mesh far = m.FarMesh(level);
                    string what = bundle + ", level " + level + ": ";
                    Assert.That(far.vertexCount, Is.LessThan(vertices), what + "fewer vertices to skin than the finer one");
                    vertices = far.vertexCount;
                    Assert.That(far.subMeshCount, Is.EqualTo(full.subMeshCount), what + "the same surfaces");
                    Assert.That(far.bindposes, Is.EqualTo(full.bindposes), what + "the same bones");
                    Assert.That(far.bounds, Is.EqualTo(full.bounds), what + "the same box");
                    Vector3[] fv = far.vertices, fn = far.normals;
                    Vector2[] fuv = far.uv;
                    Dictionary<int, float>[] fw = Weights(far);
                    for (int i = 0; i < fv.Length; i++)
                    {
                        bool found = places.TryGetValue((fv[i], fn[i]), out List<int> at) && at.Any(k => uv[k] == fuv[i] && Same(w[k], fw[i]));
                        if (!found)
                            Assert.Fail(what + "vertex " + i + " is not one of the full mesh's");
                    }
                    var used = new bool[far.vertexCount];
                    for (int s = 0; s < far.subMeshCount; s++)
                    {
                        foreach (int i in far.GetIndices(s))
                            used[i] = true;
                        Assert.That(far.GetIndexCount(s), Is.GreaterThan(0).And.LessThanOrEqualTo(full.GetIndexCount(s)), what + "surface " + s + " is there");
                    }
                    Assert.That(used, Has.None.EqualTo(false), what + "no vertex skinned for nothing");
                }
                Assert.That(m.DetailLevels, Is.GreaterThanOrEqualTo(3), bundle);
            }
        }

        [Test]
        public void AFighterSwayingAtABorderKeepsItsMeshAndAScopeBringsTheFullOneBack()
        {
            CharacterModel m = Another("wolf");
            game.Settings["graphics"] = 1.0;
            At(m, 40.0);
            int level = At(m, 8.0), changes = 0, was = level;
            for (int i = 0; i < 400; i++)
            {
                int now = At(m, 8.0 + 0.25 * Math.Sin(i * 0.9));
                if (now != was)
                    changes++;
                was = now;
            }
            Assert.That(changes, Is.LessThanOrEqualTo(1), "no jump in and out at a border");
            Assert.That(At(m, 20.0), Is.GreaterThan(0));
            eye.fieldOfView = 8f;                               // looking through a scope
            Assert.That(At(m, 20.0), Is.Zero, "the full mesh in a scope at 20 m");
            eye.fieldOfView = 60f;
            game.Settings["graphics"] = 2.0;
            int high = At(m, 20.0);
            game.Settings["graphics"] = 0.0;
            Assert.That(At(m, 20.0), Is.GreaterThan(high), "LOW lets a body be simpler than HIGH: at once, in the match");
        }

        [Test]
        public void ANewOutfitStartsInFullAndTheOutlineKeepsItsSurfaces()
        {
            CharacterModel m = Another("wolf");
            game.Settings["graphics"] = 0.0;
            At(m, 18.0);
            Assert.That(m.Detail, Is.GreaterThan(0));
            m.SetOutline(true);
            Assert.That(m.BodyRenderer.sharedMaterials, Has.Length.EqualTo(2), "a body, outlined and simpler: drawn again as its hull");
            m.SetOutline(false);
            m.ApplyBundle("neon");
            Assert.That(m.Detail, Is.Zero, "another outfit: its full mesh");
            Assert.That(At(m, 40.0), Is.EqualTo(FarDetail.OutfitSteps.Length));
            m.SetOutline(true);
            Assert.That(m.Outlined, Is.False, "40 m away: no line");
            At(m, 18.0);
            Assert.That(m.BodyRenderer.sharedMaterials, Has.Length.EqualTo(m.BodyRenderer.sharedMesh.subMeshCount), "an outfit: its last surface is the hull");
            m.SetOutline(false);
            Assert.That(m.BodyRenderer.localBounds.size.x, Is.GreaterThan(2f), "the box round any pose, not the mesh's");
        }

        [Test]
        public void OnLowOnlyAFarFightersPointsFollowTwoBones()
        {
            foreach (string look in new[] { "wolf", "default" })
            {
                game.Settings["graphics"] = 0.0;
                CharacterModel m = Another(look);
                At(m, 3.0);
                Assert.That((m.TwoBones, m.BodyRenderer.quality), Is.EqualTo((false, SkinQuality.Auto)), look + ": near, all four");
                At(m, 30.0);
                Assert.That((m.TwoBones, m.BodyRenderer.quality), Is.EqualTo((true, SkinQuality.Bone2)), look + ": 30 m away");
                eye.fieldOfView = 8f;
                At(m, 30.0);
                Assert.That((m.TwoBones, m.BodyRenderer.quality), Is.EqualTo((false, SkinQuality.Auto)), look + ": in a scope");
                eye.fieldOfView = 60f;
                At(m, 30.0);
                Assert.That(m.TwoBones, Is.True);
                game.Settings["graphics"] = 1.0;
                At(m, 30.0);
                Assert.That((m.TwoBones, m.BodyRenderer.quality), Is.EqualTo((false, SkinQuality.Auto)), look + ": MEDIUM, at once, in the match");
                // one's own man and a page's: never
                game.Settings["graphics"] = 0.0;
                CharacterModel own = Made(New("player").AddComponent<Player>().transform, look), shown = Made(New("stage").transform, look);
                At(own, 30.0);
                At(shown, 30.0);
                Assert.That((own.TwoBones, own.BodyRenderer.quality, shown.TwoBones, shown.BodyRenderer.quality),
                    Is.EqualTo((false, SkinQuality.Auto, false, SkinQuality.Auto)), look + ": one's own man, a page's man");
            }
        }

        /// Another's legs keep their clip from CharacterModel.LEGS_FAR metres on. In a crouch the hips are lower than in the clip
        /// (CharacterWeight.CROUCH_LOW), so his legs are bent to it as far off as he is drawn: his feet stand on the floor.
        [TestCase(10f)]
        [TestCase(45f)]
        public void FarOffTooACrouchingManStandsOnHisFeet(float away)
        {
            CharacterModel m = Another("default");
            At(m, away);
            for (int i = 0; i < 60; i++)
            {
                m.Tick(default, WolfArena.Core.Rules.Motion.Stance.Crouch, true, false, false, 1.0 / 60.0);
                m.Animate(1f / 60f);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
            float floor = m.transform.position.y;
            foreach (string foot in new[] { "foot_l", "foot_r" })
                Assert.That(m.Bone(foot).position.y - floor, Is.GreaterThan(0.068f), foot + ": m its ankle is over the floor");
            Assert.That(m.Bone("pelvis").position.y - floor, Is.LessThan(0.46f), "m his hips are over the floor");
        }

        /// What the player sees from behind all the time: on LOW a man in a crouch is bent as on every other level. With two bones
        /// a point (LOW until test app 13) a long coat had a slot in its back and a shirt holes at the shoulders.
        [TestCaseSource(typeof(CharacterModel), nameof(CharacterModel.BundleIds))]
        public void OnEveryLevelOnesOwnManIsBentTheSame(string look)
        {
            CharacterModel m = Made(New("player").AddComponent<Player>().transform, look);
            for (int i = 0; i < 60; i++)
            {
                m.Tick(default, WolfArena.Core.Rules.Motion.Stance.Crouch, true, false, true, 1.0 / 60.0);
                m.Animate(1f / 60f);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
            int before = QualitySettings.GetQualityLevel();
            var bent = new List<Vector3[]>();
            var baked = new Mesh();
            try
            {
                for (int level = 0; level < QualitySettings.count; level++)
                {
                    QualitySettings.SetQualityLevel(level, false);
                    m.UpdateDetail();
                    m.BodyRenderer.BakeMesh(baked, true);
                    bent.Add(baked.vertices);
                }
            }
            finally
            {
                QualitySettings.SetQualityLevel(before, false);
                Object.DestroyImmediate(baked);
            }
            for (int level = 0; level < bent.Count; level++)
            {
                float most = 0f;
                for (int i = 0; i < bent[level].Length; i++)
                    most = Mathf.Max(most, Vector3.Distance(bent[level][i], bent[1][i]));
                Assert.That(most * 1000f, Is.LessThan(0.01f), look + " on " + QualitySettings.names[level] + ", mm from MEDIUM's");
            }
        }

        [Test]
        public void PickingAMeshAllocatesNothing()
        {
            CharacterModel m = Another("blaze");
            At(m, 40.0);
            At(m, 2.0);
            Vector3 near = m.transform.position + new Vector3(0f, 1.2f, -2f), away = near + new Vector3(0f, 0f, -40f);
            Assert.That(() =>
            {
                for (int i = 0; i < 40; i++)
                {
                    eye.transform.position = i % 2 == 0 ? near : away;
                    m.UpdateDetail();
                }
            }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }
    }
}
