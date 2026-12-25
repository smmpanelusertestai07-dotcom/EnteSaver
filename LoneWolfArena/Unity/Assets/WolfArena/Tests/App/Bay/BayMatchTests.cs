// The whole match on MONSOON BAY in the scene: twenty come in their boats, land, arm themselves and fight; the player takes what
// lies on the ground; and a match is played to its end (its line in the log says who went out when, and what a frame cost).
using System.Collections;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Profiling;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class BayMatchTests
    {
        GameObject root;
        BayMatch match;

        void Begin(ulong seed)
        {
            root = new GameObject("Bay match test");
            var camera = new GameObject("Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            match = BayMatch.Create(root.transform, camera, null, seed, BayTown.MEN - 1);
        }

        [TearDown]
        public void Down()
        {
            Time.timeScale = 1f;
            Time.maximumDeltaTime = 1f / 3f;
            Object.DestroyImmediate(root);
            if (!low)
                return;
            low = false;
            if (before != null)
                Services.Register<GameState>(before);
            else
                Services.Reset();                                // (none was in before: the tests' reset, as the neighbours)
        }

        GameState before;
        bool low;

        // the phone's picture is LOW: the men's bodies ask the settings for it, the map is told
        void OnLow()
        {
            Services.TryGet(out before);
            var game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            game.Settings["graphics"] = 0L;
            Services.Register<GameState>(game);
            low = true;
        }

        // the match goes on at `speed` until `when`, or for so many s of its own
        IEnumerator Go(float speed, double seconds, System.Func<bool> when)
        {
            Time.timeScale = speed;
            Time.maximumDeltaTime = 0.34f;
            double until = match.Clock + seconds;
            while (match.Clock < until && match.Town.Winner == null && !when())
                yield return null;
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator WhoWalksAloneNeverRunsOutOfRounds()
        {
            root = new GameObject("Bay walk test");
            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            match = BayMatch.Create(root.transform, camera, null, 5);
            WeaponState w = match.You.Weapon();
            Assert.Greater(w.Def.Mag, 0);
            w.Reserve = 0;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(w.Def.Reserve, w.Reserve);
        }

        [UnityTest]
        public IEnumerator TwentyComeInTheirBoatsAndStepAshoreFree()
        {
            Begin(3);
            Assert.AreEqual(BayTown.MEN, match.Fighters.Count);
            Assert.AreEqual(BayTown.MEN, match.AliveCount);
            Assert.IsTrue(match.InBoats);
            yield return Go(1f, 0.5, () => false);
            Assert.IsTrue(match.You.Frozen, "he walks in his boat");
            float level = (float)match.Water.Level(BayPlaces.RIVER);
            Assert.That(match.You.transform.localPosition.y, Is.InRange(level, level + 0.6f), "he stands in the boat");
            int near = 0;
            foreach (BayMan m in match.Town.Men)
            {
                Assert.AreEqual("", m.GunA + m.GunB, m.Name);
                near += m != match.Me && Vector3.Distance(GodotSpace.ToUnity(m.At), match.You.transform.localPosition) < 90f ? 1 : 0;
            }
            Assert.LessOrEqual(near, 2, "too many land beside him");
            Assert.AreEqual(Weapons.FISTS, match.You.Current);
            double inland = match.You.AimYaw;
            yield return Go(4f, 7.0, () => false);
            match.You.AimYaw = inland + 1.2;                     // (he looks along the shore while the boat comes in)
            yield return Go(4f, 6.0, () => !match.InBoats);
            yield return Go(1f, 0.2, () => false);
            Assert.IsFalse(match.You.Frozen);
            Assert.AreEqual(0.0, GMath.AngleDifference(inland, match.You.AimYaw), 0.06, "he lands and looks past the stairs");
            float river = (float)match.Water.Level(BayPlaces.RIVER);
            Assert.Greater(match.You.transform.localPosition.y, river + 0.3f, "he lands in the river");
            Assert.IsFalse(match.DryGround.HasValue, "he stands on dry ground, and an arrow leads to some");
            foreach (BayMan m in match.Town.Men)
            {
                GVec3 at = m.Real ? GodotSpace.ToGodot(((Component)match.Fighters[m.Index]).transform.localPosition) : m.At;
                Assert.Greater(at.y, 1.2f, m.Name + " stands in the water");
                Assert.IsTrue(m.Alive);
            }
        }

        [UnityTest]
        public IEnumerator WhoLooksRoundInTheHopKeepsHisView()
        {
            Begin(3);
            double inland = match.You.AimYaw;
            match.You.AimYaw = inland + 1.0;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            match.Town.ClockTo(BayTown.BOATS_S - 0.35);          // (in the middle of the hop)
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.Less(GMath.AngleDifference(inland, match.You.AimYaw), 0.7, "the camera does not turn to the land");
            match.You.AimYaw = inland - 0.8;                     // his thumb
            yield return Go(1f, 0.8, () => false);
            Assert.IsFalse(match.InBoats);
            Assert.AreEqual(-0.8, GMath.AngleDifference(inland, match.You.AimYaw), 0.02, "the camera is taken out of his hand");
        }

        [UnityTest]
        public IEnumerator ThePlayerTakesAGunFromTheListAndTheRestByWalkingOverIt()
        {
            Begin(4);
            match.ClockTo(BayTown.BOATS_S);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Player you = match.You;
            BayLoot loot = match.Town.Loot;
            GVec3 feet = GodotSpace.ToGodot(you.transform.localPosition);
            yield return Go(1f, 0.6, () => false);
            Assert.IsTrue(match.NearestGun.HasValue, "with his fists, and nothing says where a gun lies");
            Vector3 way = match.NearestGun.Value - you.transform.localPosition;
            Assert.AreEqual(new Vector2(way.x, way.z).magnitude, match.GunMetres, 0.5f);
            Assert.That(match.GunMetres, Is.InRange(1f, 130f));
            BayItem At(BayItem t, float dx)
            {
                t.X = feet.x + dx;
                t.Y = feet.y;
                t.Z = feet.z;
                return t;
            }
            loot.Put(At(new BayItem { Kind = BayKind.Rounds, Count = 1 }, 0.5f));
            loot.Put(At(new BayItem { Kind = BayKind.Medkit, Count = 2 }, 0.4f));
            loot.Put(At(new BayItem { Kind = BayKind.Vest, Level = 1, Count = 1 }, 0.6f));
            int ar = loot.Put(At(new BayItem { Kind = BayKind.Gun, Gun = "ar", Ammo = 30, Reserve = 0, Count = 1 }, 1f));
            loot.Put(At(new BayItem { Kind = BayKind.Gun, Gun = "sg", Ammo = 5, Reserve = 5, Count = 1 }, 1.8f));
            double bare = you.ArmorMult("body");
            for (int i = 0; i < 30; i++)
                yield return new WaitForFixedUpdate();
            Assert.AreEqual(2, you.Medkits);
            Assert.AreEqual(1, match.Me.Vest);
            Assert.Less(you.ArmorMult("body"), bare, "the vest keeps nothing off");
            Assert.AreEqual(2, match.ListCount, "two guns lie within his reach");
            Assert.AreEqual("ar", match.Listed(0).Gun, "the nearest first");
            match.TakeListed(0);
            Assert.AreEqual("ar", you.WeaponId(Weapons.GUN));
            Assert.AreEqual(Weapons.GUN, you.Current, "in his hands");
            yield return Go(1f, 0.6, () => false);
            Assert.IsFalse(match.NearestGun.HasValue, "he has one, and the arrow still leads to another");
            Assert.IsFalse(loot.Things[ar].There);
            for (int i = 0; i < 30; i++)
                yield return new WaitForFixedUpdate();
            Assert.AreEqual(60, you.Weapon().Reserve, "the rounds he stood on, once he had a gun for them");
            match.TakeListed(0);
            Assert.AreEqual("sg", you.WeaponId(Weapons.SIDE), "the second gun into the other hand");
            you.SwitchWeapon(Weapons.SIDE);
            loot.Put(At(new BayItem { Kind = BayKind.Gun, Gun = "smg", Ammo = 3, Reserve = 9, Count = 1 }, 0.3f));
            for (int i = 0; i < 12; i++)
                yield return new WaitForFixedUpdate();
            match.TakeListed(0);
            Assert.AreEqual("smg", you.WeaponId(Weapons.SIDE));
            Assert.AreEqual(3, you.Weapon().Ammo);
            bool lies = false;
            for (int i = 0; i < loot.Count; i++)
                lies |= loot.Things[i].There && loot.Things[i].Gun == "sg" && loot.Within(i, feet, 3f);
            Assert.IsTrue(lies, "what he put down is gone");
        }

        // how many pieces of garbage a call makes (as Unity's own constraint counts them)
        static int Made(System.Action call)
        {
            var r = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            r.enabled = false;
            r.FilterToCurrentThread();
            r.enabled = true;
            call();
            r.enabled = false;
            r.CollectFromAllThreads();
            return r.sampleBlockCount;
        }

        readonly int[] made = new int[6];

        // one part of BayMatch.Tick, to be called by itself
        System.Action Part(string name, bool takesTime = false)
        {
            MethodInfo m = typeof(BayMatch).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m, name);
            if (!takesTime)
                return (System.Action)m.CreateDelegate(typeof(System.Action), match);
            var part = (System.Action<double>)m.CreateDelegate(typeof(System.Action<double>), match);
            return () => part(FighterMotion.Dt);
        }

        [UnityTest]
        public IEnumerator ATickOfTheMatchMakesNothingAndCostsLittle()
        {
            Begin(8);
            yield return Go(12f, 90.0, () => false);
            yield return null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 600; i++)
                match.Tick();
            double ms = watch.Elapsed.TotalMilliseconds / 600.0;
            // one tick a frame (what a shot shows is put back between two frames), each part of it by itself
            var parts = new[] { Part("MenTick", true), Part("WaterTick", true), Part("LootTick", true), Part("HitTick"), Part("WatchTick"), Part("OverTick") };
            int quiet = 0, dirty = 0, strange = 0, shots = 0;
            var odd = new StringBuilder();
            match.Town.FarShot += (m, foe) => shots++;
            for (int i = 0; i < 300; i++)
            {
                yield return null;
                int things = match.Town.Loot.Version, left = match.AliveCount, changed = match.Changed, sum = 0;
                shots = 0;
                for (int k = 0; k < parts.Length; k++)
                    sum += made[k] = Made(parts[k]);
                if (sum == 0)
                    quiet++;
                else if (things != match.Town.Loot.Version || left != match.AliveCount || changed != match.Changed)
                    dirty++;
                else
                {
                    strange++;
                    odd.Append(' ').Append(string.Join("+", made)).Append(shots > 0 ? "s" + shots : "");
                }
            }
            Debug.Log("300 ticks: " + quiet + " made nothing, " + dirty + " with a thing taken, a man out or a body changed, others " + strange + ":" + odd);
            Assert.LessOrEqual(strange, 3, "a tick in which nothing happens leaves garbage:" + odd);
            var all = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FixedBehaviourUpdate", 240);
            for (int i = 0; i < 240; i++)
                yield return null;
            double spent = 0.0;
            int whole = 0;
            for (int i = 0; i < all.Count; i++)
                spent += all.GetSample(i).Value * 1e-6;
            all.Dispose();
            foreach (BayMan m in match.Town.Men)
                whole += m.Alive && m.Real && !m.You ? 1 : 0;
            Debug.Log("the match's head " + ms.ToString("0.000") + " ms a tick; all bodies and it " + (spent / 240.0).ToString("0.00") + " ms a frame, " + whole + " whole bodies, " + match.AliveCount + " left");
            Assert.Less(ms, 1.0);
        }

        // what the camera has in view of the whole match, turned by `turn`: draws and triangles, and of these the men's
        (int draws, int triangles, int men, int menTriangles) InView(float turn)
        {
            Camera cam = root.GetComponentInChildren<Camera>();
            Quaternion was = cam.transform.rotation;
            cam.transform.rotation = Quaternion.Euler(0f, turn, 0f) * was;
            cam.aspect = 16f / 9f;
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
            float[] cull = cam.layerCullDistances;
            Vector3 at = cam.transform.position, ahead = cam.transform.forward;
            int draws = 0, triangles = 0, men = 0, menTriangles = 0;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff || (cam.cullingMask & 1 << r.gameObject.layer) == 0 || !GeometryUtility.TestPlanesAABB(planes, r.bounds))
                    continue;
                Vector3 e = r.bounds.extents;
                float near = Vector3.Dot(r.bounds.center - at, ahead) - Mathf.Abs(ahead.x) * e.x - Mathf.Abs(ahead.y) * e.y - Mathf.Abs(ahead.z) * e.z, end = cull[r.gameObject.layer];
                if (end > 0f && near > end)
                    continue;
                Mesh mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
                int n = 0;
                for (int k = 0; mesh != null && k < mesh.subMeshCount; k++)
                    n += (int)(mesh.GetIndexCount(k) / 3);
                int d = Mathf.Max(1, mesh != null ? Mathf.Min(mesh.subMeshCount, r.sharedMaterials.Length) : 1);
                draws += d;
                triangles += n;
                if (r.GetComponentInParent<FighterBase>() == null)
                    continue;
                men += d;
                menTriangles += n;
            }
            cam.transform.rotation = was;
            return (draws, triangles, men, menTriangles);
        }

        /// <summary>A match on LOW, looked at every half minute from where the player stands: what his phone has to draw.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator OnLowAMatchIsNoMoreThanASmallPhoneDraws()
        {
            OnLow();
            Begin(11);
            match.World.ApplyQuality(0);
            BayHands.On(match, 11);
            var log = new StringBuilder("s | most draws, triangles in view | of these the men's | men within 120 m\n");
            int most = 0, mostTriangles = 0;
            double[] when = { 4, 30, 60, 90, 120, 160, 200, 240, 280, 320 };
            for (int i = 0; i < when.Length && match.Town.Winner == null; i++)
            {
                yield return Go(16f, when[i] - match.Clock, () => false);
                yield return null;
                var top = (draws: 0, triangles: 0, men: 0, menTriangles: 0);
                for (int turn = 0; turn < 8; turn++)
                {
                    var v = InView(turn * 45f);
                    top = (Mathf.Max(top.draws, v.draws), Mathf.Max(top.triangles, v.triangles), Mathf.Max(top.men, v.men), Mathf.Max(top.menTriangles, v.menTriangles));
                }
                int close = 0;
                foreach (BayMan m in match.Town.Men)
                    close += m.Alive && !m.You && Vector3.Distance(match.Fighters[m.Index].Position, match.Watched.transform.position) < 120f ? 1 : 0;
                log.AppendLine(match.Clock.ToString("0") + " | " + top.draws + " " + top.triangles + " | " + top.men + " " + top.menTriangles + " | " + close);
                most = Mathf.Max(most, top.draws);
                mostTriangles = Mathf.Max(mostTriangles, top.triangles);
            }
            Debug.Log(log.ToString());
            Assert.LessOrEqual(most, 160, log.ToString());
            Assert.LessOrEqual(mostTriangles, 250000, log.ToString());
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator AWholeMatchIsPlayedToItsEnd()
        {
            Begin(6);
            BayHands.On(match, 6);
            var log = new StringBuilder();
            BayTown town = match.Town;
            town.Out += (m, by, cause) => log.AppendLine(town.Clock.ToString("0") + "s #" + m.Place + " " + m.Name + (by != null ? " by " + by.Name + (by.Real ? " (seen)" : "") : " " + cause) + ", " + town.Map.PlaceAt(m.At.x, m.At.z));
            float t = Time.realtimeSinceStartup;
            int armed = 0, frames = 0;
            yield return Go(20f, 100.0, () => { frames++; return false; });
            foreach (BayMan m in town.Men)
                armed += m.Alive && (m.GunA != "" || m.GunB != "") ? 1 : 0;
            log.AppendLine("armed after 100 s: " + armed + " of " + town.Alive + " left");
            Assert.Greater(armed, town.Alive * 0.7, "they find no guns");
            yield return Go(20f, 700.0, () => { frames++; return false; });
            float took = Time.realtimeSinceStartup - t;
            log.AppendLine("the end at " + town.Clock.ToString("0") + " s, " + (town.Winner != null ? town.Winner.Name : "nobody") + "; " + took.ToString("0") + " s for it, "
                + (took * 1000f / (float)(town.Clock * 60.0)).ToString("0.00") + " ms a tick");
            TestContext.WriteLine(log.ToString());
            Debug.Log(log.ToString());
            Assert.IsNotNull(town.Winner, "nobody has won");
            Assert.AreEqual(1, match.AliveCount);
            Assert.AreEqual(1, town.Winner.Place);
            Assert.AreEqual(town.Winner == match.Me ? BayEnd.Won : BayEnd.Out, match.Ended);
            Assert.That(match.Me.Place, Is.InRange(1, 20));
            Assert.Less(town.Clock, 620.0);
        }
    }
}
