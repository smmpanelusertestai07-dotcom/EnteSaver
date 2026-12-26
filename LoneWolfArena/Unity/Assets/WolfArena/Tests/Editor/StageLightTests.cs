// looks lane: the lobby stage's light held to Godot's own pictures of it (Goldens/World/stage_dump.json, made by
// make_stage_dump.gd: small plates of six materials all over the lobby's stage, on LOW and MEDIUM, without the sky's
// reflection and with it, and the sky itself). The sums are WorldStage.hlsl's and WorldSky.shader's in C# (the test
// Editor has no graphics chip to run a shader on); the lamps are LobbyStage's own. The stage has colours of its own since then
// (Tools/ported_from/look.txt, THE LOBBY'S YARD), so the sums are proven with the colours the pictures were made in: the lamps' (and
// their strength) and the sun's from the golden, the sky's, the shade's and the haze's below; the file of the sky the game ships is
// held to our sky.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.World;

namespace WolfArena.EditorTools.Tests
{
    public class StageLightTests
    {
        static GDict golden;
        static StageSkyBake.Cube sky;

        // lobby.gd's evening, in which the pictures were made: its sky, its ambient colour with its energy, and its haze
        static readonly Color SKY_TOP = new Color(0.12f, 0.04f, 0.32f), SKY_HORIZON = new Color(1f, 0.46f, 0.32f),
            GROUND_HORIZON = new Color(0.40f, 0.24f, 0.24f), GROUND_BOTTOM = new Color(0.05f, 0.04f, 0.05f),
            AMBIENT = new Color(0.58f, 0.5f, 0.62f), HAZE = new Color(0.86f, 0.58f, 0.5f);
        const float SKY_CURVE = 0.11f, AMBIENT_ENERGY = 0.34f;

        static GDict Golden
        {
            get
            {
                if (golden != null)
                    return golden;
                string path = Path.Combine(Directory.GetCurrentDirectory(), "Goldens", "World", "stage_dump.json");
                bool ok = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string why);
                Assert.That(ok, Is.True, "stage_dump.json, line " + line + ": " + why);
                return golden = (GDict)data;
            }
        }

        static float F(object o) => (float)Convert.ToDouble(o);

        static List<object> L(object o) => (List<object>)o;

        static Vector3 V(object o, int at = 0) => new Vector3(F(L(o)[at]), F(L(o)[at + 1]), F(L(o)[at + 2]));

        /// One of the stage's five lamps, in Godot's world space, as LobbyStage builds it and StageLight completes it.
        sealed class Lamp
        {
            public string Name;
            public Vector3 At, Toward, Color;       // (the colour and the energy: the golden's)
            public Color Ours;
            public float OurEnergy;
            public float Energy, Range, Attenuation = 1f, Angle, AngleAttenuation = 1f, Specular = LobbyLookRules.LIGHT_SPECULAR;
        }

        static Lamp Spot(string name, Vector3 at, Vector3 to, float energy, float range, float angle, Color color) => new Lamp
        {
            Name = name, At = at, Toward = (to - at).normalized, Color = GodotsColor(name), Ours = color, Energy = GodotsEnergy(name),
            OurEnergy = energy, Range = range, Angle = angle,
        };

        static GDict Godots(string name)
        {
            foreach (object o in L(Golden.Get("lights")))
                if ((string)((GDict)o).Get("name") == name)
                    return (GDict)o;
            throw new AssertionException("the golden has no " + name);
        }

        static Vector3 GodotsColor(string name) => V(Godots(name).Get("color"));

        static float GodotsEnergy(string name) => F(Godots(name).Get("energy"));

        static Color SunColor
        {
            get
            {
                Vector3 c = V(((GDict)L(Golden.Get("lights"))[0]).Get("color"));
                return new Color(c.x, c.y, c.z);
            }
        }

        static Material GodotsSky() => LobbyStage.SkyMaterial(SKY_TOP, SKY_HORIZON, SKY_CURVE, GROUND_HORIZON, GROUND_BOTTOM, SunColor, SunEnergy, SunToward);

