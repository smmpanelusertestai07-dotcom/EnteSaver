// A fighter who is out falls by his own weight, on the real rig (Resources/Art/character) at 60 pictures a second: from the
// pose he was drawn in, whatever he did, without a jump; the way the shot flew; onto the floor and not into it; against a
// wall and not through it, no arm or leg longer than it is; his gun falls out of his hands and lies beside him, in sight; and
// the next round has him on his feet with the gun in both hands. The Godot game played one death clip for everybody
// (Tools/ported_from/body.txt). The rules without the bones: FallingBodyTests.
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
    public sealed class FallTests
    {
        const double Dt = 1.0 / 60.0;
        static readonly float Run = (float)FighterMotion.RUN_SPEED;

        static readonly string[] Joints =
        {
            "pelvis", "spine_01", "spine_03", "neck_01", "head", "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r",
            "thigh_l", "calf_l", "foot_l", "ball_l", "thigh_r", "calf_r", "foot_r", "ball_r",
        };

        // the limbs' bones, as pairs of Joints
        static readonly int[,] Bones = { { 5, 6 }, { 6, 7 }, { 8, 9 }, { 9, 10 }, { 11, 12 }, { 12, 13 }, { 13, 14 }, { 15, 16 }, { 16, 17 }, { 17, 18 } };

        readonly List<GameObject> made = new List<GameObject>();
        GameObject parent;
        CharacterModel m, shooter;
        Func<double> clock;
        static double starts;
        double now;
        Transform[] joints;
        Vector3 speed;
        Stance stance;
        bool onFloor;

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = starts += 100.0;                          // (the shots of the test before are long past)
            FighterBase.Clock = () => now;
            parent = Made(new GameObject(nameof(FallTests)));
            m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
            m.SetLoadout("weapon_ar");
            joints = Array.ConvertAll(Joints, m.Bone);
            Assert.That(joints, Has.None.Null);
            speed = Vector3.zero;
            stance = Stance.Stand;
            onFloor = true;
            shooter = null;
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            if (shooter != null)
                shooter.ReleaseGraph();
            foreach (GameObject o in made)
                Object.DestroyImmediate(o);
            made.Clear();
            FighterBase.Clock = clock;
        }

        GameObject Made(GameObject o)
        {
            made.Add(o);
            return o;
        }

        // a box of the world: its middle and size (m)
        void Box(Vector3 at, Vector3 size)
        {
            GameObject o = Made(new GameObject("box"));
            o.layer = Layers.World;
            o.transform.position = at;
            o.AddComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
        }

        void Frame(bool alive = true)
        {
            now += Dt;
            if (alive)
            {
                parent.transform.position += speed * (float)Dt;
                m.Tick(new GVec2(speed.x, speed.z), stance, onFloor, false, false, Dt);
                m.SetAim(0f, Vector3.forward);
            }
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        // someone 10 m away shoots at him the way `fly`, and he is out
        void Out(Vector3 fly, double chance)
        {
            if (fly != Vector3.zero)
            {
                GameObject o = Made(new GameObject("shooter"));
                o.transform.position = parent.transform.position - fly.normalized * 10f;
                shooter = CharacterModel.Create(o.transform, "default");
                shooter.SetLoadout("weapon_ar");
                shooter.SetAim(0f, fly.normalized);
                shooter.OnFire();
            }
            m.FallChance = chance;
            m.PlayDeath();
        }

        Vector3[] Places()
        {
            var at = new Vector3[joints.Length];
            for (int i = 0; i < at.Length; i++)
                at[i] = joints[i].position;
            return at;
        }

        static IEnumerable<TestCaseData> States()
        {
            TestCaseData Of(string name, Vector3 v, Stance s, bool floor, string gun = "weapon_ar") => new TestCaseData(name, v, s, floor, gun);
            yield return Of("standing", Vector3.zero, Stance.Stand, true);
            yield return Of("standing with a pistol", Vector3.zero, Stance.Stand, true, "weapon_pistol");
            yield return Of("standing with bare hands", Vector3.zero, Stance.Stand, true, "");
            yield return Of("running", new Vector3(0f, 0f, Run), Stance.Stand, true);
            yield return Of("running to the right", new Vector3(Run, 0f, 0f), Stance.Stand, true);
            yield return Of("running back", new Vector3(0f, 0f, -Run), Stance.Stand, true);
            yield return Of("crouching", Vector3.zero, Stance.Crouch, true);
            yield return Of("lying", Vector3.zero, Stance.Prone, true);
            yield return Of("in the air", new Vector3(0f, 0f, 3f), Stance.Stand, false);
        }

        [TestCaseSource(nameof(States))]
        public void HeIsLetGoFromThePoseHeHadAndFallsWithoutAJump(string name, Vector3 v, Stance s, bool floor, string gun)
        {
            if (gun == "")
                m.EmptyHands();
            else
                m.SetLoadout(gun);
            speed = v;
            stance = s;
            for (int i = 0; i < 100; i++)
                Frame();
            onFloor = floor;
            for (int i = 0; i < 15; i++)
                Frame();
            float ground = parent.transform.position.y;
            foreach (Vector3 fly in new[] { Vector3.back, Vector3.forward, Vector3.right, Vector3.zero })
            {
                string say = name + ", shot that flies " + fly;
                Vector3[] was = Places();
                Vector3 gunWas = m.WeaponShown ? m.Weapon.position : Vector3.zero;
                bool held = m.WeaponShown;
                var length = new float[Bones.GetLength(0)];
                for (int i = 0; i < length.Length; i++)
                    length[i] = Vector3.Distance(was[Bones[i, 0]], was[Bones[i, 1]]);
                Out(fly, 0.5);
                Assert.That(m.Fall, Is.Not.Null, say);
                Assert.That(m.WeaponShown, Is.EqualTo(held), say + ": the gun stays in sight");
                for (int f = 0; f < 110; f++)
                {
                    Frame(false);
                    Vector3[] at = Places();
                    for (int i = 0; i < at.Length; i++)
                    {
                        // (a run and the shot's push take a head 8 cm and more a picture; a fall 1 m deep 14)
                        // (and he is down in a third of a second: his head goes up to 23 cm a picture)
                        if (Vector3.Distance(at[i], was[i]) > 0.24f)
                            Assert.Fail($"{say}: {Joints[i]} moved {Vector3.Distance(at[i], was[i]):F3} m in picture {f}");
                        if (at[i].y < ground - 0.01f)
                            Assert.Fail($"{say}: {Joints[i]} {ground - at[i].y:F3} m in the floor in picture {f}");
                    }
                    for (int i = 0; i < length.Length; i++)
                        if (Mathf.Abs(Vector3.Distance(at[Bones[i, 0]], at[Bones[i, 1]]) - length[i]) > 0.002f)
                            Assert.Fail($"{say}: {Joints[Bones[i, 0]]} is {Vector3.Distance(at[Bones[i, 0]], at[Bones[i, 1]]):F3} m long in picture {f}, not {length[i]:F3}");
                    if (held)
                    {
                        if (Vector3.Distance(m.Weapon.position, gunWas) > 0.26f)
                            Assert.Fail($"{say}: the gun moved {Vector3.Distance(m.Weapon.position, gunWas):F3} m in picture {f}");
                        gunWas = m.Weapon.position;
                    }
                    was = at;
                }
                Assert.That(m.Bone("head").position.y - ground, Is.LessThan(0.40f), say + ": he lies");
                Assert.That(m.Bone("pelvis").position.y - ground, Is.LessThan(0.42f), say);
                m.Revive();
                for (int i = 0; i < 30; i++)
                    Frame();
                Assert.That(m.Fall, Is.Null, say);
                Assert.That(m.WeaponShown, Is.EqualTo(held), say);
                if (held)
                    Assert.That(m.HoldErrorRight, Is.LessThan(0.01f), say + ": the next round: the gun in his hands again");
                if (shooter != null)
                {
                    shooter.ReleaseGraph();
                    Object.DestroyImmediate(shooter.transform.root.gameObject);
                    shooter = null;
                }
                now += 2.0;
            }
        }

        [TestCase(0f, -1f, FallWay.Back)]
        [TestCase(0f, 1f, FallWay.Forward)]
        [TestCase(1f, 0f, FallWay.Side)]
        [TestCase(-1f, 0f, FallWay.Side)]
        [TestCase(0f, 0f, FallWay.Knees)]
        public void HeFallsTheWayTheShotFlew(float x, float z, FallWay way)
        {
            var fly = new Vector3(x, 0f, z);
            for (int i = 0; i < 60; i++)
                Frame();
            Vector3 feet = (m.Bone("foot_l").position + m.Bone("foot_r").position) * 0.5f;
            Out(fly, 0.6);
            Assert.That(m.Fall.Way, Is.EqualTo(way));
            double t = 0.0, down = 0.0;
            while (!m.Fall.Still)
            {
                Frame(false);
                t += Dt;
                if (Mathf.Max(m.Bone("head").position.y, m.Bone("spine_03").position.y) > 0.45f)
                    down = t;
            }
            // (a third of a second, not two: who is out is seen to be out before the next shot is thrown away on him)
            Assert.That(down, Is.InRange(0.2, 0.45), "down after s");
            Assert.That(t, Is.LessThan(1.0), "and still after s");
            if (way != FallWay.Knees)
                Assert.That(Vector3.Dot(m.Bone("head").position - feet, fly), Is.GreaterThan(0.5f), "his head lies the way the shot flew (m from where he stood)");
        }

        [Test]
        public void NearAWallNoArmAndNoLegGoesThroughIt()
        {
            Box(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            Box(new Vector3(0f, 2f, -1.05f), new Vector3(8f, 4f, 1f));      // its face 0.55 m behind him
            for (int i = 0; i < 60; i++)
                Frame();
            foreach (double chance in new[] { 0.1, 0.5, 0.9 })
            {
                Out(Vector3.back, chance);
                Assert.That(m.Fall, Is.Not.Null);
                for (int f = 0; f < 110; f++)
                {
                    Frame(false);
                    foreach (Transform j in joints)
                        if (j.position.z < -0.55f - 0.05f)
                            Assert.Fail($"chance {chance}: {j.name} is {-0.55f - j.position.z:F3} m in the wall in picture {f}");
                }
                m.Revive();
                for (int i = 0; i < 30; i++)
                    Frame();
                now += 2.0;
                shooter.ReleaseGraph();
                Object.DestroyImmediate(shooter.transform.root.gameObject);
                shooter = null;
            }
        }

        [Test]
        public void HeFallsOffACrateOntoTheFloorBelow()
        {
            Box(new Vector3(0f, 0.5f, 0.3f), new Vector3(2f, 1f, 1.2f));      // a crate 1 m high, its back edge 0.3 m behind him
            Box(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            parent.transform.position = new Vector3(0f, 1f, 0f);
            for (int i = 0; i < 60; i++)
                Frame();
            Out(Vector3.back, 0.5);
            for (int f = 0; f < 130; f++)
                Frame(false);
            Assert.That(m.Bone("head").position.y, Is.InRange(-0.02f, 0.4f), "his head on the floor beside the crate");
            foreach (Transform j in joints)
                Assert.That(j.position.y, Is.GreaterThan(-0.03f), j.name);
        }

        /// <summary>The next round begins like the first one, from its first picture on: on his feet, the gun in both hands, no
        /// kit, whatever he died in.</summary>
        [Test]
        public void TheNextRoundBeginsOnHisFeetWhateverHeDiedIn(
            [Values("standing", "lying", "crouched", "running", "healing", "loading", "throwing", "in the air")] string how)
        {
            for (int i = 0; i < 60; i++)
                Frame();
            switch (how)
            {
                case "lying": stance = Stance.Prone; break;
                case "crouched": stance = Stance.Crouch; break;
                case "running": speed = new Vector3(0f, 0f, Run); break;
                case "healing": m.PlayHeal(true); break;
                case "loading": m.PlayReload(2.5f); break;
                case "throwing": m.PlayThrow(); break;
                case "in the air": m.OnJump(); onFloor = false; break;
            }
            for (int i = 0; i < (how == "throwing" ? 18 : 50); i++)
                Frame();
            Out(Vector3.back, 0.5);
            for (int f = 0; f < 110; f++)
                Frame(false);
            speed = Vector3.zero;
            stance = Stance.Stand;
            onFloor = true;
            GameObject place = Made(new GameObject("the first round"));
            place.transform.position = parent.transform.position;
            CharacterModel first = CharacterModel.Create(place.transform, "default");
            try
            {
                first.SetLoadout("weapon_ar");
                m.Revive();
                m.SetLoadout("weapon_ar");
                for (int i = 0; i < 60; i++)
                {
                    Frame();
                    first.Tick(GVec2.ZERO, Stance.Stand, true, false, false, Dt);
                    first.SetAim(0f, Vector3.forward);
                    first.Animate((float)Dt);
                    first.EvaluateGraph();
                    first.UpdateSkeleton();
                    foreach (string j in Joints)
                        Assert.That(Vector3.Distance(m.Bone(j).position, first.Bone(j).position), Is.LessThan(0.005f), how + ": " + j + " in picture " + i);
                    Assert.That(Vector3.Distance(m.Weapon.position, first.Weapon.position), Is.LessThan(0.005f), how + ": the gun in picture " + i);
                    Assert.That(m.KitShown, Is.False, how + ": the kit in picture " + i);
                }
            }
            finally
            {
                first.ReleaseGraph();
            }
        }

        [TestCase("weapon_ar")]
        [TestCase("weapon_sniper")]
        [TestCase("weapon_pistol")]
        public void TheGunStaysInHisHandAtFirstThenLiesFlatBesideHim(string gun)
        {
            m.SetLoadout(gun);
            for (int i = 0; i < 60; i++)
                Frame();
            Vector3 inHand = Quaternion.Inverse(m.Bone("hand_r").rotation) * (m.Weapon.position - m.Bone("hand_r").position);
            Out(Vector3.back, 0.5);
            for (int f = 0; f < 5; f++)
                Frame(false);
            Assert.That(Vector3.Distance(Quaternion.Inverse(m.Bone("hand_r").rotation) * (m.Weapon.position - m.Bone("hand_r").position), inHand), Is.LessThan(0.08f),
                "in his hand still");
            for (int f = 0; f < 130; f++)
                Frame(false);
            Assert.That(m.WeaponShown && m.Weapon.gameObject.activeInHierarchy, Is.True, "in sight");
            Bounds box = m.Weapon.GetComponentInChildren<Renderer>().bounds;
            foreach (Renderer r in m.Weapon.GetComponentsInChildren<Renderer>())
                box.Encapsulate(r.bounds);
            Assert.That(box.min.y, Is.InRange(-0.06f, 0.05f), "on the floor");
            Assert.That(box.size.y, Is.LessThan(0.22f), "flat");
            Vector3 off = m.Weapon.position - m.Bone("pelvis").position;
            Assert.That(new Vector2(off.x, off.z).magnitude, Is.LessThan(1.6f), "beside him");
        }
    }
}
