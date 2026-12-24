// sp-lineup lane, tests only: ArenaLookRules, the match's look per graphics level as arena.gd apply_graphics and
// map_builder.gd apply_quality choose it (the 3D scale, MSAA, the sun's shadow and its shadow atlas, the directional
// soft-shadow filter, the glow and the 8-bit buffer without it) and _build_environment's glow values.
using System;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class ArenaLookRulesTests
    {
        [Test]
        public void TheGlowIsMapBuildersEnvironments()
        {
            Assert.That((ArenaLookRules.GLOW_INTENSITY, ArenaLookRules.GLOW_STRENGTH, ArenaLookRules.GLOW_BLOOM,
                ArenaLookRules.GLOW_HDR_THRESHOLD), Is.EqualTo((0.55f, 1f, 0f, 1.05f)),
                "glow_intensity, glow_strength, glow_bloom, glow_hdr_threshold");
        }

        [Test]
        public void EachLevelDrawsWhatApplyGraphicsGivesIt()
        {
            Assert.That(ArenaLookRules.LEVELS, Is.EqualTo(4));
            float[] scale = { 0.7f, 0.85f, 1f, 1f };
            int[] msaa = { 1, 1, 2, 2 };
            int[] atlas = { 2048, 2048, 2048, 4096 };
            for (int g = 0; g < ArenaLookRules.LEVELS; g++)
            {
                Assert.That(ArenaLookRules.Scale3D(g), Is.EqualTo(scale[g]), "scaling_3d_scale, level " + g);
                Assert.That(ArenaLookRules.Msaa(g), Is.EqualTo(msaa[g]), "msaa_3d 2x from HIGH up, level " + g);
                Assert.That(ArenaLookRules.SunShadow(g), Is.EqualTo(g >= 1), "the sun's shadow from MEDIUM up, level " + g);
                Assert.That(ArenaLookRules.ShadowAtlas(g), Is.EqualTo(atlas[g]), "the shadow atlas, level " + g);
                Assert.That(ArenaLookRules.SunSoftFilter(g),
                    Is.EqualTo(g >= 3 ? ArenaLookRules.SoftFilter.SoftMedium : ArenaLookRules.SoftFilter.SoftLow),
                    "SOFT_MEDIUM on EXTREME, else SOFT_LOW, level " + g);
                Assert.That(ArenaLookRules.Glow(g), Is.EqualTo(g >= 1), "the glow from MEDIUM up, level " + g);
                Assert.That(ArenaLookRules.BufferClips(g), Is.EqualTo(g == 0), "no glow: the 8-bit buffer, level " + g);
            }
        }

        /// <summary>Unity's own (Tools/ported_from/world.txt): a share of the screen, and never more than the level's lines.
        /// Two phones whose screens differ only in their pixels draw the same picture; a small screen is as before.</summary>
        [TestCase(1080, new[] { 540f / 1080f, 720f / 1080f, 900f / 1080f, 1f }, new[] { 540, 720, 900, 1080 })]
        [TestCase(1440, new[] { 540f / 1440f, 720f / 1440f, 900f / 1440f, 1080f / 1440f }, new[] { 540, 720, 900, 1080 })]
        [TestCase(720, new[] { 0.7f, 0.85f, 1f, 1f }, new[] { 504, 612, 720, 720 })]
        [TestCase(480, new[] { 0.7f, 0.85f, 1f, 1f }, new[] { 336, 408, 480, 480 })]
        [TestCase(0, new[] { 0.7f, 0.85f, 1f, 1f }, new[] { 0, 0, 0, 0 })]         // (the screen is not known: the share alone)
        public void ALevelDrawsNoMoreLinesThanItsOwn(int shortSide, float[] scale, int[] lines)
        {
            Assert.That(new[] { ArenaLookRules.Lines(0), ArenaLookRules.Lines(1), ArenaLookRules.Lines(2), ArenaLookRules.Lines(3) },
                Is.EqualTo(new[] { 540, 720, 900, 1080 }));
            for (int g = 0; g < ArenaLookRules.LEVELS; g++)
            {
                float got = ArenaLookRules.Scale3D(g, shortSide);
                Assert.That(got, Is.EqualTo(scale[g]).Within(1e-6f), "level " + g);
                Assert.That(got * shortSide, Is.EqualTo(lines[g]).Within(0.01f), "the lines of level " + g);
                Assert.That(got, Is.LessThanOrEqualTo(ArenaLookRules.Scale3D(g)), "never more than its share, level " + g);
            }
        }

        /// <summary>How small a slow phone may draw a level: 0.6 of the level's own size, never under 400 lines, a whole number
        /// of steps (0.05 of it) below, and never more than the level itself.</summary>
        [TestCase(1.0, 1080, 648)]                     // EXTREME on a 1080 screen
        [TestCase(900.0 / 1080.0, 1080, 540)]          // HIGH
        [TestCase(720.0 / 1080.0, 1080, 432)]          // MEDIUM
        [TestCase(540.0 / 1080.0, 1080, 405)]          // LOW: 0.6 of it would be 324; five steps of 27 leave 405
        [TestCase(0.7, 720, 403.2)]                    // LOW on a 720 screen: 302; four steps of 25.2
        [TestCase(1.0, 720, 432)]
        [TestCase(0.7, 480, 336)]                      // a level of fewer than 400 lines stays as it is
        public void ASlowPhoneDrawsNoFewerThanFourHundredLines(double own, int shortSide, double lines)
        {
            Assert.That(PictureSize.LEAST_LINES, Is.EqualTo(400));
            double floor = PictureSize.Floor(own, 0.6, 0.05, shortSide);
            Assert.That(floor * shortSide, Is.EqualTo(lines).Within(0.01));
            double steps = (own - floor) / (own * 0.05);
            Assert.That(steps, Is.EqualTo(Math.Round(steps)).Within(1e-6), "whole steps");
            Assert.That(PictureSize.Floor(own, 0.6, 0.05, 0), Is.EqualTo(own * 0.6).Within(1e-9), "a screen that is not known");
        }

        /// <summary>Unity's own (Tools/ported_from/world.txt): EXTREME's big shadow map and its finer filter only on a phone that
        /// holds them; every other level, and every other phone, has at most 2048 texels and the plain soft filter.</summary>
        [Test]
        public void TheBigShadowIsExtremesOnAPhoneThatHoldsIt()
        {
            for (int g = 0; g < ArenaLookRules.LEVELS; g++)
            {
                Assert.That(ArenaLookRules.SunShadowMap(g, true), Is.EqualTo(ArenaLookRules.ShadowAtlas(g)), "a strong phone, level " + g);
                Assert.That(ArenaLookRules.SunShadowFilter(g, true), Is.EqualTo(ArenaLookRules.SunSoftFilter(g)));
                Assert.That(ArenaLookRules.SunShadowMap(g, false), Is.EqualTo(2048), "any other phone, level " + g);
                Assert.That(ArenaLookRules.SunShadowFilter(g, false), Is.EqualTo(ArenaLookRules.SoftFilter.SoftLow));
            }
        }

        /// <summary>Unity's own: the lamps besides the sun that one object is lit by, at every pixel of it. The sky's fill light is
        /// always one, and only EXTREME has others, three of the shots and the blasts; the lobby's hero stands in five on every
        /// level.</summary>
        [Test]
        public void AnObjectTakesTheFillLightAloneAndOnExtremeThreeLampsOfShotsBesides()
        {
            int[] lamps = { 1, 1, 1, 4 };
            for (int g = 0; g < ArenaLookRules.LEVELS; g++)
                Assert.That(ArenaLookRules.Lamps(g), Is.EqualTo(lamps[g]), "level " + g);
            Assert.That(ArenaLookRules.Lamps(9), Is.EqualTo(4), "EXTREME's");
            Assert.That(LobbyLookRules.LAMPS, Is.EqualTo(5), "key, two rims, fill, face");
        }

        [Test]
        public void ALevelOutOfRangeIsClamped()
        {
            Assert.That(ArenaLookRules.Level(-1), Is.EqualTo(0));
            Assert.That(ArenaLookRules.Scale3D(-2, 1080), Is.EqualTo(0.5f), "LOW's");
            Assert.That(ArenaLookRules.Lines(9), Is.EqualTo(1080), "EXTREME's");
            Assert.That(ArenaLookRules.Level(12), Is.EqualTo(3));
            Assert.That(ArenaLookRules.Scale3D(-2), Is.EqualTo(0.7f), "LOW's scale");
            Assert.That(ArenaLookRules.ShadowAtlas(8), Is.EqualTo(4096), "EXTREME's atlas");
            Assert.That(ArenaLookRules.SunSoftFilter(8), Is.EqualTo(ArenaLookRules.SoftFilter.SoftMedium));
        }
    }
}
