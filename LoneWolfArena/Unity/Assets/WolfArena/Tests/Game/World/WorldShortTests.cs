// The short way to the picture (Scripts/Game/World/WorldShort.cs), held to the long one, Godot's own maths (MapLook, LobbyLook),
// in numbers: the C# twins of what the shaders do, over every value the 3D buffer can hold; and the shaders' text, which has the
// twins' numbers.
using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules;
using WolfArena.Game.World;

namespace WolfArena.Game.Tests.World
{
    public class WorldShortTests
    {
        static readonly Vector3 KEY = new Vector3(3.1f, 4f, -2.7f);
        static readonly Color AMBIENT = new Color(0.1f, 0.08f, 0.12f, 1f);

        int mapLevelWas;

        [SetUp]
        public void SetUp()
        {
            Assert.That(LobbyLook.IsOn || MapLook.IsOn, Is.False, "no look is on before a test");
            mapLevelWas = MapLook.Level;
        }

        [TearDown]
        public void TearDown()
        {
            WorldShort.On = true;
            while (LobbyLook.IsOn)
                LobbyLook.Clear();
            while (MapLook.IsOn)
                MapLook.Clear();
            MapLook.SetLevel(mapLevelWas);
        }

        static string S(Vector3 v) => "(" + S(v.x) + ", " + S(v.y) + ", " + S(v.z) + ")";

        static string S(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

        static Vector3 Hall(Vector3 buffer) => WorldShort.Tone(buffer, WorldShort.HALL, WorldShort.HALL_F, MapLook.ADJUSTMENT_SATURATION);

        static Vector3 Lobby(Vector3 buffer) => WorldShort.Tone(buffer, WorldShort.LOBBY, WorldShort.LOBBY_F, LobbyLookRules.ADJUSTMENT_SATURATION);

        // the most two ways are apart, in steps of 255, over the greys and a cube of colours of the 3D buffer (0 .. 4)
        static void Apart(Func<Vector3, Vector3> longWay, Func<Vector3, Vector3> shortWay, out double greys, out double colours, out string at)
        {
            double worst = 0.0;
            string where = "";
            void Compare(Vector3 buffer)
            {
                Vector3 want = longWay(buffer), got = shortWay(buffer);
                for (int k = 0; k < 3; k++)
                    if (255.0 * Math.Abs(want[k] - got[k]) > worst)
                        (worst, where) = (255.0 * Math.Abs(want[k] - got[k]), S(buffer) + ": " + S(want) + " the long way, " + S(got));
            }
            for (int i = 0; i <= 4000; i++)
                Compare(Vector3.one * (i / 1000f));
            (greys, at) = (worst, "grey " + where);
            float[] steps = new float[31];
            for (int i = 0; i < steps.Length; i++)
                steps[i] = i <= 20 ? i * 0.06f : 1.2f + (i - 20) * 0.28f;
            foreach (float r in steps)
                foreach (float g in steps)
                    foreach (float b in steps)
                        Compare(new Vector3(r, g, b));
            colours = worst;
            at += "; colour " + where;
        }

        /// The last step's curve shows what the long way shows (MapLook.Post, LobbyLook.Post: a white point, a brightness, a
        /// contrast and a saturation of its own each): no grey more than half a step of 255 off, no colour more than one, the
        /// lobby's most vivid ones one and a half. Who changes a look's tone finds its numbers wrong here.
        [Test]
        public void TheLastStep_ShowsWhatTheLongWayShows()
        {
            Apart(MapLook.Post, Hall, out double greys, out double colours, out string at);
            Assert.That(greys, Is.LessThan(0.5), "the map's " + at);
            Assert.That(colours, Is.LessThan(1.0), "the map's " + at);
            Apart(LobbyLook.Post, Lobby, out greys, out colours, out at);
            Assert.That(greys, Is.LessThan(0.5), "the lobby's " + at);
            Assert.That(colours, Is.LessThan(1.5), "the lobby's " + at);
            // each look needs its own: with the map's numbers the lobby would be several steps off
            Apart(LobbyLook.Post, b => WorldShort.Tone(b, WorldShort.HALL, WorldShort.HALL_F, LobbyLookRules.ADJUSTMENT_SATURATION),
                out greys, out _, out _);
            Assert.That(greys, Is.GreaterThan(5.0), "the map's numbers in the lobby");
        }

        /// The way back to linear light: an sRGB target stores what goes in as its number again. Every number the interface has
        /// comes out as itself, and none between two of them is moved by more than half a step.
        [Test]
        public void TheWayBackToLinearLight_KeepsEveryNumber()
        {
            for (int n = 0; n < 256; n++)
                Assert.That(Mathf.RoundToInt(255f * Mathf.LinearToGammaSpace(WorldShort.Linear(n / 255f))), Is.EqualTo(n));
            for (int i = 0; i <= 4096; i++)
            {
                float c = i / 4096f;
                Assert.That(255.0 * Mathf.LinearToGammaSpace(WorldShort.Linear(c)), Is.EqualTo(255.0 * c).Within(0.5), "at " + S(c));
            }
        }

        /// The numbers go with the look that draws, as its tone does.
        [Test]
        public void EachLook_BringsItsNumbers()
        {
            void Has(Vector4 numbers, float f, float saturation, string what)
            {
                Assert.That(Shader.GetGlobalVector(WorldShort.ToneAId), Is.EqualTo(numbers), what);
                Vector4 b = Shader.GetGlobalVector(WorldShort.ToneBId);
                Assert.That(b.x, Is.EqualTo(f), what);
                Assert.That(b.y, Is.EqualTo(saturation), what + ": the saturation");
            }
            MapLook.Apply();
            Has(WorldShort.HALL, WorldShort.HALL_F, MapLook.ADJUSTMENT_SATURATION, "a map");
            LobbyLook.Apply(1, KEY, AMBIENT);
            Has(WorldShort.LOBBY, WorldShort.LOBBY_F, LobbyLookRules.ADJUSTMENT_SATURATION, "the lobby over it");
            LobbyLook.Clear();
            Has(WorldShort.HALL, WorldShort.HALL_F, MapLook.ADJUSTMENT_SATURATION, "the map again");
        }

        /// The shaders' text has the twins' formulas and numbers.
        [Test]
        public void TheShadersDrawTheSums()
        {
            string curve = File.ReadAllText("Assets/WolfArena/Shaders/ShortCurve.hlsl"), look = File.ReadAllText("Assets/WolfArena/Shaders/WorldLook.hlsl"),
                glow = File.ReadAllText("Assets/WolfArena/Shaders/Resources/Glow.shader");
            Assert.That(curve, Does.Contain("return (c * (c * (c * half(1.88127) + half(0.353982)) + half(0.0602043)) + half(0.000119394)) / (c * half(1.30365) + half(1.0));"));
            Assert.That(look, Does.Contain("half3 c = (e * (e * _WorldShortA.x + _WorldShortA.y) + _WorldShortA.z)"));
            Assert.That(look, Does.Contain("/ (e * (e * _WorldShortA.w + _WorldShortB.x) + half(1.0));"));
            Assert.That(look, Does.Contain("return saturate(grey + (c - grey) * _WorldShortB.y);"));
            Assert.That(glow, Does.Contain("c = WorldShortTone(c + light - c * light * (half(1.0) / _GlowValues.w));"));
            Assert.That(glow, Does.Contain("_GlowEncoded > 0.5 ? c : WorldShortLinear(c)"));
        }
    }
}
