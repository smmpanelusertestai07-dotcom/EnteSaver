// An emote on a character's body (CharacterModel.Emote.cs): it is the keys' pose, whole, on the game's own skeleton; it lies
// over what the body does and leaves nothing behind; the hit zones never see it; the gun is on the back meanwhile; whatever
// else he does ends it, and none begins while he does something else; every look's soles stay on the floor; it plays on a
// page's figure too; and a frame of it allocates nothing.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class EmoteBodyTests
    {
        const double Dt = 1.0 / 60.0;

        GameObject parent;
        CharacterModel m, twin;                 // (the twin stands there and makes none)
        EmoteMoves keys;
        Func<double> clock;
        static double starts;
        double now;
        Vector3 speed;
        Stance stance;
        bool aiming, onFloor;

        [SetUp]
        public void MakeTheBodies()
        {
            clock = FighterBase.Clock;
            now = starts += 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject(nameof(EmoteBodyTests));
            m = Body("default");
            twin = Body("default");
            keys = CharacterModel.EmoteKeys();
            Assert.That(keys, Is.Not.Null, "Resources/" + CharacterModel.EmotesPath);
            speed = Vector3.zero;
            stance = Stance.Stand;
            aiming = false;
            onFloor = true;
            Go(0.5);
        }

        [TearDown]
        public void RemoveThem()
        {
            foreach (CharacterModel b in parent.GetComponentsInChildren<CharacterModel>(true))
                b.ReleaseGraph();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
        }

        CharacterModel Body(string look)
        {
            CharacterModel b = CharacterModel.Create(parent.transform, look);
            Assert.That(b, Is.Not.Null, "the character model (Resources/Art/character)");
            b.EquipWeapon("weapon_ar");
            return b;
        }

        void Go(double seconds)
        {
            for (int k = (int)Math.Round(seconds / Dt); k > 0; k--)
            {
                now += Dt;
                Frame(m);
                Frame(twin);
            }
        }

        void Frame(CharacterModel b)
        {
            b.Tick(new GVec2(speed.x, speed.z), stance, onFloor, false, aiming, Dt);
            b.SetAim(0f, Vector3.forward);
            b.Animate((float)Dt);
            b.EvaluateGraph();
            b.UpdateSkeleton();
        }

        [Test]
        public void TheKeysAreOfThisSkeleton()
        {
            var fresh = CharacterModel.Create(parent.transform, "default");
            for (int i = 0; i < keys.Bones.Length; i++)
            {
                Transform b = fresh.Bone(keys.Bones[i]);
                Assert.That(b, Is.Not.Null, keys.Bones[i]);
                if (keys.Parents[i] >= 0)
                    Assert.That(b.parent.name, Is.EqualTo(keys.Bones[keys.Parents[i]]), keys.Bones[i]);
                var rest = new Vector3(keys.Rest[i * 3], keys.Rest[i * 3 + 1], keys.Rest[i * 3 + 2]);
                Assert.That(Vector3.Distance(b.localPosition, rest), Is.LessThan(1e-4f), keys.Bones[i] + ": its place in its parent");
            }
        }

        [Test]
        public void TheWholeBodyMakesIt([NUnit.Framework.Range(0, Emotes.Count - 1)] int e)
        {
            var turns = new float[keys.Bones.Length * 4];
            Assert.That(m.PlayEmote(e), Is.True);
            Assert.That(m.Emote, Is.EqualTo(e));
            foreach (double t in new[] { 0.5, 1.0, 1.5 })
            {
                Go(t - m.EmoteTime);
                Assert.That(m.EmoteWeight, Is.EqualTo(1f));
                keys.Sample(e, m.EmoteTime, turns, out float x, out float y, out float z);
                for (int i = 0; i < keys.Bones.Length; i++)
                {
                    string bone = keys.Bones[i];
                    if (bone.StartsWith("thigh", StringComparison.Ordinal) || bone.StartsWith("calf", StringComparison.Ordinal) || bone.StartsWith("foot", StringComparison.Ordinal))
                        continue;                           // (this look's soles are put on the floor: EveryLooksSoles...)
                    var q = new Quaternion(turns[i * 4], turns[i * 4 + 1], turns[i * 4 + 2], turns[i * 4 + 3]);
                    Assert.That(Quaternion.Angle(m.Bone(bone).localRotation, q), Is.LessThan(0.1f), bone + " at " + t);
                }
                Assert.That(Vector3.Distance(m.Bone("pelvis").localPosition, new Vector3(x, y, z)), Is.LessThan(1e-4f));
            }
        }

        [Test]
        public void ItLeavesNothingBehind([NUnit.Framework.Range(0, Emotes.Count - 1)] int e)
        {
            string before = Differs(0.0005f, 0.05f);
            Assert.That(before, Is.Empty, "the twins stand alike before it");
            m.PlayEmote(e);
            Go(0.8);
            Assert.That(Differs(0.0005f, 0.05f), Is.Not.Empty, "he makes it");
            m.EndEmote();
            Assert.That(m.Emote, Is.EqualTo(Emotes.None), "over at once");
            Assert.That(m.EmoteShown, Is.True, "and on the way out");
            Go(EmotePlay.OUT + 2.0 * Dt);
            Assert.That(m.EmoteShown, Is.False);
            Assert.That(Differs(0.0005f, 0.05f), Is.Empty, "as if there had been none");
        }

        // the bones of m that are not as the twin's (m, degrees), and its gun
        string Differs(float place, float turn)
        {
            foreach (string b in keys.Bones)
            {
                Transform a = m.Bone(b), t = twin.Bone(b);
                if (Vector3.Distance(a.position, t.position) > place || Quaternion.Angle(a.rotation, t.rotation) > turn)
                    return b;
            }
            Transform gun = m.Weapon, other = twin.Weapon;
            return Vector3.Distance(gun.position, other.position) > place || Quaternion.Angle(gun.rotation, other.rotation) > turn ? "the gun" : "";
        }

        [Test]
        public void TheHitZonesNeverSeeIt([Values(Emotes.Dhol, Emotes.RainDance, Emotes.Champion, Emotes.Laugh, Emotes.Sixer, Emotes.TaalThok)] int e)
        {
            // (Posed: where the fighter puts his hit zones on the bones)
            string[] bones = { "head", "spine_03", "pelvis", "hand_l", "hand_r", "calf_l", "calf_r", "foot_l", "foot_r" };
            var here = new Vector3[bones.Length];
            var there = new Vector3[bones.Length];
            m.Posed += () => Places(m, bones, here);
            twin.Posed += () => Places(twin, bones, there);
            m.PlayEmote(e);
            float moved = 0f;
            for (int k = 0; k < 200; k++)
            {
                Go(Dt);
                for (int i = 0; i < bones.Length; i++)
                {
                    Assert.That(Vector3.Distance(here[i], there[i]), Is.LessThan(0.0005f), bones[i] + " at " + m.EmoteTime.ToString("0.00"));
                    moved = Mathf.Max(moved, Vector3.Distance(m.Bone(bones[i]).position, twin.Bone(bones[i]).position));
                    Assert.That(m.BonePosition(bones[i] == "head" ? "head" : "hand_r"), Is.Not.EqualTo(Vector3.zero));
                }
            }
            Assert.That(moved, Is.GreaterThan(0.2f), "he does move");
        }

        static void Places(CharacterModel b, string[] bones, Vector3[] at)
        {
            for (int i = 0; i < bones.Length; i++)
                at[i] = b.Bone(bones[i]).position;
        }

        [TestCase("weapon_ar", 0.30f)]
        [TestCase("weapon_sniper", 0.30f)]
        [TestCase("weapon_pistol", 0.45f)]
        public void TheGunIsOnHimAndNotInHisHands(string gun, float away)
        {
            m.EquipWeapon(gun);
            Go(0.5);
            Transform w = m.Weapon, hand = m.Bone("hand_r");
            Assert.That(Vector3.Distance(w.position, hand.position), Is.LessThan(0.2f), "in his hands");
            m.PlayEmote(Emotes.RainDance);
            Go(4.5);                                        // (his arms are wide)
            Assert.That(Vector3.Distance(w.position, hand.position), Is.GreaterThan(away), "not in his hands");
            Assert.That(m.WeaponShown && w.gameObject.activeSelf, Is.True, "and still to be seen");
            Transform back = m.Bone(gun == "weapon_pistol" ? "pelvis" : "spine_03");
            Vector3 on = back.InverseTransformPoint(w.position);
            Go(0.7);
            Assert.That(Vector3.Distance(back.InverseTransformPoint(w.position), on), Is.LessThan(0.001f), "it hangs on him and goes along");
            m.EndEmote();
            Go(0.3);
            Assert.That(Vector3.Distance(w.position, hand.position), Is.LessThan(0.2f), "in his hands again");
        }

        [Test]
        public void AShotLeavesFromWhereTheGunWouldBe()
        {
            Vector3 muzzle = Muzzle();
            m.PlayEmote(Emotes.RainDance);
            Go(4.0);
            Assert.That(Vector3.Distance(Muzzle(), muzzle), Is.LessThan(0.05f));

            Vector3 Muzzle()
            {
                m.PlaceGun();                               // (it ends the emote as FIRE does: the muzzle is asked in that moment)
                return m.MuzzlePosition();
            }
        }

        static IEnumerable<TestCaseData> WhatEndsIt()
        {
            yield return new TestCaseData("a shot", (Action<EmoteBodyTests>)(t => t.m.OnFire()));
            yield return new TestCaseData("a punch", (Action<EmoteBodyTests>)(t => t.m.OnPunch()));
            yield return new TestCaseData("a jump", (Action<EmoteBodyTests>)(t => t.m.OnJump()));
            yield return new TestCaseData("off the floor", (Action<EmoteBodyTests>)(t => t.onFloor = false));
            yield return new TestCaseData("a step", (Action<EmoteBodyTests>)(t => t.speed = new Vector3(0f, 0f, 1.5f)));
            yield return new TestCaseData("a crouch", (Action<EmoteBodyTests>)(t => t.stance = Stance.Crouch));
            yield return new TestCaseData("lying down", (Action<EmoteBodyTests>)(t => t.stance = Stance.Prone));
            yield return new TestCaseData("a sight", (Action<EmoteBodyTests>)(t => t.aiming = true));
            yield return new TestCaseData("a reload", (Action<EmoteBodyTests>)(t => t.m.PlayReload(2f)));
            yield return new TestCaseData("a heal", (Action<EmoteBodyTests>)(t => t.m.PlayHeal(true)));
            yield return new TestCaseData("another gun", (Action<EmoteBodyTests>)(t => t.m.PlaySwap("weapon_sg", 0.5f)));
            yield return new TestCaseData("a throw", (Action<EmoteBodyTests>)(t => t.m.PlayThrow()));
            yield return new TestCaseData("a hit", (Action<EmoteBodyTests>)(t => t.m.PlayHit()));
            yield return new TestCaseData("the cheer", (Action<EmoteBodyTests>)(t => t.m.PlayVictory()));
            yield return new TestCaseData("the end of him", (Action<EmoteBodyTests>)(t => t.m.PlayDeath()));
            yield return new TestCaseData("a new round", (Action<EmoteBodyTests>)(t => t.m.Revive()));
        }

        [TestCaseSource(nameof(WhatEndsIt))]
        public void WhateverElseHeDoesEndsIt(string what, Action<EmoteBodyTests> act)
        {
            Assert.That(m.PlayEmote(Emotes.Dhol), Is.True);
            Go(1.0);
            Assert.That(m.Emote, Is.EqualTo(Emotes.Dhol), "a dance goes on");
            act(this);
            Go(Dt);
            Assert.That(m.Emote, Is.EqualTo(Emotes.None), what);
            Go(EmotePlay.OUT + Dt);
            Assert.That(m.EmoteShown, Is.False, what);
        }

        [Test]
        public void NoneBeginsWhileHeDoesSomethingElse()
        {
            void Refused(string why, Action begin, Action end, double after = 1.0)
            {
                begin();
                Go(0.1);
                Assert.That(m.PlayEmote(Emotes.Wave), Is.False, why);
                end();
                Go(after);
            }
            Refused("he runs", () => speed = new Vector3(0f, 0f, 4f), () => speed = Vector3.zero);
            Refused("he is in the air", () => onFloor = false, () => onFloor = true);
            Refused("he crouches", () => stance = Stance.Crouch, () => stance = Stance.Stand);
            Refused("he lies", () => stance = Stance.Prone, () => stance = Stance.Stand, 2.0);
            Refused("he aims", () => aiming = true, () => aiming = false);
            Refused("he heals", () => m.PlayHeal(true), () => m.PlayHeal(false));
            Refused("he reloads", () => m.PlayReload(1.5f), () => { }, 2.0);
            Assert.That(m.PlayEmote(Emotes.None), Is.False);
            Assert.That(m.PlayEmote(Emotes.Count), Is.False);
            Assert.That(m.PlayEmote(Emotes.Wave), Is.True, "and now he stands there");
            m.PlayDeath();
            Go(0.1);
            Assert.That(m.PlayEmote(Emotes.Wave), Is.False, "he is out");
        }

        [Test]
        public void AnotherOneGoesOverFromThePoseHeIsIn()
        {
            m.PlayEmote(Emotes.RainDance);
            Go(4.0);
            Vector3 hand = m.Bone("hand_r").position;
            m.PlayEmote(Emotes.Salute);
            Go(Dt);
            Assert.That(Vector3.Distance(m.Bone("hand_r").position, hand), Is.LessThan(0.12f), "no jump");
            Assert.That(m.EmoteWeight, Is.EqualTo(1f));
            Go(0.8);
            Assert.That(m.Emote, Is.EqualTo(Emotes.Salute));
        }

        [Test]
        public void EveryLooksSolesStayOnTheFloor([ValueSource(nameof(Looks))] string look)
        {
            m = Body(look);
            for (int e = 0; e < Emotes.Count; e++)
            {
                Assert.That(m.PlayEmote(e), Is.True);
                float lowest = 0f;
                for (double t = 0.0; t < Emotes.Seconds(e) - 0.2; t += 4.0 * Dt)
                {
                    Go(4.0 * Dt);
                    lowest = Mathf.Min(lowest, Mathf.Min(m.LowestSole(0), m.LowestSole(1)));
                }
                Assert.That(lowest, Is.GreaterThan(-0.012f), look + ": " + Emotes.Id(e) + " goes under the floor");
                m.EndEmote();
                Go(0.3);
            }
        }

        static IEnumerable<string> Looks() => CharacterModel.BundleIds;

        [Test]
        public void AFigureOnAPageMakesItOverItsIdle()
        {
            CharacterModel page = CharacterModel.Create(parent.transform, "default", false);
            page.PoseChoice = CharacterClips.STANCE;
            page.PlayLobby();
            m = page;
            Go(0.5);
            Vector3 hand = page.Bone("hand_r").position;
            Assert.That(page.PlayEmote(Emotes.Wave), Is.True);
            float highest = 0f;
            for (int k = 0; k < 120; k++)
            {
                Go(Dt);
                highest = Mathf.Max(highest, page.Bone("hand_r").position.y - page.Bone("head").position.y);
            }
            Assert.That(highest, Is.GreaterThan(0.1f), "his hand over his head");
            Go(1.0);
            Assert.That(page.EmoteShown, Is.False, "it ends by itself");
            Assert.That(Vector3.Distance(page.Bone("hand_r").position, hand), Is.LessThan(0.03f), "and he stands as before");
            Assert.That(page.WeaponShown, Is.False, "no gun comes out");
            Assert.That(page.PlayEmote(Emotes.Dhol), Is.True);
            Go(EmotePlay.MENU_ROUNDS * Emotes.Seconds(Emotes.Dhol) - 1.0);
            Assert.That(page.Emote, Is.EqualTo(Emotes.Dhol), "a dance goes round");
            Go(1.2);
            Assert.That(page.EmoteShown, Is.False, "and is over by itself after its rounds");
        }

        [Test]
        public void AFigureThatOnlyStandsOnAPageMakesItToo()
        {
            CharacterModel page = CharacterModel.Create(parent.transform, "default", false);
            page.PlayLobby();
            m = page;
            Go(0.3);
            page.Playback.EndLobby();               // (the vault: he stands tall, without the lobby's idle)
            page.Playback.Play(CharacterClips.LobbyStance, 0.2);
            Go(0.5);
            Vector3 hand = page.Bone("hand_r").position;
            Assert.That(page.PlayEmote(Emotes.Wave), Is.True);
            float highest = 0f;
            for (int k = 0; k < 120; k++)
            {
                Go(Dt);
                highest = Mathf.Max(highest, page.Bone("hand_r").position.y - page.Bone("head").position.y);
            }
            Assert.That(highest, Is.GreaterThan(0.1f), "his hand over his head");
            Go(1.0);
            Assert.That(page.EmoteShown, Is.False, "it ends by itself");
            Assert.That(Vector3.Distance(page.Bone("hand_r").position, hand), Is.LessThan(0.03f), "and he stands as before");
            page.PlayVictory("victory_pose");
            Go(0.3);
            Assert.That(page.PlayEmote(Emotes.Wave), Is.False, "none in the cheer after a match");
        }

        [Test]
        public void HeIsHeardAsHeIsSeen()
        {
            var audio = new MatchAudio();
            WolfArena.Core.Services.Register<WolfArena.Core.IAudio>(audio);
            try
            {
                m.PlayEmote(Emotes.Clap);
                Go(0.45);
                Assert.That(audio.Calls, Is.Empty, "the palms have not met yet");
                Go(1.9);
                Assert.That(audio.Calls.FindAll(c => c.StartsWith("PlayAt " + EmoteSounds.CLAP)).Count, Is.EqualTo(3));
                audio.Calls.Clear();
                m.PlayEmote(Emotes.Dhol);
                Go(0.6);
                m.EndEmote();
                int heard = audio.Calls.Count;
                Assert.That(heard, Is.GreaterThanOrEqualTo(3), "two beats, and what comes between");
                Go(1.0);
                Assert.That(audio.Calls.Count, Is.EqualTo(heard), "over with the emote");
            }
            finally
            {
                WolfArena.Core.Services.Reset();
            }
        }

        [Test]
        public void AFrameOfItAllocatesNothing()
        {
            void All()
            {
                m.PlayEmote(Emotes.Dhol);
                for (int i = 0; i < 30; i++)
                    Go(Dt);
                m.PlayEmote(Emotes.Clap);
                for (int i = 0; i < 30; i++)
                    Go(Dt);
                m.EndEmote();
                for (int i = 0; i < 12; i++)
                    Go(Dt);
            }
            All();
            Assert.That(All, Is.Not.AllocatingGCMemory());
        }
    }
}
