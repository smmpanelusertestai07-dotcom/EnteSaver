// What the big map answers a bullet, a blast and a wading man with: stone, steel, wood and earth each in its own way, its water with water;
// and the flash of a fight one only sees from afar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Game.World;
using ToAllocate = UnityEngine.TestTools.Constraints.ConstraintExtensions;

namespace WolfArena.App.Tests
{
    public class BayGroundTests
    {
        const float DT = 1f / 60f;

        GameObject root;
        BayMatch match;
        Camera camera;
        EffectsRunner effects;
        BaySplashes water;
        Func<long> ticks;
        long now = 1000000;

        [OneTimeSetUp]
        public void Up()
        {
            root = new GameObject("Bay ground test");
            camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            match = BayMatch.Create(root.transform, camera, null, 5, 1);
            effects = Effects.Scene(match);
            water = root.GetComponentInChildren<BaySplashes>();
            ticks = Effects.TicksMsec;
            Effects.TicksMsec = () => now;
        }

        [OneTimeTearDown]
        public void Down()
        {
            Effects.TicksMsec = ticks;
            UnityEngine.Object.DestroyImmediate(root);
            Assert.That(Effects.WaterHeight == null && Effects.WaterSplash == null, "the map takes its water with it");
        }

        static string Boxes(Color c, bool adds = false) => Effects.MatKey(c, adds, null, false);

        static string Puffs(Color c) => Boxes(c) + Effects.PUFFS;

        // the materials of what one hit throws up, and whether it leaves a hole
        (string[] thrown, bool hole) Hit(Vector3 at, Vector3 normal, Vector3 from = default)
        {
            int first = effects.Bursts.Count, hole = effects.NextHole;
            now += 1000;
            Effects.Impact(match, at, normal, from);
            return (effects.Bursts.Skip(first).Select(b => b.Material.name).ToArray(), effects.NextHole != hole);
        }

        // the upper sides of the map's own boxes that are made of this, as far as they lie open
        IEnumerable<RaycastHit> Tops(Func<BayShape, bool> these)
        {
            foreach (BayShape s in match.World.Map.Shapes)
            {
                if (!these(s) || !s.Body(out GVec3 middle, out GVec3 half, out _, out GVec3 up, out _))
                    continue;
                Vector3 high = GodotSpace.ToUnity(up), top = GodotSpace.ToUnity(middle) + high * (float)half.y;
                if (Physics.Raycast(top + high * 0.4f, -high, out RaycastHit hit, 0.42f, 1 << Layers.World, QueryTriggerInteraction.Ignore) && (hit.point - top).sqrMagnitude < 1e-3f)
                    yield return hit;
            }
        }

        [TestCase(Ground.Concrete)]
        [TestCase(Ground.Metal)]
        [TestCase(Ground.Wood)]
        [TestCase(Ground.Earth)]
        public void ABulletIsAnsweredByWhatItMeets(Ground made)
        {
            var kinds = new BayGround(null);
            List<RaycastHit> tops = Tops(s => !BayStands.IsBody(s) && kinds.Of(s) == made).Take(300).ToList();
            Assert.That(tops.Count, Is.GreaterThan(20));
            int right = tops.Count(h => Effects.GroundOf(h.collider, h.triangleIndex) == made);
            Assert.That(right, Is.GreaterThan(tops.Count * 9 / 10), right + " of " + tops.Count + " (two of them may lie in one another)");
            RaycastHit hit = tops.First(h => Effects.GroundOf(h.collider, h.triangleIndex) == made && !(h.point.y < Effects.WaterHeight(h.point)));
            (string[] thrown, bool hole) = Hit(hit.point, hit.normal);
            string[] want = made == Ground.Metal ? new[] { Boxes(Effects.SPARK, true) }
                : made == Ground.Wood ? new[] { Boxes(Effects.SPLINTER), Puffs(Effects.SAWDUST) }
                : made == Ground.Earth ? new[] { Boxes(Effects.CLOD), Puffs(Effects.EARTH_DUST) }
                : new[] { Boxes(Effects.CHIP), Puffs(Effects.DUST) };
            Assert.That(thrown, Is.EqualTo(want));
            Assert.That(hole, Is.EqualTo(made != Ground.Earth), "a round hole stays in what is hard");
        }

        [Test]
        public void AFinishedThingIsMadeOfWhatItShows()
        {
            var seen = new HashSet<Ground>();
            foreach (RaycastHit hit in Tops(s => BayStands.IsBody(s)))
                seen.Add(Effects.GroundOf(hit.collider, hit.triangleIndex));
            Assert.That(seen, Is.SupersetOf(new[] { Ground.Metal, Ground.Wood, Ground.Concrete }));
        }

        // a place in the river with so much water over its bed
        Vector3 InTheRiver(float least, float most)
        {
            for (float z = -120f; z < 120f; z += 3f)
                for (float x = 172f; x < 198f; x += 0.5f)
                    if (Physics.Raycast(new Vector3(x, 12f, z), Vector3.down, out RaycastHit hit, 20f, 1 << Layers.World, QueryTriggerInteraction.Ignore))
                    {
                        float deep = Effects.WaterHeight(hit.point) - hit.point.y;
                        if (deep > least && deep < most && hit.normal.y > 0.95f)
                            return hit.point;
                    }
            Assert.Fail("no such place");
            return default;
        }

