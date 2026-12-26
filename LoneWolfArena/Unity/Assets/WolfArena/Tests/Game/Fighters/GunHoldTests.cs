// Both hands on the gun, always: every gun model on the real rig (Resources/Art/character, Art/weapons), its measures as
// GunHold has them, and the drawn body in every gait and stance: the knuckles round the grip, the support palm on the
// gun, the gun low across the chest until he shoots, at the shoulder and on the aim a tenth of a second later, down again
// without a jump. Not the Godot game's carry, one hand at the thigh (Tools/ported_from/body.txt).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class GunHoldTests
    {
        const double Dt = 1.0 / 60.0;

        GameObject parent;
        CharacterModel m;
        Func<double> clock;
        double now;

        public static IEnumerable<string> Guns() => GunHold.Shapes.Select(s => s.Model);
        public static IEnumerable<string> LongGuns() => GunHold.Shapes.Where(s => s.Stock).Select(s => s.Model);

        readonly struct Pose
        {
            public readonly string Name;
            public readonly GVec2 V;
            public readonly Stance Stance;
            public readonly bool Sprint, OnFloor;

            public Pose(string name, float right, float forward, Stance stance = Stance.Stand, bool sprint = false, bool onFloor = true)
            {
                Name = name;
                V = new GVec2(right, forward);
                Stance = stance;
                Sprint = sprint;
                OnFloor = onFloor;
            }
        }

        static readonly Pose[] Poses =
        {
            new Pose("standing", 0f, 0f), new Pose("walking", 0f, 1.85f), new Pose("running", 0f, (float)FighterMotion.RUN_SPEED),
            new Pose("running to the side", (float)FighterMotion.RUN_SPEED, 0f), new Pose("sprinting", 0f, (float)FighterMotion.SPRINT_SPEED, sprint: true),
            new Pose("crouching", 0f, 0f, Stance.Crouch), new Pose("walking in a crouch", 0f, (float)FighterMotion.CROUCH_SPEED, Stance.Crouch),
            new Pose("in the air", 0f, (float)FighterMotion.RUN_SPEED, onFloor: false),
        };

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject(nameof(GunHoldTests));
            m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
        }

        void Frame(in Pose p, bool aiming = false)
        {
            now += Dt;
            m.Tick(p.V, p.Stance, p.OnFloor, p.Sprint, aiming, Dt);
            m.SetAim(0f, Vector3.forward);
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        void Frames(in Pose p, int n, bool aiming = false)
        {
            for (int i = 0; i < n; i++)
                Frame(p, aiming);
        }

        // degrees to the left of where his chest faces (across the line of his shoulders) and down that the gun points
        void Points(out float left, out float down)
        {
            Vector3 f = m.Weapon.forward, line = m.BonePosition("upperarm_r") - m.BonePosition("upperarm_l");
            Vector3 chest = Vector3.Cross(line, Vector3.up);
            left = Vector3.SignedAngle(new Vector3(f.x, 0f, f.z), new Vector3(chest.x, 0f, chest.z), Vector3.up);
            down = Mathf.Asin(-f.y) * Mathf.Rad2Deg;
        }

        [Test]
        public void EveryGunOfTheGameHasItsMeasures()
        {
            foreach (string id in Weapons.GunIds())
                Assert.That(Guns(), Does.Contain(CharacterModel.GunModel(id)), id);
        }

        [TestCaseSource(nameof(Guns))]
        public void TheMeasuresAreTheModelsOwn(string gun)
        {
            m.SetLoadout(gun);
            GunShape s = m.Shape;
            Assert.That(s.Model, Is.EqualTo(gun));
            Assert.That(m.MuzzleLocal.z, Is.EqualTo(s.MuzzleZ).Within(0.005f), "the muzzle ahead of the grip");
            Assert.That(m.MuzzleLocal.y, Is.EqualTo(s.BoreY).Within(0.005f), "the bore over the grip");
            Assert.That(m.SupportLocal.HasValue, Is.True, "a place for the other hand");
            Assert.That(m.SupportLocal.Value.magnitude >= CharacterModel.HANDGUN_NEAR, Is.EqualTo(s.Stock),
                "the other hand under a long gun, round the firing hand on a handgun");
            var at = new List<Vector3>();
            foreach (MeshFilter f in m.Weapon.GetComponentsInChildren<MeshFilter>(true))
                foreach (Vector3 v in f.sharedMesh.vertices)
                    at.Add(m.Weapon.InverseTransformPoint(f.transform.TransformPoint(v)));
            float back = at.Min(v => v.z);
            Assert.That(-back, Is.EqualTo(s.ButtBack).Within(0.01f), "the butt's end behind the grip");
            if (s.Stock)
            {
                List<Vector3> plate = at.Where(v => v.z < back + 0.02f).ToList();
                float lo = plate.Min(v => v.y), hi = plate.Max(v => v.y);
                Assert.That((lo + hi) * 0.5f, Is.EqualTo(s.ButtY).Within(0.012f), "the butt plate's middle");
                Assert.That((hi - lo) * 0.5f, Is.EqualTo(s.ButtHalf).Within(0.012f), "and half its height");
                Assert.That(s.ForeNear, Is.GreaterThan(0.09f).And.LessThan(m.SupportLocal.Value.z + 0.001f), "the support hand clear of the firing one");
            }
            if (s.MagZ != 0f)
                Assert.That(at.Where(v => Mathf.Abs(v.z - s.MagZ) < 0.03f).Min(v => v.y), Is.EqualTo(s.MagY).Within(0.03f), "the magazine's foot");
        }

        [TestCaseSource(nameof(Guns))]
        public void BothHandsHoldItLowAcrossTheChestInEveryGaitAndStance(string gun)
        {
            m.SetLoadout(gun);
            bool stock = m.Shape.Stock;
            foreach (Pose p in Poses)
            {
                Frames(p, 150);
                for (int i = 0; i < 45; i++)
                {
                    Frame(p);
                    string who = gun + ", " + p.Name;
                    Assert.That(m.WeaponShown, Is.True, who);
                    Assert.That(m.HoldErrorRight, Is.LessThan(0.01f), who + ": the firing hand's knuckles round the grip");
                    Assert.That(m.HoldErrorLeft, Is.LessThan(0.01f), who + ": the support palm on the gun");
                    Points(out float left, out float down);
                    if (p.Name == "walking in a crouch")        // (ready: at the shoulder all the while)
                    {
                        Assert.That(m.Locomotion.GunRaised, Is.EqualTo(1.0), who + ": at the shoulder");
                        Assert.That(Vector3.Angle(m.Weapon.forward, m.transform.forward), Is.LessThan(8f), who + ": on what he looks at");
                        continue;
                    }
                    Assert.That(left, stock ? Is.InRange(40f, 75f) : Is.InRange(22f, 52f), who + ": across his chest, to the front left");
                    Assert.That(down, Is.InRange(5f, 56f), who + ": the muzzle down");
                    Vector3 grip = m.Weapon.position, chest = m.BonePosition("spine3"), belt = m.BonePosition("pelvis");
                    // (his trunk bent forward in a crouch and in the air: up to the height of his shoulder)
                    float top = p.Stance == Stance.Stand && p.OnFloor ? chest.y + 0.05f : m.BonePosition("upperarm_r").y;
                    Assert.That(grip.y, Is.InRange(belt.y - 0.05f, top), who + ": between the belt and the chest, not at the thigh");
                    Assert.That(Vector3.Dot(grip - chest, m.transform.forward), Is.GreaterThan(0.12f), who + ": in front of him");
                    Assert.That(Mathf.Abs(Vector3.Dot(grip - chest, m.transform.right)), Is.LessThan(0.25f), who + ": before the chest, not beside it");
                }
            }
        }

        // how much of the gun lies open to the player, who looks at his own man from behind over his right shoulder (PlayerCamera), with
        // his eye at `height`: from its butt to its muzzle, right of the man's back and with nothing of him before it (m of the
        // picture, measured where the man stands); and how near it comes to the crosshair (tangent of the angle)
        float Seen(float height, out float nearest)
        {
            var baked = new Mesh();
            m.BodyRenderer.BakeMesh(baked, true);
            var skin = new GameObject("skin").AddComponent<MeshCollider>();
            try
            {
                skin.transform.SetPositionAndRotation(m.BodyRenderer.transform.position, m.BodyRenderer.transform.rotation);
                skin.sharedMesh = baked;
                Physics.SyncTransforms();
                var eye = new Vector3(PlayerCamera.CAM_SHOULDER, height, -PlayerCamera.CAM_DIST);
                Vector3 back = m.BonePosition("spine3") - eye, butt = new Vector3(0f, m.Shape.ButtY + m.Shape.ButtHalf, -m.Shape.ButtBack);
                float seen = 0f;
                nearest = float.MaxValue;
                Vector2 last = default;
                bool open = false;
                const int Steps = 40;
                for (int i = 0; i <= Steps; i++)
                {
                    Vector3 to = m.Weapon.TransformPoint(Vector3.Lerp(butt, m.MuzzleLocal, i / (float)Steps)) - eye;
                    Vector2 at = new Vector2(to.x, to.y) / to.z;
                    bool free = at.x > back.x / back.z && !skin.Raycast(new Ray(eye, to), out _, to.magnitude);
                    if (free && open)
                        seen += (at - last).magnitude * PlayerCamera.CAM_DIST;
                    nearest = Mathf.Min(nearest, at.magnitude);
                    last = at;
                    open = free;
                }
                return seen;
            }
            finally
            {
                Object.DestroyImmediate(skin.gameObject);
                Object.DestroyImmediate(baked);
            }
        }

        // the height of his eye: as the camera stands from the hip, and at the man's own eyes
        static readonly float[] Eyes = { PlayerCamera.CAM_HEIGHT + PlayerCamera.CAM_RAISE, PlayerCamera.CAM_HEIGHT };

        // the gun that hangs low lies at the man's right side in the open, 20 cm of it and more, at every moment of his breath, and
        // it stays away from the crosshair
        [TestCaseSource(nameof(LongGuns))]
        public void HisOwnPlayerSeesTheLowGunAtTheMansRightSide(string gun)
        {
            m.SetLoadout(gun);
            Frames(Poses[0], 150);
            for (int moment = 0; moment < 8; moment++)
            {
                foreach (float eye in Eyes)
                {
                    Assert.That(Seen(eye, out float nearest), Is.GreaterThan(0.2f), $"{gun}, moment {moment}, from {eye:0.00} m: of it in the open, at his right side (m)");
                    Assert.That(nearest, Is.GreaterThan(0.1f), gun + ": away from the crosshair (tangent of the angle; the picture's edge is at 0.58)");
                }
                Frames(Poses[0], 25);
            }
        }

        // running to a side in a fight he does not lose it behind the man either: 8 cm of it are in the open over a stride, and to
        // the man's right, where his arm hangs, at every moment of it
        [TestCaseSource(nameof(LongGuns))]
        public void RunningToASideHisOwnPlayerStillSeesTheLowGun(string gun)
        {
            const int Moments = 12;
            m.SetLoadout(gun);
            foreach (int side in new[] { 1, -1 })
            {
                var run = new Pose("", side * (float)FighterMotion.RUN_SPEED, 0f);
                Frames(run, 150);
                var all = new float[Eyes.Length];
                for (int moment = 0; moment < Moments; moment++)
                {
                    for (int i = 0; i < Eyes.Length; i++)
                    {
                        float seen = Seen(Eyes[i], out _);
                        all[i] += seen / Moments;
                        if (side > 0)
                            Assert.That(seen, Is.GreaterThan(0.08f), $"{gun}, to his right, moment {moment}, from {Eyes[i]:0.00} m: of it in the open (m)");
                    }
                    Frames(run, 5);
                }
                for (int i = 0; i < Eyes.Length; i++)
                    Assert.That(all[i], Is.GreaterThan(0.08f), $"{gun}, to his {(side > 0 ? "right" : "left")}, from {Eyes[i]:0.00} m: of it in the open over a stride (m)");
            }
        }

        // his cheek comes to the stock of a long gun at his shoulder (CharacterModel.LookHead): the head goes a little down and a
        // little over to its side. With the gun low, with a handgun and lying it stays as it is
        [Test]
        public void HisCheekComesToTheStockOfALongGunAtHisShoulder()
        {
            Quaternion Head(string gun, bool aiming, Stance stance)
            {
                RemoveIt();
                MakeTheBody();
                m.SetLoadout(gun);
                Frames(new Pose("", 0f, 0f, stance), 90, aiming);
                return m.Bone("head").rotation;
            }
            Quaternion Turned(string gun, bool aiming, Stance stance) => Head(gun, aiming, stance) * Quaternion.Inverse(Head("weapon_pistol", aiming, stance));
            foreach (string gun in new[] { "weapon_ar", "weapon_sniper" })
            {
                Quaternion turn = Turned(gun, true, Stance.Stand);
                Assert.That((turn * Vector3.forward).y, Is.InRange(-0.14f, -0.07f), gun + ": his face goes down to it (6 degrees)");
                Assert.That((turn * Vector3.up).x, Is.InRange(0.055f, 0.12f), gun + ": his head goes over to it, to his right (5 degrees)");
                Assert.That(Quaternion.Angle(Turned(gun, false, Stance.Stand), Quaternion.identity), Is.LessThan(1f), gun + ": the gun low");
                Assert.That(Quaternion.Angle(Turned(gun, true, Stance.Prone), Quaternion.identity), Is.LessThan(1f), gun + ": lying");
            }
            Assert.That(Quaternion.Angle(Turned("weapon_m1917", true, Stance.Stand), Quaternion.identity), Is.LessThan(1f), "a handgun is held before him");
        }

        [TestCaseSource(nameof(Guns))]
        public void AShotBringsItToTheShoulderOnTheAimInATenthOfASecondAndItComesDownWithoutAJump(string gun)
        {
            m.SetLoadout(gun);
            var standing = new Pose("standing", 0f, 0f);
            foreach (Pose p in new[] { standing, new Pose("sprinting", 0f, (float)FighterMotion.SPRINT_SPEED, sprint: true) })
            {
                Frames(p, 200);
                m.PlaceGun();
                Vector3 leaves = m.MuzzlePosition();
                Assert.That(Vector3.Dot(leaves - m.BonePosition("spine3"), Vector3.forward), Is.GreaterThan(0.35f), gun + ": a shot at once leaves ahead of the chest");
                Vector3 gunWas = m.Weapon.forward;
                for (int i = 0; i < 6; i++)
                    Frame(standing);
                Assert.That(Vector3.Angle(m.Weapon.forward, Vector3.forward), Is.LessThan(0.5f), gun + ", " + p.Name + ": on the aim after 0.1 s");
                Assert.That(Vector3.Angle(gunWas, Vector3.forward), Is.GreaterThan(20f), gun + ": it was low");
                Assert.That(Vector3.Distance(m.MuzzlePosition(), m.Weapon.TransformPoint(m.MuzzleLocal)), Is.LessThan(1e-4f), "the muzzle that is drawn");
                if (p.V.y == 0f)
                    Assert.That(Vector3.Distance(m.MuzzlePosition(), leaves), Is.LessThan(0.03f), gun + ": where the first shot left from");
                Assert.That(m.HoldErrorRight, Is.LessThan(0.01f));
                Assert.That(m.HoldErrorLeft, Is.LessThan(0.01f));
                Quaternion was = m.Weapon.rotation;
                float most = 0f;
                for (int i = 0; i < 150; i++)
                {
                    Frame(standing);
                    most = Mathf.Max(most, Quaternion.Angle(was, m.Weapon.rotation));
                    was = m.Weapon.rotation;
                }
                Points(out _, out float down);
                Assert.That(down, Is.GreaterThan(20f), gun + ": low again");
                // (it is down in CharacterGait.LOWER_TIME, 0.18 s: it was twice as long on its way, a slower turn)
                Assert.That(most, Is.LessThan(12f), gun + ": the most it turned from one picture to the next on the way down (degrees)");
            }
        }

        [TestCaseSource(nameof(Guns))]
        public void RunningOffRightAfterAShotBothHandsStayOnIt(string gun)
        {
            m.SetLoadout(gun);
            var run = new Pose("running", 0f, (float)FighterMotion.RUN_SPEED);
            var sprint = new Pose("sprinting", 0f, (float)FighterMotion.SPRINT_SPEED, sprint: true);
            float worst = 0f;
            int at = 0;
            for (int step = 0; step < 4; step++)                // (at four moments of his stride)
            {
                Frames(run, 100 + 9 * step);
                m.OnFire();
                Frame(run);
                for (int i = 1; i <= 90; i++)
                {
                    Frame(sprint);
                    Assert.That(m.HoldErrorRight, Is.LessThan(0.01f), gun + ": the firing hand, picture " + i);
                    if (m.HoldErrorLeft > worst)
                    {
                        worst = m.HoldErrorLeft;
                        at = i;
                    }
                }
            }
            Assert.That(worst, Is.LessThan(0.02f), gun + ": m the support hand is off it at most, " + at + " pictures into the sprint");
        }

        // While he stands, his arms are the stand's own; setting off they get a layer of their own over the legs' clips, and
        // they lose it as he stops. Neither is seen: as the clips give them (the hold has not put the hands on the gun yet),
        // no joint from the shoulder to the fingers does more in a picture than he does breathing.
        [Test]
        public void SettingOffAndStoppingHisArmsGoOnWhereTheyAre()
        {
            m.SetLoadout("weapon_ar");
            Transform[] arms = Array.ConvertAll(new[] {
                "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l", "index_01_l", "thumb_02_l",
                "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r", "index_01_r", "thumb_02_r",
            }, m.Bone);
            Assert.That(arms, Has.None.Null);
            Quaternion[] was = Array.ConvertAll(arms, b => b.localRotation);
            double speed = 0.0;
            for (int i = 0; i < 400; i++)
            {
                bool runs = i % 97 >= 40;                   // (each time at another breath)
                speed = GMath.MoveToward(speed, runs ? FighterMotion.RUN_SPEED : 0.0, FighterMotion.ACCEL_FLOOR * Dt);
                now += Dt;
                m.Tick(new GVec2(0f, (float)speed), Stance.Stand, true, false, false, Dt);
                m.SetAim(0f, Vector3.forward);
                m.Animate((float)Dt);
                m.EvaluateGraph();
                for (int b = 0; b < arms.Length; b++)
                {
                    float turned = Quaternion.Angle(was[b], arms[b].localRotation);
                    if (i > 0)
                        Assert.That(turned, Is.LessThan(1f), "picture " + i + ": " + arms[b].name + " (degrees)");
                    was[b] = arms[b].localRotation;
                }
                m.UpdateSkeleton();
            }
        }

        [Test]
        public void HoldingAGunAllocatesNothing()
        {
            m.SetLoadout("weapon_ar");
            var run = new Pose("running", 0f, (float)FighterMotion.RUN_SPEED);
            Frames(run, 120);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                m.Tick(run.V, run.Stance, true, false, i > 30, Dt);
                m.UpdateSkeleton();
                m.MuzzlePosition();
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
        }
    }
}
