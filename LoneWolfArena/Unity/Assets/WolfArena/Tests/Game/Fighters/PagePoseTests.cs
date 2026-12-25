// People lane: how this game's own people stand on a page (CharacterModel.PagePose.cs): in the lobby, in a group, in the
// WARDROBE and on the result page their shoulders come in and a little down (LookInfo.ShouldersIn), the hands stay where the
// clip has them; the four bodies of the Godot game stand as they did. In a match nothing of it runs: with a gun, and in the cheer after
// it, every bone is where the clip puts it. The clips are played by hand here, as the model's Update and LateUpdate play
// them in the game (Animate, EvaluateGraph, UpdateSkeleton).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class PagePoseTests
    {
        const float Frame = 1f / 60f;

        // the arms and what hangs on them: all that may move
        static readonly string[] Arms = { "clavicle_", "upperarm_", "lowerarm_", "hand_", "thumb_", "index_", "middle_", "ring_", "pinky_" };

        GameObject parent;

        [SetUp]
        public void MakeTheStage()
        {
            Services.Reset();
            parent = new GameObject(nameof(PagePoseTests));
        }

        [TearDown]
        public void RemoveTheStage()
        {
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            Pcg32.Global.Randomize();                   // (no test leaves the game's generator on a known seed)
            Services.Reset();
        }

        public static IEnumerable<string> Outfits() => CharacterModel.BundleIds;

        // the look in a clip `seconds` after its start: on a page, or in a match (made with its gun; the clip puts it away)
        CharacterModel In(string look, string clip, float seconds, bool page)
        {
            CharacterModel m = CharacterModel.Create(parent.transform, look, !page);
            Assert.That(m, Is.Not.Null, "the character's GLB (Resources/Art/character)");
            Assert.That(m.Bundle, Is.EqualTo(look));
            if (clip == CharacterClips.ClipNames[CharacterClips.LobbyIdle] || clip == CharacterClips.STANCE)
            {
                m.PoseChoice = clip == CharacterClips.STANCE ? clip : "";
                Pcg32.Global.Seed = 24;                 // when a gesture comes, and which, is chance: the same for the two that are compared
                m.PlayLobby();
            }
            else
            {
                m.PlayVictory(clip);
            }
            Play(m, seconds);
            return m;
        }

        static void Play(CharacterModel m, float seconds)
        {
            int frames = (int)Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                m.Animate(Frame);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
        }

        static float Wide(CharacterModel m) => Vector3.Distance(m.Bone("upperarm_l").position, m.Bone("upperarm_r").position);

        static bool OfAnArm(string bone) => Array.Exists(Arms, a => bone.StartsWith(a, StringComparison.Ordinal));

        static float Mm(Vector3 a, Vector3 b) => Vector3.Distance(a, b) * 1000f;

        [TestCaseSource(nameof(Outfits))]
        public void OnAPageTheShouldersComeInAndTheHandsStay(string look)
        {
            float into = Looks.Of(look).ShouldersIn;
            foreach (string clip in new[] { "lobby_idle", "lobby_stance", "victory_pose", "victory" })
            {
                CharacterModel page = In(look, clip, 1.2f, true), match = In(look, clip, 1.2f, false);
                string what = look + ", " + clip + ": ";
                Assert.That(page.ShouldersIn, Is.EqualTo(into), what + "its own number, from the list of looks");
                Assert.That(match.ShouldersIn, Is.EqualTo(0f), what + "none in a match");
                Assert.That((Wide(match) - Wide(page)) * 500f, Is.EqualTo(into * 1000f).Within(1.0), what + "each shoulder's joint, mm in");
                foreach (Transform b in page.RootScene.GetComponentsInChildren<Transform>(true))
                {
                    Transform there = match.Bone(b.name);
                    if (there == null)
                        continue;
                    if (into == 0f || !OfAnArm(b.name))
                    {
                        Assert.That(Mm(b.position, there.position), Is.LessThan(0.05f), what + b.name + " where the clip has it, mm");
                        Assert.That(Quaternion.Angle(b.rotation, there.rotation), Is.LessThan(0.1f), what + b.name + " turned as the clip has it");
                    }
                }
                foreach (string side in new[] { "l", "r" })
                {
                    Transform hand = page.Bone("hand_" + side), theirs = match.Bone("hand_" + side);
                    // (an arm that hangs straight can not reach so far: then it is straight, and the hand comes in with it)
                    Vector3 joint = page.Bone("upperarm_" + side).position, elbow = page.Bone("lowerarm_" + side).position;
                    bool straight = Vector3.Distance(joint, hand.position) > 0.998f * (Vector3.Distance(joint, elbow) + Vector3.Distance(elbow, hand.position));
                    Assert.That(Mm(hand.position, theirs.position), Is.LessThan(into * (straight ? 1000f : 450f) + 0.05f), what + "hand_" + side + ", mm from the clip's");
                    Assert.That(Quaternion.Angle(hand.rotation, theirs.rotation), Is.LessThan(0.1f), what + "hand_" + side + " keeps its turn");
                    foreach (var (a, b) in new[] { ("upperarm_", "lowerarm_"), ("lowerarm_", "hand_") })
                        Assert.That(Mm(page.Bone(a + side).position, page.Bone(b + side).position),
                            Is.EqualTo(Mm(match.Bone(a + side).position, match.Bone(b + side).position)).Within(0.1), what + "no arm longer or shorter, " + a + side);
                }
                Clear();
            }
        }

        [Test]
        public void ItNeverAddsUp()
        {
            // the step is taken from the clip's pose afresh each frame: after four seconds the shoulders are as far in as after one
            CharacterModel page = In("w_jugnu", "lobby_idle", 1f, true), match = In("w_jugnu", "lobby_idle", 1f, false);
            float into = Looks.Of("w_jugnu").ShouldersIn * 1000f;
            for (int second = 1; second <= 4; second++)
            {
                Assert.That((Wide(match) - Wide(page)) * 500f, Is.EqualTo(into).Within(1.0), "after " + second + " s, mm in");
                foreach (string side in new[] { "l", "r" })
                    Assert.That(Mm(page.Bone("hand_" + side).position, match.Bone("hand_" + side).position), Is.LessThan(into + 0.05f), "hand_" + side + " after " + second + " s");
                Pcg32.Global.Seed = (ulong)second;
                Play(page, 1f);
                Pcg32.Global.Seed = (ulong)second;
                Play(match, 1f);
            }
        }

        [Test]
        public void ALookChangedOnThePageStandsAsItsOwn()
        {
            Assert.That(Looks.Of("strike").ShouldersIn, Is.Zero, "one that stands as the clip has him");
            CharacterModel m = In("strike", "lobby_idle", 0.5f, true);
            float man = Wide(m);
            m.ApplyBundle("w_koel");
            Play(m, 0.1f);
            Assert.That((man - Wide(m)) * 500f, Is.EqualTo(Looks.Of("w_koel").ShouldersIn * 1000f).Within(1.0));
            m.Setup("w_koel", true);
            Assert.That(m.ShouldersIn, Is.EqualTo(0f), "taken into a match");
            m.Setup("w_koel", false);
            Assert.That(m.ShouldersIn, Is.EqualTo(Looks.Of("w_koel").ShouldersIn), "and back on a page");
            m.ApplyBundle("strike");
            Play(m, 0.1f);
            Assert.That(Wide(m), Is.EqualTo(man).Within(2e-3f));
        }

        [TestCase("w_jugnu")]
        [TestCase("w_koel")]
        [TestCase("m_garaj")]
        [TestCase("m_cheel")]
        public void InAMatchTheArmsAreTheClipsInEveryStance(string look)
        {
            // beside ROOKIE, whose bones the clips move with nothing of a body's fit; the gun up, so that the carry's swing is out
            CharacterModel own = CharacterModel.Create(parent.transform, look), rookie = CharacterModel.Create(parent.transform, "default");
            foreach (Stance s in new[] { Stance.Stand, Stance.Crouch, Stance.Prone })
            {
                for (int i = 0; i < 90; i++)
                    foreach (CharacterModel m in new[] { own, rookie })
                    {
                        m.RaiseGun();
                        m.Tick(new GVec2(0f, 0f), s, true, false, true, Frame);
                        m.Animate(Frame);
                        m.EvaluateGraph();
                        m.UpdateSkeleton();
                    }
                foreach (string bone in new[] { "clavicle_l", "clavicle_r", "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r", "hand_l", "hand_r" })
                    Assert.That(Mm(own.Bone(bone).position, rookie.Bone(bone).position), Is.LessThan(0.5f), look + ", " + s + ": " + bone + ", mm from ROOKIE's");
            }
        }

        [Test, Category("NotOnThePhone")]
        public void AFrameOfItAllocatesNothing()
        {
            CharacterModel m = In("w_jugnu", "lobby_idle", 0.5f, true);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Play(m, 0.5f);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L), "bytes allocated by half a second of it");
        }

        void Clear()
        {
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
            {
                m.ReleaseGraph();
                Object.DestroyImmediate(m.gameObject);
            }
        }
    }
}
