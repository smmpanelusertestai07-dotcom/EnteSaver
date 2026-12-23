// The cut-out (a surface that leaves pixels out by its picture's alpha: the painted signs, the brows and lashes) is a shader
// variant of its own (WorldMap.shader, Character.shader: _ALPHATEST_ON; MapMaterials.SetCutOut). A phone's GPU finds out what a
// nearer thing hides before it shades it, but not for a program that may discard a pixel, whether it ever does or not; so the
// boxes, the walls, the floor and a fighter's clothes are drawn with programs that cannot. The programs are read as the phone
// gets them: their GLSL text.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;
using Object = UnityEngine.Object;
using ShaderType = UnityEditor.Rendering.ShaderType;
using ShaderWarmup = WolfArena.Game.World.ShaderWarmup;

namespace WolfArena.Game.Tests.World
{
    public class CutOutTests
    {
        GameObject parent;

        [SetUp]
        public void SetUp() => parent = new GameObject("CutOutTests");

        [TearDown]
        public void TearDown()
        {
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
        }

        /// Every pass of the two shaders: its program can discard a pixel in the cut-out's variant and in no other.
        [Test]
        public void OnlyTheCutOutsProgram_CanDiscard([Values(MapMaterials.MapShader, CharacterModel.SurfaceShader)] string name)
        {
            ShaderData.Subshader sub = ShaderUtil.GetShaderData(MapMaterials.LoadShader(name)).GetSubshader(0);
            Assert.That(sub.PassCount, Is.EqualTo(3), "the colour, the shadow, the depth");
            for (int i = 0; i < sub.PassCount; i++)
            {
                ShaderData.Pass pass = sub.GetPass(i);
                foreach (bool cut in new[] { false, true })
                {
                    // (the vertex stage's code for GLES holds the whole program: MapBuilderTests.WorldShaders_CompileForThePhone)
                    ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Vertex,
                        cut ? new[] { MapMaterials.CUT_OUT } : Array.Empty<string>(), ShaderCompilerPlatform.GLES3x, BuildTarget.Android);
                    string what = name + " " + pass.Name + (cut ? " with" : " without") + " the cut-out";
                    Assert.That(info.Success, Is.True, what);
                    string code = Encoding.UTF8.GetString(info.ShaderData);
                    Assert.That(code, Does.Contain("gl_Position").And.Contain("SV_Target0"), what + ": both stages' code");
                    Assert.That(code.Contains("discard"), Is.EqualTo(cut), what + ": a discard");
                }
            }
        }

        static void Consistent(Material m, string what)
        {
            bool cut = m.IsKeywordEnabled(MapMaterials.CUT_OUT);
            Assert.That(m.GetFloat("_AlphaClip"), Is.EqualTo(cut ? 1f : 0f), what + ": the property and the variant");
            Assert.That(m.renderQueue == (int)RenderQueue.AlphaTest, Is.EqualTo(cut), what + ": drawn after the solid things");
        }

        /// Of everything in the map the painted signs alone are cut out.
        [Test]
        public void TheMap_CutsOutItsSignsAlone()
        {
            var map = new MapBuilder();
            map.Build(parent.transform);
            try
            {
                Shader world = MapMaterials.LoadShader(MapMaterials.MapShader);
                var cut = new SortedSet<string>(StringComparer.Ordinal);
                int all = 0;
                foreach (Material m in map.Root.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Distinct())
                {
                    if (m.shader != world)
                        continue;
                    all++;
                    Consistent(m, m.name);
                    if (m.IsKeywordEnabled(MapMaterials.CUT_OUT))
                        cut.Add(m.name);
                }
                Assert.That(all, Is.GreaterThan(20), "the map's materials");
                Assert.That(cut, Is.EqualTo(new[] { "signs" }));
            }
            finally
            {
                map.Dispose();
            }
        }

        /// A fighter in the character's pieces has cut-out surfaces, his brows and lashes among them, and solid clothes; one in
        /// a body of its own has none.
        [Test]
        public void AFighter_IsCutOutAtTheHairAlone()
        {
            string[] Cut(string bundle)
            {
                Material[] worn = CharacterModel.Create(parent.transform, bundle).BodyRenderer.sharedMaterials;
                foreach (Material m in worn)
                    Consistent(m, bundle + " " + m.name);
                return worn.Where(m => m.IsKeywordEnabled(MapMaterials.CUT_OUT)).Select(m => m.name).ToArray();
            }
            string[] rookie = Cut(ShaderWarmup.WARM_PIECES);
            Assert.That(rookie, Does.Contain("M_Eyebrows").And.Contain("M_Eyelashes"));
            Assert.That(rookie, Has.None.Contain("Skin").And.None.Contain("_default_"), "his skin and clothes are solid");
            Assert.That(Cut("wolf"), Is.Empty, "NIGHT ALPHA's body");
        }
    }
}
