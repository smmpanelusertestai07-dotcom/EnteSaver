// sp-lineup lane, tests only: ArenaLookRules, the match's look per graphics level as arena.gd apply_graphics and
// map_builder.gd apply_quality choose it (the 3D scale, MSAA, the sun's shadow and its shadow atlas, the directional
// soft-shadow filter, the glow and the 8-bit buffer without it) and _build_environment's glow values.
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

        [Test]
        public void ALevelOutOfRangeIsClamped()
        {
            Assert.That(ArenaLookRules.Level(-1), Is.EqualTo(0));
            Assert.That(ArenaLookRules.Level(12), Is.EqualTo(3));
            Assert.That(ArenaLookRules.Scale3D(-2), Is.EqualTo(0.7f), "LOW's scale");
            Assert.That(ArenaLookRules.ShadowAtlas(8), Is.EqualTo(4096), "EXTREME's atlas");
            Assert.That(ArenaLookRules.SunSoftFilter(8), Is.EqualTo(ArenaLookRules.SoftFilter.SoftMedium));
        }
    }
}
