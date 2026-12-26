// A fighter loads each of the thirteen guns in its own way (CharacterModel.Reload.cs, GunParts.cs, GunLoads.cs), on the real
// rig with the real gun models at 60 pictures a second: the gun before him, a hand always on it, the magazine out and a new
// one in, the bolt, slide, cylinder or lever worked, nothing in the floor, no picture that jumps, everything in its place and
// the gun in one piece as the time is over. The Godot game has one reload clip for every gun: the gun hung from that clip's
// hand, up to 11 cm in the chest (Tools/ported_from/body.txt).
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
    public sealed class ReloadTests
    {
        const double Dt = 1.0 / 60.0;
        static readonly float Run = (float)FighterMotion.RUN_SPEED;

        GameObject parent;
        CharacterModel m;
        Func<double> clock;
        static double starts = 9000.0;
        double now;
        Vector3 speed, want;
        Stance stance;

        static IEnumerable<string> Guns() => GunHold.Shapes.Select(s => s.Model);

        // (a gun with a magazine as well with rounds left in it: done at 0.76 of the time, its bolt as it is)
        static IEnumerable<TestCaseData> GunsAndPoses() =>
            Guns().SelectMany(g => new[] { "standing", "running", "crouching", "lying" }.SelectMany(p =>
                (GunLoads.Of(g).HasMagazine ? new[] { 1f, 0.76f } : new[] { 1f }).Select(o => new TestCaseData(g, p, o))));

        static double SecondsOf(string gun) => Weapons.DEFS.Values.First(d => d.Model == gun && !d.Melee).Reload;

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = starts += 100.0;                          // (the shots of the test before are long past)
            FighterBase.Clock = () => now;
            CharacterModel.DetailEnabled = false;           // (his hands and the gun's parts are drawn however far he runs from a camera)
            parent = new GameObject(nameof(ReloadTests));
            m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
            speed = want = Vector3.zero;
            stance = Stance.Stand;
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
            CharacterModel.DetailEnabled = true;
        }

        void Frame()
        {
            now += Dt;
            speed = Vector3.MoveTowards(speed, want, 38f * (float)Dt);
            parent.transform.position += speed * (float)Dt;
            m.Tick(new GVec2(speed.x, speed.z), stance, true, false, false, Dt);
            m.SetAim(0f, Vector3.forward);
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        void Frames(double seconds)
        {
            for (int i = (int)Math.Round(seconds / Dt); i > 0; i--)
                Frame();
        }

        static Mesh Drawn(Transform t) => t.GetComponent<MeshFilter>().sharedMesh;

        // the gun as it lies in the model: one mesh (its own parts are drawn besides only while he works at them)
        Mesh GunNow() => m.Weapon.GetComponentsInChildren<MeshFilter>(true).First(f => f.gameObject.name != "Magazine" && f.gameObject.name != "MovingPart").sharedMesh;

        static Vector3 Middle(Transform t)
        {
            Vector3[] v = Drawn(t).vertices;
            Vector3 sum = Vector3.zero;
            foreach (Vector3 p in v)
                sum += p;
            return t.TransformPoint(sum / v.Length);
        }

        [TestCaseSource(nameof(Guns))]
        public void ItsPartsAreWholePiecesOfItsModel(string gun)
        {
            GunLoad load = GunLoads.Of(gun);
            Assert.That(load.Model, Is.EqualTo(gun));
            m.SetLoadout(gun);
            MeshFilter f = m.Weapon.GetComponentsInChildren<MeshFilter>(true).First(x => x.gameObject.name != "Magazine" && x.gameObject.name != "MovingPart");
            Assert.That(f.sharedMesh.isReadable, Is.True, "taken apart as it is drawn");
            GunParts parts = GunParts.Of(f.sharedMesh, m.Weapon.worldToLocalMatrix * f.transform.localToWorldMatrix, load);
            Assert.That(parts, Is.Not.Null);
            Assert.That(parts.RestCount + parts.MagazineCount + parts.PartCount, Is.EqualTo(parts.Count), "each triangle once");
            Assert.That(parts.Count, Is.EqualTo(f.sharedMesh.triangles.Length / 3));
            Assert.That(parts.MagazineCount, load.HasMagazine ? Is.InRange(12, parts.Count / 2) : Is.EqualTo(0));
            Assert.That(parts.PartCount, load.HasPart ? Is.InRange(12, parts.Count / 2) : Is.EqualTo(0));
            Assert.That(parts.Magazine, Is.Not.Null, "something to put in");
            Assert.That(parts.Part != null, Is.EqualTo(load.HasPart));
            // (in the gun's frame both, where the table has them; the box he has in his hand as well)
            Bounds mag = parts.Magazine.bounds;
            Vector3 low = new Vector3(load.MagMin.x, load.MagMin.y, load.MagMin.z), high = new Vector3(load.MagMax.x, load.MagMax.y, load.MagMax.z);
            var held = new Bounds(new Vector3(load.HeldAt.x, load.HeldAt.y, load.HeldAt.z), new Vector3(load.HeldSize.x, load.HeldSize.y, load.HeldSize.z));
            if (!load.HasMagazine)
                low = high = held.center;
            if (load.HeldSize.x > 0f)
            {
                low = Vector3.Min(low, held.min);
                high = Vector3.Max(high, held.max);
            }
            for (int i = 0; i < 3; i++)
            {
                Assert.That(mag.min[i], Is.GreaterThan(low[i] - 0.001f), "axis " + i);
                Assert.That(mag.max[i], Is.LessThan(high[i] + 0.001f), "axis " + i);
            }
        }

        [TestCaseSource(nameof(GunsAndPoses))]
        public void HeLoadsItInItsTimeAndNothingJumps(string gun, string pose, float over)
        {
            GunLoad load = GunLoads.Of(gun);
            double seconds = SecondsOf(gun);
            stance = pose == "crouching" ? Stance.Crouch : pose == "lying" ? Stance.Prone : Stance.Stand;
            want = pose == "running" ? new Vector3(0f, 0f, Run) : Vector3.zero;
            m.SetLoadout(gun);
            Frames(2.0);
            Mesh whole = GunNow();
            Assert.That(m.Magazine, Is.Null);
            Assert.That(m.MovingPart, Is.Null, "in one piece while he does not load it");

            Transform[] joints = new[] { "hand_l", "hand_r", "lowerarm_l", "lowerarm_r", "head" }.Select(m.Bone).ToArray();
            float[] most = { 18f, 18f, 18f, 18f, 3f };       // cm in one picture
            var was = new Vector3[joints.Length];
            Vector3 gunWas = Vector3.zero;
            Quaternion turnWas = Quaternion.identity, chestWas = Quaternion.identity;
            GunShape shape = GunHold.ShapeOf(gun);
            float far = 0f, worked = 0f, grip = 0f;
            if (over < 1f)
                m.PlayReload((float)seconds, over);
            else
                m.PlayReload((float)seconds);
            int pictures = (int)Math.Ceiling(seconds * over / Dt) + 12;
            for (int i = 0; i < pictures; i++)
            {
                Frame();
                string when = $"{gun} {pose}, {(i + 1) * Dt:0.00} of {seconds:0.00} s: ";
                Vector3 at = parent.transform.position;
                for (int j = 0; j < joints.Length; j++)
                {
                    Vector3 p = joints[j].position - at;
                    if (i > 0 && Vector3.Distance(p, was[j]) * 100f > most[j])
                        Assert.Fail($"{when}{joints[j].name} moves {Vector3.Distance(p, was[j]) * 100f:0.0} cm in one picture");
                    if (p.y < 0.005f)
                        Assert.Fail($"{when}{joints[j].name} is {p.y * 100f:0.0} cm in the floor");
                    was[j] = p;
                }
                Transform w = m.Weapon;
                Vector3 gunAt = w.position - at;
                if (i > 0 && Vector3.Distance(gunAt, gunWas) * 100f > 12f)
                    Assert.Fail($"{when}the gun moves {Vector3.Distance(gunAt, gunWas) * 100f:0.0} cm in one picture");
                if (i > 0 && Quaternion.Angle(w.rotation, turnWas) > 26f)
                    Assert.Fail($"{when}the gun turns {Quaternion.Angle(w.rotation, turnWas):0} degrees in one picture");
                gunWas = gunAt;
                turnWas = w.rotation;
                foreach (Vector3 end in new[] { new Vector3(0f, shape.BoreY, shape.MuzzleZ), new Vector3(0f, shape.BoreY, -shape.ButtBack), shape.Stock ? Vector3.zero : new Vector3(0f, -0.05f, 0f) })
                    if ((w.position + w.rotation * end).y < 0.005f)
                        Assert.Fail($"{when}the gun is in the floor");
                Assert.That(m.HoldErrorRight, Is.LessThan(0.02f), when + "the firing hand is on the grip, or at the bolt");
                // (lying, that arm is 3 cm short of the longest gun's fore-end, whether he loads it or not)
                Assert.That(m.HoldErrorLeft, Is.LessThan(gun == "weapon_sniper" && pose == "lying" ? 0.035f : 0.02f), when + "the support hand is on the gun, or at work");
                if (m.Locomotion.Loading.Right(now).Home)
                    grip = Mathf.Max(grip, Vector3.Distance(m.Bone("hand_r").position, w.position));
                if (m.Magazine != null)
                {
                    float off = m.Magazine.localPosition.magnitude;
                    far = Mathf.Max(far, off);
                    if (off > 0.01f)
                        Assert.That(Vector3.Distance(Middle(m.Magazine), m.Bone("hand_l").position), Is.LessThan(0.26f), when + "what he puts in is in his left hand");
                }
                if (m.MovingPart != null)
                    worked = Mathf.Max(worked, Vector3.Distance(m.MovingPart.TransformPoint(Knob(load)), w.TransformPoint(Knob(load))));
            }
            Assert.That(grip, Is.LessThan(0.14f), "the grip in his right hand");
            Assert.That(far, Is.GreaterThan(0.2f), "what goes in came from his hip");
            Assert.That(worked, load.HasPart && over == 1f ? Is.GreaterThan(0.028f) : Is.EqualTo(0f), "its bolt, slide, cylinder or lever moved");
            Assert.That(m.Locomotion.Loading.On, Is.False);
            Assert.That(GunNow(), Is.SameAs(whole), "in one piece again");
            Assert.That(m.Magazine == null && m.MovingPart == null, Is.True);
            Frames(0.2);
            Assert.That(m.HoldErrorLeft + m.HoldErrorRight, Is.LessThan(gun == "weapon_sniper" && pose == "lying" ? 0.035f : 0.01f), "both hands on it");
        }

        static Vector3 Knob(GunLoad load) => new Vector3(load.Knob.x, load.Knob.y, load.Knob.z);

        /// His head stays where the server has it: a look down at the gun, no more.
        [TestCase(Stance.Stand)]
        [TestCase(Stance.Crouch)]
        [TestCase(Stance.Prone)]
        public void HisHeadStaysWhereItWas(Stance as_)
        {
            stance = as_;
            foreach (string gun in new[] { "weapon_ak", "weapon_groza", "weapon_kar98k", "weapon_pistol" })
            {
                m.SetLoadout(gun);
                Frames(2.0);
                Vector3 before = Vector3.zero;
                for (int i = 0; i < 60; i++)
                {
                    Frame();
                    before += m.Bone("head").position / 60f;
                }
                m.PlayReload((float)SecondsOf(gun));
                for (int i = (int)(SecondsOf(gun) / Dt); i > 0; i--)
                {
                    Frame();
                    Assert.That(Vector3.Distance(m.Bone("head").position, before), Is.LessThan(0.03f), gun);
                }
            }
        }

        [TestCase("weapon_kar98k")]
        [TestCase("weapon_sniper")]
        public void TheBoltIsWorkedAfterEachShotWhileTheGunStaysUp(string gun)
        {
            m.SetLoadout(gun);
            Frames(2.0);
            Mesh whole = GunNow();
            GunLoad load = GunLoads.Of(gun);
            for (int shot = 0; shot < 2; shot++)
            {
                m.OnFire();
                Frames(0.2);
                Vector3 up = m.Weapon.rotation * Vector3.forward, was = m.Bone("hand_r").position;
                float worked = 0f, hand = 0f;
                for (int i = 0; i < 60; i++)
                {
                    Frame();
                    Vector3 at = m.Bone("hand_r").position;
                    Assert.That(Vector3.Distance(at, was) * 100f, Is.LessThan(8f), "no picture jumps");
                    was = at;
                    if (m.MovingPart != null)
                    {
                        worked = Mathf.Max(worked, Vector3.Distance(m.MovingPart.TransformPoint(Knob(load)), m.Weapon.TransformPoint(Knob(load))));
                        hand = Mathf.Max(hand, Vector3.Distance(at, m.Weapon.position));
                    }
                    Assert.That(Vector3.Angle(m.Weapon.rotation * Vector3.forward, up), Is.LessThan(3f), "the gun stays on what he aims at");
                    Assert.That(m.HoldErrorLeft, Is.LessThan(0.01f), "the left hand holds it");
                }
                Assert.That(worked, Is.GreaterThan(0.08f), "open and shut");
                Assert.That(hand, Is.GreaterThan(0.10f), "the hand at the bolt");
                Assert.That(GunNow(), Is.SameAs(whole));
                Assert.That(m.HoldErrorRight, Is.LessThan(0.01f), "back on the grip before the next shot");
                Frames(0.1);
            }
        }

        [TestCase("a heal")]
        [TestCase("another gun")]
        [TestCase("a shot")]
        [TestCase("he is out")]
        [TestCase("a new round")]
        public void GivenUpInItsMiddleTheGunIsInOnePieceAndNothingJumps(string why)
        {
            foreach (string gun in new[] { "weapon_ar", "weapon_sg", "weapon_kar98k", "weapon_m1917" })
            {
                m.SetLoadout(gun);
                Frames(1.5);
                Mesh whole = GunNow();
                m.PlayReload((float)SecondsOf(gun));
                Frames(SecondsOf(gun) * 0.45);
                Assert.That(GunNow(), Is.Not.SameAs(whole), "at work");
                switch (why)
                {
                    case "a heal": m.PlayHeal(true); break;
                    case "another gun": m.PlaySwap("weapon_sidearm", 0.3f); break;
                    case "a shot": m.OnFire(); break;
                    case "he is out": m.PlayDeath(); break;
                    default: m.Revive(); break;
                }
                Transform of = m.Weapon;
                Vector3 l = m.Bone("hand_l").position, r = m.Bone("hand_r").position;
                for (int i = 0; i < 40; i++)
                {
                    Frame();
                    Assert.That(m.Locomotion.Loading.On, Is.False, why);
                    if (m.Weapon == of && !(why == "a shot" && GunLoads.Of(gun).WorkedByHand))
                        Assert.That(GunNow(), Is.SameAs(whole), $"{gun}, {why}: in one piece, picture {i}");
                    float most = why == "he is out" ? 0.25f : 0.2f;     // (falling, he is down in a third of a second)
                    Assert.That(Vector3.Distance(m.Bone("hand_l").position, l), Is.LessThan(most), $"{gun}, {why}: the left hand, picture {i}");
                    Assert.That(Vector3.Distance(m.Bone("hand_r").position, r), Is.LessThan(most), $"{gun}, {why}: the right hand, picture {i}");
                    l = m.Bone("hand_l").position;
                    r = m.Bone("hand_r").position;
                }
                m.PlayHeal(false);
                m.Revive();
            }
        }
    }
}
