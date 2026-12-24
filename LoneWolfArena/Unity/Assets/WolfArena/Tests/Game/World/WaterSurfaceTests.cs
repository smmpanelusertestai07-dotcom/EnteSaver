// WaterSurface: the flood as a player sees it: what it draws and how little (two draws, nothing allocated in a frame), that
// its line is the rule's circle to the centimetre and the foam lies on it, the rings and the splashes, its colours on LOW and
// on the levels with the glow, and its two shaders, compiled for the phone.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.World;

namespace WolfArena.Game.Tests.World
{
    public class WaterSurfaceTests
    {
        const float DT = 1f / 60f;

        GameObject hall;
        WaterSurface water;

        [SetUp]
        public void SetUp()
        {
            hall = new GameObject("WaterSurfaceTests");
            water = WaterSurface.Build(hall.transform, WaterGround.Of(null, WaterSurface.LEVEL, new Rect(-20f, -15f, 40f, 30f)));
        }

        [TearDown]
        public void TearDown()
        {
            water?.Dispose();
            Object.DestroyImmediate(hall);
        }

        static Mesh Shape(Renderer r) => r.GetComponent<MeshFilter>().sharedMesh;

        static Vector4[] Spots => Shader.GetGlobalVectorArray(WaterSurface.SpotsId);
        static int Rings => Spots.Take(WaterSurface.PEOPLE).Count(s => s.w > 0f);
        static int Splashes => Spots.Skip(WaterSurface.PEOPLE).Count(s => s.w > 0f);

        // ---------------------------------------------------------------- how much it draws

        [Test]
        public void ItIsTwoDrawsThatNoShadowAndNoSmallMapSees()
        {
            Renderer[] all = water.Root.GetComponentsInChildren<Renderer>(true);
            Assert.That(all, Is.EquivalentTo(new Renderer[] { water.Surface, water.Foam }));
            foreach (Renderer r in all)
            {
                Assert.That(r.sharedMaterials.Length, Is.EqualTo(1));
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(r.gameObject.layer, Is.EqualTo(Layers.Actors), "not in the small map's own picture");
                Assert.That(r.enabled, Is.False, "just built");
            }
            Assert.That(water.Surface.sharedMaterial.renderQueue, Is.LessThan((int)RenderQueue.Geometry), "before the ground it hides, solid");
            Assert.That(water.Foam.sharedMaterial.renderQueue, Is.InRange((int)RenderQueue.GeometryLast + 1, (int)RenderQueue.Transparent));
            water.Drawn = true;
            Assert.That(water.Surface.enabled && water.Foam.enabled && water.Drawn, Is.True);
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            float x = 0f;
            void Everybody()
            {
                water.Place(new Vector3(0.1f, 0f, 0f), 6f);
                for (int i = 0; i < WaterSurface.PEOPLE; i++)
                    water.Stand(i, new Vector3(-14f + x, 0f, 9f - i), DT);
                x = x > 3f ? 0f : x + 0.7f;
                water.Frame(DT);
            }
            for (int i = 0; i < 6; i++)
                Everybody();
            Assert.That(Splashes, Is.GreaterThan(3), "all of them splash");
            QuietFrame.AllocatesNothing(Everybody, "a frame with everybody in the water");
        }

        // ---------------------------------------------------------------- where it stands

        [Test]
        public void ItsLineIsTheRulesCircle()
        {
            var middle = new Vector3(3f, 0f, -2f);
            foreach (float radius in new[] { 30f, 11.5f, 4f })
            {
                water.Place(middle, radius);
                for (int i = 0; i < 90; i++)
                {
                    float turn = i * 4f * Mathf.Deg2Rad;
                    var way = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                    Assert.That(water.LevelAt(middle + way * (radius - 0.05f)), Is.Zero, "dry 5 cm inside " + radius);
                    Assert.That(water.LevelAt(middle + way * (radius + 0.05f)), Is.EqualTo(WaterSurface.LEVEL), "wet 5 cm outside " + radius);
                }
                // the picture's: where the shader's vertices put the water and its foam
                Assert.That(water.Surface.sharedMaterial.GetVector(WaterSurface.PlaceId), Is.EqualTo(new Vector4(3f, -2f, radius, 0f)));
                Assert.That(water.Foam.sharedMaterial.GetVector(WaterSurface.PlaceId), Is.EqualTo(new Vector4(3f, -2f, radius, 0f)));
            }
            float round = 1f - Mathf.Cos(Mathf.PI / WaterSurface.PARTS);
            Assert.That(30f * round, Is.LessThan(0.02f), "m that a straight side is off the circle at most");
            Vector3[] at = Shape(water.Surface).vertices;
            Vector2[] uv = Shape(water.Surface).uv;
            for (int i = 0; i < at.Length; i++)
            {
                Assert.That(new Vector2(at[i].x, at[i].z).magnitude, Is.EqualTo(1f).Within(1e-5f), "a way out from the middle");
                Assert.That(at[i].y, Is.EqualTo(Mathf.Min(uv[i].x, WaterSurface.LEVEL)).Within(1e-5f), "it comes out of the floor on the line, and is flat behind its bank");
            }
        }

