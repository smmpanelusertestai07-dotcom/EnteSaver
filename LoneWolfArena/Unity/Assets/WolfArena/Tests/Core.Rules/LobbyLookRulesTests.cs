// sp-lineup lane, tests only: LobbyLookRules, the lobby stage's look as lobby.gd has it: StageEnv's values (the tone map,
// the adjustment, the fog, the glow, the lights' specular), _apply_quality's choices per graphics level (STAGE_QUALITY's
// scale and MSAA, FXAA on LOW, the glow, the key light's shadow and its pass of its own, the motes, the 8-bit buffer on
// LOW) and the exponential fog's maths (fog_process).
using System;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class LobbyLookRulesTests
    {
        [Test]
        public void TheEnvironmentIsStageEnvs()
        {
            Assert.That((LobbyLookRules.TONEMAP_EXPOSURE, LobbyLookRules.TONEMAP_WHITE), Is.EqualTo((0.95f, 4f)), "FILMIC, 0.95, 4.0");
            Assert.That((LobbyLookRules.ADJUSTMENT_BRIGHTNESS, LobbyLookRules.ADJUSTMENT_CONTRAST, LobbyLookRules.ADJUSTMENT_SATURATION),
                Is.EqualTo((1f, 1.1f, 1.18f)), "brightness (default), contrast, saturation");
            Assert.That((LobbyLookRules.FOG_R, LobbyLookRules.FOG_G, LobbyLookRules.FOG_B), Is.EqualTo((0.74f, 0.86f, 0.94f)),
                "the haze: ours, a sunny day's light blue air (Tools/ported_from/look.txt, THE LOBBY'S YARD)");
            Assert.That((LobbyLookRules.FOG_LIGHT_ENERGY, LobbyLookRules.FOG_DENSITY, LobbyLookRules.FOG_SKY_AFFECT),
                Is.EqualTo((1f, 0.0045f, 0f)), "fog_light_energy (default), fog_density, fog_sky_affect");
            Assert.That((LobbyLookRules.GLOW_INTENSITY, LobbyLookRules.GLOW_BLOOM, LobbyLookRules.GLOW_HDR_THRESHOLD),
                Is.EqualTo((0.55f, 0.06f, 1f)), "glow_intensity, glow_bloom, glow_hdr_threshold");
            Assert.That((LobbyLookRules.LIGHT_SPECULAR, LobbyLookRules.FACE_LIGHT_SPECULAR), Is.EqualTo((0.5f, 0.3f)),
                "light_specular: the default, face_light()'s");
        }

        [Test]
        public void EachLevelDrawsWhatApplyQualityGivesIt()
        {
            // STAGE_QUALITY := [[0.85, MSAA_DISABLED], [1.0, MSAA_2X], [1.0, MSAA_2X], [1.0, MSAA_4X]]
            Assert.That(LobbyLookRules.LEVELS, Is.EqualTo(4));
            float[] scale = { 0.85f, 1f, 1f, 1f };
            int[] msaa = { 1, 2, 2, 4 };
            for (int g = 0; g < LobbyLookRules.LEVELS; g++)
            {
                Assert.That(LobbyLookRules.Scale3D(g), Is.EqualTo(scale[g]), "the 3D scale of level " + g);
                Assert.That(LobbyLookRules.Msaa(g), Is.EqualTo(msaa[g]), "MSAA of level " + g);
                Assert.That(LobbyLookRules.Fxaa(g), Is.EqualTo(g == 0), "FXAA only on LOW, level " + g);
                Assert.That(LobbyLookRules.Glow(g), Is.EqualTo(g >= 1), "the glow from MEDIUM up, level " + g);
                Assert.That(LobbyLookRules.KeyShadow(g), Is.EqualTo(g >= 1), "the key light's shadow from MEDIUM up, level " + g);
                Assert.That(LobbyLookRules.KeyHasItsOwnPass(g), Is.EqualTo(g >= 1), "a light with a shadow has a pass of its own, level " + g);
                Assert.That(LobbyLookRules.BufferClips(g), Is.EqualTo(g == 0), "no glow: the 8-bit buffer clips, level " + g);
                Assert.That(LobbyLookRules.Motes(g, true), Is.EqualTo(g >= 1), "the motes from MEDIUM up, level " + g);
                Assert.That(LobbyLookRules.Motes(g, false), Is.False, "VISUAL EFFECTS off drops the motes, level " + g);
            }
        }

        /// <summary>Unity's own (Tools/ported_from/lobby.txt): the stage's share of the screen, and never more than its lines, a
        /// step more than a match has.</summary>
        [TestCase(1080, new[] { 720, 900, 1080, 1080 })]
        [TestCase(1440, new[] { 720, 900, 1080, 1080 })]
        [TestCase(720, new[] { 612, 720, 720, 720 })]
        public void TheStageHasNoMoreLinesThanItsLevels(int shortSide, int[] lines)
        {
            for (int g = 0; g < LobbyLookRules.LEVELS; g++)
            {
                Assert.That(LobbyLookRules.Scale3D(g, shortSide) * shortSide, Is.EqualTo(lines[g]).Within(0.01f), "level " + g);
                Assert.That(LobbyLookRules.Scale3D(g, shortSide), Is.LessThanOrEqualTo(LobbyLookRules.Scale3D(g)), "its share, level " + g);
                Assert.That(LobbyLookRules.Lines(g), Is.GreaterThanOrEqualTo(ArenaLookRules.Lines(g)), "no less than a match, level " + g);
            }
        }

        [Test]
        public void ALevelOutOfRangeIsClamped()
        {
            // clampi(int(Game.settings.graphics), 0, STAGE_QUALITY.size() - 1)
            Assert.That(LobbyLookRules.Level(-3), Is.EqualTo(0));
            Assert.That(LobbyLookRules.Level(7), Is.EqualTo(3));
            Assert.That(LobbyLookRules.Level(long.MaxValue), Is.EqualTo(3));
            Assert.That(LobbyLookRules.Msaa(9), Is.EqualTo(4), "EXTREME's 4x");
            Assert.That(LobbyLookRules.Scale3D(-1), Is.EqualTo(0.85f), "LOW's scale");
            Assert.That(LobbyLookRules.Fxaa(-1) && !LobbyLookRules.Glow(-1), Is.True, "below LOW is LOW");
        }

        [Test]
        public void TheFogIsExponential()
        {
            // fog_process: 1 - exp(min(0.0, -length(vertex) * fog_density))
            Assert.That(LobbyLookRules.FogAmount(0f), Is.EqualTo(0f), "none at the camera");
            Assert.That(LobbyLookRules.FogAmount(-5f), Is.EqualTo(0f), "min(0, ...): never below none");
            Assert.That(LobbyLookRules.FogAmount(3.18f), Is.EqualTo(1.0 - Math.Exp(-3.18 * 0.0045)).Within(1e-6), "the hero, CAM_DIST away: 1.4 %");
            Assert.That(LobbyLookRules.FogAmount(96f), Is.EqualTo(0.35078).Within(1e-4), "the skyline's distance: a third");
            Assert.That(LobbyLookRules.FogAmount(1000f), Is.EqualTo(0.98889).Within(1e-4), "far away: nearly all fog");
            float last = 0f;
            for (int d = 1; d <= 400; d += 7)
            {
                float a = LobbyLookRules.FogAmount(d);
                Assert.That(a, Is.GreaterThan(last).And.LessThan(1f), "it grows with the distance, below 1 (" + d + " m)");
                last = a;
            }
        }
    }
}
