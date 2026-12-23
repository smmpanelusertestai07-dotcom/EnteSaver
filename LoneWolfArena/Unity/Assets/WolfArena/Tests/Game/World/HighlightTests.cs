// How much a light's highlight counts in a match (Godot's light_specular), held to the Godot game's own pictures of the
// highlights alone: Goldens/World/highlight_dump.json (make_highlight_dump.gd: small plates without diffuse light under the
// map's sun, its fill and the flash of a shot, one light at a time). The numbers are the ones the shaders have
// (Shaders/WorldLighting.hlsl, whose WorldLit the map's surfaces and the shield wall's bags both call), read from their text;
// the sums are Godot's light_compute (the test Editor has no graphics chip to run a shader on).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class HighlightTests
    {
        const string LIGHTING = "Assets/WolfArena/Shaders/WorldLighting.hlsl";
        const string BAGS = "Assets/WolfArena/Scripts/Game/Arena/Resources/SandBags.shader";

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "highlight_dump.json"));

        static Dictionary<string, object> Light(string name)
        {
            foreach (object o in Arr(Golden["lights"]))
                if (Str(Obj(o)["name"]) == name)
                    return Obj(o);
            throw new AssertionException("highlight_dump.json has no light " + name);
        }

        static Vector3 V(double[] a, int at = 0) => new Vector3((float)a[at], (float)a[at + 1], (float)a[at + 2]);

        /// A number of a shader's text: #define NAME number.
        static float Defined(string name)
        {
            Match m = Regex.Match(File.ReadAllText(LIGHTING), "^#define " + name + " ([0-9.]+)$", RegexOptions.Multiline);
            Assert.That(m.Success, Is.True, LIGHTING + " has no #define " + name);
            return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        /// What the shaders count of a light's highlight: the sun, the fill (_WorldFillSpecular as it is: the map's row's, here
        /// the Godot game's), a lamp.
        static float Counted(string light) => light == "Sun" ? Defined("WORLD_SUN_SPECULAR") : light == "Fill" ? GodotRow.Row.FillSpecular
            : Defined("WORLD_LAMP_SPECULAR");

        [Test]
        public void TheLightsAreGodots()
        {
            Dictionary<string, object> sun = Light("Sun"), fill = Light("Fill"), flash = Light("Flash");
            foreach (Dictionary<string, object> l in new[] { sun, fill })
                Assert.That(Str(l["class"]), Is.EqualTo("DirectionalLight3D"), "(its light_specular is 1.0 where none is set, and counts once)");
            Assert.That(Str(flash["class"]), Is.EqualTo("OmniLight3D"), "(0.5 where none is set, and it counts twice)");
            Assert.That(MapBuilder.SUN_SPECULAR, Is.EqualTo((float)Num(sun["specular"])).Within(1e-6f), "the sun's light_specular");
            Assert.That(GodotRow.Row.FillSpecular, Is.EqualTo((float)Num(fill["specular"])).Within(1e-6f), "the fill's");
            Assert.That(Num(flash["specular"]), Is.EqualTo(0.5).Within(1e-6), "a flash's");
        }

        [Test]
        public void AHighlightCountsAsInGodotsPictures([Values("Sun", "Fill", "Flash")] string light)
        {
            float counted = Counted(light);
            (double worst, double mean) = Off(light, counted);
            string said = light + " counted " + counted.ToString(CultureInfo.InvariantCulture) + ": " + F(worst) + " bytes off at most, " + F(mean) + " on average";
            Debug.Log("WolfArena: " + said);
            Assert.That(worst, Is.LessThan(1.0), said);
            foreach (float wrong in new[] { 0.5f * counted, 2f * counted })
                Assert.That(Off(light, wrong).mean, Is.GreaterThan(3.0), light + ": the pictures tell " + F(wrong) + " from it");
        }

        /// The fill of the map that ships has no highlight, and a light without one costs none: the shaders leave the sum out.
        [Test]
        public void TheFillHasNoHighlight()
        {
            Assert.That(MapStyle.Of(MapStyle.CARGO_CAGE).FillSpecular, Is.EqualTo(0f));
            Assert.That(File.ReadAllText(LIGHTING), Does.Contain("UNITY_BRANCH\n        if (highlight > 0.0h)"));
        }

        /// Both shaders take the numbers from one place, and none counts a light's once more on its own.
        [Test]
        public void TheMapsSurfacesAndTheShieldWallCountALightAlike()
        {
            string lighting = File.ReadAllText(LIGHTING), bags = File.ReadAllText(BAGS);
            Assert.That(lighting, Does.Contain("half highlight = WorldLightSpecular(i);")
                .And.Contain("reflects += brdf.specular * DirectBRDFSpecular(brdf, normalWS, light.direction, viewWS) * highlight;")
                .And.Contain("half3 lit = reflects * radiance;")
                .And.Contain("? (half)_WorldFillSpecular : (half)WORLD_LAMP_SPECULAR;"), "the map's surfaces (the sun in full: LightingPhysicallyBased)");
            Assert.That(Defined("WORLD_SUN_SPECULAR"), Is.EqualTo(1f), "(URP's LightingPhysicallyBased, the map's sun, knows no other number)");
            Assert.That(bags, Does.Contain("= WorldLit(albedo, ").And.Not.Contain("GetAdditionalLight(").And.Not.Contain("GetMainLight("),
                "the shield wall: the map's own sum of the lights");
            foreach (string path in new[] { LIGHTING, BAGS })
                Assert.That(Regex.Matches(File.ReadAllText(path), "^[^/\n]*_WorldFillSpecular", RegexOptions.Multiline).Count,
                    Is.EqualTo(path == LIGHTING ? 2 : 0), path + ": its declaration and WorldLightSpecular read it, nothing else");
        }

        static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// How far (bytes) the plates of `light` lie from Godot's picture when its highlight counts `amount` times.
        static (double worst, double mean) Off(string light, float amount)
        {
            Dictionary<string, object> l = Light(light);
            var materials = new List<double[]>();
            foreach (object m in Arr(Golden["materials"]))
                materials.Add(Nums(m));
            byte[] bytes = Convert.FromBase64String(Str(l["bytes"]));
            List<object> plates = Arr(l["plates"]);
            Assert.That(bytes.Length, Is.EqualTo(plates.Count * 3));
            double worst = 0.0, sum = 0.0;
            for (int i = 0; i < plates.Count; i++)
            {
                double[] p = Nums(plates[i]);
                Vector3 c = Highlight(l, V(p), V(p, 3), materials[(int)p[6]]) * amount;
                for (int k = 0; k < 3; k++)
                {
                    double off = Math.Abs(255.0 * Mathf.Clamp01(MapLook.LinearToSrgb(c[k])) - bytes[i * 3 + k]);
                    worst = Math.Max(worst, off);
                    sum += off;
                }
            }
            return (worst, sum / bytes.Length);
        }

        /// light_compute's highlight (GGX, the exact visibility, Schlick's Fresnel) of one plate, linear, counted once.
        static Vector3 Highlight(Dictionary<string, object> l, Vector3 at, Vector3 normal, double[] material)
        {
            Vector3 view = (V(Nums(l["camera"])) - at).normalized, toLight;
            float arrives = 1f;
            if (l.ContainsKey("at"))
            {
                // an OmniLight3D: get_omni_spot_attenuation
                Vector3 away = V(Nums(l["at"])) - at;
                float d = away.magnitude, n = d / (float)Num(l["range"]);
                toLight = away / d;
                float window = Mathf.Max(1f - n * n * n * n, 0f);
                arrives = window * window * Mathf.Pow(d, -(float)Num(l["attenuation"]));
            }
            else
                toLight = -V(Nums(l["toward"])).normalized;
            float metallic = (float)material[3], alpha = (float)(material[4] * material[4]), specular = (float)material[5];
            Vector3 f0 = Vector3.Lerp(Vector3.one * (0.16f * specular * specular), MapLook.SrgbToLinear(V(material)), metallic);
            Vector3 halfway = (view + toLight).normalized;
            float nDotL = Mathf.Clamp01(Vector3.Dot(normal, toLight)), nDotV = Mathf.Max(Vector3.Dot(normal, view), 1e-4f);
            float nDotH = Mathf.Clamp01(Vector3.Dot(normal, halfway)), lDotH = Mathf.Clamp01(Vector3.Dot(toLight, halfway));
            float a = nDotH * alpha, k = alpha / (1f - nDotH * nDotH + a * a);
            float g = 0.5f / Mathf.Lerp(2f * nDotL * nDotV, nDotL + nDotV, alpha);
            Vector3 f = f0 + (Vector3.one * Mathf.Clamp01(50f * f0.y) - f0) * Mathf.Pow(1f - lDotH, 5f);
            Vector3 light = MapLook.SrgbToLinear(V(Nums(l["color"]))) * (float)Num(l["energy"]);
            return Vector3.Scale(f, light) * (nDotL * k * k * g * arrives);
        }
    }
}