        /// His sun's strength and the way it shines, as the golden has them: ours stands elsewhere.
        static float SunEnergy => F(((GDict)L(Golden.Get("lights"))[0]).Get("energy"));

        static Vector3 SunToward => V(((GDict)L(Golden.Get("lights"))[0]).Get("toward"));

        static Lamp[] Lamps()
        {
            Lamp key = Spot("KeyLight", LobbyStage.KEY_POS, LobbyStage.KEY_AT, LobbyStage.KEY_ENERGY, LobbyStage.KEY_RANGE,
                LobbyStage.KEY_ANGLE, LobbyStage.KEY_COLOR);
            key.Attenuation = StageLight.KEY_ATTENUATION;
            Lamp face = Spot("FaceLight", LobbyStage.FACE_LIGHT_POS, LobbyStage.FACE_LIGHT_AT, LobbyStage.FACE_LIGHT_ENERGY,
                LobbyStage.FACE_LIGHT_RANGE, LobbyStage.FACE_LIGHT_ANGLE, LobbyStage.FACE_LIGHT_COLOR);
            face.Specular = StageLight.FACE_SPECULAR;
            face.AngleAttenuation = StageLight.FACE_ANGLE_ATTENUATION;
            return new[]
            {
                key,
                Spot("RimLight", LobbyStage.RIM_POS, LobbyStage.RIM_AT, LobbyStage.RIM_ENERGY, LobbyStage.RIM_RANGE,
                    LobbyStage.RIM_ANGLE, LobbyStage.RIM_COLOR),
                Spot("RimLight2", LobbyStage.RIM2_POS, LobbyStage.RIM2_AT, LobbyStage.RIM2_ENERGY, LobbyStage.RIM2_RANGE,
                    LobbyStage.RIM2_ANGLE, LobbyStage.RIM2_COLOR),
                new Lamp
                {
                    Name = "FillLight", At = LobbyStage.FILL_POS, Toward = Vector3.back, Energy = GodotsEnergy("FillLight"), OurEnergy = LobbyStage.FILL_ENERGY,
                    Range = LobbyStage.FILL_RANGE, Color = GodotsColor("FillLight"), Ours = LobbyStage.FILL_COLOR,
                },
                face,
            };
        }

        [Test]
        public void TheLampsStandAndReachAsGodots()
        {
            List<object> lights = L(Golden.Get("lights"));
            Lamp[] lamps = Lamps();
            Assert.That(lights.Count, Is.EqualTo(lamps.Length + 1), "the sun and the five lamps");
            var sun = (GDict)lights[0];
            Assert.That(LobbyStage.SUN_ENERGY, Is.InRange(F(sun.Get("energy")) * 0.7f, F(sun.Get("energy")) * 0.85f),
                "his stood low behind the yard; ours stands before it and lights the hero too, so it is weaker");
            Assert.That(F(sun.Get("specular")), Is.EqualTo(StageLight.SUN_SPECULAR));
            Assert.That(V(sun.Get("toward")).z, Is.GreaterThan(0f), "his shines toward the camera");
            Assert.That(LobbyStage.SUN_TOWARD_GODOT.z, Is.LessThan(0f), "ours away from it: the yard's near sides are the lit ones");
            Assert.That(-LobbyStage.SUN_TOWARD_GODOT.normalized.y, Is.InRange(0.7f, 0.9f), "a day's height");
            for (int i = 0; i < lamps.Length; i++)
            {
                Lamp l = lamps[i];
                var g = (GDict)lights[i + 1];
                Assert.That(g.Get("name"), Is.EqualTo(l.Name));
                Assert.That(Vector3.Distance(V(g.Get("at")), l.At), Is.LessThan(1e-5f), l.Name + ": its place");
                float his = F(g.Get("energy"));
                if (l.Name == "KeyLight")
                    Assert.That(l.OurEnergy, Is.InRange(his * 0.34f, his * 0.42f), "well under half of his: the sun does the rest, and the white shirt keeps its folds");
                else if (l.Name == "FillLight")
                    Assert.That(l.OurEnergy, Is.InRange(his * 1.3f, his * 1.7f), "... and his shaded side is not black");
                else
                    Assert.That(l.OurEnergy, Is.EqualTo(his).Within(1e-5f), l.Name + ": energy");
                Assert.That(F(g.Get("range")), Is.EqualTo(l.Range).Within(1e-5f), l.Name + ": range");
                Assert.That(F(g.Get("attenuation")), Is.EqualTo(l.Attenuation).Within(1e-5f), l.Name + ": attenuation");
                Assert.That(F(g.Get("specular")), Is.EqualTo(l.Specular).Within(1e-5f), l.Name + ": light_specular");
                if (l.Angle == 0f)
                    continue;
                Assert.That(Vector3.Distance(V(g.Get("toward")), l.Toward), Is.LessThan(1e-5f), l.Name + ": where it looks");
                Assert.That(F(g.Get("angle")), Is.EqualTo(l.Angle).Within(1e-5f), l.Name + ": spot_angle");
                Assert.That(F(g.Get("angle_attenuation")), Is.EqualTo(l.AngleAttenuation).Within(1e-5f), l.Name + ": spot_angle_attenuation");
            }
        }

