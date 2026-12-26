// The app's letters (Resources/Fonts: three cuts of one family, made by Tools/fonts/cut_letters.py): what every page counts on.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public sealed class LettersTests
    {
        /// <summary>What the app's own texts are written with, and the marks they may need: the rupee sign too, and the empty letter that
        /// Canvas2D puts after a backslash.</summary>
        const string LETTERS = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~"
            + "\u00b7\u00d7\u2013\u2014\u2018\u2019\u201c\u201d\u2022\u2026\u20b9\u200b";

        UiFonts fonts;

        [SetUp]
        public void MakeFonts()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
        }

        [TearDown]
        public void DropFonts()
        {
            Services.Reset();
            fonts.Dispose();
        }

        [Test]
        public void ThreeFilesAndNoMore()
        {
            var files = new[] { "number", "title", "ui_semibold" };
            Assert.That(Resources.LoadAll<Font>(UiFonts.FONT_DIR.TrimEnd('/')).Select(f => f.name).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(files), "the font files in the APK");
            Assert.That(UiFonts.FONT_FILES.Values.Distinct().OrderBy(n => n, StringComparer.Ordinal), Is.EqualTo(files), "each is drawn with");
            foreach (string kind in UiFonts.FONT_FILES.Keys)
                Assert.That(fonts.Style(kind), Is.EqualTo(FontStyle.Normal), kind + ": no made-up bold, no made-up slant");
        }

        /// <summary>One atlas of 1024 x 1024 a file is all the memory the letters take (1 MB each).</summary>
        [TestCase("bold")]
        [TestCase("heavy")]
        [TestCase("number")]
        public void EveryLetterIsThereAndAllStandInOnePicture(string kind)
        {
            FontAsset asset = fonts.FontAsset(kind);
            Assert.That(asset.TryAddCharacters(LETTERS, out string missing, false), Is.True, "missing: '" + missing + "'");
            Assert.That(asset.atlasTextures.Count(t => t != null), Is.EqualTo(1), "pictures of letters");
        }

        [TestCase("bold")]
        [TestCase("heavy")]
        [TestCase("number")]
        public void EveryDigitIsAsWideAsTheNext(string kind)
        {
            var metrics = new FontMetrics(fonts);
            FontAsset asset = fonts.FontAsset(kind);
            float zero = metrics.Width(asset, "0", 100f);
            Assert.That(zero, Is.GreaterThan(40f));
            foreach (char c in "123456789")
                Assert.That(metrics.Width(asset, c.ToString(), 100f), Is.EqualTo(zero).Within(0.01f), "the digit " + c);
        }

        /// <summary>A capital stands in the middle of its line, so a word stands in the middle of its plate; and a line is as high as it was in
        /// the first game's letters, which the pages were laid out with.</summary>
        [TestCase("bold", 1.276f)]
        [TestCase("heavy", 1.2f)]
        [TestCase("number", 1.433f)]
        public void ACapitalStandsInTheMiddleOfItsLine(string kind, float line)
        {
            var face = fonts.FontAsset(kind).faceInfo;
            float em = face.pointSize;
            Assert.That((face.ascentLine + face.descentLine) / em, Is.EqualTo(face.capLine / em).Within(0.015f), "as much above a capital as under it");
            Assert.That((face.ascentLine - face.descentLine) / em, Is.EqualTo(line).Within(0.015f), "a line's height");
        }

        /// <summary>The capitals of titles and buttons have their room (0.03 em after each) in the letters themselves; the numbers' file, cut
        /// from the same weight, has none.</summary>
        [Test]
        public void TheCapitalsOfATitleKeepTheirRoom()
        {
            var metrics = new FontMetrics(fonts);
            float with = metrics.Width(fonts.FontAsset("heavy"), "HOME", 100f), without = metrics.Width(fonts.FontAsset("number"), "HOME", 100f);
            Assert.That(with - without, Is.EqualTo(4f * 3f).Within(0.3f));
        }

        /// <summary>TextCore moves pairs such as LT and AV together, the kit's width does not count it: so a word is drawn at most as wide as
        /// it is measured, never wider than the room it was given.</summary>
        [TestCase("heavy", "VICTORY")]
        [TestCase("heavy", "PLAY TODAY")]
        [TestCase("bold", "LV 14  AVATAR VAULT")]
        [TestCase("bold", "Pick a name, a profile picture and a name card.")]
        [TestCase("number", "1,234,567")]
        public void NoWordIsDrawnWiderThanItIsMeasured(string kind, string words)
        {
            using var window = new GodotWindow(fonts);
            Label l = UiKit.Label(words, 40, Color.white, kind);
            window.Root.Add(l);
            window.LayOut();
            float drawn = l.MeasureTextSize(words, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
            float measured = UiKit.StringWidth(kind, words, 40);
            Assert.That(drawn, Is.LessThanOrEqualTo(measured + 1f), words);
            Assert.That(drawn, Is.GreaterThan(measured * 0.9f), words);
        }
    }
}
