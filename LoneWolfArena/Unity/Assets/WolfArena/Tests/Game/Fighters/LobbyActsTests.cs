// The hero of the lobby does something by himself (CharacterClips.ProcessLobby), whatever he wears: his acts' clips play on his
// own body. The clips are played by hand here, as the model's Update and LateUpdate play them in the game (Animate,
// EvaluateGraph, UpdateSkeleton).
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class LobbyActsTests
    {
        const float Frame = 1f / 20f;               // (a coarse one: thirteen bodies, twenty seconds each)

        GameObject parent;

        [SetUp]
        public void MakeTheStage()
        {
            Services.Reset();
            parent = new GameObject(nameof(LobbyActsTests));
        }

        [TearDown]
        public void RemoveTheStage()
        {
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            Pcg32.Global.Randomize();               // (no test leaves the game's generator on a known seed)
            Services.Reset();
        }

        public static IEnumerable<string> Outfits() => CharacterModel.BundleIds;

        CharacterModel InTheLobby(string look)
        {
            CharacterModel m = CharacterModel.Create(parent.transform, look, false);
            Assert.That(m, Is.Not.Null, "the character's GLB (Resources/Art/character)");
            Assert.That(m.Bundle, Is.EqualTo(look));
            m.PoseChoice = CharacterClips.STANCE;   // (a new player's: STAND TALL)
            m.PlayLobby(true);
            Step(m, 1f);
            return m;
        }

        static void Step(CharacterModel m, float seconds)
        {
            for (float t = Frame * 0.5f; t < seconds; t += Frame)
            {
                m.Animate(Frame);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
        }

        [TestCaseSource(nameof(Outfits))]
        public void InTwentySecondsHeMovesTwiceByHimself(string look)
        {
            Pcg32.Global.Seed = 7;
            CharacterModel m = InTheLobby(look);
            CharacterClips clips = m.Playback;
            Transform left = m.Bone("hand_l"), right = m.Bone("hand_r"), head = m.Bone("head") ?? m.Bone("Head");
            Vector3 leftAt = Vector3.zero, rightAt = Vector3.zero;
            Quaternion headAt = Quaternion.identity;
            bool acting = false, seen = false;
            int acts = 0;
            for (float t = 1f; t < 20f; t += Frame)
            {
                bool now = clips.Acting || Mathf.Abs((float)clips.Look) > 0.1f;
                if (now && !acting)
                {
                    (leftAt, rightAt, headAt) = (left.position, right.position, head.rotation);
                    seen = false;
                }
                acting = now;
                Step(m, Frame);
                if (!acting || seen)
                    continue;
                seen = Vector3.Distance(left.position, leftAt) > 0.05f || Vector3.Distance(right.position, rightAt) > 0.05f
                    || Quaternion.Angle(head.rotation, headAt) > 12f;
                if (seen)
                    acts++;
            }
            Assert.That(acts, Is.GreaterThanOrEqualTo(2), look + ": acts in 20 s in which a hand went more than 5 cm or the head turned more than 12 degrees");
        }
    }
}
