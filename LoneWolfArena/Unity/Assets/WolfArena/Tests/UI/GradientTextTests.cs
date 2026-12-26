// loading.gd gradient_text_material (UI/Screens/Results/GradientText.cs): the results' big title fades from the first to the
// second colour of its kind as the live game's shader draws it, whatever a letter's corners reach over it.
using System;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public sealed class GradientTextTests
    {
        // the title (results_screen.gd: 80 px, 118 of the fade in a 96 px line): its capitals, between their top edge and the baseline
        const float HEIGHT = 118f, TOP = 20.7f, BASE = 75.5f;

        /// The shader's own line: smoothstep(0.25, 0.8, clamp(y / height, 0, 1)).
        [TestCase(0f, 0f)]
        [TestCase(29.5f, 0f)]
        [TestCase(45.725f, 0.15625f)]
        [TestCase(61.95f, 0.5f)]
        [TestCase(78.175f, 0.84375f)]
        [TestCase(94.4f, 1f)]
        [TestCase(200f, 1f)]
        public void TheCurveIsTheShaders(float y, float mix) =>
            Assert.That(GradientText.Mix(y, HEIGHT), Is.EqualTo(mix).Within(1e-4f));

        [TestCase("victory")]
        [TestCase("defeat")]
        [TestCase("draw")]
        [TestCase("invalid")]
        public void ALetterFadesFromTheFirstColourToTheSecondAsInTheLiveGame(string kind)
        {
            Color[] pal = ResultsRules.Palette(kind);
            var fade = new GradientText(pal[0], pal[1], HEIGHT, TOP, BASE);
            // a letter's quad: a little higher and lower than the letter, the italic's top corners further right (bottom left, top left, top
            // right, bottom right)
            var quad = new NativeArray<Vertex>(4, Allocator.Temp);
            float high = TOP - 9f, low = BASE + 9f;
            quad[0] = Corner(100f, low);
            quad[1] = Corner(114f, high);
            quad[2] = Corner(154f, high);
            quad[3] = Corner(140f, low);
            fade.Paint(quad);
            Color upper = quad[1].tint, lower = quad[0].tint;
            Assert.That((Color)quad[2].tint, Is.EqualTo(upper), "level across the letter");
            Assert.That((Color)quad[3].tint, Is.EqualTo(lower));
            Assert.That(quad[0].tint.a, Is.EqualTo(204), "the letter's own alpha stays");
            Assert.That(quad[0].position, Is.EqualTo(new Vector3(100f, low, Vertex.nearZ)), "nothing moves");
            float worst = 0f, sum = 0f;
            for (float y = TOP; y <= BASE; y += 1f)
            {
                Color godot = Color.Lerp(pal[0], pal[1], GradientText.Mix(y, HEIGHT));
                Color here = Color.Lerp(upper, lower, (y - high) / (low - high));
                float off = Mathf.Max(Mathf.Abs(here.r - godot.r), Mathf.Max(Mathf.Abs(here.g - godot.g), Mathf.Abs(here.b - godot.b)));
                worst = Mathf.Max(worst, off);
                sum += off / (BASE - TOP + 1f);
            }
            Assert.That(worst, Is.LessThan(0.12f), "a channel's furthest from the live game's");
            Assert.That(sum, Is.LessThan(0.055f), "and over the letter");
        }

        static Vertex Corner(float x, float y) =>
            new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = new Color32(255, 255, 255, 204) };

        /// The letters are where the title's fade is fitted: the title font's capitals and its line at 80 px.
        [Test]
        public void TheTitlesCapitalsStandWhereItsFadeIsFitted()
        {
            using (var fonts = new UiFonts())
            {
                var face = fonts.FontAsset("heavy").faceInfo;
                float scale = 80f / face.pointSize;
                Assert.That((face.ascentLine - face.descentLine) * scale, Is.EqualTo(96f).Within(0.6f), "one line fills the title's box, y 52 to 148");
                Assert.That(face.ascentLine * scale, Is.EqualTo(ResultsRules.TITLE_BASE).Within(0.6f));
                Assert.That((face.ascentLine - face.capLine) * scale, Is.EqualTo(ResultsRules.TITLE_TOP).Within(0.6f));
            }
            Assert.That(ResultsRules.TITLE_TOP, Is.EqualTo(TOP));
            Assert.That(ResultsRules.TITLE_BASE, Is.EqualTo(BASE));
        }
    }
}
