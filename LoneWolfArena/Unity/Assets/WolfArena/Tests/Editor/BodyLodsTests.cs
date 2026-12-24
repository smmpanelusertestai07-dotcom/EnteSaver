// Looks lane, EditMode: the fighters' simpler meshes as the import makes them (BodyLods, MeshDetail), against the levels of
// detail Godot's import makes of the same GLBs (Goldens/Chars/detail.json, by make_detail.gd), and that importing them
// again gives the same ones. Two GLB importers never give the last bit alike (Godot stores its positions in 16 bits and
// lays the rest pose under them), so a level may differ a little: TRIANGLES and EDGE say how much.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;

namespace WolfArena.EditorTools.Tests
{
    public class BodyLodsTests
    {
        const string Folder = "Assets/WolfArena/Resources/Art/character/";
        /// The Godot game's bodies (detail.json has their levels), then those that only this game has.
        static readonly string[] Godots = { "meshy/hero_75", "meshy/orange", "meshy/purple", "meshy/yellow", "character" }, Ours = { "meshy/jugnu", "meshy/koel", "meshy/garaj", "meshy/cheel" };
        static readonly string[] Glbs = Godots.Concat(Ours).ToArray();

        /// How far a level may be from Godot's: its triangles and its edge length, as a share of Godot's (SHADOW's helmet's
        /// second level has 6 % fewer triangles, every other one is within 3 %).
        const double TRIANGLES = 0.07, EDGE = 0.12;

        static CharacterDetail Load(string glb) => AssetDatabase.LoadAssetAtPath<CharacterDetail>(Folder + glb + BodyLods.Suffix);

        static GDict GoldenMeshes()
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Goldens", "Chars", "detail.json");
            return (GDict)((GDict)GodotJson.ParseString(File.ReadAllText(path, Encoding.UTF8)))["meshes"];
        }

