using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.UI.Tests
{
    /// <summary>The game's colours (design/STYLE_SPEC.txt): the numbers, and that every text reads on every ground it is used on: a
    /// contrast of 4.5 or better (WCAG's measure for text of any size), a translucent plate over the lightest and the darkest
    /// picture behind it.</summary>
    public class PaletteTests
    {
        const double READS = 4.5;

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        static double Linear(float v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

        static double Luminance(Color c) => 0.2126 * Linear(c.r) + 0.7152 * Linear(c.g) + 0.0722 * Linear(c.b);

        /// <summary>`top` (its alpha counts) on `under`.</summary>
        internal static Color Over(Color top, Color under) => new Color(top.r * top.a + under.r * (1f - top.a),
            top.g * top.a + under.g * (1f - top.a), top.b * top.a + under.b * (1f - top.a), 1f);

        /// <summary>The contrast of words on an opaque ground, 1 .. 21.</summary>
        internal static double Contrast(Color words, Color ground)
        {
            double a = Luminance(Over(words, ground)), b = Luminance(ground);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        static void Reads(string words, Color w, string ground, Color g)
        {
            double c = Contrast(w, g);
            TestContext.WriteLine(words + " on " + ground + ": " + c.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            Assert.That(c, Is.GreaterThanOrEqualTo(READS), words + " (" + Hex(w) + ") on " + ground + " (" + Hex(g) + ")");
        }

        [Test]
        public void TokensMatchTheStyleSpec()
        {
            Assert.That(Hex(Palette.Accent), Is.EqualTo("0FA69B"), "flood teal");
            Assert.That(Hex(Palette.AccentEdge), Is.EqualTo("0A6F68"));
            Assert.That(Hex(Palette.AccentLine), Is.EqualTo("3FE0C5"));
            Assert.That(Hex(Palette.PlayTop) + Hex(Palette.Play) + Hex(Palette.PlayFoot) + Hex(Palette.PlayLine), Is.EqualTo("45F0DA1FCDBB0C8379A8FFF0"), "PLAY's own teal");
            Assert.That(Hex(Palette.Gold), Is.EqualTo("F0A21C"), "marigold");
            Assert.That(Hex(Palette.GoldEdge), Is.EqualTo("A8660A"), "a coin's rim");
            Assert.That(Hex(Palette.Danger), Is.EqualTo("E8452C"), "vermilion");
            Assert.That(Hex(Palette.DangerFill), Is.EqualTo("B12F1A"));
            Assert.That(Hex(Palette.Bad), Is.EqualTo("FF7D66"));
            Assert.That(Hex(Palette.Ink), Is.EqualTo("0E2329"));
            Assert.That(Hex(Palette.PageTop), Is.EqualTo("0E2329"));
            Assert.That(Hex(Palette.PageBottom), Is.EqualTo("0A1A1F"));
            Assert.That(Hex(Palette.Card), Is.EqualTo("0E3B43"));
            Assert.That(Hex(Palette.Panel), Is.EqualTo("0E2329"));
            Assert.That(Hex(Palette.Row), Is.EqualTo("0E343B"));
            Assert.That(Hex(Palette.TabDark), Is.EqualTo("0A1B20"));
            Assert.That(Hex(Palette.ChatBg), Is.EqualTo("0B1C21"));
            Assert.That(Hex(Palette.Bubble), Is.EqualTo("0E2A31"));
            Assert.That(Hex(Palette.Light), Is.EqualTo("E3DAC5"));
            Assert.That(Hex(Palette.Text), Is.EqualTo("F3EBD8"), "cream");
            Assert.That(Hex(Palette.TextDim), Is.EqualTo("A9B3AE"));
            Assert.That((Hex(Palette.WaitTop), Hex(Palette.Wait), Hex(Palette.WaitText)), Is.EqualTo(("0B5A55", "0A4643", "9FB5AC")), "PLAY asleep");
            Assert.That(Palette.Panel.a, Is.EqualTo(0.9f));
            Assert.That(Palette.Row.a, Is.EqualTo(0.62f));
            Assert.That(Palette.TabDark.a, Is.EqualTo(0.92f));
        }

        /// <summary>The grounds words stand on: pages, cards, rows, tabs, plates over a picture.</summary>
        static Dictionary<string, Color> Grounds()
        {
            var g = new Dictionary<string, Color>
            {
                { "a page's top", Palette.PageTop }, { "a page's foot", Palette.PageBottom }, { "the page's glow", Over(UiKit.PAGE_GLOW, Palette.PageTop) },
                { "a card", Palette.Card }, { "the chat", Palette.ChatBg }, { "a chat message", Palette.Bubble },
            };
            foreach (var page in new[] { "a page's top", "a page's foot", "the page's glow" })
            {
                g["a row over " + page] = Over(Palette.Row, g[page]);
                g["a side tab over " + page] = Over(Palette.TabDark, g[page]);
                g["a dark button over " + page] = Over(UiColor.WithAlpha(Palette.Card, 0.92f), g[page]);
            }
            foreach (var (name, picture) in new[] { ("a white wall", Color.white), ("a dark corner", Color.black) })
            {
                g["a popup over " + name] = Over(Palette.Panel, picture);
                g["a plate over " + name] = Over(UiColor.WithAlpha(Palette.PageBottom, 0.86f), picture);
            }
            return g;
        }

        [Test]
        public void EveryTextReadsOnEveryDarkGround()
        {
            foreach (var ground in Grounds())
            {
                Reads("text", Palette.Text, ground.Key, ground.Value);
                Reads("quiet text", Palette.TextDim, ground.Key, ground.Value);
                Reads("small teal words", Palette.AccentLine, ground.Key, ground.Value);
                Reads("what went wrong", Palette.Bad, ground.Key, ground.Value);
                Reads("a mode's name", Palette.Amber, ground.Key, ground.Value);
            }
        }

        [Test]
        public void TheAccentIsAWordOnlyOnAPage()
        {
            // on a card its light tone has to be taken
            foreach (var page in new[] { Palette.PageTop, Palette.PageBottom, Over(UiKit.PAGE_GLOW, Palette.PageTop), Over(Palette.TabDark, Palette.PageTop) })
                Reads("the accent", Palette.Accent, "a page", page);
            Assert.That(Contrast(Palette.Accent, Palette.Card), Is.LessThan(READS), "(why there is AccentLine)");
        }

        /// <summary>PLAY is the brightest plate of the lobby and stays teal; its ink word reads on it, held too, and so does the cream
        /// one over a dimmed plate (PlayPlate: 47 % of its light) and over one that cannot be pressed.</summary>
        [Test]
        public void PlaysWordReadsOnItsOwnBrighterTeal()
        {
            foreach (var plate in new[] { Palette.PlayTop, Palette.Play })
            {
                Color.RGBToHSV(plate, out float hue, out _, out _);
                Assert.That(hue * 360f, Is.InRange(168f, 178f), "teal: what goes");
                Assert.That(Luminance(plate), Is.GreaterThan(Luminance(Palette.AccentTop)), "brighter than any other button");
                Reads("PLAY", Palette.Ink, "its plate", plate);
                Reads("PLAY held", Palette.Ink, "its plate", UiColor.Darkened(plate, UiKit.TEAL_PRESSED));
                Reads("a dimmed PLAY", Palette.Text, "its plate", new Color(plate.r * 0.47f, plate.g * 0.47f, plate.b * 0.47f));
            }
            Reads("a PLAY that waits", Palette.Text, "its plate", UiColor.Darkened(Palette.Accent, 0.35f));
        }

        [TestCase("primary")]
        [TestCase("light")]
        [TestCase("dark")]
        [TestCase("ghost")]
        [TestCase("danger")]
        public void AButtonsWordsReadInEveryState(string style)
        {
            using var fonts = new UiFonts();
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            try
            {
                var b = UiKit.Button("PLAY", 22, style);
                foreach (string state in new[] { "normal", "hover", "pressed" })
                {
                    var box = (StyleBoxFlat)b.GetThemeStyleboxOverride(state);
                    foreach (var page in new[] { Palette.PageTop, Palette.PageBottom })
                        Reads(style + " " + state, b.GetThemeColor(state == "normal" ? "font_color" : "font_" + state + "_color"), "its plate", Over(box.BgColor, page));
                }
            }
            finally
            {
                Services.Reset();
            }
        }

        /// <summary>A button that cannot be pressed is quiet, but what it would do can still be read: one plate and one word for every
        /// kind (they were each kind's own colour at 45 %, 1.3 on teal), on a page and over a bright picture.</summary>
        [TestCase("primary")]
        [TestCase("light")]
        [TestCase("dark")]
        [TestCase("ghost")]
        [TestCase("danger")]
        public void AButtonThatCannotBePressedStillReads(string style)
        {
            using var fonts = new UiFonts();
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            try
            {
                var b = UiKit.Button("PLAY", 22, style);
                var box = (StyleBoxFlat)b.GetThemeStyleboxOverride("disabled");
                foreach (var under in new[] { Palette.PageTop, Palette.PageBottom, Color.white })
                {
                    Reads(style + " word", b.GetThemeColor("font_disabled_color"), "its plate", Over(box.BgColor, under));
                    Reads(style + " picture", b.GetThemeColor("icon_disabled_color"), "its plate", Over(box.BgColor, under));
                }
                Assert.That(Hex(box.BgColor), Is.EqualTo("2B3A3F"));
                Assert.That((box.BorderWidthBottom, box.BorderWidthTop, box.BorderWidthLeft), Is.EqualTo((1, 1, 1)), "a thin edge all round, no foot: it does not stand up");
            }
            finally
            {
                Services.Reset();
            }
        }

        [Test]
        public void AnOpenTabIsTealAndAClosedOneQuiet()
        {
            using var fonts = new UiFonts();
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            try
            {
                UiButton open = UiKit.SideTab("SOUND", true), closed = UiKit.SideTab("SOUND", false);
                var plate = (StyleBoxFlat)open.GetThemeStyleboxOverride("normal");
                Assert.That(Hex(plate.BgColor), Is.EqualTo("0FA69B"));
                Assert.That((Hex(plate.BorderColor), plate.BorderWidthBottom), Is.EqualTo(("0A6F68", 3)), "on its darker foot");
                foreach (string state in new[] { "", "_hover", "_pressed" })
                {
                    string box = state == "" ? "normal" : state.Substring(1);
                    foreach (var page in new[] { Palette.PageTop, Palette.PageBottom })
                    {
                        Reads("the open tab's word", open.GetThemeColor("font" + state + "_color"), box, Over(((StyleBoxFlat)open.GetThemeStyleboxOverride(box)).BgColor, page));
                        Reads("a closed tab's word", closed.GetThemeColor("font" + state + "_color"), box, Over(((StyleBoxFlat)closed.GetThemeStyleboxOverride(box)).BgColor, page));
                    }
                }
                foreach (var tab in new[] { open, closed })
                    Assert.That(((StyleBoxFlat)tab.GetThemeStyleboxOverride("pressed")).BgColor,
                        Is.Not.EqualTo(((StyleBoxFlat)tab.GetThemeStyleboxOverride("normal")).BgColor), "a finger on it is seen");
                Color ground = Palette.PageTop;
                Assert.That(Contrast(plate.BgColor, Over(((StyleBoxFlat)closed.GetThemeStyleboxOverride("normal")).BgColor, ground)), Is.GreaterThan(4.0),
                    "one look tells which is open");
                Assert.That(((StyleBoxFlat)closed.GetThemeStyleboxOverride("normal")).BorderWidthBottom, Is.EqualTo(0), "a closed one has no edge");
            }
            finally
            {
                Services.Reset();
            }
        }

        /// <summary>PLAY asleep is quiet, and its word reads all the same: it is a big one (3 is WCAG's measure from 24 px on), on the lightest
        /// part of its plate too. Next to the search's plate nobody takes it for the one to press.</summary>
        [Test]
        public void ThePlateThatWaitsIsQuietAndItsBigWordReads()
        {
            Reads("its word", Palette.WaitText, "the plate over the water", Palette.Wait);
            Assert.That(Contrast(Palette.WaitText, Palette.WaitTop), Is.GreaterThanOrEqualTo(3.0));
            foreach (var plate in new[] { Palette.WaitTop, Palette.Wait })
                Assert.That(Contrast(Palette.Accent, plate), Is.GreaterThan(2.0), "the bright teal stands out from it");
        }

        [Test]
        public void ABadgesWordsRead()
        {
            Reads("ink", Palette.Ink, "teal", Palette.Accent);
            Reads("ink", Palette.Ink, "cream", Palette.Light);
            Reads("ink", Palette.Ink, "marigold", Palette.Gold);
            Reads("cream", Palette.Text, "deep vermilion", Palette.DangerFill);
            Reads("white", Color.white, "deep vermilion", Palette.DangerFill);
        }

        /// <summary>The number of new letters or messages reads on its red circle (InboxDraw.CountBox: INBOX's and the friends').</summary>
        [Test]
        public void ARedCountReads()
        {
            Reads("a count", UiKit.TEXT, "its circle", InboxDraw.CountBox().BgColor);
            Assert.That(Contrast(UiKit.TEXT, Palette.Bad), Is.LessThan(READS), "(why the circle has not the colour of the words that say what went wrong)");
        }

        static float Hue(Color c)
        {
            Color.RGBToHSV(c, out float h, out _, out _);
            return h * 360f;
        }

        /// <summary>The loud colours keep their meanings apart: what can be pressed is never the colour of a reward or of danger,
        /// not even for an eye that sees reds and greens alike (they differ in blue or in lightness too).</summary>
        [Test]
        public void AButtonIsNeverMistakenForARewardOrForDanger()
        {
            foreach (var (name, other) in new[] { ("a reward", Palette.Gold), ("danger", Palette.Danger), ("danger's words", Palette.Bad) })
                foreach (var teal in new[] { Palette.Accent, Palette.AccentLine, Palette.AccentEdge })
                {
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(Hue(teal), Hue(other))), Is.GreaterThan(90f), Hex(teal) + " and " + name);
                    Assert.That(teal.b - other.b > 0.05f || Mathf.Abs(teal.grayscale - other.grayscale) > 0.25f, Is.True,
                        Hex(teal) + " and " + name + ": the blue in them, or how light they are");
                }
        }
    }
}
