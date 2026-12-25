// Brain lane: tests/bot_check.gd (main b2353d6) in PlayMode, on a counted match against the bot (NORMAL, as the check
// sets Game.settings.difficulty) on the world lane's map in a scene of its own, in the engine's own frame loop: the same
// match in every run, however busy the machine is (SEED).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (brain lane STEP 2): tests/bot_check.gd. Once the arena's navigation has baked and the fight is on: a frag
    /// the bot throws at a floor spot 7 to 13 m away with an open lane for its arc (the spot on the navigation mesh, at
    /// Godot's height over the floor) lands within 2 m of it (_check_grenade_arc); then, the player invulnerable (its HP
    /// endless) and still, the match runs to its time limit four times as fast and the bot gets into the closing zone and
    /// is still up at the end, outside the closing zone less than 4 s and never more than 2.5 m past its edge
    /// (_check_zone). bot_check.gd's camera part (the player's camera beside cover, the body never over the crosshair
    /// unless see-through: covers_crosshair, the fade and the model) waits for the character model: TODO(chars).
    /// </summary>
    public class BotCheckSceneTests
    {
        const double Dt = FighterMotion.Dt;

        /// <summary>
        /// What the match's numbers are drawn from (the zone's last spot, the bot's choices, its walks and its aim, the frag's
        /// spin), each generator from its own. bot_check.gd plays another match each time, and so did this test: in about one
        /// of twenty the bot was too long outside the zone, and the test failed there by chance (seed 21 was one: the bot set
        /// off for the roof of a container, 3 m over the floor spot it had picked, and ran the long way round to its ramp;
        /// since then Arena.ClosestNavPoint gives the floor beside the container, as Godot's map_get_closest_point does).
        /// Nothing else may make two runs differ either: no tick before the map's navigation is there (its bake takes the
        /// time the machine has), the machine's clock goes by the ticks (TickClock), the drawn bodies hold still
        /// (HoldTheModelsStill), a frame holds the same ticks however long it took (Time.captureDeltaTime), and every wait
        /// counts ticks. The log's "track" is the bot's whole way in one number: the same in every run of the same game.
        /// </summary>
        const ulong SEED = 1;

        GameObject root;
        Camera camera;
        Arena arena;
        float captureBefore;
        Func<double> clockBefore;
        ulong seedBefore, stateBefore;
        ulong track;

        /// <summary>
        /// The machine's time (Godot's Time.get_ticks_msec(): the fighters' FighterBase.Clock, and IClock, which the arena's
        /// generator is seeded from as it is made) as a machine that keeps up has it: a tick's time each tick, and at four
        /// times the speed a quarter of it. First in each tick.
        /// </summary>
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

        static string N(double v, string format = "F1") => v.ToString(format, CultureInfo.InvariantCulture);

        // the arena's own Godot space of a Unity place, and back
        GVec3 G(Vector3 world) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(world));
        Vector3 W(GVec3 godot) => arena.transform.TransformPoint(GodotSpace.ToUnity(godot));

        [UnitySetUp]
        public IEnumerator MakeASceneOfItsOwn()
        {
            captureBefore = Time.captureDeltaTime;
            clockBefore = FighterBase.Clock;
            seedBefore = Pcg32.Global.Seed;
            stateBefore = Pcg32.Global.State;
            Services.Reset();
            yield return OwnScene.Only("BotCheck");
            NavMesh.RemoveAllNavMeshData();
            root = new GameObject("BotCheckSceneTests");
            camera = new GameObject("BotCheckSceneTests camera", typeof(Camera)).GetComponent<Camera>();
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
            if (arena != null && arena.Map is IDisposable map)
                map.Dispose();
            arena = null;
            Object.Destroy(root);
            Object.Destroy(camera.gameObject);
            yield return null;
            NavMesh.RemoveAllNavMeshData();
        }

        // (its own limit, not the framework's 3 minutes: a machine that stalls makes the match slow, never another one)
        [UnityTest, Timeout(10 * 60 * 1000)]
        public IEnumerator TheBotsFragLandsNearItsSpotAndTheBotLivesThroughTheClosingZone()
        {
            Time.timeScale = 0f;                         // no tick until all is set
            TickClock clock = root.AddComponent<TickClock>();
            FighterBase.Clock = () => clock.Now;
            Services.Register<IClock>(clock);
            Pcg32.Global.Seed = SEED;
            arena = Arena.Create(root.transform, new MapBuilder(), camera, null, false);
            HoldTheModelsStill();
            Player p = arena.Player;
            Bot b = arena.Bot;
            Assert.That(arena.Practice, Is.False, "a counted match against the bot");
            double waited = 0.0;                         // (of the frames there were: one the machine slept in counts little)
            while (!arena.NavReady && waited < 30.0)
            {
                yield return null;
                waited += Math.Min(Time.unscaledDeltaTime, 0.1f);
            }
            Assert.That(arena.NavReady && b.NavReady, Is.True, "the map's navigation baked within 30 s (bot.nav_ready)");
            Pcg32.Global.Seed = SEED;                    // (again: each frame of that wait drew from it)
            arena.Rng.Seed = SEED + 1;
            p.SeedRng(SEED + 2);
            b.SeedRng(SEED + 3);
            b.Configure(1, p);                           // Game.settings.difficulty = 1
            arena.PrepLeft = 0.5 * Dt;
            Time.captureDeltaTime = (float)Dt;           // a frame: one tick, and four at four times the speed
            Time.timeScale = 1f;
            for (int i = 0; i < 30 && arena.Phase != ArenaPhase.Fight; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "arena reached FIGHT");
            Assert.That(arena.GetComponentInChildren<FighterFootShade>()?.Followed, Is.EqualTo(2), "a shade under the feet of both");
            yield return GrenadeArc(b);
            yield return ZoneSurvival(p, b);
        }

        // The character models play no clip: their clips go by this test's clock (CharacterModel.Now), but also by the frames,
        // and how many there are before the fight, while the navigation bakes, is the machine's affair; and the bot aims at the
        // hit zones on their bones, so each run would be another match. The zones stand where the
        // stance's skeleton has them, as they do until a model's first pose (FighterBase.PlaceHitZones). That the zones follow
        // the bones is ZonesOnBonesTests' to say.
        void HoldTheModelsStill()
        {
            foreach (CharacterModel model in arena.GetComponentsInChildren<CharacterModel>(true))
                model.enabled = false;
        }

        // _check_grenade_arc: a floor spot 7-13 m from the bot with an open lane for the arc (the map has plenty of cover,
        // which would make the bounce, not the aim, decide where it lands), the bot's throw at it, where it comes down.
        IEnumerator GrenadeArc(Bot b)
        {
            GVec3 home = G(b.transform.position);
            GVec3 eye = b.EyeG();
            GVec3 facing = BotSteer.Facing(b.AimYaw);
            GVec3 goal = GVec3.INF;
            foreach (float dist in new[] { 10f, 12f, 8f })
            {
                foreach (double ang in new[] { 0.0, 30.0, -30.0, 60.0, -60.0, 90.0, -90.0, 135.0, -135.0, 180.0 })
                {
                    GVec3 dir = BotSteer.RotY(GMath.DegToRad(ang), facing);
                    dir.y = 0f;
                    GVec3 spot = b.NavPoint(home + dir.Normalized() * dist);       // (Godot's mesh: ~0.5 m over the floor)
                    float d = new GVec2(spot.x - home.x, spot.z - home.z).Length();
                    if (d < 7f || d > 13f || Math.Abs(spot.y - home.y) > 0.8f)
                        continue;
                    GVec3 top = (eye + spot) * 0.5f + GVec3.UP * 2.5f;
                    GVec3 low = spot + GVec3.UP * 0.3f;
                    if (LaneClear(b, eye, low) && LaneClear(b, eye, top) && LaneClear(b, top, low))
                    {
                        goal = spot;
                        break;
                    }
                }
                if (goal != GVec3.INF)
                    break;
            }
            Assert.That(goal, Is.Not.EqualTo(GVec3.INF), "found an open throwing lane");
            var before = new HashSet<Grenade>(Object.FindObjectsByType<Grenade>(FindObjectsSortMode.None));
            float throwDist = new GVec2(goal.x - home.x, goal.z - home.z).Length();
            Assert.That(b.ThrowGrenade(W(goal)), Is.True, "bot throw accepted");
            yield return Ticks(FighterRules.THROW_RELEASE + 0.1);
            Grenade g = null;
            foreach (Grenade c in Object.FindObjectsByType<Grenade>(FindObjectsSortMode.None))
                if (!before.Contains(c))
                    g = c;
            Assert.That(g, Is.Not.Null, "grenade released");
            GVec3 landed = GVec3.INF;
            double t = 0.0;
            while (g != null && t < 2.8)
            {
                yield return new WaitForFixedUpdate();
                t += Dt;
                if (g == null)
                    break;
                GVec3 at = G(g.transform.position);
                if (g.Body.linearVelocity.y < 0f && at.y < goal.y + 0.35f)
                {
                    landed = at;
                    break;
                }
            }
            Assert.That(landed, Is.Not.EqualTo(GVec3.INF), "grenade landed within 2.5 s");
            float miss = new GVec2(landed.x - goal.x, landed.z - goal.z).Length();
            Debug.Log("WolfArena test: BOT CHECK the frag missed by " + N(miss, "F2") + " m on a " + N(throwDist) + " m throw");
            Assert.That(miss, Is.LessThan(2f), "grenade lands near the aimed point (miss " + N(miss, "F2") + " m on a " + N(throwDist) + " m throw)");
            yield return Ticks(3.0);                     // let it go off before the zone test
        }

        // `seconds` of the game, by its ticks
        static IEnumerator Ticks(double seconds)
        {
            for (int left = (int)Math.Ceiling(seconds / Dt); left > 0; left--)
                yield return new WaitForFixedUpdate();
        }

        // _check_zone: the player invulnerable and still, the bot's HP full again (b.hp = Fighter.MAX_HP), the match at
        // four times the speed to its time limit
        IEnumerator ZoneSurvival(Player p, Bot b)
        {
            p.EndlessHp = true;
            p.Frozen = true;
            b.SetHp(FighterRules.MAX_HP);
            Time.timeScale = 4f;
            double outsideLate = 0.0, worst = 0.0;
            string left = "";                            // (where it was, and where to, as it first left the zone)
            track = 14695981039346656037UL;
            int ticks = 0, most = (int)Math.Ceiling(arena.TimeLeft / Dt) + 60;
            for (; arena.Phase == ArenaPhase.Fight && b.Alive && ticks < most; ticks++)
            {
                yield return new WaitForFixedUpdate();
                GVec3 c = arena.ZoneCenterGodot;
                double r = arena.ZoneRadius;
                GVec3 at = G(b.transform.position);
                Follow(at);
                double d = new GVec2(at.x - c.x, at.z - c.z).Length();
                if (!string.Equals(arena.ZoneState, "stationary", StringComparison.Ordinal))
                {
                    worst = Math.Max(worst, d - r);
                    if (d > r)
                    {
                        outsideLate += Dt;
                        if (left.Length == 0)
                            left = "; it first left it " + N(arena.Elapsed) + " s into the fight at " + V(at) + ", on its way to "
                                + (b.Zone.Goal == GVec3.INF ? "no spot of the zone" : V(b.Zone.Goal)) + ", the zone's centre at " + V(c);
                    }
                }
            }
            Time.timeScale = 1f;
            Debug.Log("WolfArena test: BOT CHECK the zone: " + N(outsideLate, "F2") + " s outside it while it closed, at most "
                + N(worst, "F2") + " m past its edge, HP " + N(b.HpValue) + ", seed " + SEED.ToString(CultureInfo.InvariantCulture)
                + ", " + ticks.ToString(CultureInfo.InvariantCulture) + " ticks, track "
                + track.ToString("x16", CultureInfo.InvariantCulture) + left);
            Assert.That(b.Alive, Is.True, "bot survived to the end of the round (zone + shots), hp " + N(b.HpValue, "F0") + left);
            Assert.That(arena.Phase, Is.Not.EqualTo(ArenaPhase.Fight), "the round ran to its end (in its own time)");
            Assert.That(outsideLate, Is.LessThan(4.0), "bot spent " + N(outsideLate) + " s outside the closing zone" + left);
            Assert.That(worst, Is.LessThan(2.5), "bot was never more than " + N(worst) + " m outside the edge" + left);
        }

        static string V(GVec3 p) => "(" + N(p.x) + ", " + N(p.y) + ", " + N(p.z) + ")";

        // the bot's place of this tick into `track` (FNV-1a over its bits)
        void Follow(GVec3 at)
        {
            foreach (float v in new[] { at.x, at.y, at.z })
                track = unchecked((track ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL);
        }

        // _lane_clear(f, a, z): f.trace finds nothing of the map or a wall (LAYER_WORLD | LAYER_SHIELD) between `a` and `z`
        // (Godot space): the fighter's own query (the areas too, as fighter.gd's trace asks for them; never its own zones)
        bool LaneClear(FighterBase f, GVec3 a, GVec3 z)
        {
            Vector3 from = W(a), to = W(z);
            Vector3 d = to - from;
            return !f.Trace(from, d.normalized, d.magnitude, FighterBase.SightMask, out _);
        }
    }
}