        [Test]
        public void EveryCharacterGlbHasItsLevels()
        {
            // every body's GLB is in its folder (the GLBs beside character.glb are only read for their animations)
            string[] bodies = Directory.GetFiles(Folder + "meshy", "*.glb").Select(p => "meshy/" + Path.GetFileNameWithoutExtension(p)).ToArray();
            Assert.That(bodies.Append("character"), Is.EquivalentTo(Glbs), "a new body needs its _far.detail (BodyLods) and its place here");
            foreach (string glb in Glbs)
            {
                CharacterDetail detail = Load(glb);
                Assert.That(detail, Is.Not.Null, glb + BodyLods.Suffix + " is imported");
                Assert.That(Resources.Load<CharacterDetail>("Art/character/" + glb + "_far"), Is.SameAs(detail), glb + ": found as the game loads it");
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + glb + ".glb");
                foreach (SkinnedMeshRenderer r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    for (int s = 0; s < r.sharedMesh.subMeshCount; s++)
                    {
                        Assert.That(detail.Surfaces.Count(x => x.Mesh == r.name && x.Submesh == s), Is.EqualTo(1), glb + ": " + r.name + " " + s);
                        int full = (int)r.sharedMesh.GetIndexCount(s);
                        float edge = 0f;
                        foreach (CharacterDetail.Level level in detail.Of(r.name, s))
                        {
                            string at = glb + ": " + r.name + " " + s + ", " + level.Indices.Length / 3 + " triangles: ";
                            Assert.That(level.Indices.Length % 3, Is.Zero, at + "whole triangles");
                            Assert.That(level.Indices.Length, Is.InRange(3, full - 3), at + "fewer than the finer one");
                            Assert.That(level.Edge, Is.GreaterThan(edge).And.LessThanOrEqualTo(BodyLods.REACH), at + "further off than the finer one");
                            Assert.That(level.Indices.Max(i => (int)i), Is.LessThan(r.sharedMesh.vertexCount), at + "the mesh's own vertices");
                            full = level.Indices.Length;
                            edge = level.Edge;
                        }
                    }
                }
            }
        }

        [Test, Category("Golden")]
        public void TheLevelsAreTheOnesGodotsImportMakes()
        {
            GDict golden = GoldenMeshes();
            var off = new List<string>();
            int compared = 0;
            foreach (string glb in Godots)
            {
                bool body = glb != "character";
                CharacterDetail detail = Load(glb);
                // what a fighter's mesh can be made of: a body's levels, an outfit's within its last step
                double reach = body ? BodyLods.REACH : FarDetail.OutfitSteps[FarDetail.OutfitSteps.Length - 1];
                foreach (string mesh in detail.Surfaces.Select(x => x.Mesh).Distinct())
                {
                    var surfaces = (List<object>)golden[mesh];
                    for (int s = 0; s < surfaces.Count; s++)
                    {
                        CharacterDetail.Level[] have = detail.Of(mesh, s);
                        int k = 0;
                        foreach (List<object> want in (List<object>)((GDict)surfaces[s])["levels"])
                        {
                            double edge = GV.Float(want[0]), triangles = GV.Float(want[1]);
                            if (edge > reach)
                                break;
                            string at = mesh + " " + s + ", level " + (k + 1) + ": Godot's " + triangles + " at " + edge * 1000 + " mm, ";
                            if (k >= have.Length)
                                off.Add(at + "none here");
                            else if (Math.Abs(have[k].Indices.Length / 3 - triangles) > triangles * TRIANGLES || Math.Abs(have[k].Edge - edge) > edge * EDGE)
                                off.Add(at + "here " + have[k].Indices.Length / 3 + " at " + have[k].Edge * 1000 + " mm");
                            k++;
                            compared++;
                        }
                    }
                }
            }
            TestContext.WriteLine(compared + " levels compared, " + off.Count + " off");
            Assert.That(compared, Is.GreaterThan(80));
            Assert.That(off, Is.Empty, string.Join("\n", off));
        }

        /// A body that only this game has is never dearer than the others, step by step: as many simpler meshes, each with no more
        /// triangles than the dearest of the Godot game's bodies has in that step, and each begins no further off than the last
        /// of theirs does.
        [Test]
        public void OurOwnBodiesAreAsSimpleFarOffAsTheOthers()
        {
            (int triangles, float edge)[][] theirs = Godots.Where(g => g != "character").Select(Steps).ToArray();
            foreach (string glb in Ours)
            {
                (int triangles, float edge)[] has = Steps(glb);
                Assert.That(has, Has.Length.GreaterThanOrEqualTo(theirs.Min(t => t.Length)), glb + ": its steps");
                for (int k = 0; k < has.Length && k < theirs.Min(t => t.Length); k++)
                {
                    int most = theirs.Max(t => t[k].triangles);
                    float last = theirs.Max(t => t[k].edge);
                    string what = glb + ", step " + k + ": " + has[k].triangles + " triangles from " + has[k].edge * 1000f + " mm on, the others at most "
                        + most + " and by " + last * 1000f + " mm";
                    TestContext.WriteLine(what);
                    Assert.That(has[k].triangles, Is.LessThanOrEqualTo(most), what);
                    Assert.That(has[k].edge, Is.LessThanOrEqualTo(last), what);
                }
            }
        }

        // a body's meshes, the whole one first: their triangles, and how far off (m) a mesh may be where each is drawn
        static (int triangles, float edge)[] Steps(string glb)
        {
            SkinnedMeshRenderer r = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + glb + ".glb").GetComponentInChildren<SkinnedMeshRenderer>(true);
            Assert.That(r.sharedMesh.subMeshCount, Is.EqualTo(1), glb + ": one surface");
            var steps = new List<(int, float)> { ((int)r.sharedMesh.GetIndexCount(0) / 3, 0f) };
            foreach (CharacterDetail.Level level in Load(glb).Of(r.name, 0))
                steps.Add((level.Indices.Length / 3, level.Edge));
            return steps.ToArray();
        }

        [Test]
        public void ImportingThemAgainGivesTheSame()
        {
            foreach (string glb in Glbs)
            {
                string path = Folder + glb + BodyLods.Suffix, before = Text(Load(glb));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                Assert.That(Text(Load(glb)) == before, Is.True, path + ": a second import gave other levels");
                Assert.That(before.Length, Is.GreaterThan(1000), path);
            }
        }

        static string Text(CharacterDetail detail)
        {
            var b = new StringBuilder();
            foreach (CharacterDetail.Surface s in detail.Surfaces)
            {
                b.Append(s.Mesh).Append(' ').Append(s.Submesh).Append('\n');
                foreach (CharacterDetail.Level l in s.Levels)
                    b.Append(BitConverter.ToInt32(BitConverter.GetBytes(l.Edge), 0)).Append(':').Append(string.Join(",", l.Indices)).Append('\n');
            }
            return b.ToString();
        }
    }
}
