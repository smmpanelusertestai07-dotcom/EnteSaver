// The effects a match keeps ready (Scripts/Game/Effects: EffectsRunner.Keep, Effects.WarmUp), Unity's own: Godot makes each
// effect's nodes when it shows. Held here:
// - once a match's scene is warmed up, its shots, hits, walls and frags make no object, no mesh, no material and no texture,
//   at every graphics level and when the level changes in the fight, and nothing is allocated (a shotgun blast at a wall, on
//   a body, a wall and a frag), in the frame it is fired in and in those after it;
// - more effects at once than were ready are made then, and kept: the next time as many make nothing;
// - a node that comes again is as one made now: the default layer after the warm-up's, no scale, colour, light or particle of
//   its last time; the same random numbers give the same particles in the same places, drawn as many;
// - what an impact sounds like is asked once for a collider;
// - the scene's end frees the meshes that wait too, and one match after another leaves no more behind than one.
// That a kept effect shows where, how long and as strong as Godot's is EffectsTests' and EffectFramesTests' (their checks run
// on a runner that keeps and on one that does not).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game.Tests.World
{
    public class EffectPoolTests
    {
        const double Frame = 1.0 / 60.0;

        GameObject ctx, wall;
        Collider wallCollider;
        Func<float> keepRandf;
        Func<long> keepTicks;
        Func<GameObject> keepExtra;
        Func<bool> keepInPhysics;
        double keepLastDelta, keepShare;
        bool keepLights;
        System.Random random;
        long now;

        [SetUp]
        public void SetUp()
        {
            keepRandf = Effects.Randf;
            keepTicks = Effects.TicksMsec;
            keepExtra = Effects.WarmUpExtra;
            keepInPhysics = Effects.InPhysics;
            keepLastDelta = Effects.LastFrameDelta;
            keepLights = Effects.LightsEnabled;
            keepShare = Effects.ParticleShare;
            random = new System.Random(19);
            Effects.Randf = NextRandom;
            now = 1000000;
            Effects.TicksMsec = Ticks;
            Effects.WarmUpExtra = null;
            Effects.InPhysics = InProcess;
            Effects.LastFrameDelta = Frame;
            Effects.Configure(3, true);
            Services.Reset();
            Services.Register<IAudio>(new Silent());
            ctx = new GameObject("Ctx");
            wall = new GameObject("Container_7");
            wallCollider = wall.AddComponent<BoxCollider>();
        }

        [TearDown]
        public void TearDown()
        {
            DropRunners();
            UnityEngine.Object.DestroyImmediate(ctx);
            UnityEngine.Object.DestroyImmediate(wall);
            Services.Reset();
            Effects.Randf = keepRandf;
            Effects.TicksMsec = keepTicks;
            Effects.WarmUpExtra = keepExtra;
            Effects.InPhysics = keepInPhysics;
            Effects.LastFrameDelta = keepLastDelta;
            Effects.LightsEnabled = keepLights;
            Effects.ParticleShare = keepShare;
        }

        float NextRandom() => (float)random.NextDouble();
        long Ticks() => now;
        static bool InProcess() => false;

        static void DropRunners()
        {
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
        }

        // (counts, so that a call allocates nothing of its own)
        sealed class Silent : IAudio
        {
            public int Played;
            public string Last;

            public void Play(string soundName, double volumeDb, double pitch) => Played++;
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb, double pitch, double maxDistance)
            {
                Played++;
                Last = soundName;
            }
            public void PlayMusic(string soundName, double volumeDb) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb) { }
            public void StopAmbience() { }
        }

        EffectsRunner Runner => Effects.Scene(ctx.transform);

        void Run(double seconds)
        {
            EffectsRunner r = Runner;
            for (int f = 0; f < seconds / Frame; f++)
            {
                now += 16;
                r.Tick(Frame);
            }
        }

        // a match's scene, its warm-up over
        void Warmed()
        {
            Effects.WarmUp(ctx.transform);
            Run(2.0);
        }

        // perform_shot of a shotgun at a wall 12 m ahead: 8 pellets' chips and holes and their one cloud, the tracers of the first pellet
        // and every third, one flash
        void BlastAtTheWall()
        {
            var muzzle = new Vector3(0f, 1.4f, 0f);
            var blast = new Effects.Blast();
            for (int i = 0; i < 8; i++)
            {
                var end = new Vector3(-0.7f + 0.2f * i, 1f + 0.1f * (i % 4), 12f);
                if (i % 3 == 0)
                    Effects.Tracer(ctx.transform, muzzle, end);
                Effects.Impact(ctx.transform, end, Vector3.back, muzzle, true);
                blast.Add(end, Vector3.back);
                Effects.ImpactSound(ctx.transform, end, wallCollider);
            }
            blast.Cloud(ctx.transform);
            Effects.MuzzleFlash(ctx.transform, muzzle, Vector3.forward, Effects.Flash.Big);
        }

        void BlastOnABody()
        {
            for (int i = 0; i < 8; i++)
                Effects.HitSpark(ctx.transform, new Vector3(0.05f * i, 1.2f, 6f), Vector3.back, i == 0, true);
            Effects.MuzzleFlash(ctx.transform, new Vector3(0f, 1.4f, 0f), Vector3.forward, Effects.Flash.Big);
        }

        void AWallAndAFrag()
        {
            Effects.ShieldForm(ctx.transform, new Vector3(2f, 0f, 5f), Quaternion.identity);
            Effects.ShieldHit(ctx.transform, new Vector3(2f, 1f, 5f), Vector3.back);
            Effects.ShieldBreak(ctx.transform, new Vector3(2f, 0f, 5f));
            Effects.Explosion(ctx.transform, new Vector3(-3f, 0.2f, 8f));
            Effects.Eliminated(ctx.transform, new Vector3(0f, 0f, 6f));
        }

        // two blasts of each, 0.3 s apart, a wall and a frag, and the frames until all of it is over
        void AFight()
        {
            for (int k = 0; k < 2; k++)
            {
                BlastAtTheWall();
                Run(0.3);
                BlastOnABody();
                Run(0.3);
            }
            AWallAndAFrag();
            Run(2.5);
        }

        static int[] Things() => new[]
        {
            Resources.FindObjectsOfTypeAll<Transform>().Length, Resources.FindObjectsOfTypeAll<Mesh>().Length,
            Resources.FindObjectsOfTypeAll<Material>().Length, Resources.FindObjectsOfTypeAll<Texture>().Length,
            Resources.FindObjectsOfTypeAll<Component>().Length,
        };

        // Things while a blast is still in the air: what is made and freed again counts too
        int[] ThingsInTheAir(Action shot)
        {
            shot();
            Run(3 * Frame);
            int[] seen = Things();
            Run(2.5);
            return seen;
        }

        // (what a test build's log names when the picture took long: App/SpeedTest/SlowFrames)
        [Test]
        public void ABlastAndABodyMarkTheirPicture()
        {
            Effects.Configure(2, true);
            Warmed();
            FrameMarks.Take();
            BlastAtTheWall();
            Assert.That(FrameMarks.Take() & (FrameMarks.Blast | FrameMarks.Fall), Is.Zero, "a shot is no heavy moment");
            Effects.Explosion(ctx.transform, new Vector3(-3f, 0.2f, 8f));
            Assert.That(FrameMarks.Take() & (FrameMarks.Blast | FrameMarks.Fall), Is.EqualTo(FrameMarks.Blast));
            Effects.Eliminated(ctx.transform, new Vector3(0f, 0f, 6f));
            Assert.That(FrameMarks.Take() & (FrameMarks.Blast | FrameMarks.Fall), Is.EqualTo(FrameMarks.Fall));
            Run(2.5);
        }

        [Test]
        public void AfterTheWarmUpAShotMakesNothing([Values(0, 1, 2, 3)] int level, [Values] bool full)
        {
            Effects.Configure(level, full);
            Warmed();
            int[] before = Things();
            Assert.That(ThingsInTheAir(BlastAtTheWall), Is.EqualTo(before), "a blast at a wall");
            Assert.That(ThingsInTheAir(BlastOnABody), Is.EqualTo(before), "a blast on a body");
            Assert.That(ThingsInTheAir(AWallAndAFrag), Is.EqualTo(before), "a wall formed, hit and broken, a frag, a body");
            Assert.That(Things(), Is.EqualTo(before), "and nothing is gone after it");
            Assert.That(Runner.Bursts.Count, Is.Zero, "all of it is over");
        }

        [Test]
        public void AfterTheWarmUpAShotAllocatesNothing([Values(0, 3)] int level)
        {
            Effects.Configure(level, true);
            // (each window is the first fight after a warm-up)
            QuietFrame.AllocatesNothing(AFight, "two blasts at a wall and on a body, a wall and a frag", () =>
            {
                DropRunners();
                Warmed();
            });
            Assert.That(() => QuietFrame.AllocatesNothing(AFight, "it", DropRunners), Throws.TypeOf<AssertionException>(),
                "(without a warm-up the same fight does)");
        }

        [Test]
        public void ALevelChangedInTheFightMakesNothingNew()
        {
            Warmed();
            int[] before = Things();
            for (int level = 3; level >= 0; level--)
            {
                Effects.Configure(level, level % 2 == 0);
                Assert.That(ThingsInTheAir(BlastAtTheWall), Is.EqualTo(before), "level " + level.ToString(CultureInfo.InvariantCulture));
                Assert.That(ThingsInTheAir(AWallAndAFrag), Is.EqualTo(before), "level " + level.ToString(CultureInfo.InvariantCulture));
            }
        }

        [Test]
        public void MoreAtOnceThanWereReadyAreKeptToo()
        {
            Warmed();
            void Everybody()
            {
                for (int i = 0; i < 20; i++)
                    BlastAtTheWall();
                AWallAndAFrag();
                AWallAndAFrag();
            }
            int[] ready = Things();
            int[] most = ThingsInTheAir(Everybody);
            Assert.That(most[1], Is.GreaterThan(ready[1]), "twenty blasts in one frame: more than were ready");
            Assert.That(Things(), Is.EqualTo(most), "none of them goes");
            Assert.That(ThingsInTheAir(Everybody), Is.EqualTo(most), "and as many again make nothing");
        }

        [Test]
        public void AKeptBurstIsAsOneMadeNow()
        {
            // a runner without a warm-up makes its bursts; the same calls with the same random numbers on one that has shown others
            List<Vector3[]> made = Drawn(false, out List<Bounds> madeBounds, out List<uint> madeIndices);
            DropRunners();
            List<Vector3[]> kept = Drawn(true, out List<Bounds> keptBounds, out List<uint> keptIndices);
            Assert.That(kept.Count, Is.EqualTo(made.Count));
            for (int i = 0; i < made.Count; i++)
            {
                string what = "burst " + i.ToString(CultureInfo.InvariantCulture);
                Assert.That(keptIndices[i], Is.EqualTo(madeIndices[i]), what + ": as many boxes drawn");
                for (int v = 0; v < made[i].Length; v++)
                    Assert.That((kept[i][v] - made[i][v]).magnitude, Is.LessThan(1e-6f), what + ": in the same places");
                Assert.That((keptBounds[i].center - madeBounds[i].center).magnitude + (keptBounds[i].size - madeBounds[i].size).magnitude,
                    Is.LessThan(1e-5f), what + ": and the same bounds");
            }
        }

        List<Vector3[]> Drawn(bool warmed, out List<Bounds> bounds, out List<uint> indices)
        {
            if (warmed)
            {
                Warmed();
                AFight();                               // (each of them drawn, bigger and smaller, before)
            }
            random = new System.Random(7);
            EffectsRunner r = Runner;
            Effects.Configure(3, true);
            BlastAtTheWall();
            Effects.Configure(0, true);                 // (half the particles: fewer than the ones before drew)
            BlastOnABody();
            AWallAndAFrag();
            for (int f = 0; f < 6; f++)
                r.Tick(Frame);
            var vertices = new List<Vector3[]>();
            bounds = new List<Bounds>();
            indices = new List<uint>();
            var puff = new List<Vector2>();
            foreach (EffectBurst b in r.Bursts)
            {
                if (b.Wait > 0.0)
                {
                    Assert.That(b.Showing, Is.False, "an explosion's smoke comes later: nothing of what it was before is seen meanwhile");
                    continue;
                }
                b.Mesh.GetUVs(1, puff);                 // (a box's corners are where they are; a puff's reach out from its middle, a streak's too)
                Vector3[] all = b.Mesh.vertices;
                Array.Resize(ref all, b.Amount * 8);
                vertices.Add(all);
                Bounds of = b.Mesh.bounds;
                bounds.Add(of);
                Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
                for (int v = 0; v < all.Length; v++)
                {
                    Vector3 reach = Vector3.one * (b.Puffs ? puff[v].x : b.Streaks ? EffectBurst.STREAK_REACH : 0f);
                    low = Vector3.Min(low, all[v] - reach);
                    high = Vector3.Max(high, all[v] + reach);
                }
                Assert.That((of.min - low).magnitude + (of.max - high).magnitude, Is.LessThan(1e-4f), "the bounds of the pieces it draws");
                indices.Add(b.Mesh.GetIndexCount(0));
                Assert.That(b.Showing, Is.True);
            }
            return vertices;
        }

        [Test]
        public void WhatComesAgainHasNothingOfItsLastTime()
        {
            Warmed();                                   // (the warm-up drew everything on the actors' layer, and the light on the floor went)
            var floor = new GameObject("Floor") { layer = Layers.World };
            floor.AddComponent<BoxCollider>().size = new Vector3(6f, 0.1f, 6f);
            floor.transform.position = new Vector3(-3f, 0f, 8f);
            Physics.SyncTransforms();
            Effects.Explosion(ctx.transform, new Vector3(-3f, 0.2f, 8f));
            UnityEngine.Object.DestroyImmediate(floor);
            BlastAtTheWall();
            EffectsRunner r = Runner;
            int seen = 0;
            foreach (Transform t in r.transform)
            {
                if (!t.gameObject.activeSelf || t.gameObject == r.Holes)
                    continue;
                seen++;
                foreach (Transform part in t.GetComponentsInChildren<Transform>(true))
                    Assert.That(part.gameObject.layer, Is.EqualTo(Layers.World), part.name + ": the default layer");
                if (t.name == "BlastLight" || t.name == "Burn")
                {
                    Assert.That(t.localScale.x, Is.EqualTo(t.name == "Burn" ? Effects.BURN_M : Effects.BLAST_LIGHT_M), t.name + ": as wide as ever");
                    Assert.That(Effects.Modulate(t.gameObject), Is.EqualTo(Color.white), "and whole");
                }
                if (t.name == "ExplosionLight")
                    Assert.That(t.GetComponent<Light>().intensity, Is.EqualTo(6f), "its light at its strongest");
                if (t.name == "MuzzleLight")
                    Assert.That(t.GetComponent<Light>().intensity, Is.EqualTo(2.2f), "a shotgun's flash");
            }
            Assert.That(seen, Is.EqualTo(3 + 2 + 9 + 5 + 3), "tracers, the flash and its light, the bursts, the frag's, its light, that on the floor, its mark");
            Run(Effects.BURN_S + 0.5);
            foreach (Transform t in r.transform)
                Assert.That(t.gameObject.activeSelf, Is.EqualTo(t.gameObject == r.Holes), t.name + ": over");
        }

        [Test]
        public void AnImpactsSoundIsAskedOnceForACollider()
        {
            Warmed();
            Services.TryGet(out IAudio audio);
            var heard = (Silent)audio;
            now += 1000;
            Effects.ImpactSound(ctx.transform, Vector3.zero, wallCollider);
            Assert.That(heard.Last, Is.EqualTo("impact_metal"), "a container");
            now += 1000;
            Effects.ImpactSound(ctx.transform, Vector3.zero, null);
            Assert.That(heard.Last, Is.EqualTo("impact_concrete"));
            var late = new GameObject("Crate_2");       // (made after the warm-up: a shield wall, a frag)
            try
            {
                Collider crate = late.AddComponent<BoxCollider>();
                now += 1000;
                Effects.ImpactSound(ctx.transform, Vector3.zero, crate);
                Assert.That(heard.Last, Is.EqualTo("impact_wood"));
                QuietFrame.AllocatesNothing(() => Effects.ImpactSound(ctx.transform, Vector3.zero, crate),
                    "a hit on a crate that was hit before", () => now += 1000);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(late);
            }
        }

        [Test]
        public void TheScenesEndFreesTheMeshesThatWait()
        {
            int before = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            Warmed();
            BlastAtTheWall();
            EffectsRunner r = Runner;
            r.Release();
            UnityEngine.Object.DestroyImmediate(r.gameObject);
            // (the boxes, the quads and the ball stay, one of each: Effects.Boxes, Effects.Quads)
            int shared = Effects.Boxes.Count + Effects.Quads.Count + 2;
            Assert.That(Resources.FindObjectsOfTypeAll<Mesh>().Length, Is.LessThanOrEqualTo(before + shared));
        }

        // a match keeps its effects to its end: the next one makes its own, and nothing of any of them stays
        [Test]
        public void OneMatchAfterAnotherLeavesNoMoreThanOne()
        {
            int[] first = null;
            for (int match = 0; match < 3; match++)
            {
                Warmed();
                int[] ready = Things();
                for (int i = 0; i < 10; i++)
                    BlastAtTheWall();                   // (more than were ready: kept too)
                AFight();
                Assert.That(Things()[1], Is.GreaterThanOrEqualTo(ready[1]));
                DropRunners();
                int[] left = Things();
                first ??= left;
                Assert.That(left, Is.EqualTo(first), "after match " + (match + 1).ToString(CultureInfo.InvariantCulture));
            }
        }

        // what one blast costs, for the log: not a check of the clock
        [Test]
        public void WhatABlastCosts()
        {
            double Cost(bool warmed, out double worst)
            {
                DropRunners();
                if (warmed)
                    Warmed();
                else
                {
                    BlastAtTheWall();                   // (the materials, the shared meshes and the holes' layer are there)
                    Run(2.0);
                }
                var clock = new Stopwatch();
                double all = 0;
                worst = 0;
                const int n = 20;
                for (int i = 0; i < n; i++)
                {
                    clock.Restart();
                    BlastAtTheWall();
                    double ms = clock.Elapsed.TotalMilliseconds;
                    all += ms;
                    worst = Math.Max(worst, ms);
                    Run(1.0);
                }
                return all / n;
            }
            double plain = Cost(false, out double plainWorst), ready = Cost(true, out double readyWorst);
            var fill = Stopwatch.StartNew();
            DropRunners();
            fill.Restart();
            Effects.WarmUp(ctx.transform);
            TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "a shotgun blast's own time: {0:0.000} ms made on demand (worst {1:0.000}), {2:0.000} ms from the kept ones (worst {3:0.000}); the warm-up {4:0.0} ms",
                plain, plainWorst, ready, readyWorst, fill.Elapsed.TotalMilliseconds));
        }
    }
}
