// What is left out of a man at the lens (Thinning): how many of his pixels are drawn how near, what of him lies on the
// crosshair's line, that nothing of it happens within one picture, and that the shader draws the very same numbers.
// And a man at the lens as he is drawn (CharacterModel.Thin.cs, Shaders/Resources/Thinned.shader): his own clothes, his gun, the gun on
// his back and the kit in his hand with pixels left out, in one pass and with every number and picture of their own materials; whole
// again with those very materials; and the shader's light is his own shader's. (The picture itself: no test's Editor draws one.)
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class ThinningTests
    {
        [Test]
        public void HeIsWholeFromAStepAwayAndNeverFewerThanAThirdOfHimIsDrawn()
        {
            Assert.That(Thinning.LEAST, Is.EqualTo(0.35f));
            Assert.That(Thinning.At(2f).On, Is.False, "2 m away: his own materials");
            Assert.That(Thinning.At(2f).Share(2f), Is.EqualTo(1f));
            Assert.That(Thinning.At(Thinning.FROM_M).Share(Thinning.FROM_M), Is.EqualTo(1f).Within(1e-4f));
            float last = 1f;
            for (float m = 1.19f; m > Thinning.CLOTH_M; m -= 0.01f)
            {
                Thinning t = Thinning.At(m);
                Assert.That(t.On, Is.True);
                Assert.That(t.Share(m), Is.InRange(Thinning.LEAST - 1e-4f, last + 1e-4f), "the nearer the fewer, at " + m);
                last = t.Share(m);
                Assert.That(t.Share(m + 0.6f), Is.EqualTo(Mathf.Min(1f, 1f - 0.65f * (Thinning.FROM_M - m - 0.6f) / 0.6f)).Within(1e-3f),
                    "his legs, further away than his shoulders, go by their own distance");
            }
            Assert.That(last, Is.EqualTo(Thinning.LEAST).Within(1e-4f));
            Assert.That(Thinning.At(0.5f).Share(1.3f), Is.EqualTo(1f), "the lens at his neck: his boots are whole");
        }

        [Test]
        public void ClothThatWouldFillThePictureIsGone()
        {
            Assert.That(Thinning.CLOTH_M, Is.LessThan(0.45f), "only that near");
            Thinning t = Thinning.At(0.02f);
            Assert.That(t.Share(0.02f), Is.EqualTo(0f).Within(1e-4f), "at the lens: nothing of it");
            Assert.That(t.Share(0.18f), Is.InRange(0.1f, 0.25f));
            Assert.That(t.Share(Thinning.CLOTH_M), Is.EqualTo(Thinning.LEAST).Within(1e-4f));
            Assert.That(t.Share(0.9f), Is.GreaterThan(0.6f), "his hands and his gun are seen before him");
        }

        [Test]
        public void WhatLiesOnTheCrosshairsLineIsThinnedHoweverFarHeIsAndTheRestOfHimWhole()
        {
            Thinning t = Thinning.At(3.1f, true);
            Assert.That(t.On, Is.True);
            Assert.That(t.Share(3.1f, 0f), Is.EqualTo(Thinning.LEAST).Within(1e-4f));
            Assert.That(t.Share(3.1f, Thinning.LINE_M), Is.EqualTo(Thinning.LEAST).Within(1e-4f), "0.1 m beside it");
            Assert.That(t.Share(3.1f, 0.15f), Is.InRange(0.6f, 0.75f), "soft at the edge");
            Assert.That(t.Share(3.1f, Thinning.LINE_END_M), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(t.Share(3.1f, 0.6f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(Thinning.At(0.6f, true).Share(0.6f, 0f), Is.EqualTo(Thinning.LEAST).Within(1e-4f), "near and on it: no fewer");
        }

        [Test]
        public void NothingOfItHappensWithinOnePicture([Values(30, 60, 90)] int pictures, [Values(0.6f, 0.2f)] float at)
        {
            float dt = 1f / pictures;
            var t = new Thinning();
            t.Step(3.2f, false, dt);
            Assert.That(t.On, Is.False, "the first picture: whole at once");
            float last = 1f, took = 0f;
            for (int i = 0; i < 40; i++)
            {
                t.Step(at, false, dt);
                float share = t.Share(at);
                Assert.That(last - share, Is.InRange(-1e-4f, 0.2f), "in, picture " + i);
                if (share > Thinning.LEAST + 1e-3f)
                    took += dt;
                last = share;
            }
            Assert.That(took, Is.InRange(0.08f, 0.25f), "in after a tenth of a second or two");
            // out in the open again, 3 m from him with the next picture: what was thin comes back as softly
            for (int i = 0; i < 40; i++)
            {
                t.Step(3f, false, dt);
                float share = t.Share(3f);
                Assert.That(share - last, Is.InRange(-1e-4f, 0.2f), "out, picture " + i);
                last = share;
            }
            Assert.That(last, Is.EqualTo(1f));
            Assert.That(t.On, Is.False, "his own materials again");
            // on and off the crosshair's line
            last = 1f;
            for (int i = 0; i < 60; i++)
            {
                t.Step(3f, i < 30, dt);
                Assert.That(Mathf.Abs(t.Share(3f, 0f) - last), Is.LessThan(0.2f), "the line, picture " + i);
                last = t.Share(3f, 0f);
                if (i == 29)
                    Assert.That(last, Is.EqualTo(Thinning.LEAST).Within(1e-4f));
            }
            Assert.That(last, Is.EqualTo(1f));
        }

        [Test]
        public void AtNoDistanceDoesHeTremble()
        {
            // a man who breathes with the lens at the worst places: a hand's breadth to and fro changes a hand's breadth's share
            const float dt = 1f / 60f;
            foreach (float at in new[] { Thinning.NONE_M, Thinning.CLOTH_M, Thinning.FULL_M, 0.9f, Thinning.FROM_M, Thinning.REST_M })
            {
                var t = Thinning.At(at);
                float last = t.Share(at);
                for (int i = 0; i < 120; i++)
                {
                    float m = at + 0.01f * Mathf.Sin(i * 0.9f);
                    t.Step(m, false, dt);
                    Assert.That(Mathf.Abs(t.Share(m) - last), Is.LessThan(0.03f), "at " + at + ", picture " + i);
                    last = t.Share(m);
                }
            }
        }

        [Test]
        public void AnotherViewIsAsItShouldBeAtOnceAndTheScopesEndIsSoft()
        {
            const float dt = 1f / 60f;
            var t = new Thinning();
            t.Step(3.2f, false, dt);
            t.Step(0.7f, false, dt, true);
            Assert.That(t.Share(0.7f), Is.EqualTo(Thinning.At(0.7f).Share(0.7f)).Within(1e-4f), "a cut: nothing eases into it");
            // the scope closes: the lens swings out of his head; he comes in from nothing, never a picture full of him
            t.Step(Thinning.HIDDEN_M, false, dt, true);
            float last = 0f, lastGun = 0f;
            for (int i = 1; i <= 27; i++)
            {
                float m = 0.3f + 2.9f * (1f - Mathf.Exp(-12f * i * dt));
                t.Step(m, false, dt);
                Assert.That(t.Share(m) - last, Is.InRange(-0.05f, 0.2f), "he, picture " + i);
                Assert.That(t.Share(m + 0.4f) - lastGun, Is.InRange(-0.05f, 0.2f), "his gun before him, picture " + i);
                last = t.Share(m);
                lastGun = t.Share(m + 0.4f);
            }
            Assert.That(last, Is.EqualTo(1f).Within(1e-4f), "whole again before half a second is over");
        }

        [Test]
        public void TheShaderCountsThem()
        {
            string text = File.ReadAllText("Assets/WolfArena/Shaders/Resources/Thinned.shader");
            string most = (1f - Thinning.LEAST).ToString("0.##", CultureInfo.InvariantCulture), least = Thinning.LEAST.ToString("0.##", CultureInfo.InvariantCulture);
            StringAssert.Contains("half near = half(1.0) - saturate(metres * _ThinNear.x + _ThinNear.y);", text);
            StringAssert.Contains("half on = saturate(_ThinLine.y - length(fromLine) * _ThinLine.z);", text);
            StringAssert.Contains("half gone = half(1.0) - saturate(metres * _ThinNear.z + _ThinNear.w);", text);
            StringAssert.Contains("return half(1.0) - max(near * half(" + most + "), on * _ThinLine.x) - gone * half(" + least + ");", text);
        }
    }

    public class ThinnedTests
    {
        const string SHADERS = "Assets/WolfArena/Shaders/Resources/";

        GameObject parent;
        readonly List<CharacterModel> models = new List<CharacterModel>();

        [SetUp]
        public void MakeTheParent()
        {
            parent = new GameObject("ThinnedTests");
        }

        [TearDown]
        public void RemoveAll()
        {
            foreach (CharacterModel m in models)
                if (m != null)
                    m.ReleaseGraph();
            models.Clear();
            Object.DestroyImmediate(parent);
        }

        CharacterModel Make(string bundle, string gun = "weapon_ar")
        {
            CharacterModel m = CharacterModel.Create(parent.transform, bundle);
            Assert.That(m, Is.Not.Null);
            models.Add(m);
            m.EquipWeapon(gun);
            m.SetOutline(false);
            return m;
        }

        // every renderer of him but the body
        static List<Renderer> Things(CharacterModel m)
        {
            var all = new List<Renderer>(m.GetComponentsInChildren<Renderer>(true));
            all.Remove(m.BodyRenderer);
            return all;
        }

        static readonly Thinning WHOLE = Thinning.At(3f), NEAR = Thinning.At(0.7f);

        static void AreThinned(Material[] drawn, Material[] own, string what)
        {
            Assert.That(drawn, Has.Length.EqualTo(own.Length), what + ": one pass for each surface, as whole");
            Shader thinned = Resources.Load<Shader>(CharacterModel.ThinShader);
            for (int i = 0; i < own.Length; i++)
            {
                Material t = drawn[i], o = own[i];
                Assert.That(t.shader, Is.SameAs(thinned), what + " " + i);
                Assert.That(t.renderQueue, Is.InRange((int)RenderQueue.AlphaTest, (int)RenderQueue.GeometryLast), what + ": among the solid things");
                Assert.That(t.GetShaderPassEnabled("ShadowCaster"), Is.True, what + ": his shadow stays");
                Assert.That(t.GetVector("_ThinNear"), Is.EqualTo(NEAR.Near), what);
                Assert.That(t.GetVector("_ThinLine"), Is.EqualTo(NEAR.Line), what);
                // everything its own material says that this shader knows
                int said = 0;
                for (int p = 0; p < o.shader.GetPropertyCount(); p++)
                {
                    string name = o.shader.GetPropertyName(p);
                    if (!t.HasProperty(name))
                        continue;
                    said++;
                    switch (o.shader.GetPropertyType(p))
                    {
                        case ShaderPropertyType.Texture:
                            Assert.That(t.GetTexture(name), Is.SameAs(o.GetTexture(name)), what + " " + name);
                            break;
                        case ShaderPropertyType.Vector:
                        case ShaderPropertyType.Color:
                            Assert.That(t.GetVector(name), Is.EqualTo(o.GetVector(name)), what + " " + name);
                            break;
                        default:
                            Assert.That(t.GetFloat(name), Is.EqualTo(o.GetFloat(name)), what + " " + name);
                            break;
                    }
                }
                Assert.That(said, Is.GreaterThan(8), what + ": his colours, his pictures, his roughness");
                Assert.That(t.IsKeywordEnabled("_ALPHATEST_ON"), Is.EqualTo(o.IsKeywordEnabled("_ALPHATEST_ON")), what + ": a cut-out stays one");
            }
        }

        [Test]
        public void HeAndHisGunKeepTheirOwnColours([Values("default", "wolf", "neon")] string bundle, [Values(false, true)] bool glows)
        {
            CharacterModel m = Make(bundle);
            m.SetGlow(glows);
            SkinnedMeshRenderer body = m.BodyRenderer;
            Mesh mesh = body.sharedMesh;
            Material[] own = body.sharedMaterials;
            var things = Things(m);
            Assert.That(things, Is.Not.Empty, "his gun");
            var their = things.ConvertAll(r => r.sharedMaterials);
            m.SetThinned(WHOLE);
            Assert.That(m.IsThinned, Is.False);
            Assert.That(body.sharedMaterials, Is.EqualTo(own), "whole: nothing changes");

            m.SetThinned(NEAR);
            Assert.That(m.IsThinned, Is.True);
            Assert.That(body.sharedMesh, Is.SameAs(mesh), "the same mesh on the same bones");
            AreThinned(body.sharedMaterials, own, bundle);
            for (int i = 0; i < things.Count; i++)
                AreThinned(things[i].sharedMaterials, their[i], things[i].name);

            m.SetThinned(WHOLE);
            Assert.That(m.IsThinned, Is.False);
            Assert.That(body.sharedMaterials, Is.EqualTo(own));
            for (int i = 0; i < things.Count; i++)
                Assert.That(things[i].sharedMaterials, Is.EqualTo(their[i]), things[i].name + ": its own again");
        }

        [Test]
        public void AnotherGunOutfitOrSideTakenMeanwhileIsThinnedToo()
        {
            CharacterModel m = Make("default");
            m.SetThinned(NEAR);
            m.EquipWeapon("weapon_sg");
            m.ApplyBundle("neon");
            Assert.That(m.BodyRenderer.sharedMaterial.shader.name, Is.EqualTo("WolfArena/Character"), "dressed anew: whole");
            Material[] own = m.BodyRenderer.sharedMaterials;
            m.SetThinned(NEAR);
            AreThinned(m.BodyRenderer.sharedMaterials, own, "the next picture");
            List<Renderer> things = Things(m).FindAll(r => r.gameObject.activeInHierarchy);
            Assert.That(things, Is.Not.Empty);
            foreach (Renderer r in things)
                Assert.That(r.sharedMaterial.shader.name, Is.EqualTo("WolfArena/Thinned"), r.name);
            m.SetThinned(WHOLE);
            Assert.That(m.BodyRenderer.sharedMaterials, Is.EqualTo(own));
            foreach (Renderer r in things)
                Assert.That(r.sharedMaterial.shader.name, Is.Not.EqualTo("WolfArena/Thinned"), r.name + ": its own");
        }

        [Test]
        public void TheKitInHisHandIsThinnedToo()
        {
            CharacterModel m = Make("default");
            m.PlayHeal(true);
            Renderer kit = Things(m).Find(r => r.sharedMaterials.Length > 1);
            Assert.That(kit, Is.Not.Null, "the kit is in his hand");
            Material[] own = kit.sharedMaterials;
            m.SetThinned(NEAR);
            AreThinned(kit.sharedMaterials, own, "each of its surfaces, once");
        }

        [Test]
        public void AnEnemysLineStaysWhenHeIsThinned()
        {
            CharacterModel m = Make("default");
            m.SetOutline(true);
            m.KeepLine();
            Material[] own = m.BodyRenderer.sharedMaterials;
            Assert.That(own[own.Length - 1], Is.SameAs(CharacterModel.OutlineMaterial()), "the line is on");
            m.SetThinned(NEAR);
            Material[] drawn = m.BodyRenderer.sharedMaterials;
            Assert.That(drawn, Has.Length.EqualTo(own.Length));
            Assert.That(drawn[own.Length - 1], Is.SameAs(CharacterModel.OutlineMaterial()));
            Assert.That(drawn[0].GetFloat("_StencilPass"), Is.EqualTo((float)StencilOp.Replace), "his silhouette keeps the line outside it");
        }

        [Test]
        public void WhatWasMadeForHimGoesWithHim()
        {
            CharacterModel m = Make("neon");
            m.SetThinned(NEAR);
            Material body = m.BodyRenderer.sharedMaterial, gun = Things(m).Find(r => r.gameObject.activeInHierarchy).sharedMaterial;
            m.ReleaseGraph();
            Assert.That(body == null && gun == null, Is.True);
            models.Remove(m);
        }

        [Test]
        public void OnceMadeAPictureOfHimAllocatesNothing()
        {
            CharacterModel m = Make("default");
            Thinning t = Thinning.At(3f);
            for (int i = 0; i < 4; i++)
                m.SetThinned(i % 2 == 0 ? NEAR : WHOLE);
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 60; i++)
                {
                    t.Step(i % 30 < 15 ? 0.6f : 3f, i % 20 < 10, 1f / 60f);
                    m.SetThinned(t);
                }
            }, "whole and thinned by turns");
        }

        // ------------------------------------------------------------------ the shader

        static string Source(string shader) => File.ReadAllText(SHADERS + shader + ".shader");

        // the body of `head`'s braces
        static string Block(string source, string head)
        {
            int at = source.IndexOf(head, System.StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), head);
            int from = source.IndexOf('{', at), depth = 0;
            for (int i = from; i < source.Length; i++)
                if (source[i] == '{')
                    depth++;
                else if (source[i] == '}' && --depth == 0)
                    return source.Substring(from + 1, i - from - 1);
            throw new AssertionException("no end of " + head);
        }

        // the lines of code that a short program of a match compiles; what a level or a cut-out switches stays with its question
        static List<string> ShortLines(string block)
        {
            var lines = new List<string>();
            var on = new Stack<(bool Here, bool Asked)>();
            foreach (string raw in block.Split('\n'))
            {
                string l = Regex.Replace(Regex.Replace(raw, @"//.*", ""), @"\s+", " ").Trim();
                if (l.StartsWith("#if", System.StringComparison.Ordinal))
                {
                    bool? known = l == "#if defined(WORLD_SHORT)" ? true
                        : l == "#if defined(_WORLD_STAGE)" || l == "#if !defined(_WORLD_STAGE) && !defined(WORLD_SHORT)" ? false : (bool?)null;
                    on.Push((known ?? true, !known.HasValue));
                    if (known.HasValue)
                        continue;
                }
                else if (l == "#else" && !on.Peek().Asked)
                {
                    on.Push((!on.Pop().Here, false));
                    continue;
                }
                else if (l == "#endif")
                {
                    bool asked = on.Peek().Asked, all = on.All(o => o.Here);
                    on.Pop();
                    if (asked && all)
                        lines.Add(l);
                    continue;
                }
                if (l.Length > 0 && on.All(o => o.Here))
                    lines.Add(l);
            }
            return lines;
        }

        [Test]
        public void HisLightIsHisOwnShaders()
        {
            string whole = Source("Character"), thinned = Source("Thinned");
            foreach (string part in new[] { "Varyings Vert(Attributes input)", "half CharacterEdge(", "half4 Frag(", "half4 CharacterAlbedoSrgb(",
                "float3 CharacterGrow(", "Varyings ShadowVert(", "half4 ShadowFrag(" })
            {
                List<string> own = ShortLines(Block(whole, part));
                // what only this shader has: the pixels left out, a gun's lamps, and the question before the relief
                List<string> his = ShortLines(Block(thinned, part)).FindAll(l => !l.StartsWith("clip(Share(", System.StringComparison.Ordinal)
                    && l != "output.fromLine = (half2)position.positionVS.xy;" && l != "baseLight += _Emission.rgb;");
                own.RemoveAll(l => l == "UNITY_BRANCH");
                his.RemoveAll(l => l == "UNITY_BRANCH");
                Assert.That(his, Is.EqualTo(own), part + ") of Thinned.shader is Character.shader's in a level's short program: take over what changed there");
            }
        }

        [Test]
        public void HisShadowIsWholeAndHeIsDrawnOnce()
        {
            var shader = Resources.Load<Shader>(CharacterModel.ThinShader);
            Assert.That(shader, Is.Not.Null);
            ShaderData.Subshader sub = ShaderUtil.GetShaderData(shader).GetSubshader(0);
            Assert.That(Enumerable.Range(0, sub.PassCount).Select(i => sub.GetPass(i).Name), Is.EqualTo(new[] { "ForwardLit", "ShadowCaster" }));
            string text = Source("Thinned");
            Assert.That(Regex.Matches(text, @"clip\(Share\(").Count, Is.EqualTo(1), "only his picture is thinned");
            Assert.That(Block(text, "Name \"ForwardLit\""), Is.Not.Null);
            Assert.That(text, Does.Not.Contain("Blend "), "nothing is seen through anything else of him");
        }

        [Test]
        public void ItCompilesForThePhoneOnEveryLevel()
        {
            var shader = Resources.Load<Shader>(CharacterModel.ThinShader);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
            ShaderData.Pass pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
            foreach (string level in WorldShort.KEYWORDS)
                foreach (string[] more in new[] { new string[0], new[] { "_MAIN_LIGHT_SHADOWS_CASCADE" }, new[] { "_ALPHATEST_ON" } })
                    foreach (ShaderCompilerPlatform api in new[] { ShaderCompilerPlatform.Vulkan, ShaderCompilerPlatform.GLES3x })
                        foreach (ShaderType stage in new[] { ShaderType.Vertex, ShaderType.Fragment })
                        {
                            string[] keywords = more.Append(level).ToArray();
                            ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, keywords, api, BuildTarget.Android);
                            Assert.That(info.Success, Is.True, string.Join(" ", keywords) + " " + stage + " " + api + ": "
                                + string.Join(" ", info.Messages.Select(x => x.message)));
                        }
        }
    }
}