        [Test]
        public void TheFoamIsThickestOnTheLineAndTheRainFallsInIt()
        {
            Vector3[] at = Shape(water.Foam).vertices;
            var uv = new List<Vector4>();
            Shape(water.Foam).GetUVs(0, uv);
            var edge = new List<(float away, float thick)>();
            var rain = new List<(float high, float thick)>();
            for (int i = 0; i < at.Length; i++)
                if (uv[i].z == 0f)
                    edge.Add((uv[i].x, uv[i].y));
                else if (uv[i].z == 1f)
                {
                    Assert.That(uv[i].x, Is.Zero, "on the circle itself");
                    rain.Add((at[i].y, uv[i].y));
                }
            edge = edge.Distinct().OrderBy(e => e.away).ToList();
            Assert.That(edge.First(), Is.EqualTo((-WaterSurface.FOAM_IN, 0f)), "torn on the dry side");
            Assert.That(edge.Last(), Is.EqualTo((WaterSurface.FOAM_OUT, 0f)), "torn on the water");
            Assert.That(edge.Where(e => e.thick == 1f).Min(e => e.away), Is.LessThan(-0.05f));
            Assert.That(edge.Where(e => e.thick == 1f).Max(e => e.away), Is.GreaterThan(0.05f), "solid over the line itself: the water's straight edge is never seen");
            rain = rain.Distinct().OrderBy(r => r.high).ToList();
            Assert.That(rain.First().high, Is.Zero, "down to the floor");
            Assert.That(rain.Last().thick, Is.Zero, "gone at the top");
            float At(float high)
            {
                int i = rain.FindIndex(r => r.high >= high);
                return Mathf.Lerp(rain[i - 1].thick, rain[i].thick, Mathf.InverseLerp(rain[i - 1].high, rain[i].high, high));
            }
            Assert.That(At(1.6f), Is.InRange(0.1f, 0.2f), "at the eye's height");
            Assert.That(At(4.2f), Is.InRange(0.1f, 0.2f), "at the eye's height on a container");
            Assert.That(At(0.2f), Is.GreaterThan(0.3f), "spray at its foot");
        }

        // ---------------------------------------------------------------- who is in it

        [Test]
        public void ARingLiesRoundWhoStandsInIt()
        {
            water.Place(Vector3.zero, 6f);
            var feet = new Vector3(-14f, 0f, 9f);
            for (int i = 0; i < 3; i++)
            {
                water.Stand(0, feet, DT);
                water.Stand(1, new Vector3(0f, 0f, 5.9f), DT);
                water.Stand(2, new Vector3(-10f, 1.2f, 0f), DT);
                water.Frame(DT);
            }
            Assert.That(Rings, Is.EqualTo(1), "a ring for the one in the water, none inside the circle and none on a box");
            Vector4 ring = Spots[0];
            Assert.That(((Vector3)ring - new Vector3(-14f, WaterSurface.LEVEL, 9f)).magnitude, Is.LessThan(0.02f), "round his feet, on the water");
            Assert.That(ring.w, Is.InRange(0.4f, 0.8f), "a small one");
            water.Gone(0);
            water.Frame(DT);
            Assert.That(Rings, Is.Zero, "gone with him");
            water.Stand(WaterSurface.PEOPLE, feet, DT);
            water.Gone(-1);
            Assert.That(WaterSurface.PEOPLE, Is.GreaterThanOrEqualTo(TeamRules.MAX_FIGHTERS), "room for a whole SQUAD match");
        }

        [Test]
        public void EveryStepInItSplashesAndNoneElsewhere([Values(30, 60, 120)] int fps)
        {
            water.Place(Vector3.zero, 6f);
            float dt = 1f / fps;
            int steps = 0, most = 0;
            for (int i = 0; i < fps * 2; i++)
            {
                steps += water.Stand(0, new Vector3(-18f + 5.5f * dt * i, 0f, 0f), dt) ? 1 : 0;
                water.Frame(dt);
                most = Mathf.Max(most, Splashes);
            }
            Assert.That(steps, Is.InRange(9, 11), "11 m of running");
            Assert.That(most, Is.InRange(1, 4), "none stays");
            for (int i = 0; i < fps; i++)
            {
                Assert.That(water.Stand(0, new Vector3(-7f, 0f, 0f), dt) && i > 0, Is.False, "who stands still splashes no more");
                water.Frame(dt);
            }
            Assert.That(Splashes, Is.Zero);
            Assert.That(water.Stand(0, new Vector3(12f, 0f, 0f), dt), Is.False, "put somewhere else, as a new round does it: no step");
            for (int i = 0; i < fps; i++)
                Assert.That(water.Stand(1, new Vector3(-5f + 5f * dt * i, 0f, 0f), dt), Is.False, "on dry ground");
        }

        [Test]
        public void ANewRoundBeginsStill()
        {
            water.Place(Vector3.zero, 6f);
            for (int i = 0; i < 40; i++)
            {
                water.Stand(0, new Vector3(-18f + 0.2f * i, 0f, 0f), DT);
                water.Frame(DT);
            }
            Assert.That(Rings + Splashes, Is.GreaterThan(1));
            water.Still();
            water.Frame(DT);
            Assert.That(Rings + Splashes, Is.Zero);
        }