        /// ... in our colours: the face light is warm as his, the key a day's warm white; the hero's edges are lit cool from one side (the
        /// sky's shade) and warm from the other (the sun), and the fill is the shade's.
        [Test]
        public void TheLampsColoursAreASunnyDays()
        {
            foreach (Lamp l in Lamps())
            {
                bool cool = l.Name == "RimLight" || l.Name == "FillLight";
                Assert.That(cool ? l.Ours.b > l.Ours.r && l.Ours.g > l.Ours.r : l.Ours.r > l.Ours.g && l.Ours.g > l.Ours.b, Is.True,
                    l.Name + (cool ? ": cool" : ": warm"));
                if (l.Name == "FaceLight")
                    Assert.That(Vector3.Distance(new Vector3(l.Ours.r, l.Ours.g, l.Ours.b), l.Color), Is.LessThan(1e-5f), l.Name + ": as his");
                Color.RGBToHSV(l.Ours, out float hue, out float strong, out _);
                Assert.That(hue * 360f, Is.InRange(20f, 40f).Or.InRange(195f, 215f), l.Name + ": no purple, no pink, no teal");
                Assert.That(strong, Is.LessThan(0.3f), l.Name + ": a day's light, nearly white");
            }
        }

        /// WorldStage.hlsl tells the lamps apart by what URP has of each: 1 / (1 - cos(half the cone)) and the range, alone
        /// and in the line-up.
        [Test]
        public void TheShaderKnowsTheFaceLightAndTheKeyLight()
        {
            string hlsl = File.ReadAllText("Assets/WolfArena/Shaders/WorldStage.hlsl");
            Assert.That(hlsl, Does.Contain("#define WORLD_STAGE_NARROW 40.0").And.Contain("#define WORLD_STAGE_FAR (1.0 / 121.0)"));
            float Narrow(float angle) => 1f / (1f - Mathf.Cos(angle * Mathf.Deg2Rad));
            Assert.That(Narrow(LobbyStage.FACE_LIGHT_ANGLE), Is.GreaterThan(60f));
            foreach (float angle in new[] { LineupRules.KEY_ANGLE[0], LineupRules.KEY_ANGLE[1], LobbyStage.RIM_ANGLE, LobbyStage.RIM2_ANGLE,
                LineupRules.MEMBER_LIGHT_ANGLE })
                Assert.That(Narrow(angle), Is.LessThan(20f));
            Assert.That(LobbyStage.KEY_RANGE, Is.GreaterThan(11.5f));
            foreach (float range in new[] { LobbyStage.RIM_RANGE, LobbyStage.RIM2_RANGE, LobbyStage.FACE_LIGHT_RANGE, LineupRules.FILL_RANGE[0],
                LineupRules.FILL_RANGE[1], LineupRules.MEMBER_LIGHT_RANGE })
                Assert.That(range, Is.LessThan(10.5f));
        }

