// Matches of bots in COACH SHED, in PlayMode in a scene of their own and in the engine's own frame loop: the
// same matches in every run, however busy the machine is (each from its own seed, as BotCheckSceneTests has it).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: rounds of 4 vs 4 on map 2, all of them bots but the player, who goes down as each fight starts. While a round
    /// runs no bot is stuck: none tries to get on for four seconds without getting a metre further, none runs about the same
    /// spot for ten with nobody in sight. The bots use the hall: its platform, its coaches and both sides of it. The rounds
    /// end by themselves, and the last circle is one the bots reach.
    /// </summary>
    public class CoachShedBotsTests
    {
        const double Dt = FighterMotion.Dt;
        const int Rounds = 4;
        /// Trying to move all this time (s) and less than this far (m) along the way: stuck.
        const double StuckS = 4.0, StuckM = 1.0;
        /// Trying to move, nobody in sight, and never farther than this (m) from where it was, all this time (s): lost.
        const double LostS = 10.0, LostM = 1.5;

        GameObject root;
        Camera camera;
        Arena arena;
        TickClock clock;
        float captureBefore;
        Func<double> clockBefore;
        ulong seedBefore, stateBefore;

        /// <summary>The machine's time as a machine that keeps up has it: a tick's time each tick (BotCheckSceneTests').</summary>
        [DefaultExecutionOrder(-32000)]
        sealed class TickClock : MonoBehaviour, IClock
        {
            public double Now = 1000.0;

            public long TicksUs => (long)(Now * 1000000.0);
            public long TicksMs => TicksUs / 1000;
            public double UnixTime => 1780000000.0 + Now;
            public long UnixMs => (long)(UnixTime * 1000.0);

            void FixedUpdate()
            {
                Now += Dt / Time.timeScale;
            }
        }

        /// A bot's last ticks: how long it has been trying to get on, how far it came and from where.
        sealed class Trail
        {
            public int Tries, Alone;
            public double Went;
            public GVec3 Last, Since;
        }

        static string N(double v, string format = "F1") => v.ToString(format, CultureInfo.InvariantCulture);
        static string V(GVec3 p) => "(" + N(p.x) + ", " + N(p.y) + ", " + N(p.z) + ")";

        /// What a bot is at, what stands in its way and who is near it.
        string At(Bot b)
        {
            double yaw = b.Motion.AimYaw, x = b.Motion.MoveDir.x, y = b.Motion.MoveDir.y;
            var way = new Vector3((float)(-Math.Sin(yaw) * y + Math.Cos(yaw) * x), 0f, (float)(Math.Cos(yaw) * y + Math.Sin(yaw) * x)).normalized;
            string ahead = Physics.Raycast(b.transform.position + Vector3.up * 0.6f + way * 0.45f, way, out RaycastHit hit, 1.5f)
                ? hit.collider.name + " of " + hit.collider.transform.root.name + " (layer " + hit.collider.gameObject.layer + ") " + N(hit.distance + 0.45, "F2") + " m ahead" : "nothing ahead";
            string near = string.Join(", ", arena.Fighters.OfType<FighterBase>().Where(f => f != b && Vector3.Distance(f.transform.position, b.transform.position) < 2.5f)
                .Select(f => f.name + (f.Team == b.Team ? " (his side) " : " (the other) ") + (f.Knocked ? "knocked " : f.IsAlive ? "" : "out ") + V(GodotSpace.ToGodot(f.transform.position))));
            return " (" + b.State + (b.SeeTarget ? ", sees its foe at " + V(GodotSpace.ToGodot(b.Target.transform.position)) : ", sees nobody") + ", stick ("
                + N(x, "F2") + ", " + N(y, "F2") + "), looks " + N(yaw * 180.0 / Math.PI) + " deg, wanders to " + (b.WanderPoint == GVec3.INF ? "-" : V(b.WanderPoint))
                + ", steps round for " + N(b.DetourT) + " s to " + (b.Detour == GVec3.INF ? "-" : V(b.Detour)) + ", " + ahead + ", near: " + near + ")";
        }

        [UnitySetUp]
        public IEnumerator MakeASceneOfItsOwn()
        {
            captureBefore = Time.captureDeltaTime;
            clockBefore = FighterBase.Clock;
            seedBefore = Pcg32.Global.Seed;
            stateBefore = Pcg32.Global.State;
            Services.Reset();
            yield return OwnScene.Only("CoachShedBots");
            NavMesh.RemoveAllNavMeshData();
            root = new GameObject("CoachShedBotsTests");
            camera = new GameObject("CoachShedBotsTests camera", typeof(Camera)).GetComponent<Camera>();
            Time.timeScale = 0f;
            clock = root.AddComponent<TickClock>();
            FighterBase.Clock = () => clock.Now;
            Services.Register<IClock>(clock);
        }

        [UnityTearDown]
        public IEnumerator RemoveTheScene()
        {
            Time.timeScale = 1f;
            Time.captureDeltaTime = captureBefore;
            FighterBase.Clock = clockBefore;
            Pcg32.Global.Seed = seedBefore;
            Pcg32.Global.State = stateBefore;
            Services.Reset();
            RemoveTheArena();
            Object.Destroy(root);
            Object.Destroy(camera.gameObject);
            yield return null;
            NavMesh.RemoveAllNavMeshData();
        }

        void RemoveTheArena()
        {
            if (arena == null)
                return;
            if (arena.Map is IDisposable map)
                map.Dispose();
            Object.Destroy(arena.gameObject);
            arena = null;
        }

        [UnityTest, Timeout(15 * 60 * 1000)]
        public IEnumerator NoBotGetsStuckInMatchesOfFourAgainstFour()
        {
            var stuck = new List<string>();
            var visited = new HashSet<(int, int, int)>();
            int zoneDeaths = 0;
            for (int round = 0; round < Rounds; round++)
            {
                yield return NewRound(100 + 10 * round);
                double longest = arena.TimeLeft + 30.0;
                var trails = new Dictionary<Bot, Trail>();
                Bot[] bots = arena.Fighters.OfType<Bot>().ToArray();
                Assert.That(bots, Has.Length.EqualTo(7), "a side of four each, the player one of them");
                foreach (Bot b in bots)
                    b.Died += (victim, killer, head) =>
                    {
                        if (string.Equals(victim.LastHitCause, "zone", StringComparison.Ordinal))
                            zoneDeaths++;
                    };
                int ticks = 0;
                for (; arena.Phase == ArenaPhase.Fight && ticks < longest / Dt; ticks++)
                {
                    yield return new WaitForFixedUpdate();
                    foreach (Bot b in bots)
                        Follow(b, trails, visited, stuck, round, ticks);
                }
                Debug.Log("WolfArena test: COACH SHED bots, round " + round + ": " + N(ticks * Dt) + " s, up at the end: "
                    + bots.Count(b => b.Alive && !b.Knocked) + " of 7, score " + arena.TeamScore[0] + "-" + arena.TeamScore[1] + ", visited so far "
                    + visited.Count + " m2, stuck so far " + stuck.Count);
                Assert.That(arena.Phase, Is.Not.EqualTo(ArenaPhase.Fight), "round " + round + " came to its end");
                RemoveTheArena();
                yield return null;
            }
            int On(Func<(int X, int Y, int Z), bool> where) => visited.Count(c => where((c.Item1, c.Item2, c.Item3)));
            int platform = On(c => c.Y == 1 && Math.Abs(c.X) <= 9 && Math.Abs(c.Z) <= 2);
            int coaches = On(c => c.Y == 1 && Math.Abs(c.Z) >= 3), west = On(c => c.X < 0), east = On(c => c.X > 0);
            Debug.Log("WolfArena test: COACH SHED bots, " + Rounds + " rounds: " + visited.Count + " m2 walked (platform " + platform + ", coaches and decks "
                + coaches + ", side A " + west + ", side B " + east + "), out by the zone " + zoneDeaths);
            Assert.That(stuck, Is.Empty, string.Join("\n", stuck));
            Assert.That(platform, Is.GreaterThan(20), "m2 of the platform the bots walked on");
            Assert.That(coaches, Is.GreaterThan(10), "m2 of the coaches and their decks");
            Assert.That(west, Is.GreaterThan(100), "side A's half");
            Assert.That(east, Is.GreaterThan(100), "side B's half");
            Assert.That(zoneDeaths, Is.LessThanOrEqualTo(Rounds), "the bots reach the last circle");
        }

        // a new arena with its fight on, every generator from its own seed, the player out
        IEnumerator NewRound(int seed)
        {
            Time.timeScale = 0f;                         // no tick until all is set
            Pcg32.Global.Seed = (ulong)seed;
            arena = Arena.CreateTeam(root.transform, GameMaps.Create(Maps.CoachShed), camera, TeamRules.OfflineMatch(4, "training", 1, "ME", "default"));
            Assert.That(arena.MapName, Is.EqualTo("COACH SHED"));
            foreach (CharacterModel model in arena.GetComponentsInChildren<CharacterModel>(true))
                model.enabled = false;                   // (the drawn bodies hold still: they go by the machine's frames)
            double waited = 0.0;
            while (!arena.NavReady && waited < 30.0)
            {
                yield return null;
                waited += Math.Min(Time.unscaledDeltaTime, 0.1f);
            }
            Assert.That(arena.NavReady, Is.True, "the map's navigation baked within 30 s");
            Pcg32.Global.Seed = (ulong)seed;
            arena.Rng.Seed = (ulong)(seed + 1);
            for (int i = 0; i < arena.Fighters.Count; i++)
                ((FighterBase)arena.Fighters[i]).SeedRng((ulong)(seed + 2 + i));
            arena.SetRoundsToWin(1);
            arena.PrepLeft = 0.5 * Dt;
            Time.captureDeltaTime = (float)Dt;
            Time.timeScale = 1f;
            for (int i = 0; i < 30 && arena.Phase != ArenaPhase.Fight; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "the fight is on");
            Player p = arena.Player;
            FighterBase foe = arena.Members(1 - p.Team)[0];
            p.TakeDamage(9999.0, "body", foe, foe.transform.position);       // knocked, and then out
            p.TakeDamage(9999.0, "body", foe, foe.transform.position);
            Assert.That(p.IsAlive, Is.False, "the player is out: the bots play");
            Time.timeScale = 4f;
        }

        void Follow(Bot b, Dictionary<Bot, Trail> trails, HashSet<(int, int, int)> visited, List<string> stuck, int round, int tick)
        {
            GVec3 at = GodotSpace.ToGodot(arena.transform.InverseTransformPoint(b.transform.position));
            if (!trails.TryGetValue(b, out Trail t))
                trails[b] = t = new Trail { Last = at, Since = at };
            bool up = b.Alive && !b.Knocked && arena.Phase == ArenaPhase.Fight;
            if (up)
                visited.Add(((int)Math.Floor(at.x), at.y > 0.6f ? 1 : 0, (int)Math.Floor(at.z)));
            bool tries = up && b.Motion.MoveDir.Length() > 0.2;
            if (!tries)
            {
                t.Tries = t.Alone = 0;
                t.Went = 0.0;
                t.Last = t.Since = at;
                return;
            }
            t.Went += at.DistanceTo(t.Last);
            t.Last = at;
            if (++t.Tries * Dt >= StuckS)
            {
                if (t.Went < StuckM)
                    stuck.Add("round " + round + ", " + N(tick * Dt) + " s: " + b.DisplayName + " stuck at " + V(at) + ", went " + N(t.Went, "F2") + " m in " + N(StuckS) + " s, on its way to "
                        + (b.Zone.Goal == GVec3.INF ? "its own spot" : V(b.Zone.Goal)) + At(b));
                t.Tries = 0;
                t.Went = 0.0;
            }
            if (b.SeeTarget || at.DistanceTo(t.Since) > LostM)
            {
                t.Alone = 0;
                t.Since = at;
            }
            else if (++t.Alone * Dt >= LostS)
            {
                stuck.Add("round " + round + ", " + N(tick * Dt) + " s: " + b.DisplayName + " runs about " + V(at) + " for " + N(LostS) + " s with nobody in sight" + At(b));
                t.Alone = 0;
                t.Since = at;
            }
        }
    }
}
