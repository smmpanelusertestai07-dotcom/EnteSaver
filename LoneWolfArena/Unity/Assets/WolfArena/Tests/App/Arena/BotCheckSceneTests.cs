// Brain lane: tests/bot_check.gd (main b2353d6) in PlayMode, on a counted match against the bot (NORMAL, as the check
// sets Game.settings.difficulty) on the world lane's map in a scene of its own, in the engine's own frame loop.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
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

        Scene scene;
        GameObject root;
        Camera camera;
        Arena arena;

        static string N(double v, string format = "F1") => v.ToString(format, CultureInfo.InvariantCulture);

        // the arena's own Godot space of a Unity place, and back
        GVec3 G(Vector3 world) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(world));
        Vector3 W(GVec3 godot) => arena.transform.TransformPoint(GodotSpace.ToUnity(godot));

        [UnitySetUp]
        public IEnumerator MakeASceneOfItsOwn()
        {
            scene = SceneManager.CreateScene("BotCheck " + Time.frameCount.ToString(CultureInfo.InvariantCulture));
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(other);     // (as a scene load would: nothing else in play)
            }
            NavMesh.RemoveAllNavMeshData();
            root = new GameObject("BotCheckSceneTests");
            camera = new GameObject("BotCheckSceneTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [UnityTearDown]
        public IEnumerator RemoveTheScene()
        {
            Time.timeScale = 1f;
            if (arena != null && arena.Map is IDisposable map)
                map.Dispose();
            arena = null;
            Object.Destroy(root);
            Object.Destroy(camera.gameObject);
            yield return null;
            NavMesh.RemoveAllNavMeshData();
        }

        [UnityTest]
        public IEnumerator TheBotsFragLandsNearItsSpotAndTheBotLivesThroughTheClosingZone()
        {
            arena = Arena.Create(root.transform, new MapBuilder(), camera, null, false);
            Player p = arena.Player;
            Bot b = arena.Bot;
            Assert.That(arena.Practice, Is.False, "a counted match against the bot");
            b.Configure(1, p);                           // Game.settings.difficulty = 1
            float until = Time.realtimeSinceStartup + 30f;
            while (!arena.NavReady && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(arena.NavReady && b.NavReady, Is.True, "the map's navigation baked within 30 s (bot.nav_ready)");
            arena.PrepLeft = 0.5 * Dt;
            for (int i = 0; i < 30 && arena.Phase != ArenaPhase.Fight; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "arena reached FIGHT");
            yield return GrenadeArc(b);
            yield return ZoneSurvival(p, b);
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
            yield return new WaitForSeconds((float)(FighterRules.THROW_RELEASE + 0.1));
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
            yield return new WaitForSeconds(3f);         // let it go off before the zone test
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
            float until = Time.realtimeSinceStartup + 240f;
            while (arena.Phase == ArenaPhase.Fight && b.Alive && Time.realtimeSinceStartup < until)
            {
                yield return new WaitForFixedUpdate();
                GVec3 c = arena.ZoneCenterGodot;
                double r = arena.ZoneRadius;
                GVec3 at = G(b.transform.position);
                double d = new GVec2(at.x - c.x, at.z - c.z).Length();
                if (!string.Equals(arena.ZoneState, "stationary", StringComparison.Ordinal))
                {
                    worst = Math.Max(worst, d - r);
                    if (d > r)
                        outsideLate += Dt;
                }
            }
            Time.timeScale = 1f;
            Debug.Log("WolfArena test: BOT CHECK the zone: " + N(outsideLate) + " s outside it while it closed, at most " + N(worst)
                + " m past its edge, HP " + N(b.HpValue, "F0"));
            Assert.That(arena.Phase, Is.Not.EqualTo(ArenaPhase.Fight), "the round ran to its end (within 4 min)");
            Assert.That(b.Alive, Is.True, "bot survived to the end of the round (zone + shots), hp " + N(b.HpValue, "F0"));
            Assert.That(outsideLate, Is.LessThan(4.0), "bot spent " + N(outsideLate) + " s outside the closing zone");
            Assert.That(worst, Is.LessThan(2.5), "bot was never more than " + N(worst) + " m outside the edge");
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