        /// The key light's shadow is looked up as far off a surface as Godot's: 10 texels of its map for each metre to the lamp
        /// (Light3D's shadow_normal_bias, 1). The map's size is ProjectSetup's, so the shader's number goes with it.
        [Test]
        public void TheShadowIsLookedUpOffTheSurfaceAsGodots()
        {
            string hlsl = File.ReadAllText("Assets/WolfArena/Shaders/WorldStage.hlsl");
            Assert.That(hlsl, Does.Contain($"#define WORLD_STAGE_LIFT (10.0 / {ProjectSetup.KeyShadowTexels}.0)")
                .And.Contain("GetAdditionalLight(i, lifted, "));
        }

        [Test]
        public void TheLampsLightIsGodots([Values("stage", "face", "behind")] string view)
        {
            foreach (int level in new[] { 0, 1 })
                Compare(view, level, "lights", (s, n) => Vector3.zero, 1.05, 2.1, 0.6);
        }

        [Test]
        public void TheSkysReflectionIsGodots([Values("stage", "face", "behind")] string view)
        {
            // (the widest: a smooth plate that looks along the horizon's edge)
            foreach (int level in new[] { 0, 1 })
                Compare(view, level, "sky", Reflection, 7.5, 8.5, 1.0);
        }

        [Test]
        public void TheSkyIsGodots()
        {
            Material m = GodotsSky();
            var look = new StageSkyBake.Sky(m);
            UnityEngine.Object.DestroyImmediate(m);
            var s = (GDict)Golden.Get("sky");
            List<object> toward = L(s.Get("toward"));
            float by = F(Golden.Get("bright_by"));
            foreach (string kind in new[] { "dark", "bright" })
            {
                byte[] bytes = Convert.FromBase64String((string)s.Get(kind));
                for (int i = 0; i < toward.Count; i++)
                {
                    // (the sky code's colour, linear, encoded for the buffer: WorldSky.shader)
                    Vector3 c = look.Color(GodotVec.ToUnity(V(toward[i])));
                    for (int k = 0; k < 3; k++)
                        Assert.That(Shown(MapLook.LinearToSrgb(MapLook.SrgbToLinear(c[k])), kind == "dark" ? 1f : by),
                            Is.EqualTo(bytes[i * 3 + k]).Within(3.0), kind + " " + V(toward[i]) + " channel " + k);
                }
            }
        }

        [Test]
        public void TheSkysFileIsWhatTheSkyGives()
        {
            Material m = LobbyStage.SkyMaterial();
            byte[] made = StageSkyBake.Bake(new StageSkyBake.Sky(m)), file = File.ReadAllBytes(StageSkyBake.FILE);
            UnityEngine.Object.DestroyImmediate(m);
            Assert.That(file.Length, Is.EqualTo(StageLight.SkyBytes));
            Assert.That(made.Length, Is.EqualTo(file.Length));
            int worst = 0;
            for (int i = 0; i < file.Length; i++)
                worst = Math.Max(worst, Math.Abs(file[i] - made[i]));
            Assert.That(worst, Is.LessThanOrEqualTo(1), "the lobby's sky has changed: run StageSkyBake.Write (menu Wolf Arena)");
        }

        // ---------------------------------------------------------------- the first shirt in our light

