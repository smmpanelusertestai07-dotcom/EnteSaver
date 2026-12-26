// What a body costs in a frame: nothing is allocated, whatever he does (on a cheap phone every collection is a picture that
// sticks). Standing, running and turning, aiming, shots, a hit, a throw, a heal, loading each kind of gun, a jump, crouching,
// lying down and getting up, falling and standing there for the next round: each done once before, since what a body keeps
// for good (a gun's parts, a body's measures) is made the first time.
using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class BodyFrameTests
    {
        const double Dt = 1.0 / 60.0;
        static readonly float Run = (float)FighterMotion.RUN_SPEED;

        GameObject parent;
        CharacterModel m;
        Func<double> clock;
        static double starts;
        double now;
        Vector3 speed, want;
        float yaw, turn;
        Stance stance;
        bool aiming, onFloor;

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = starts += 100.0;                          // (the shots of the test before are long past)
            FighterBase.Clock = () => now;
            parent = new GameObject(nameof(BodyFrameTests));
            m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
            speed = want = Vector3.zero;
            yaw = turn = 0f;
            stance = Stance.Stand;
            aiming = false;
            onFloor = true;
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
        }

        [Test]
        public void NothingIsAllocatedWhateverHeDoes(
            [Values("weapon_ar", "weapon_groza", "weapon_sg", "weapon_lever", "weapon_kar98k", "weapon_pistol", "weapon_m1917")] string gun)
        {
            m.EquipWeapon(gun);
            Everything();
            Assert.That(() => Everything(), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), gun);
        }

        // about twenty seconds of a match
        void Everything()
        {
            Frames(0.3);
            m.PlayReload(2.6f);
            Frames(2.8);
            want = Vector3.forward * Run;
            Frames(0.6);
            turn = 200f;
            Frames(0.5);
            turn = 0f;
            m.OnJump();
            onFloor = false;
            Frames(0.7);
            onFloor = true;
            Frames(0.3);
            want = Vector3.right * Run;
            Frames(0.3);
            aiming = true;
            for (int i = 0; i < 6; i++)
            {
                m.OnFire();
                Frames(0.12);
            }
            aiming = false;
            want = Vector3.zero;
            m.PlayHit();
            Frames(1.6);
            turn = 300f;
            Frames(0.4);
            turn = 0f;
            Frames(0.6);
            m.PlayThrow();
            Frames(1.1);
            m.PlayHeal(true);
            Frames(0.8);
            m.PlayHeal(false);
            Frames(0.4);
            stance = Stance.Crouch;
            Frames(0.4);
            m.PlayReload(2.6f);
            Frames(2.8);
            stance = Stance.Prone;
            Frames(0.7);
            m.PlayReload(2.6f);
            Frames(2.8);
            stance = Stance.Stand;
            Frames(0.8);
            m.PlayDeath();
            Frames(1.3);
            m.Revive();
            Frames(0.5);
        }

        void Frames(double seconds)
        {
            for (int k = (int)Math.Round(seconds / Dt); k > 0; k--)
                Frame();
        }

        void Frame()
        {
            now += Dt;
            yaw += turn * (float)Dt;
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            speed = Vector3.MoveTowards(speed, facing * want, 38f * (float)Dt);
            parent.transform.SetPositionAndRotation(parent.transform.position + speed * (float)Dt, facing);
            Vector3 v = Quaternion.Inverse(facing) * speed;
            m.Tick(new GVec2(v.x, v.z), stance, onFloor, false, aiming, Dt);
            m.SetAim(0f, facing * Vector3.forward);
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }
    }
}
