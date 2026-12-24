// A shot's fire at the muzzle, the game's own (Tools/ported_from/own_look.txt): one star of the picture and not all four of it, chosen
// and turned by chance, as big as the gun's kind asks, seen in two pictures at least at every picture rate and some 67 ms long,
// at the muzzle of a gun that moves, never large in the picture however near the camera is, one a gun at a time, and nothing
// allocated for it. What of it is still Godot's: EffectsTests (its place, its light).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.Online;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Tests.World
{
    public class MuzzleFlashTests
    {
        GameObject ctx;
        Func<float> keepRandf;
        bool keepLights;

        [SetUp]
        public void SetUp()
        {
            DropRunners();
            keepRandf = Effects.Randf;
            keepLights = Effects.LightsEnabled;
            var random = new System.Random(7);
            Effects.Randf = () => (float)random.NextDouble();
            Effects.LightsEnabled = false;
            ctx = new GameObject("Ctx");
        }

        [TearDown]
        public void TearDown()
        {
            DropRunners();
            UnityEngine.Object.DestroyImmediate(ctx);
            Effects.Randf = keepRandf;
            Effects.LightsEnabled = keepLights;
        }

        static void DropRunners()
        {
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
        }

        EffectsRunner Runner(bool keeps = true)
        {
            EffectsRunner r = Effects.Scene(ctx.transform);
            if (keeps)
                r.Keep();
            return r;
        }

        static List<GameObject> Seen(EffectsRunner r)
        {
            var seen = new List<GameObject>();
            foreach (Transform t in r.transform)
                if (t.name == "MuzzleFlash" && t.gameObject.activeSelf)
                    seen.Add(t.gameObject);
            return seen;
        }

        static string S(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        [Test]
        public void AShotShowsOneStarOfTheFour_EachInItsTurn_AndTurned()
        {
            EffectsRunner r = Runner();
            var shown = new HashSet<Vector2>();
            var turns = new List<float>();
            for (int i = 0; i < 60; i++)
            {
                Effects.MuzzleFlash(ctx.transform, Vector3.zero, Vector3.forward);
                GameObject f = Seen(r)[0];
                Rect uv = Extent(f.GetComponent<MeshFilter>().sharedMesh.uv);
                Assert.That((uv.width, uv.height), Is.EqualTo((0.5f, 0.5f)), "a quarter of the picture: one star");
                Assert.That((uv.x % 0.5f, uv.y % 0.5f), Is.EqualTo((0f, 0f)), "a whole quarter");
                shown.Add(uv.position);
                Assert.That(Vector3.Angle(f.transform.forward, Vector3.forward), Is.LessThan(0.1f), "turned about its own front alone");
                turns.Add(f.transform.localEulerAngles.z);
                for (int k = 0; k < 10; k++)
                    r.Tick(1.0 / 60.0);
                Assert.That(Seen(r), Is.Empty, "its time over");
            }
            Assert.That(shown.Count, Is.EqualTo(4), "all four of them come");
            turns.Sort();
            Assert.That(turns[0] < 40f && turns[turns.Count - 1] > 320f && turns[turns.Count / 2] > 100f && turns[turns.Count / 2] < 260f, Is.True, "any way round");
            Material whole = Effects.FlashMat(false), late = Effects.FlashMat(true);
            Assert.That((whole.GetFloat("_Billboard"), late.GetFloat("_Billboard")), Is.EqualTo((3f, 3f)), "the program that keeps its turn");
            Assert.That((Effects.Adds(whole), Effects.Adds(late)), Is.EqualTo((false, false)), "drawn over a bright wall, not added to it");
            Assert.That(late.GetVector("_BaseColor").w, Is.LessThan(0.7f), "thinner in its later half");
        }

        static Rect Extent(Vector2[] uv)
        {
            Vector2 a = uv[0], b = uv[0];
            foreach (Vector2 p in uv)
            {
                a = Vector2.Min(a, p);
                b = Vector2.Max(b, p);
            }
            return new Rect(a, b - a);
        }

        [Test]
        public void EveryShotIsSeenInTwoPicturesAtLeast_AtEveryPictureRate([Values] bool kept)
        {
            EffectsRunner r = Runner(kept);
            foreach (int fps in new[] { 15, 20, 24, 30, 45, 60, 90, 120, 144 })
            {
                double frame = 1.0 / fps;
                r.Tick(frame);
                Effects.MuzzleFlash(ctx.transform, Vector3.zero, Vector3.forward);
                int pictures = 0, late = 0;
                for (int k = 0; k < 60; k++)
                {
                    r.Tick(frame);                     // the end of a frame: what is active now is in its picture
                    List<GameObject> seen = Seen(r);
                    if (seen.Count == 0)
                        break;
                    pictures++;
                    if (seen[0].GetComponent<MeshRenderer>().sharedMaterial == Effects.FlashMat(true))
                    {
                        late++;
                        Assert.That(seen[0].transform.localScale.x, Is.LessThan(Effects.FLASH_MIDDLE * 0.8f), "smaller, too");
                    }
                }
                double ms = pictures * frame * 1000.0;
                TestContext.WriteLine(fps + " pictures a second: seen in " + pictures + ", " + S(ms) + " ms, the later half in " + late);
                Assert.That(pictures, Is.GreaterThanOrEqualTo(2), fps + " pictures a second");
                Assert.That(late, Is.InRange(1, pictures - 1), fps + ": whole first, thin then");
                if (fps >= 30)
                    Assert.That(ms, Is.InRange(60.0, 72.0), fps + ": how long");
                if (fps == 30)
                    Assert.That(pictures, Is.EqualTo(2), "a dark picture before the next shot of a gun of 100 ms");
            }
        }

        [Test]
        public void ItStaysAtTheMuzzleOfAGunThatMoves_AndWhereItWasWhenTheGunIsGone()
        {
            EffectsRunner r = Runner();
            var holder = new GameObject("Holder");
            CharacterModel gun = holder.AddComponent<CharacterModel>();       // (no body: its muzzle is 1.4 m over its feet)
            Effects.MuzzleFlash(ctx.transform, gun.MuzzlePosition(), Vector3.right, Effects.Flash.Small, gun);
            for (int k = 0; k < 3; k++)
            {
                holder.transform.position += new Vector3(0.2f, 0.1f, 0f);
                r.Tick(1.0 / 60.0);
                Vector3 at = Seen(r)[0].transform.position;
                Assert.That(Vector3.Distance(at, gun.MuzzlePosition() + Vector3.right * 0.08f), Is.LessThan(1e-4f), "picture " + k);
            }
            Vector3 last = Seen(r)[0].transform.position;
            UnityEngine.Object.DestroyImmediate(holder);
            r.Tick(1.0 / 60.0);
            Assert.That(Vector3.Distance(Seen(r)[0].transform.position, last), Is.LessThan(1e-4f), "its fighter gone");
        }

        /// A gun that is still low, or on its way up: another's flash is where one sees its muzzle, one's own where the shot leaves from.
        [Test]
        public void AnothersFlashIsAtTheGunOneSees()
        {
            EffectsRunner r = Runner();
            var holder = new GameObject("Holder");
            Func<double> clock = FighterBase.Clock;
            double now = 100.0;
            FighterBase.Clock = () => now;                  // (before he is made: his gun counts from this clock)
            CharacterModel m = CharacterModel.Create(holder.transform, "wolf");
            m.SetLoadout("weapon_ar");
            for (int k = 0; k < 60; k++)                    // (he stands and has not fired: the gun is low)
            {
                now += 1.0 / 30.0;
                m.Tick(new WolfArena.Core.GVec2(0f, 0f), WolfArena.Core.Rules.Motion.Stance.Stand, true, false, false, 1.0 / 30.0);
                m.SetAim(0f, Vector3.forward);
                m.Animate(1f / 30f);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
            FighterBase.Clock = clock;
            Vector3 drawn = m.Weapon.TransformPoint(m.MuzzleLocal), leaves = m.MuzzlePosition();
            Assert.That(Vector3.Distance(drawn, leaves), Is.GreaterThan(0.1f), "the gun is low as it fires");
            foreach (bool seen in new[] { true, false })
            {
                Effects.MuzzleFlash(ctx.transform, leaves, Vector3.forward, Effects.Flash.Middle, m, seen);
                r.Tick(1.0 / 60.0);
                Vector3 at = Seen(r)[0].transform.position - Vector3.forward * 0.08f;
                Assert.That(Vector3.Distance(at, seen ? drawn : leaves), Is.LessThan(1e-3f), seen ? "another's" : "one's own");
                r.Tick(1.0);
                r.Tick(1.0);
            }
            m.ReleaseGraph();
            UnityEngine.Object.DestroyImmediate(holder);
        }

        [Test]
        public void AGunHasOneFlashAtATime()
        {
            EffectsRunner r = Runner();
            var holders = new List<GameObject> { new GameObject("One"), new GameObject("Two") };
            CharacterModel one = holders[0].AddComponent<CharacterModel>(), two = holders[1].AddComponent<CharacterModel>();
            for (int shot = 0; shot < 6; shot++)            // (a gun of 33 ms: quicker than any)
            {
                Effects.MuzzleFlash(ctx.transform, Vector3.up, Vector3.forward, Effects.Flash.Middle, one);
                Effects.MuzzleFlash(ctx.transform, Vector3.up, Vector3.forward, Effects.Flash.Middle, two);
                Assert.That(Seen(r).Count, Is.EqualTo(2), "one a gun");
                r.Tick(1.0 / 60.0);
                foreach (GameObject f in Seen(r))
                    Assert.That(f.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(Effects.FlashMat(false)), "a new shot's is whole again");
                r.Tick(1.0 / 60.0);
            }
            foreach (GameObject h in holders)
                UnityEngine.Object.DestroyImmediate(h);
        }

        [Test]
        public void ItIsAsBigAsItsGun_AndNeverLargeInThePicture()
        {
            var by = new Dictionary<string, Effects.Flash>
            {
                ["pistol"] = Effects.Flash.Small, ["m1917"] = Effects.Flash.Small, ["sidearm"] = Effects.Flash.Small,
                ["smg"] = Effects.Flash.Small, ["bizon"] = Effects.Flash.Small, ["ar"] = Effects.Flash.Middle, ["ak"] = Effects.Flash.Middle,
                ["groza"] = Effects.Flash.Middle, ["sks"] = Effects.Flash.Middle, ["lever"] = Effects.Flash.Big, ["sg"] = Effects.Flash.Big,
                ["sniper"] = Effects.Flash.Big, ["kar98k"] = Effects.Flash.Big,
            };
            foreach (KeyValuePair<string, Effects.Flash> kv in by)
            {
                Assert.That(Effects.FlashOf(Weapons.Def(kv.Key).Class), Is.EqualTo(kv.Value), kv.Key);
                Assert.That(Effects.FlashOf(OnlineGuns.Of(kv.Key).Class), Is.EqualTo(kv.Value), kv.Key + " online");
            }
            EffectsRunner r = Runner();
            foreach (Effects.Flash kind in new[] { Effects.Flash.Small, Effects.Flash.Middle, Effects.Flash.Big })
            {
                Effects.MuzzleFlash(ctx.transform, Vector3.zero, Vector3.forward, kind);
                r.Tick(1.0 / 60.0);
                Assert.That(Seen(r)[0].transform.localScale.x, Is.EqualTo(Effects.FlashSize(kind)).Within(1e-6f), kind.ToString());
                r.Tick(1.0);
            }
            float half = Mathf.Tan(30f * Mathf.Deg2Rad);            // the view from the hip, 60 degrees high
            foreach (float ahead in new[] { 0.3f, 0.6f, 1f, 1.5f, 2f, 3.9f, 20f })
            {
                float share = Effects.FlashDrawn(Effects.FLASH_BIG, ahead, half) / (2f * half * ahead);
                TestContext.WriteLine("a shotgun's, " + S(ahead) + " m before the camera: " + S(share * 100.0) + " % of the picture's height");
                Assert.That(share, Is.LessThanOrEqualTo(Effects.FLASH_MOST + 1e-4f), S(ahead) + " m");
            }
            Assert.That(Effects.FlashDrawn(Effects.FLASH_MIDDLE, 3.9f, half), Is.EqualTo(Effects.FLASH_MIDDLE), "where one's own gun is seen from: as big as it is");
            string program = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "WolfArena/Shaders/Resources/WorldEffect.shader"));
            Assert.That(program, Does.Contain("float most = " + Effects.FLASH_MOST.ToString(CultureInfo.InvariantCulture) + " * 2.0 *"), "the program's own number");
        }

        [Test]
        public void AFlashAllocatesNothing()
        {
            EffectsRunner r = Runner();
            var holder = new GameObject("Holder");
            CharacterModel gun = holder.AddComponent<CharacterModel>();
            Effects.Randf = () => 0.4f;
            void Shots()
            {
                for (int shot = 0; shot < 4; shot++)
                {
                    Effects.MuzzleFlash(ctx.transform, Vector3.up, Vector3.forward, Effects.Flash.Middle, gun);
                    for (int k = 0; k < 6; k++)
                        r.Tick(1.0 / 60.0);
                }
            }
            Effects.FlashQuad(1);
            Effects.FlashMat(true);
            Shots();
            Assert.That(Shots, Is.Not.AllocatingGCMemory());
            UnityEngine.Object.DestroyImmediate(holder);
        }
    }
}