        /// White cloth with its folds, not one white patch: under the lobby's lamps the GLB's near-white burnt out on the levels that
        /// give the key light a pass of its own. On LOW, which shows the same light darker, it is no greyer than it was.
        [Test]
        public void TheFirstShirtIsWhiteClothWithItsFolds()
        {
            var picture = new Texture2D(2, 2);
            try
            {
                Assert.That(ImageConversion.LoadImage(picture, File.ReadAllBytes("Assets/WolfArena/Resources/" + CharacterModel.PicturePrefix
                    + CharacterModel.TEE_PICTURE + ".jpg")), Is.True);
                var glb = new Color(0.969f, 0.969f, 0.959f);        // (0.93, 0.93, 0.91 of light in the file)
                foreach (int level in new[] { 0, 2 })
                {
                    List<Seen> now = Chest(picture, level == 0 ? CharacterModel.TEE_CLOTH_LOW : CharacterModel.TEE_CLOTH, level), was = Chest(null, glb, level);
                    string what = "level " + level + ": " + Said(now) + "; the GLB's colour alone: " + Said(was);
                    TestContext.WriteLine(what);
                    Assert.That(Share(now, s => s.Light >= 250f), Is.LessThanOrEqualTo(0.02f), what + " (burnt out)");
                    Assert.That(Share(now, s => s.Stripe), Is.InRange(0.03f, 0.12f), what + " (the stripe)");
                    Assert.That(Share(now, s => !s.Stripe && s.Cloth < 0.95f), Is.InRange(0.08f, 0.35f), what + " (its folds)");
                    if (level == 0)
                        Assert.That(Middle(now), Is.GreaterThanOrEqualTo(Middle(was)), what + " (not greyer)");
                    else
                    {
                        Assert.That(Mean(now), Is.InRange(195f, 215f), what);
                        Assert.That(Mean(was), Is.GreaterThan(215f), what + " (the measure itself)");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(picture);
            }
        }

        /// One bit of the chest as the lobby's camera sees it: how bright it is shown (0 .. 255), the picture's own brightness there
        /// (0 .. 1), whether it is the stripe, and how much of the camera's picture it takes.
        struct Seen
        {
            public float Light, Cloth, Size;
            public bool Stripe;
        }

        static float Share(List<Seen> chest, Predicate<Seen> which) => chest.Where(s => which(s)).Sum(s => s.Size) / chest.Sum(s => s.Size);

        static float Mean(List<Seen> chest) => chest.Sum(s => s.Light * s.Size) / chest.Sum(s => s.Size);

        static float Middle(List<Seen> chest)
        {
            float half = chest.Sum(s => s.Size) * 0.5f;
            foreach (Seen s in chest.OrderBy(s => s.Light))
                if ((half -= s.Size) <= 0f)
                    return s.Light;
            return 0f;
        }

        static string Said(List<Seen> chest) => FormattableString.Invariant(
            $"mean {Mean(chest):F1}, middle {Middle(chest):F1}, {Share(chest, s => s.Light >= 250f):P1} of 250 and more");

        static float Bright(Vector3 c) => 0.299f * c.x + 0.587f * c.y + 0.114f * c.z;

        /// The shirt of the model's file as he stands in the lobby, its chest bit by bit, lit by our lamps; `picture` null: the cloth's
        /// colour alone.
        static List<Seen> Chest(Texture2D picture, Color cloth, int level)
        {
            Mesh mesh = Array.Find(Resources.Load<GameObject>(CharacterModel.GlbPath).GetComponentsInChildren<SkinnedMeshRenderer>(true),
                r => r.name == "Outfit_default_Top").sharedMesh;
            // from the file as Unity reads it (its left and right changed) to Godot's space, turned as he stands
            float yaw = LobbyStage.MODEL_YAW - Mathf.PI, cos = Mathf.Cos(yaw), sin = Mathf.Sin(yaw);
            Vector3 Stands(Vector3 p) => new Vector3(-p.x * cos + p.z * sin, p.y, p.x * sin + p.z * cos);
            Vector3[] at = Array.ConvertAll(mesh.vertices, Stands), normals = Array.ConvertAll(mesh.normals, Stands);
            Vector2[] uv = mesh.uv;
            int[] t = mesh.triangles;
            var camera = new Vector3(0f, LobbyStage.CAM_Y, LobbyStage.CAM_DIST);
            Color shade = LobbyStage.AMBIENT.linear * LobbyStage.AMBIENT_ENERGY;
            var ambient = new Vector3(shade.r, shade.g, shade.b);
            Lamp[] lamps = Lamps();
            var bits = new[] { new Vector3(4f, 1f, 1f) / 6f, new Vector3(1f, 4f, 1f) / 6f, new Vector3(1f, 1f, 4f) / 6f };
            var chest = new List<Seen>();
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = t[i], b = t[i + 1], c = t[i + 2];
                float area = Vector3.Cross(at[b] - at[a], at[c] - at[a]).magnitude;
                foreach (Vector3 w in bits)
                {
                    Vector3 point = at[a] * w.x + at[b] * w.y + at[c] * w.z, normal = (normals[a] * w.x + normals[b] * w.y + normals[c] * w.z).normalized;
                    float away = Vector3.Distance(camera, point), facing = Vector3.Dot(normal, (camera - point) / away);
                    if (point.y < 1f || point.y > 1.4f || Mathf.Abs(point.x) > 0.17f || facing < 0.05f)
                        continue;
                    Vector2 on = uv[a] * w.x + uv[b] * w.y + uv[c] * w.z;
                    Color painted = picture != null ? picture.GetPixelBilinear(on.x, on.y) : Color.white, paint = cloth * painted;
                    Surface s = Of(new List<object> { paint.r, paint.g, paint.b, 0f, 0.85f, 0.5f }, normal, (camera - point) / away);
                    Vector3 key = Vector3.zero, still = Vector3.Scale(ambient, s.Diffuse) + Vector3.Scale(
                        LampOnto(s, -LobbyStage.SUN_TOWARD_GODOT.normalized, StageLight.SUN_SPECULAR), Light(LobbyStage.SUN_COLOR, LobbyStage.SUN_ENERGY));
                    foreach (Lamp l in lamps)
                    {
                        float arrives = Arrives(l, point, out Vector3 toLight);
                        Vector3 lit = Vector3.Scale(LampOnto(s, toLight, 2f * l.Specular), Light(l.Ours, l.OurEnergy)) * arrives;
                        if (l.Name == "KeyLight")
                            key += lit;
                        else
                            still += lit;
                    }
                    chest.Add(new Seen
                    {
                        Light = 255f * Bright(LobbyLook.Display(still, key, away, level)), Cloth = Bright(new Vector3(painted.r, painted.g, painted.b)),
                        Stripe = painted.g > painted.r + 0.3f, Size = area * facing / (away * away),
                    });
                }
            }
            Assert.That(chest, Has.Count.GreaterThan(1000), "the chest looks at the camera");
            return chest;
        }

        // ---------------------------------------------------------------- WorldStage.hlsl

        struct Surface
        {
            public Vector3 Normal, View, Diffuse, F0;
            public float F90, Alpha, NdotV, Roughness, Metallic;
        }

        static Surface Of(List<object> material, Vector3 normal, Vector3 view)
        {
            var albedo = new Vector3(MapLook.SrgbToLinear(F(material[0])), MapLook.SrgbToLinear(F(material[1])), MapLook.SrgbToLinear(F(material[2])));
            float metallic = F(material[3]), roughness = F(material[4]), specular = F(material[5]);
            Vector3 f0 = Vector3.Lerp(Vector3.one * (0.16f * specular * specular), albedo, metallic);
            return new Surface
            {
                Normal = normal, View = view, Diffuse = albedo * (1f - metallic), F0 = f0, F90 = Mathf.Clamp01(50f * f0.y),
                Alpha = roughness * roughness, NdotV = Mathf.Max(Vector3.Dot(normal, view), 1e-4f), Roughness = roughness, Metallic = metallic,
            };
        }

        static Vector3 LampOnto(in Surface s, Vector3 toLight, float highlight)
        {
            float NdotL = Mathf.Clamp01(Vector3.Dot(s.Normal, toLight));
            Vector3 halfway = (s.View + toLight).normalized;
            float NdotH = Mathf.Clamp01(Vector3.Dot(s.Normal, halfway)), LdotH = Mathf.Clamp01(Vector3.Dot(toLight, halfway));
            float a = NdotH * s.Alpha;
            float d = s.Alpha / Mathf.Max(1f - NdotH * NdotH + a * a, 1e-7f);
            float v = 0.5f / Mathf.Max(Mathf.Lerp(2f * NdotL * s.NdotV, NdotL + s.NdotV, s.Alpha), 1e-6f);
            Vector3 f = s.F0 + (Vector3.one * s.F90 - s.F0) * Mathf.Pow(1f - LdotH, 5f);
            return (s.Diffuse + f * (d * d * v * highlight)) * NdotL;
        }

        static float Arrives(Lamp l, Vector3 position, out Vector3 toLight)
        {
            Vector3 away = l.At - position;
            float d = away.magnitude;
            toLight = away / d;
            float n = d * d / (l.Range * l.Range);
            float window = Mathf.Max(1f - n * n, 0f), reach = Mathf.Pow(d, -l.Attenuation), cone = 1f;
            if (l.Angle > 0f)
            {
                // (URP's z = 1 / (1 - cos), w = -cos z for a cone that fades from its middle)
                float cos = Mathf.Cos(l.Angle * Mathf.Deg2Rad), z = 1f / (1f - cos);
                cone = 1f - Mathf.Pow(Mathf.Max(1f - Mathf.Clamp01(-Vector3.Dot(l.Toward, toLight) * z - cos * z), 1e-4f), 1f / l.AngleAttenuation);
            }
            return window * window * reach * cone;
        }

        static Vector3 Ambient => new Vector3(AMBIENT.linear.r, AMBIENT.linear.g, AMBIENT.linear.b) * AMBIENT_ENERGY;

        static Vector3 Haze => new Vector3(MapLook.SrgbToLinearExact(HAZE.r), MapLook.SrgbToLinearExact(HAZE.g), MapLook.SrgbToLinearExact(HAZE.b));

        static Vector3 Reflection(Surface s, Vector3 normal)
        {
            Vector3 toward = Vector3.LerpUnclamped(2f * Vector3.Dot(normal, s.View) * normal - s.View, normal, s.Roughness * s.Roughness);
            float horizon = Mathf.Min(1f + Vector3.Dot(toward, normal), 1f);
            Vector3 c = SkyFile.Look(GodotVec.ToUnity(toward), Mathf.Max(Mathf.Sqrt(s.Roughness) * 5f - 2f, 0f));
            c = new Vector3(MapLook.SrgbToLinear(c.x), MapLook.SrgbToLinear(c.y), MapLook.SrgbToLinear(c.z));
            float occlusion = Mathf.Min(Vector3.Dot(Ambient, new Vector3(0.3f, 0.59f, 0.11f)) * 8f, 1f);
            occlusion = Mathf.Max(Mathf.Min((1f - s.Roughness) * s.Metallic * occlusion * 10f, 1f), occlusion);
            Vector4 r = s.Roughness * new Vector4(-1f, -0.0275f, -0.572f, 0.022f) + new Vector4(1f, 0.0425f, 1.04f, -0.04f);
            float a = Mathf.Min(r.x * r.x, Mathf.Pow(2f, -9.28f * Mathf.Clamp01(Vector3.Dot(normal, s.View)))) * r.x + r.y;
            float x = -1.04f * a + r.z, y = 1.04f * a + r.w;
            Vector3 share = x * s.F0 + Vector3.one * (y * Mathf.Clamp(50f * s.F0.y, s.Metallic, 1f));
            return Vector3.Scale(c, share) * (horizon * horizon * occlusion);
        }

        /// His sky, baked as the game's file is.
        static StageSkyBake.Cube SkyFile
        {
            get
            {
                if (sky != null)
                    return sky;
                Material m = GodotsSky();
                sky = StageSkyBake.Cube.From(StageSkyBake.Bake(new StageSkyBake.Sky(m)));
                UnityEngine.Object.DestroyImmediate(m);
                return sky;
            }
        }

        // ---------------------------------------------------------------- the pictures

        /// A value of the 3D buffer as the golden's pictures show it: Godot's linear tone map at the brightness `by`.
        static float Shown(float buffer, float by) => 255f * Mathf.Clamp01(MapLook.LinearToSrgb(MapLook.SrgbToLinear(buffer) * by));

        static void Compare(string view, int level, string part, Func<Surface, Vector3, Vector3> extra, double low, double medium, double mean)
        {
            var v = (GDict)((GDict)Golden.Get("views")).Get(view);
            Vector3 camera = V(v.Get("camera"));
            List<object> plates = L(v.Get("plates"));
            List<object> materials = L(Golden.Get("materials"));
            Lamp[] lamps = Lamps();
            var buffer = new Vector3[plates.Count];
            for (int i = 0; i < plates.Count; i++)
            {
                Vector3 at = V(plates[i]), normal = V(plates[i], 3);
                Surface s = Of(L(materials[(int)F(L(plates[i])[6])]), normal, (camera - at).normalized);
                Vector3 still = Vector3.Scale(Ambient, s.Diffuse) + extra(s, normal), key = Vector3.zero;
                still += Vector3.Scale(LampOnto(s, -SunToward.normalized, StageLight.SUN_SPECULAR), Light(SunColor, SunEnergy));
                foreach (Lamp l in lamps)
                {
                    float arrives = Arrives(l, at, out Vector3 toLight);
                    Vector3 lit = Vector3.Scale(LampOnto(s, toLight, 2f * l.Specular), Light(new Color(l.Color.x, l.Color.y, l.Color.z), l.Energy)) * arrives;
                    if (l.Name == "KeyLight")
                        key += lit;
                    else
                        still += lit;
                }
                // (the golden's buffer has the exposure at 1: LobbyLook.Encode without it)
                float fog = LobbyLookRules.FogAmount(Vector3.Distance(camera, at));
                buffer[i] = LobbyLookRules.KeyHasItsOwnPass(level)
                    ? Encode(Vector3.Lerp(still, Haze, fog)) + Encode(key * (1f - fog))
                    : Vector3.Min(Encode(Vector3.Lerp(still + key, Haze, fog)), Vector3.one);
            }
            foreach (string kind in level == 0 ? new[] { "dark" } : new[] { "dark", "bright" })
            {
                string name = view + (level == 0 ? "_low_" : "_medium_") + part + "_" + kind;
                byte[] bytes = Convert.FromBase64String((string)((GDict)Golden.Get("pictures")).Get(name));
                Assert.That(bytes.Length, Is.EqualTo(plates.Count * 3), name);
                float by = kind == "dark" ? 1f : F(Golden.Get("bright_by"));
                double sum = 0.0;
                for (int i = 0; i < plates.Count; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        float mine = Shown(buffer[i][k], by);
                        sum += Mathf.Abs(mine - bytes[i * 3 + k]);
                        Assert.That(mine, Is.EqualTo(bytes[i * 3 + k]).Within(level == 0 ? low : medium), name + " plate " + i + " channel " + k);
                    }
                Assert.That(sum / bytes.Length, Is.LessThan(mean), name + ": the mean difference");
                Assert.That(bytes.Distinct().Count(), Is.GreaterThan(20), name + " shows something");
            }
        }

        static Vector3 Light(Color c, float energy) => new Vector3(MapLook.SrgbToLinearExact(c.r), MapLook.SrgbToLinearExact(c.g),
            MapLook.SrgbToLinearExact(c.b)) * energy;

        static Vector3 Encode(Vector3 c) => new Vector3(MapLook.LinearToSrgb(c.x), MapLook.LinearToSrgb(c.y), MapLook.LinearToSrgb(c.z));
    }
}