        [Test]
        public void TheRiverIsHitAsWater()
        {
            Vector3 bed = InTheRiver(0.4f, 1.1f);
            float level = Effects.WaterHeight(bed);
            Assert.That(float.IsNaN(Effects.WaterHeight(GodotSpace.ToUnity(new GVec3(match.World.Map.Places[4].X, 0, match.World.Map.Places[4].Z)))), "the market is dry while its walls stand");
            int before = water.Thrown;
            (string[] thrown, bool hole) = Hit(bed, Vector3.up, bed + new Vector3(-20f, 6f, 0f));
            Assert.That(thrown, Is.EqualTo(new[] { Puffs(Effects.WATER) }));
            Assert.That(!hole && water.Thrown == before + 1, "a splash and no hole");
            Vector3 at = GodotVec.ToUnity(effects.Bursts[effects.Bursts.Count - 1].GodotEmittedAt);
            Assert.That(at.y, Is.EqualTo(level).Within(1e-3f), "on the water");
            Assert.That(at.x, Is.LessThan(bed.x - 0.5f), "where the shot goes in, not where it ends");
            int first = effects.Bursts.Count;
            Effects.Explosion(match, bed + Vector3.up * 0.05f);
            Assert.That(effects.Bursts[first].Material.name, Is.EqualTo(Puffs(Effects.WATER)), "a blast throws it up too");
            Assert.That(water.Thrown, Is.EqualTo(before + 2));
        }

        [Test]
        public void WhoWadesHasARingAndASplashAtEveryStep()
        {
            Vector3 bed = InTheRiver(0.4f, 1.1f);
            Transform man = match.You.transform;
            camera.transform.position = bed + new Vector3(-8f, 3f, 0f);
            man.position = bed;
            for (int i = 0; i < 60; i++)
                water.Frame(DT);
            int before = water.Thrown;
            Assert.That(water.Shown == 1 && water.Drawn.enabled, "the ring round his legs");
            for (int i = 0; i < 120; i++)
            {
                man.position += new Vector3(0f, 0f, 3f * DT);
                water.Frame(DT);
            }
            Assert.That(water.Thrown - before, Is.InRange(5, 6), "six metres: one each " + WaterSurface.STEP_M + " m");
            Assert.That(() => water.Frame(DT), ToAllocate.AllocatingGCMemory(Is.Not));
            man.position = bed + Vector3.up * 3f;
            water.Frame(DT);
            before = water.Thrown;
            for (int i = 0; i < 20; i++)
            {
                man.position += Vector3.down * 0.15f;
                water.Frame(DT);
            }
            Assert.That(water.Thrown, Is.EqualTo(before + 1), "he falls in");
            Assert.That(Shader.GetGlobalVectorArray(WaterSurface.SpotsId).Skip(WaterSurface.PEOPLE).Max(s => s.w), Is.EqualTo(0.3f * BaySplashes.FALL).Within(1e-3f), "a big one");
            camera.transform.position = bed + new Vector3(-BaySplashes.FAR - 20f, 3f, 0f);
            for (int i = 0; i < 90; i++)
            {
                man.position += new Vector3(0f, 0f, 3f * DT);
                water.Frame(DT);
            }
            Assert.That(water.Thrown == before + 1 && water.Shown == 0 && !water.Drawn.enabled, "far from the camera none, and then nothing is drawn");
        }

        [Test]
        public void FiveWhoWadeAreOneDraw()
        {
            Vector3 bed = InTheRiver(0.4f, 1.1f);
            camera.transform.position = bed + new Vector3(-8f, 3f, 0f);
            Transform[] men = match.Fighters.OfType<FighterBase>().Where(f => ((IFighterView)f).Alive).Take(5).Select(f => f.transform).ToArray();
            Assert.That(men.Length, Is.EqualTo(5));
            Vector3[] were = men.Select(m => m.position).ToArray();
            for (int i = 0; i < men.Length; i++)
                men[i].position = bed + new Vector3(0f, 0f, i * 0.9f);
            var clock = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < 600; i++)
            {
                foreach (Transform m in men)
                    m.position += new Vector3(0f, 0f, (i < 300 ? 3f : -3f) * DT);
                clock.Start();
                water.Frame(DT);
                clock.Stop();
                if (i == 100)
                    Assert.That(water.Shown, Is.InRange(5, WaterSurface.PEOPLE + WaterSurface.SPLASHES), "each his ring, and the splashes behind them");
            }
            TestContext.WriteLine("five who wade: " + (clock.Elapsed.TotalMilliseconds / 600.0).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + " ms a picture");
            Assert.That(water.GetComponentsInChildren<Renderer>().Length, Is.EqualTo(1));
            for (int i = 0; i < men.Length; i++)
                men[i].position = were[i];
        }

        [Test]
        public void AShotOfAFarFightHasItsFlash()
        {
            Bot far = root.GetComponentInChildren<Bot>();
            const BindingFlags HIDDEN = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(FighterBase).GetMethod("BayGun", HIDDEN).Invoke(far, new object[] { Weapons.GUN, "ar", 30, 30 });
            MethodInfo shot = typeof(FighterBase).GetMethod("BayShot", HIDDEN);
            int Flashes() => effects.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled && r.name == "MuzzleFlash");
            foreach ((float away, int flashes) in new[] { (100f, 1), (140f, 0) })
            {
                for (int i = 0; i < 60; i++)
                    effects.Tick(DT);
                Assert.That(Flashes(), Is.Zero);
                camera.transform.position = far.transform.position + new Vector3(away, 1.5f, 0f);
                shot.Invoke(far, new object[] { match.You, -10.0 });
                Assert.That(Flashes(), Is.EqualTo(flashes), away + " m from the camera");
            }
        }
    }
}
