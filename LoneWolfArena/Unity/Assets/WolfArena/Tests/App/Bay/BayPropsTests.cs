// The finished things and plants of the big map as they are drawn: whole forms at hand, far forms and cards behind them, never two of
// one thing, nothing solid unseen or seen and not solid, no work and no memory while one stands still.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;

namespace WolfArena.App.Tests
{
    public class BayPropsTests
    {
        GameObject root;
        BayMap map;
        BayProps props;
        Material land;

        [SetUp]
        public void Up()
        {
            root = new GameObject("Things test");
            map = new BayMap(Resources.Load<TextAsset>("Art/map/bay/bay").bytes);
            land = new Material(Resources.Load<Shader>("BayWorld"));
            for (int i = 0; i < BayProps.LIGHT.Length; i++)
                land.SetVector(BayProps.LIGHT[i], new Vector4(0.1f * i + 0.21f, 0.3f, 0.4f, 0f));
            props = BayProps.Load(map);
            Assert.IsNotNull(props, "the list of the things does not fit the map: run LoneWolfArena/tools/map/bay/props/place.py again");
            props.Build(root.transform, land);
        }

        [TearDown]
        public void Down()
        {
            props?.Dispose();
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(land);
        }

        MeshRenderer[] Drawn(string kind) => root.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.name.StartsWith(kind)).ToArray();

        // the stand in the middle of the most things: the busiest spot of the map
        Vector3 Busy()
        {
            BayStand[] all = props.Stands.All;
            var things = Enumerable.Range(0, all.Length).Where(i => !props.List.Things[all[i].Thing].Plant && props.IsHere(i)).Select(i => all[i]).ToArray();
            BayStand best = things.OrderByDescending(s => things.Count(t => (t.X - s.X) * (t.X - s.X) + (t.Z - s.Z) * (t.Z - s.Z) < 200f)).First();
            return new Vector3(best.X + 1f, best.Y + 1.7f, -best.Z + 1f);
        }

        [Test]
        public void ThingsStandInTheLightOfTheLand()
        {
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                for (int i = 0; i < BayProps.LIGHT.Length; i++)
                    Assert.AreEqual(0.1f * i + 0.21f, r.sharedMaterial.GetVector(BayProps.LIGHT[i]).x, 1e-4f, r.name + " " + BayProps.LIGHT[i]);
        }

        [Test]
        public void OnlyTheNearestThingsAreDrawnOneByOneAndTheLowestLevelHasTheirLightForm()
        {
            Vector3 at = Busy();
            for (int level = 0; level < 4; level++)
            {
                props.ApplyQuality(level);
                props.Near(at);
                MeshRenderer[] hand = Drawn("At hand");
                Assert.That(hand.Length, Is.InRange(1, BayProps.STOCK));
                foreach (MeshRenderer r in hand)
                {
                    Vector3 d = r.transform.localPosition - at;
                    Assert.Less(new Vector2(d.x, d.z).magnitude, BayProps.HAND[level] * 4f + .1f, r.name);
                    Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
                    BayThing t = props.List.Things.First(q => "Bay " + q.Name == m.name);
                    Assert.AreEqual((level == 0 ? t.Far : t.Near).Corners, m.vertexCount, t.Name);
                }
                if (level == 0)
                {
                    Assert.IsEmpty(Drawn("Plant"), "the lowest level has no whole palms");
                    Assert.IsEmpty(Drawn("ThingFar"), "nor things that are drawn and not seen");
                }
            }
            props.Near(at + new Vector3(900f, 0f, 0f));
            Assert.IsEmpty(Drawn("At hand"), "far away nothing is at hand");
        }