        // ---------------------------------------------------------------- the look

        [Test]
        public void ItIsMudNotSea()
        {
            MapLook.Apply();
            try
            {
                water.SetLight(WaterSurface.LightOf(null));
                Material m = water.Surface.sharedMaterial;
                foreach (string target in new[] { "", "Glow" })
                {
                    Vector4 c = m.GetVector("_Mud" + target), foam = m.GetVector("_Foam" + target);
                    Assert.That(c.x, Is.GreaterThan(c.y), "brown" + target);
                    Assert.That(c.y, Is.GreaterThan(c.z * 1.15f), "never blue" + target);
                    Assert.That(foam.x, Is.GreaterThan(c.x * 1.3f), "the foam stands out" + target);
                }
                Assert.That(m.GetTexture("_Ripple"), Is.Not.Null);
                Assert.That(m.GetTexture("_Ground"), Is.Not.Null);
                Assert.That(water.Foam.sharedMaterial.GetTexture("_Ripple"), Is.Not.Null);
            }
            finally
            {
                MapLook.Clear();
            }
        }

        /// The rain is cream on every level: what LOW's target gets and what the glow's last step makes of its buffer are one colour.
        [Test]
        public void TheRainIsCreamOnEveryLevel()
        {
            MapLook.Apply();
            try
            {
                water.SetLight(WaterSurface.LightOf(null));
                Material m = water.Foam.sharedMaterial;
                foreach ((string name, Color32 want) in new[] { ("_Rain", WaterSurface.RAIN_COLOR), ("_Drop", WaterSurface.DROP_COLOR) })
                {
                    Vector4 low = m.GetVector(name), buffer = m.GetVector(name + "Glow") * 4f;
                    Vector3 shown = MapLook.Post(buffer);
                    for (int k = 0; k < 3; k++)
                    {
                        float w = (k == 0 ? want.r : k == 1 ? want.g : want.b) / 255f;
                        Assert.That(low[k], Is.EqualTo(MapLook.SrgbToLinearExact(w)).Within(1e-4f), name + " on LOW");
                        Assert.That(shown[k], Is.EqualTo(w).Within(1.5f / 255f), name + " with the glow");
                    }
                    Assert.That(want.r > want.g && want.g > want.b && want.r < 250, Is.True, name + ": never blue, never white");
                }
            }
            finally
            {
                MapLook.Clear();
            }
        }

        [Test]
        public void ItsPictureIsKeptAsTheNumbersItHolds()
        {
            var ripple = Resources.Load<Texture2D>(WaterSurface.RIPPLE);
            var how = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(ripple));
            Assert.That((ripple.width, ripple.height), Is.EqualTo((256, 256)));
            Assert.That(how.sRGBTexture, Is.False, "slopes and thresholds, no colours");
            Assert.That((how.wrapMode, how.mipmapEnabled, how.alphaIsTransparency), Is.EqualTo((TextureWrapMode.Repeat, true, false)));
            TextureImporterPlatformSettings phone = how.GetPlatformTextureSettings("Android");
            Assert.That((phone.overridden, phone.maxTextureSize, phone.format), Is.EqualTo((true, 256, TextureImporterFormat.ASTC_4x4)), "one byte a pixel");
        }

        [Test]
        public void ItLeavesNothingBehind()
        {
            Mesh flat = Shape(water.Surface), air = Shape(water.Foam);
            Material a = water.Surface.sharedMaterial, b = water.Foam.sharedMaterial;
            water.Dispose();
            Assert.That(water.Root == null && flat == null && air == null && a == null && b == null && !water.Drawn, Is.True);
            water.Dispose();
        }

        /// (WorldShortTests and MapBuilderTests compile the foam's and the rain's with every level's keyword.)
        [Test]
        public void ItsShadersCompileForThePhone()
        {
            var problems = new List<string>();
            foreach (string name in new[] { WaterSurface.SHADER, WaterSurface.FOAM_SHADER })
            {
                Shader shader = MapMaterials.LoadShader(name);
                if (ShaderUtil.ShaderHasError(shader))
                    problems.Add(name + ": " + string.Join("; ", ShaderUtil.GetShaderMessages(shader).Select(m => m.message)));
                Assert.That(ShaderUtil.GetShaderData(shader).GetSubshader(0).PassCount, Is.EqualTo(1), name);
                ShaderData.Pass pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
                foreach (ShaderCompilerPlatform platform in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                    foreach (string[] keywords in new[] { new string[0], new[] { WorldShort.KEYWORDS[0] } })
                    {
                        ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Vertex, keywords, platform, BuildTarget.Android);
                        string what = name + " " + platform + " [" + string.Join(" ", keywords) + "]";
                        if (!info.Success)
                            problems.Add(what + ": does not compile");
                        problems.AddRange(info.Messages.Select(m => what + ": " + m.message + " (line " + m.line + ")"));
                    }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }
    }
}
