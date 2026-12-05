using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The greybox's shader (Scripts/Game/Arena/Resources/ArenaGreybox.shader): it ships (a Resources folder), it has
    /// URP's forward and shadow passes, every pass and keyword set compiles for the phone's graphics APIs (Android:
    /// Vulkan and OpenGL ES 3), and its materials take Godot's colours. A shader that does not compile would draw the
    /// TRAINING GROUND in nothing on the phone, and only the APK build would say so.
    /// </summary>
    public class GreyboxShaderTests
    {
        static readonly string[][] ForwardKeywords =
        {
            new string[0], new[] { "_MAIN_LIGHT_SHADOWS" }, new[] { "_MAIN_LIGHT_SHADOWS_CASCADE" },
        };
        static readonly string[][] ShadowKeywords = { new string[0], new[] { "_CASTING_PUNCTUAL_LIGHT_SHADOW" } };
        static readonly UnityEditor.Rendering.ShaderCompilerPlatform[] PhoneApis =
        {
            UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan, UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x,
        };

        [Test]
        public void TheShaderShipsInResources()
        {
            var shader = Resources.Load<Shader>(Greybox.ShaderResource);
            Assert.That(shader, Is.Not.Null, "Resources/" + Greybox.ShaderResource + ".shader");
            Assert.That(shader.name, Is.EqualTo(Greybox.ShaderName));
            Assert.That(Greybox.Shader, Is.SameAs(shader));
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, Messages(ShaderUtil.GetShaderMessages(shader)));
        }

        [Test]
        public void EveryPassCompilesForThePhone()
        {
            var data = ShaderUtil.GetShaderData(Greybox.Shader);
            Assert.That(data.SubshaderCount, Is.EqualTo(1));
            var subshader = data.GetSubshader(0);
            Assert.That(subshader.PassCount, Is.EqualTo(2));
            int compiled = 0;
            for (int p = 0; p < subshader.PassCount; p++)
            {
                var pass = subshader.GetPass(p);
                // (Unity keeps its built-in light modes upper case, "SHADOWCASTER"; light modes match ignoring case)
                string lightMode = pass.FindTagValue(new ShaderTagId("LightMode")).name;
                string expected = p == 0 ? "UniversalForward" : "ShadowCaster";
                Assert.That(string.Equals(lightMode, expected, System.StringComparison.OrdinalIgnoreCase), Is.True,
                    pass.Name + ": the light mode " + lightMode + ", not " + expected);
                foreach (var keywords in p == 0 ? ForwardKeywords : ShadowKeywords)
                    foreach (var api in PhoneApis)
                        foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                        {
                            var result = pass.CompileVariant(stage, keywords, api, BuildTarget.Android);
                            Assert.That(result.Success, Is.True, pass.Name + " " + stage + " for " + api + " with ["
                                + string.Join(" ", keywords) + "]: " + Messages(result.Messages));
                            compiled++;
                        }
            }
            Assert.That(compiled, Is.EqualTo(20));
        }

        [Test]
        public void AMaterialTakesGodotsColours()
        {
            var colour = new Color(0.74f, 0.74f, 0.75f);
            var emission = new Color(0.36f, 0.37f, 0.39f);
            var lit = Greybox.NewMaterial("lit", colour, true, emission);
            var shaded = Greybox.NewMaterial("shaded", colour, false);
            try
            {
                Assert.That(lit.shader, Is.SameAs(Greybox.Shader));
                Assert.That(lit.GetFloat("_SunLit"), Is.EqualTo(1f));
                Assert.That(shaded.GetFloat("_SunLit"), Is.EqualTo(0f), "the walls keep the sun off");
                var c = lit.GetColor("_BaseColor");
                Assert.That(new Vector3(c.r, c.g, c.b), Is.EqualTo(new Vector3(colour.r, colour.g, colour.b)).Using(CloseVectors));
                var light = lit.GetVector("_Emission");
                Assert.That(light.x, Is.EqualTo(emission.linear.r).Within(1e-5f), "the self-light is linear");
                Assert.That(shaded.GetVector("_Emission"), Is.EqualTo(Vector4.zero));
                Assert.That(lit.GetVector("_AmbientSky"), Is.EqualTo(Greybox.AmbientAbove));
                Assert.That(lit.GetVector("_AmbientGround"), Is.EqualTo(Greybox.AmbientBelow));
                // the sky is brighter than the ground (map_builder.gd's sky colours, ambient energy 0.5)
                Assert.That(Greybox.AmbientAbove.x, Is.GreaterThan(Greybox.AmbientBelow.x));
                Assert.That(Greybox.AmbientAbove.x, Is.EqualTo((new Color(0.78f, 0f, 0f).linear.r + new Color(0.9f, 0f, 0f).linear.r) * 0.25f).Within(1e-6f));
            }
            finally
            {
                Object.DestroyImmediate(lit);
                Object.DestroyImmediate(shaded);
            }
        }

        static readonly System.Collections.Generic.IEqualityComparer<Vector3> CloseVectors =
            new UnityEngine.TestTools.Utils.Vector3EqualityComparer(1e-5f);

        static string Messages(ShaderMessage[] messages)
        {
            if (messages == null || messages.Length == 0)
                return "no messages";
            var sb = new StringBuilder();
            foreach (var m in messages)
                sb.Append(m.severity).Append(' ').Append(m.message).Append(" (").Append(m.file).Append(':')
                    .Append(m.line.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(") ");
            return sb.ToString();
        }
    }
}