        [Test]
        public void SmallPlantsEndWhereTheLevelSaysAndTheLowestAtFortyMetres()
        {
            Assert.LessOrEqual(BayProps.SMALL[0], 40f);
            props.ApplyQuality(0);
            Assert.IsNotEmpty(root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("Stone")), "stones are drawn with the grass");
            foreach (BayPlace p in map.Places)
            {
                var at = new Vector3(p.X, 9f, -p.Z);
                props.Near(at);
                foreach (MeshRenderer r in Drawn("Grass").Concat(Drawn("Stone")))
                    Assert.Less(Mathf.Sqrt(r.bounds.SqrDistance(new Vector3(at.x, r.bounds.center.y, at.z))), BayProps.SMALL[0] + 45f, p.Name);
            }
        }

        [Test]
        public void EachFormBeginsWhereTheOneBeforeItEnds()
        {
            Vector3 at = Busy();
            for (int level = 0; level < 4; level++)
            {
                props.ApplyQuality(level);
                props.Near(at);
                Vector4 Range(string kind) => root.GetComponentsInChildren<MeshRenderer>(true).First(r => r.name.StartsWith(kind)).sharedMaterial.GetVector("_Range");
                Vector4 far = Range("ThingFar"), card = Range("Wide"), plant = Range("Plant"), landmark = Range("Landmark");
                Assert.AreEqual(BayProps.SMALL[level], Range("Stone").z, "a stone ends where the grass ends");
                Assert.AreEqual(BayProps.SMALL[level], Range("Grass").z);
                Assert.That(far.x, Is.InRange(1f, BayProps.HAND[level]), "far forms begin where those at hand end");
                Assert.AreEqual(level == 0 ? 0f : far.x, landmark.x);
                Assert.AreEqual(far.z, card.x, "cards begin where the far forms end");
                Assert.AreEqual(plant.z, card.y, "far palms begin where the whole ones end");
                Assert.Greater(card.z, 1000f);
                Assert.Greater(landmark.z, 1000f, "a landmark is seen from everywhere");
                Vector4 eye = Shader.GetGlobalVector("_BayEye");
                Assert.AreEqual(at.x, eye.x);
                Assert.AreEqual(at.z, eye.y);
            }
        }

        [Test]
        public void AThingThatNeedsABodyIsOnlyDrawnWhereTheMapHoldsIt()
        {
            var bodies = map.Shapes.Where(s => BayStands.IsBody(s)).ToArray();
            BayStand[] all = props.Stands.All;
            int need = 0, there = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if ((all[i].Flags & BayStand.BODY) == 0)
                {
                    Assert.IsTrue(props.IsHere(i));
                    continue;
                }
                need++;
                there += props.IsHere(i) ? 1 : 0;
                foreach (BayThingBox b in props.List.Things[all[i].Thing].Boxes)
                {
                    var m = BayStands.Middle(all[i], b);
                    bool held = bodies.Any(q => Mathf.Abs(q.Cx - m.x) < .02f && Mathf.Abs(q.Cy - m.y) < .02f && Mathf.Abs(q.Cz - m.z) < .02f);
                    if (props.IsHere(i))
                        Assert.IsTrue(held, props.List.Things[all[i].Thing].Name);
                }
            }
            Assert.Greater(need, 100);
            Assert.That(there, bodies.Length == 0 ? Is.EqualTo(0) : Is.EqualTo(need), "all or none: run place.py after make_bay.py");
        }

        [Test]
        public void LookingRoundCostsNoMemory()
        {
            props.ApplyQuality(3);
            Vector3 at = Busy();
            for (int i = 0; i < 40; i++)
                props.Near(at + new Vector3(i * 2f - 40f, 0f, i % 7));
            Assert.That(() =>
            {
                for (int i = 0; i < 40; i++)
                    props.Near(at + new Vector3(i * 2f - 40f, 0f, i % 7));
            }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }

#if UNITY_EDITOR
        // a form of the shader that does not compile for Android would leave the things out on the phone, and only the build of the app would say so
        [Test]
        public void TheShaderCompilesForThePhoneInEveryForm()
        {
            var shader = Resources.Load<Shader>("Art/map/bay/props/BayProps");
            Assert.IsNotNull(shader);
            string Said(UnityEditor.ShaderMessage[] said) => string.Join("; ", said.Select(m => m.message + " (" + m.file + ":" + m.line + ")"));
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(shader), Said(UnityEditor.ShaderUtil.GetShaderMessages(shader)));
            UnityEditor.ShaderData.Subshader sub = UnityEditor.ShaderUtil.GetShaderData(shader).GetSubshader(0);
            Assert.AreEqual(1, sub.PassCount, "one picture and the haze: no second pass for a cheap phone");
            foreach (string[] form in new[] { new string[0], new[] { "_WORLD_LOW" }, new[] { "_LEAVES" }, new[] { "_LEAVES", "_WORLD_LOW" } })
                foreach (var api in new[] { UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan, UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x })
                    foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                    {
                        UnityEditor.ShaderData.VariantCompileInfo made = sub.GetPass(0).CompileVariant(stage, form, api, UnityEditor.BuildTarget.Android);
                        Assert.IsTrue(made.Success, stage + " for " + api + " with [" + string.Join(" ", form) + "]: " + Said(made.Messages));
                    }
        }
#endif

        [Test]
        public void TheWholeListIsLightEnoughForACheapPhone()
        {
            props.ApplyQuality(3);
            var seen = new HashSet<Mesh>();
            long bytes = 0, corners = 0;
            foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && seen.Add(f.sharedMesh))
                {
                    corners += f.sharedMesh.vertexCount;
                    bytes += f.sharedMesh.vertexCount * 20L + f.sharedMesh.GetIndexCount(0) * (f.sharedMesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? 2L : 4L);
                }
            Debug.Log("bay things: " + seen.Count + " meshes, " + corners + " corners, " + bytes / 1024 + " KB");
            Assert.Less(bytes, 14L * 1024 * 1024);
        }
    }
}
