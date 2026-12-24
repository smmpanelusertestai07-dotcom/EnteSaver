// World lane (the round 2 review of STEP 1f and STEP 3): HOW Godot's renderer puts a world pixel together, checked
// against its own frames, Goldens/World/blend_dump.json (Goldens/World/make_blend_dump.gd, Godot's Compatibility
// renderer): the sun's pass of its own when it casts shadows, the 8-bit buffer on LOW, the blends of transparent
// surfaces in the encoded 3D buffer, and a material's albedo and emission (the product made linear, Godot's cubic).
// MapLook's twin (Encode, Post, Buffer, Mix, Add) is what WorldLook.hlsl, WorldLighting.hlsl and WorldMap.shader draw
// for an opaque surface, and for a blended one while the glow is on (GlowPass keeps the buffer). Without it (LOW, the
// minimap) the port tones each fragment and URP blends the toned colours, and this test measures how far that is from Godot
// (the bounds WorldLook.hlsl, WorldBarrier.shader and ZoneWall.cs state).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class MapBlendTests
    {
        IDisposable row;

        /// The golden's own values (what the game ships with: MapStyleTests).
        [SetUp]
        public void SetUp() => row = GodotRow.Use();

        [TearDown]
        public void TearDown() => row.Dispose();

        static Dictionary<string, object> golden;
        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "blend_dump.json"));

        static int Byte(float c) => (int)Math.Floor(Mathf.Clamp01(c) * 255.0 + 0.5);

        static int[] Bytes(Vector3 c) => new[] { Byte(c.x), Byte(c.y), Byte(c.z) };

        static int[] Pixel(object v)
        {
            double[] p = Nums(v);
            return new[] { (int)p[0], (int)p[1], (int)p[2] };
        }

        static Vector3 V(object v)
        {
            double[] p = Nums(v);
            return new Vector3((float)p[0], (float)p[1], (float)p[2]);
        }

        static string S(int[] p) => "[" + p[0].ToString(CultureInfo.InvariantCulture) + ", "
            + p[1].ToString(CultureInfo.InvariantCulture) + ", " + p[2].ToString(CultureInfo.InvariantCulture) + "]";

        static string S(Vector3 v) => v.ToString("F3", CultureInfo.InvariantCulture);

        static int Miss(int[] want, int[] got) =>
            Math.Max(Math.Abs(want[0] - got[0]), Math.Max(Math.Abs(want[1] - got[1]), Math.Abs(want[2] - got[2])));

        /// A buffer value whose light passes the glow's threshold in a channel: there Godot's glow (here a pass of its own,
        /// GlowPass, not in the twin's sums) adds light around it, so Godot may show more, never less.
        static bool Glows(Vector3 buffer) =>
            Mathf.Max(MapLook.SrgbToLinear(buffer.x), Mathf.Max(MapLook.SrgbToLinear(buffer.y), MapLook.SrgbToLinear(buffer.z)))
            > MapLook.GLOW_HDR_THRESHOLD;

        /// Godot's pixel against the twin's: within `tolerance` bytes; where it glows, Godot up to 20 bytes brighter (a
        /// whole 2 m patch past the threshold: the glow's blur adds up to 16 on the golden) and at most 3 darker (the
        /// saturation comes after the glow: a glowing red shows its blue 2 darker).
        static void Compare(List<string> problems, string what, int[] want, Vector3 buffer, int tolerance, ref int worst)
        {
            int[] got = Bytes(MapLook.Post(buffer));
            if (!Glows(buffer))
            {
                worst = Math.Max(worst, Miss(want, got));
                if (Miss(want, got) > tolerance)
                    problems.Add(what + ": Godot " + S(want) + ", twin " + S(got));
                return;
            }
            for (int k = 0; k < 3; k++)
                if (want[k] < got[k] - 3 || want[k] > got[k] + 20)
                {
                    problems.Add(what + " (glows): Godot " + S(want) + ", twin " + S(got));
                    return;
                }
        }

        /// The map's sun on a lit grey or coloured patch facing it (n.l = 1, no specular): MEDIUM and up (its shadows
        /// on: a pass of its own, added to the encoded buffer), LOW (no shadows, no glow: the base pass, clipped at
        /// 1.0), and the sun without shadows under the glow (the base pass unclipped), near (20 m) and in the fog (60 m).
        [Test]
        public void Sun_IsGodotsOwnPass()
        {
            var problems = new List<string>();
            int compared = 0, worst = 0;
            Color sunColour = GodotRow.Row.SunColor.linear;  // Godot makes a light's colour linear exactly
            var sun = new Vector3(sunColour.r, sunColour.g, sunColour.b) * GodotRow.Row.SunEnergy;
            foreach (object o in Arr(Golden["sun"]))
            {
                Dictionary<string, object> p = Obj(o);
                Vector3 albedo = V(p["albedo"]);
                Vector3 normal = -V(p["light_direction"]);
                Vector3 baseLight = Vector3.Scale(albedo, MapLook.Ambient(normal.y));
                Vector3 sunLight = Vector3.Scale(albedo, sun);
                float distance = (float)Num(p["distance"]);
                string kind = Str(p["case"]);
                Vector3 buffer = kind == "shadow" ? MapLook.Buffer(baseLight, sunLight, distance, 2)
                    : kind == "low" ? MapLook.Buffer(baseLight, sunLight, distance, 0)
                    : MapLook.Encode(Vector3.Lerp(baseLight + sunLight, MapLook.FogColor, MapLook.FogAmount(distance)));
                Compare(problems, kind + " " + S(albedo) + " at " + distance.ToString("F1", CultureInfo.InvariantCulture)
                    + " m", Pixel(p["pixel"]), buffer, 1, ref worst);
                compared++;
            }
            Assert.That(compared, Is.EqualTo(60));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            // the reason the sun has a pass of its own here: a 0.2 grey in the sun, MEDIUM against the base pass
            Vector3 grey = new Vector3(0.2f, 0.2f, 0.2f);
            Vector3 b = Vector3.Scale(grey, MapLook.Ambient(0.913545f)), s = Vector3.Scale(grey, sun);
            int own = Bytes(MapLook.Post(MapLook.Buffer(b, s, 20f, 2)))[1];
            int inBase = Bytes(MapLook.Display(b + s))[1];
            Assert.Greater(own, inBase + 30, "the sun's own pass is much brighter than the same light in the base pass");
            TestContext.WriteLine("sun: " + compared + " patches, worst " + worst + " byte(s) without glow; a 0.2 grey in "
                + "the sun shows " + own + " (" + inBase + " if the sun were in the base pass)");
        }

        /// Transparent unshaded patches over grey floors: Godot blends in its encoded 3D buffer and tones the result
        /// (MapLook.Mix, MapLook.Add), which the twin matches; the port tones each fragment and URP blends the toned
        /// colours in linear, which this measures against the bounds the shaders' notes state; the decals' alpha
        /// curve keeps the black patches within 10 bytes.
        [Test]
        public void Blends_AreGodotsEncodedBuffer_AndThePortsGapIsKnown()
        {
            var problems = new List<string>();
            int compared = 0, worst = 0, blackGap = 0, colourGap = 0, addGap = 0, decalGap = 0;
            foreach (object o in Arr(Golden["blend"]))
            {
                Dictionary<string, object> p = Obj(o);
                float floor = (float)Num(p["floor"]), alpha = (float)Num(p["alpha"]);
                Vector3 colour = V(p["colour"]);
                bool add = Str(p["mode"]) == "add";
                int[] want = Pixel(p["pixel"]);
                Vector3 dst = MapLook.Encode(new Vector3(floor, floor, floor));
                Vector3 src = MapLook.Encode(MapLook.SrgbToLinear(colour));
                Vector3 buffer = add ? MapLook.Add(src, alpha, dst) : MapLook.Mix(src, alpha, dst);
                string what = Str(p["mode"]) + " " + S(colour) + " alpha " + alpha.ToString("F2", CultureInfo.InvariantCulture)
                    + " over " + floor.ToString("F2", CultureInfo.InvariantCulture);
                Compare(problems, what, want, buffer, 2, ref worst);
                compared++;

                // the port: each fragment toned (Post), then URP's blend of the linear values in an sRGB target
                Vector3 s = MapLook.Post(src), d = MapLook.Post(dst);
                bool black = colour == Vector3.zero;
                int gap = Miss(want, PortBlend(s, alpha, d, add));
                if (black)
                {
                    blackGap = Math.Max(blackGap, gap);
                    float curved = 1f - Mathf.Pow(1f - alpha, MapLook.DECAL_ALPHA_CURVE);
                    decalGap = Math.Max(decalGap, Miss(want, PortBlend(s, curved, d, false)));
                }
                else if (add)
                    addGap = Math.Max(addGap, gap);
                else
                    colourGap = Math.Max(colourGap, gap);
            }
            Assert.That(compared, Is.EqualTo(48));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            TestContext.WriteLine("blends: " + compared + " patches, the twin within " + worst + " byte(s) without glow; "
                + "the port's per-fragment blend off by up to " + blackGap + " (black), " + colourGap + " (colour), " + addGap
                + " (additive); the decals' curve " + decalGap);
            // the bounds WorldLook.hlsl, MapLook.cs, WorldBarrier.shader and ZoneWall.cs state (a post pass makes them 0)
            Assert.That(blackGap, Is.InRange(50, 60), "the port's black blend gap (WorldLook.hlsl: up to 58)");
            Assert.That(colourGap, Is.LessThanOrEqualTo(70), "the port's coloured blend gap (WorldLook.hlsl: up to 66)");
            Assert.That(addGap, Is.LessThanOrEqualTo(70), "the port's additive gap (WorldLook.hlsl: up to 66)");
            Assert.That(decalGap, Is.LessThanOrEqualTo(10), "the decals' alpha curve (MapLook.DECAL_ALPHA_CURVE: within 10)");
        }

        /// The byte URP's blend gives: toned source and destination (sRGB 0..1), blended in linear (the sRGB target).
        static int[] PortBlend(Vector3 src, float alpha, Vector3 dst, bool add)
        {
            var o = new int[3];
            for (int k = 0; k < 3; k++)
            {
                float s = Mathf.GammaToLinearSpace(src[k]), d = Mathf.GammaToLinearSpace(dst[k]);
                o[k] = Byte(Mathf.LinearToGammaSpace(Mathf.Clamp01(add ? s * alpha + d : s * alpha + d * (1f - alpha))));
            }
            return o;
        }

        /// albedo_color x an albedo texture or x the vertex colour (vertex_color_is_srgb on or off: it changes nothing),
        /// then Godot's srgb_to_linear of the product; the emission: srgb_to_linear(emission x energy)
        /// (MapMaterials.EmissionLinear). WorldMap.shader draws the same (WorldAlbedo).
        [Test]
        public void Albedo_IsTheProductMadeLinear()
        {
            var problems = new List<string>();
            int compared = 0, worst = 0, srgbOn = 0;
            foreach (object o in Arr(Golden["albedo"]))
            {
                Dictionary<string, object> p = Obj(o);
                Vector3 colour = V(p["colour"]), other = V(p["other"]);
                string kind = Str(p["kind"]);
                Vector3 linear;
                if (kind == "emission")
                {
                    var d = new MapMaterialDef
                    {
                        EmissionEnabled = true, Emission = new Color(colour.x, colour.y, colour.z),
                        EmissionEnergy = (float)Num(p["energy"]),
                    };
                    linear = MapMaterials.EmissionLinear(d);
                }
                else
                {
                    linear = MapLook.SrgbToLinear(Vector3.Scale(colour, other));
                }
                if (Bool(p["srgb"]))
                    srgbOn++;
                Compare(problems, kind + (Bool(p["srgb"]) ? " (sRGB)" : "") + " " + S(colour) + " x " + S(other),
                    Pixel(p["pixel"]), MapLook.Encode(linear), 1, ref worst);
                compared++;
            }
            Assert.That(compared, Is.EqualTo(24));
            Assert.That(srgbOn, Is.EqualTo(6), "the vertex colours with vertex_color_is_srgb on");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            TestContext.WriteLine("albedo: " + compared + " patches, worst " + worst + " byte(s) without glow");
        }

        /// The golden's own record: Godot's renderer, the pin, the source it measured.
        [Test]
        public void Golden_IsGodotsCompatibilityRenderer()
        {
            Dictionary<string, object> meta = Obj(Golden["meta"]);
            Assert.That(Str(meta["renderer"]), Does.StartWith("gl_compatibility"));
            Assert.That(Str(meta["godot"]), Does.StartWith("4.7.2"));
            Assert.That(Keys(meta["sources_sha256"]), Does.Contain("scripts/map_builder.gd"));
        }
    }
}
