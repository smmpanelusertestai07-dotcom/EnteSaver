// Chars lane, tests only: character_model.gd's gait and its AnimationTree (CharacterGait, GodotBlendSpace,
// CharacterAnimTree) as Godot 4.7 evaluates them: the blend spaces' weights, which clips run and which stand still,
// the one-shots' fades, the filtered layers. The expected numbers are worked out by hand from character_model.gd's
// constants and Godot's scene/animation code.
using System;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class CharacterAnimTreeTests
    {
        const double Dt = 1.0 / 60.0;
        const double Eps = 1e-4;

        // ---------------------------------------------------------------- gait

        [Test]
        public void TheGaitSpeedsAreCharacterModelGds()
        {
            GVec2 stand = CharacterGait.GaitSpeeds(Stance.Stand, CharacterGait.RUNX_AUTHORED);
            Assert.That(stand.x, Is.EqualTo(5.0f));
            Assert.That(stand.y, Is.EqualTo((float)(4.05 * 0.6)));
            GVec2 crouch = CharacterGait.GaitSpeeds(Stance.Crouch, CharacterGait.RUNX_AUTHORED);
            Assert.That(crouch.x, Is.EqualTo(1.0f));
            Assert.That(crouch.y, Is.EqualTo((float)(2.35 * 0.6)));
            GVec2 prone = CharacterGait.GaitSpeeds(Stance.Prone, CharacterGait.RUNX_AUTHORED);
            Assert.That(prone.x, Is.EqualTo(0.3f));
            Assert.That(prone.y, Is.EqualTo(0.3f));
        }

        [Test]
        public void TheGaitWeightReachesOneAtSixTenthsOfTheStancesSpeed()
        {
            const double run = CharacterGait.RUNX_AUTHORED;
            Assert.That(CharacterGait.GaitWeight(0.0, Stance.Stand, run), Is.EqualTo(0.0));
            Assert.That(CharacterGait.GaitWeight(1.215, Stance.Stand, run), Is.EqualTo(0.5).Within(1e-6));
            Assert.That(CharacterGait.GaitWeight(4.05, Stance.Stand, run), Is.EqualTo(1.0));
            Assert.That(CharacterGait.GaitWeight(0.705, Stance.Crouch, run), Is.EqualTo(0.5).Within(1e-6));
            Assert.That(CharacterGait.GaitWeight(0.15, Stance.Prone, run), Is.EqualTo(0.5).Within(1e-6));
        }

        [Test]
        public void TheGaitScaleCoversTheRealSpeedAndEasesToOneAtRest()
        {
            const double run = CharacterGait.RUNX_AUTHORED;
            Assert.That(CharacterGait.GaitScale(0.0, Stance.Stand, run), Is.EqualTo(1.0));
            // a full run: 4.05 m/s over runx's 5.0
            Assert.That(CharacterGait.GaitScale(4.05, Stance.Stand, run), Is.EqualTo(0.81).Within(1e-6));
            // a slow walk: the scale of the full-weight speed (2.43 / 5), half eased back to 1
            Assert.That(CharacterGait.GaitScale(0.2, Stance.Stand, run), Is.EqualTo(1.0 + (2.43 / 5.0 - 1.0) * 0.5).Within(1e-6));
            Assert.That(CharacterGait.GaitScale(1.6, Stance.Crouch, run), Is.EqualTo(1.6).Within(1e-6));
            Assert.That(CharacterGait.GaitScale(0.7, Stance.Prone, run), Is.EqualTo(0.7 / 0.3).Within(1e-6));
            // every gun's crawl, the fists' too: the feet keep up with the body
            foreach (double crawl in new[] { 1.11, FighterMotion.PRONE_SPEED, 1.40 })
                Assert.That(CharacterGait.GaitScale(crawl, Stance.Prone, run) * CharacterGait.PRONE_AUTHORED, Is.EqualTo(crawl).Within(1e-6), "a crawl of " + crawl);
            // (at most 3.5, a crawl 4.8)
            Assert.That(CharacterGait.GaitScale(4.0, Stance.Crouch, run), Is.EqualTo(3.5));
            Assert.That(CharacterGait.GaitScale(2.0, Stance.Prone, run), Is.EqualTo(4.8));
            // (on the way down to the floor and up from it the slower the higher he is, whatever his speed)
            Assert.That(CharacterGait.GaitScale(4.05, Stance.Prone, run, 0.8), Is.EqualTo(3.0).Within(1e-6));
            Assert.That(CharacterGait.GaitScale(0.7, Stance.Prone, run, 0.2), Is.EqualTo(1.5).Within(1e-6));
            Assert.That(CharacterGait.GaitScale(0.6, Stance.Prone, run, 0.9), Is.EqualTo(2.0).Within(1e-6));
        }

        [Test]
        public void TheLocalVelocityIsInTheModelsFrame()
        {
            // facing Godot's -Z (yaw 0): forward is -Z, right +X
            GVec2 fwd = CharacterGait.LocalVelocity(new GVec3(0f, 0f, -3f), 0.0);
            Assert.That(fwd.x, Is.EqualTo(0f).Within(1e-6));
            Assert.That(fwd.y, Is.EqualTo(3f).Within(1e-6));
            GVec2 right = CharacterGait.LocalVelocity(new GVec3(2f, 0f, 0f), 0.0);
            Assert.That(right.x, Is.EqualTo(2f).Within(1e-6));
            Assert.That(right.y, Is.EqualTo(0f).Within(1e-6));
            // turned a quarter left (yaw +pi/2: facing -X), moving along -X is forward
            GVec2 turned = CharacterGait.LocalVelocity(new GVec3(-3f, 0f, 0f), Math.PI / 2.0);
            Assert.That(turned.x, Is.EqualTo(0f).Within(1e-6));
            Assert.That(turned.y, Is.EqualTo(3f).Within(1e-6));
        }

        // ---------------------------------------------------------------- blend spaces

        static float[] Weights2D(float x, float y)
        {
            var w = new float[5];
            GodotBlendSpace.Weights2D(new GVec2(x, y), GodotBlendSpace.Diamond, GodotBlendSpace.DiamondTriangles, w);
            return w;
        }

        [Test]
        public void TheDiamondsCentreIsTheIdleAndItsCornersTheRuns()
        {
            Assert.That(Weights2D(0f, 0f), Is.EqualTo(new[] { 1f, 0f, 0f, 0f, 0f }));
            Assert.That(Weights2D(0f, 1f), Is.EqualTo(new[] { 0f, 1f, 0f, 0f, 0f }));
            Assert.That(Weights2D(0f, -1f), Is.EqualTo(new[] { 0f, 0f, 1f, 0f, 0f }));
            Assert.That(Weights2D(-1f, 0f), Is.EqualTo(new[] { 0f, 0f, 0f, 1f, 0f }));
            Assert.That(Weights2D(1f, 0f), Is.EqualTo(new[] { 0f, 0f, 0f, 0f, 1f }));
        }

        [Test]
        public void InsideTheDiamondTheWeightsAreBarycentric()
        {
            float[] w = Weights2D(0.25f, 0.25f);
            Assert.That(w[0], Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(w[1], Is.EqualTo(0.25f).Within(1e-6));
            Assert.That(w[4], Is.EqualTo(0.25f).Within(1e-6));
            Assert.That(w[2] + w[3], Is.EqualTo(0f));
            float[] walk = Weights2D(0f, 0.5f);
            Assert.That(walk[0], Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(walk[1], Is.EqualTo(0.5f).Within(1e-6));
        }

        [Test]
        public void ADiagonalRunOutsideTheDiamondTakesTheClosestEdge()
        {
            float h = (float)Math.Sqrt(0.5);
            float[] w = Weights2D(h, h);
            Assert.That(w[1], Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(w[4], Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(w[0] + w[2] + w[3], Is.EqualTo(0f));
            float[] backLeft = Weights2D(-1f, -1f);
            Assert.That(backLeft[2], Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(backLeft[3], Is.EqualTo(0.5f).Within(1e-6));
        }

        [Test]
        public void TheProneSpaceIsLinearAndHoldsItsEnds()
        {
            float[] points = { 0f, 1f };
            var w = new float[2];
            GodotBlendSpace.Weights1D(0.0, points, w);
            Assert.That(w, Is.EqualTo(new[] { 1f, 0f }));
            GodotBlendSpace.Weights1D(0.25, points, w);
            Assert.That(w[0], Is.EqualTo(0.75f).Within(1e-6));
            Assert.That(w[1], Is.EqualTo(0.25f).Within(1e-6));
            GodotBlendSpace.Weights1D(1.0, points, w);
            Assert.That(w, Is.EqualTo(new[] { 0f, 1f }));
            GodotBlendSpace.Weights1D(1.5, points, w);
            Assert.That(w, Is.EqualTo(new[] { 0f, 1f }));
            GodotBlendSpace.Weights1D(-0.5, points, w);
            Assert.That(w, Is.EqualTo(new[] { 1f, 0f }));
        }

        // ---------------------------------------------------------------- the tree

        static T Started()
        {
            var t = new T();
            t.Process(Dt);
            return t;
        }

        static void Run(T t, int frames)
        {
            for (int i = 0; i < frames; i++)
                t.Process(Dt);
        }

        static float BaseSum(T t)
        {
            float sum = 0f;
            for (int c = 0; c < T.ClipCount; c++)
                if (T.ClipLayer[c] == T.LayerBase)
                    sum += t.ClipWeight(c);
            return sum;
        }

        [Test]
        public void TheClipsAndLayersAreCharacterModelGds()
        {
            Assert.That(T.ClipNames.Length, Is.EqualTo(T.ClipCount));
            Assert.That(T.DefaultLengths.Length, Is.EqualTo(T.ClipCount));
            Assert.That(T.ClipLayer.Length, Is.EqualTo(T.ClipCount));
            var t = new T();
            Assert.That(t.Loops(T.Idle) && t.Loops(T.RunFwd) && t.Loops(T.Sprint) && t.Loops(T.Heal), Is.True);
            Assert.That(t.Loops(T.CrouchMove) && t.Loops(T.ProneMove) && t.Loops(T.CarryIdle), Is.True);
            Assert.That(t.Loops(T.JumpAir) || t.Loops(T.JumpLand) || t.Loops(T.Reload) || t.Loops(T.FistsA), Is.False);
            // the filters with their fingers: 15 a hand
            Assert.That(T.LayerBones(T.LayerBase), Is.Empty);
            Assert.That(T.LayerBones(T.LayerCarry).Length, Is.EqualTo(8 + 30));
            Assert.That(T.LayerBones(T.LayerFists).Length, Is.EqualTo(6 + 30));
            Assert.That(T.LayerBones(T.LayerPump).Length, Is.EqualTo(4 + 15));
            Assert.That(T.LayerBones(T.LayerReload).Length, Is.EqualTo(13 + 30));
            Assert.That(T.LayerBones(T.LayerHeal), Does.Contain("spine_01").And.Contain("pinky_03_r"));
            Assert.That(T.LayerBones(T.LayerPump), Does.Contain("index_02_l").And.Not.Contain("hand_r"));
        }

        [Test]
        public void AtRestTheIdleHasTheWholeBody()
        {
            T t = Started();
            Run(t, 10);
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(1f));
            Assert.That(BaseSum(t), Is.EqualTo(1f).Within(Eps));
            Assert.That(t.LayerWeight(T.LayerBase), Is.EqualTo(1f));
            for (int l = 1; l < T.LayerCount; l++)
                Assert.That(t.LayerWeight(l), Is.EqualTo(0f), "layer " + l);
        }

        [Test]
        public void TheFirstFrameSeeksEveryClipToItsStart()
        {
            var t = new T();
            t.Process(0.5);
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(0.0));
            t.Process(0.5);
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(0.5).Within(1e-9));
            t.LocoScale = 2.0;
            t.Process(0.1);
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(0.7).Within(1e-9));
            // the idle (2 s) loops
            t.Process(1.5);
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(1.7).Within(1e-9));
        }

        [Test]
        public void TheLocoSpacesRunsKeepStepAtWeightZero()
        {
            T t = Started();
            t.LocoPosition = new GVec2(0f, 1f);
            t.LocoScale = 0.92;
            Run(t, 30);
            Assert.That(t.ClipWeight(T.RunFwd), Is.EqualTo(1f));
            Assert.That(t.ClipWeight(T.RunBack) + t.ClipWeight(T.RunLeft) + t.ClipWeight(T.RunRight), Is.EqualTo(0f));
            // sync: every run moves at the space's pace, so a turn blends legs in step
            double expected = GMath.Fposmod(30 * Dt * 0.92, 18 / 30.0);
            Assert.That(t.ClipTime(T.RunFwd), Is.EqualTo(expected).Within(1e-9));
            Assert.That(t.ClipTime(T.RunBack), Is.EqualTo(expected).Within(1e-9));
            Assert.That(t.ClipTime(T.RunLeft), Is.EqualTo(expected).Within(1e-9));
            // the idle point (a Blend2 inside: no sync) stands still at weight zero
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(0.0));
        }

        [Test]
        public void AWalkBlendsTheIdleWithTheRun()
        {
            T t = Started();
            t.LocoPosition = new GVec2(0f, 0.5f);
            Run(t, 5);
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(t.ClipWeight(T.RunFwd), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(5 * Dt).Within(1e-9));
            Assert.That(BaseSum(t), Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void AStanceOutOfTheBlendStandsStill()
        {
            T t = Started();
            Run(t, 20);
            // crouch_blend at 0: the crouch space has no weight, so Godot gives it no time
            Assert.That(t.ClipTime(T.CrouchIdle), Is.EqualTo(0.0));
            Assert.That(t.ClipTime(T.ProneIdle), Is.EqualTo(0.0));
            Assert.That(t.ClipTime(T.Sprint), Is.EqualTo(0.0));
            t.CrouchBlend = 0.5;
            t.CrouchScale = 2.0;
            Run(t, 6);
            Assert.That(t.ClipTime(T.CrouchIdle), Is.EqualTo(6 * Dt * 2.0).Within(1e-9));
            Assert.That(t.ClipWeight(T.CrouchIdle), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(0.5f).Within(Eps));
        }

        [Test]
        public void TheStanceBlendsShareTheBaseInTheTreesOrder()
        {
            T t = Started();
            t.LocoPosition = new GVec2(0f, 1f);
            t.SprintBlend = 0.25;
            Run(t, 2);
            Assert.That(t.ClipWeight(T.Sprint), Is.EqualTo(0.25f).Within(Eps));
            Assert.That(t.ClipWeight(T.RunFwd), Is.EqualTo(0.75f).Within(Eps));
            t.CrouchBlend = 1.0;
            t.CrouchPosition = new GVec2(1f, 1f);
            Run(t, 2);
            // (the four crouch points play crouch_fwd: the edge's two have it all)
            Assert.That(t.ClipWeight(T.CrouchMove), Is.EqualTo(1f).Within(Eps));
            Assert.That(t.ClipWeight(T.Sprint) + t.ClipWeight(T.RunFwd), Is.EqualTo(0f).Within(Eps));
            t.ProneBlend = 1.0;
            t.PronePosition = 0.5;
            t.AirBlend = 0.5;
            Run(t, 2);
            Assert.That(t.ClipWeight(T.JumpAir), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(t.ClipWeight(T.ProneIdle), Is.EqualTo(0.25f).Within(Eps));
            Assert.That(t.ClipWeight(T.ProneMove), Is.EqualTo(0.25f).Within(Eps));
            Assert.That(BaseSum(t), Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void TheCarryIdleIsTheRelaxedRestPoint()
        {
            T t = Started();
            t.IdleCarry = 1.0;
            Run(t, 10);
            Assert.That(t.ClipWeight(T.CarryIdle), Is.EqualTo(1f));
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(0f));
            Assert.That(t.ClipTime(T.CarryIdle), Is.EqualTo(10 * Dt).Within(1e-9));
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(0.0));
        }

        /// (the carry's arms are the aim's in the app: both hands round a gun, Tools/ported_from/body.txt)
        [Test]
        public void EveryNodePlaysItsGodotClipButTheCarrysArmsPlayTheAim()
        {
            for (int c = 0; c < T.ClipCount; c++)
                Assert.That(T.Played(c), Is.EqualTo(c == T.CarryA || c == T.CarryB ? "idle" : T.ClipNames[c]));
        }

        [Test]
        public void TheFilteredBlendsAreLayersWithTheirAmounts()
        {
            T t = Started();
            t.CarryBlend = 0.4;
            t.CarrySwing = 0.25;
            t.FistsBlend = 1.0;
            t.FistsMove = 0.5;
            t.FistsSwing = 0.5;
            t.HealBlend = 1.0;
            Run(t, 3);
            Assert.That(t.LayerWeight(T.LayerCarry), Is.EqualTo(0.4f).Within(Eps));
            Assert.That(t.ClipWeight(T.CarryA), Is.EqualTo(0.75f).Within(Eps));
            Assert.That(t.ClipWeight(T.CarryB), Is.EqualTo(0.25f).Within(Eps));
            Assert.That(t.LayerWeight(T.LayerFists), Is.EqualTo(1f));
            Assert.That(t.ClipWeight(T.FistsRest), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(t.ClipWeight(T.FistsA), Is.EqualTo(0.25f).Within(Eps));
            Assert.That(t.ClipWeight(T.FistsB), Is.EqualTo(0.25f).Within(Eps));
            Assert.That(t.LayerWeight(T.LayerHeal), Is.EqualTo(1f));
            Assert.That(t.ClipWeight(T.Heal), Is.EqualTo(1f));
            Assert.That(t.ClipTime(T.Heal), Is.EqualTo(3 * Dt).Within(1e-9));
            // the heal covers the upper body only: the legs' idle runs on
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(3 * Dt).Within(1e-9));
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(1f));
        }

        [Test]
        public void AFilteredBlendAtZeroStandsStill()
        {
            T t = Started();
            Run(t, 10);
            Assert.That(t.ClipTime(T.Heal), Is.EqualTo(0.0));
            Assert.That(t.ClipTime(T.CarryA), Is.EqualTo(0.0));
            Assert.That(t.ClipTime(T.FistsRest), Is.EqualTo(0.0));
        }

        [Test]
        public void AnUpperOneShotFadesInPlaysAndFadesOutWithItsEnd()
        {
            T t = Started();
            Run(t, 5);
            t.Fire(T.ShotReload);
            t.Process(Dt);   // the start: seeks the clip to 0, weight CMP_EPSILON (its first key counts)
            Assert.That(t.ShotActive(T.ShotReload), Is.True);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo((float)GMath.CMP_EPSILON));
            Assert.That(t.ClipTime(T.Reload), Is.EqualTo(0.0));
            Assert.That(t.ClipWeight(T.Reload), Is.EqualTo(1f));
            t.Process(Dt);   // the fade-in starts counting after the start frame
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo((float)GMath.CMP_EPSILON));
            Assert.That(t.ClipTime(T.Reload), Is.EqualTo(Dt).Within(1e-9));
            t.Process(Dt);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo((float)(Dt / 0.12)).Within(Eps));
            Run(t, 6);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo((float)(7 * Dt / 0.12)).Within(Eps));
            t.Process(Dt);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo(1f));
            // the base under it runs on (FILTER_BLEND keeps the legs)
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(1f));
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(15 * Dt).Within(1e-9));
            // reload is 2 s: 0.18 s before its end it starts fading out, and the fade ends with it
            Run(t, 101);     // frame 110 after the start: 1.833 s in, 0.167 s left
            Assert.That(t.ClipTime(T.Reload), Is.EqualTo(110 * Dt).Within(1e-9));
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo(1f));
            t.Process(Dt);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo((float)((10 * Dt) / 0.18)).Within(Eps));
            Run(t, 8);
            Assert.That(t.ShotActive(T.ShotReload), Is.True);
            t.Process(Dt);   // its last frame: at its end
            Assert.That(t.ClipTime(T.Reload), Is.EqualTo(2.0).Within(1e-9));
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo((float)(Dt / 0.18)).Within(Eps));
            Assert.That(t.ShotActive(T.ShotReload), Is.False);
            t.Process(Dt);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo(0f));
        }

        [Test]
        public void AShotsTimeScaleShortensIt()
        {
            T t = Started();
            t.ShotScale[T.ShotReload] = 2.0;
            t.Fire(T.ShotReload);
            t.Process(Dt);
            Run(t, 59);
            Assert.That(t.ShotActive(T.ShotReload), Is.True);
            Assert.That(t.ClipTime(T.Reload), Is.EqualTo(2 * 59 * Dt).Within(1e-9));
            t.Process(Dt);
            Assert.That(t.ShotActive(T.ShotReload), Is.False);
        }

        [Test]
        public void AFadeOutRequestEndsTheShotOverItsFadeOutTime()
        {
            T t = Started();
            t.Fire(T.ShotReload);
            Run(t, 30);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo(1f));
            t.FadeOut(T.ShotReload);
            t.Process(Dt);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo(1f));
            t.Process(Dt);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo((float)((0.18 - Dt) / 0.18)).Within(Eps));
            Run(t, 9);
            Assert.That(t.ShotActive(T.ShotReload), Is.True);
            t.Process(Dt);
            Assert.That(t.ShotActive(T.ShotReload), Is.False);
            Assert.That(t.LayerWeight(T.LayerReload), Is.LessThanOrEqualTo((float)GMath.CMP_EPSILON));
            t.Process(Dt);
            Assert.That(t.LayerWeight(T.LayerReload), Is.EqualTo(0f));
        }

        [Test]
        public void TheLandingCoversTheWholeBodyAndStopsTheBaseUnderIt()
        {
            T t = Started();
            Run(t, 3);
            t.Fire(T.ShotJumpLand);
            t.Process(Dt);
            t.Process(Dt);
            Assert.That(t.ClipWeight(T.JumpLand), Is.EqualTo((float)GMath.CMP_EPSILON).Within(1e-7));
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(1f));
            t.Process(Dt);
            Assert.That(t.ClipWeight(T.JumpLand), Is.EqualTo((float)(Dt / 0.05)).Within(Eps));
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo((float)(1.0 - Dt / 0.05)).Within(Eps));
            Assert.That(BaseSum(t), Is.EqualTo(1f).Within(Eps));
            Run(t, 2);
            Assert.That(t.ClipWeight(T.JumpLand), Is.EqualTo(1f));
            double idle = t.ClipTime(T.Idle);
            Run(t, 3);
            // (the base's tracks all have weight 0: Godot gives it no time)
            Assert.That(t.ClipTime(T.Idle), Is.EqualTo(idle));
            Assert.That(t.LayerWeight(T.LayerBase), Is.EqualTo(1f));
            Run(t, 40);
            Assert.That(t.ShotActive(T.ShotJumpLand), Is.False);
            Assert.That(t.ClipWeight(T.Idle), Is.EqualTo(1f));
        }

        [Test]
        public void TheJumpSeeksAndHoldsItsEnd()
        {
            T t = Started();
            t.SeekJump(CharacterGait.JUMP_FALL);
            t.Process(Dt);
            Assert.That(t.ClipTime(T.JumpAir), Is.EqualTo(0.55).Within(1e-9));
            // off the jump (air 0) it stands still
            Run(t, 5);
            Assert.That(t.ClipTime(T.JumpAir), Is.EqualTo(0.55).Within(1e-9));
            t.AirBlend = 1.0;
            Run(t, 6);
            Assert.That(t.ClipTime(T.JumpAir), Is.EqualTo(0.55 + 6 * Dt).Within(1e-9));
            Assert.That(t.ClipWeight(T.JumpAir), Is.EqualTo(1f));
            Run(t, 60);
            Assert.That(t.ClipTime(T.JumpAir), Is.EqualTo(0.9).Within(1e-9));
            t.SeekJump(0.0);
            t.Process(Dt);
            Assert.That(t.ClipTime(T.JumpAir), Is.EqualTo(0.0));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void TheTreeAllocatesNothingPerFrame()
        {
            T t = Started();
            t.LocoPosition = new GVec2(0.3f, 0.6f);
            t.CrouchBlend = 0.3;
            t.CarryBlend = 0.5;
            Allocations.AssertNone("CharacterAnimTree.Process", () =>
            {
                for (int i = 0; i < 200; i++)
                {
                    if (i == 10)
                        t.Fire(T.ShotReload);
                    if (i == 50)
                        t.Fire(T.ShotJumpLand);
                    t.Process(Dt);
                }
            });
        }
    }
}
