// duelnet lane, tests only (EditMode): what this phone's player puts in the other phone's arena in the 1 vs 1 over a
// LoopbackLink (arena.gd on main, 50e2852: net_shot, net_wall and net_grenade, the "shot", "wall" and "grenade"
// handlers of _on_net_event, the states that carry the player's moves): a shot, a wall and a frag go out once each, the
// frag where and as fast as it left the hand (before the physics step moved it: ArenaNetWatch), and show on the other
// phone as they were sent; a custom room's unlimited walls stop at DuelNet.ROOM_SPAWN_CAP in a round; the player's
// walk reaches the other phone's fighter.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Game.Tests
{
    public class DuelItemsTests : DuelFixture
    {
        /// <summary>
        /// net_shot: one "shot" a trigger pull, along the crosshair's line from level with the eyes (the arena's Godot
        /// space); the other phone's fighter fires it (model.on_fire, the tracer) once the message is there, not before.
        /// </summary>
        [Test]
        public void AShotGoesOutOnceAndShowsOnTheOtherPhone()
        {
            Load(host, 2);
            Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(1.0);
            int shown = 0;
            guest.Remote.ModelFired += () => shown++;
            Use(host);
            Player p = host.Player;
            p.AssistOn = false;                     // (manual aim: the first shot at once)
            p.Draw(1f, (float)Dt);                  // (a frame's LateUpdate: the camera follows, the crosshair's line with it)
            int shots = Count(link.Host, "shot");
            p.SetFiring(true);
            p.Tick();
            p.SetFiring(false);
            Assert.That(Count(link.Host, "shot"), Is.EqualTo(shots + 1), "net_shot: one for the shot");
            List<object> d = LastSent(link.Host, "shot");
            Assert.That(d.Count, Is.EqualTo(6));
            GVec3 origin = DuelNet.NetVec(d, 0), dir = DuelNet.NetVec(d, 3);
            GVec3 eye = GodotSpace.ToGodot(host.Arena.transform.InverseTransformPoint(p.EyePosition()));
            GVec3 aim = GodotSpace.ToGodot(host.Arena.transform.InverseTransformDirection(p.AimForward()));
            Assert.That(origin.DistanceTo(eye), Is.LessThan(1.5f), "from the crosshair's line, level with the eyes");
            Assert.That(dir.Length(), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(dir.Dot(aim), Is.GreaterThan(Math.Cos(15.0 * Math.PI / 180.0)), "along the aim");
            Run(0.2);
            Assert.That(shown, Is.Zero, "nothing before the message is there");
            Run(0.3);
            Assert.That(shown, Is.EqualTo(1), "the other phone's fighter fired it");
            Run(1.0);
            Assert.That(Count(link.Host, "shot"), Is.EqualTo(shots + 1), "only the one");
            Assert.That(shown, Is.EqualTo(1));
        }

        /// <summary>
        /// net_wall and net_grenade with the players' and the physics' own ticks: the wall goes out once, where it stands
        /// and the way it faces; the frag in the tick it left the hand, where and as fast as it left it (the physics step
        /// that follows moves it), once. The other phone puts the same wall at the same spot, and a frag of its own
        /// (only for show: the thrower's phone deals the damage) where the message says, as fast.
        /// </summary>
        [Test]
        public void AWallAndAFragGoOutAsTheyLeaveTheHand()
        {
            Load(host, 2);
            Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(1.0);
            TickPlayers = true;
            UsePhysics();
            Use(host);
            Player p = host.Player;
            int walls = Count(link.Host, "wall");
            p.UseShield();
            Assert.That(WallsIn(host).Count, Is.EqualTo(1), "QUICK WALL's wall, at once");
            ShieldWall mine = WallsIn(host)[0];
            Step();
            Assert.That(Count(link.Host, "wall"), Is.EqualTo(walls + 1), "net_wall at the next tick");
            List<object> w = LastSent(link.Host, "wall");
            Assert.That(w.Count, Is.EqualTo(4));
            GVec3 at = GodotSpace.ToGodot(mine.transform.localPosition);
            GVec3 fwd = GodotSpace.ToGodot(mine.transform.localRotation * Vector3.forward);
            Near(DuelNet.NetVec(w, 0), at, 1e-4f, "where it stands");
            Assert.That(GV.Float(w[3]), Is.EqualTo(Math.Atan2(-fwd.x, -fwd.z)).Within(1e-9), "the way it faces");
            Assert.That(RunUntil(() => WallsIn(guest).Count == 1, 1.0), "the wall never showed on the other phone");
            ShieldWall theirs = WallsIn(guest)[0];
            Near(theirs.transform.localPosition, mine.transform.localPosition, 1e-3f, "the other phone's: the same spot");
            Near(theirs.transform.forward, mine.transform.forward, 1e-3f, "facing the same way");
            Run(1.0);
            Assert.That(Count(link.Host, "wall"), Is.EqualTo(walls + 1), "once");
            Assert.That(WallsIn(guest).Count, Is.EqualTo(1));

            int frags = Count(link.Host, "grenade");
            Use(host);
            p.UseGrenade();
            p.SetFiring(true);
            Step();
            Use(host);
            p.SetFiring(false);
            Assert.That(p.Throwing, Is.True, "thrown as FIRE is let go");
            Assert.That(RunUntil(() => FragIn(host, false) != null, 1.0), "the frag never left the hand");
            Grenade g = FragIn(host, false);
            Assert.That(Count(link.Host, "grenade"), Is.EqualTo(frags + 1), "net_grenade in the tick it left the hand");
            List<object> f = LastSent(link.Host, "grenade");
            Assert.That(f.Count, Is.EqualTo(6));
            Vector3 launchAt = g.Body.position, launchV = g.Body.linearVelocity;
            GVec3 launch = ArenaGodot(host, launchAt);
            GVec3 speed = ArenaGodotDir(host, launchV);
            Near(DuelNet.NetVec(f, 0), launch, 1e-4f, "where it left the hand");
            Near(DuelNet.NetVec(f, 3), speed, 1e-4f, "as fast");
            Assert.That(speed.Length(), Is.GreaterThan(3f), "(a throw)");
            Assert.That(RunUntil(() => FragIn(guest, true) != null, 1.0), "the frag never showed on the other phone");
            Assert.That((g.Body.position - launchAt).magnitude, Is.GreaterThan(0.05f),
                "the physics steps moved the thrower's frag on (a send a step late would differ)");
            Grenade copy = FragIn(guest, true);
            Assert.That(copy.Thrower, Is.SameAs(guest.Remote), "the other phone's fighter threw it");
            Near(ArenaGodot(guest, copy.Body.position), launch, 1e-3f, "the copy starts where the frag left the hand");
            Near(ArenaGodotDir(guest, copy.Body.linearVelocity), speed, 1e-3f, "as fast");
            Run(1.0);
            Assert.That(Count(link.Host, "grenade"), Is.EqualTo(frags + 1), "once");
            Assert.That(FragIn(host, true), Is.Null, "the thrower's phone has only its own");
        }

        /// <summary>
        /// _net_wall_at: a wall of the other phone's never stands in this phone's player, who moved into its spot while the
        /// message was on its way: it stands as near as it is clear of it, facing as sent, and the player stays where it is;
        /// with a map wall at its back there is no spot, so there is no wall here, but it counts as one of the other phone's.
        /// </summary>
        [Test]
        public void AWallFromTheOtherPhoneNeverStandsInThePlayer()
        {
            Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(1.0);
            TickPlayers = true;
            UsePhysics();
            Player p = guest.Player;
            Run(0.2);
            Vector3 stood = p.transform.localPosition;
            GVec3 at = GodotSpace.ToGodot(stood);
            // the host's player puts it down toward the guest's (Godot's yaw 0 looks along -Z: the host's side is +Z)
            link.Host.SendEvent("wall", new List<object> { (double)at.x + 0.2, (double)at.y, (double)at.z - 0.1, 0.0 });
            Assert.That(RunUntil(() => WallsIn(guest).Count == 1, 1.0), "the wall never showed");
            ShieldWall wall = WallsIn(guest)[0];
            GVec3 spot = GodotSpace.ToGodot(wall.transform.localPosition);
            Assert.That(spot.x, Is.EqualTo(at.x + 0.2f).Within(1e-3f));
            Assert.That(spot.z - at.z, Is.InRange(0.5f, 0.75f), "between the two: the player stays behind it");
            Assert.That(Vector3.Angle(wall.transform.forward, GodotSpace.ToUnity(new GVec3(0f, 0f, -1f))), Is.LessThan(0.1f), "facing as sent");
            Run(1.0);
            Assert.That(Vector3.Distance(p.transform.localPosition, stood), Is.LessThan(0.002f), "not shoved");

            // a map wall close on either side of the player: no spot for the next one, so none here; but it was the last of its
            // round's (the one after it, in the open, is dropped)
            Assert.That(g.SpawnCap("wall"), Is.EqualTo(2));
            at = GodotSpace.ToGodot(p.transform.localPosition);
            int near = g.World.AddBox(at + new GVec3(0f, 1.5f, -0.75f), new GVec3(3f, 1.5f, 0.1f), 0f);
            int far = g.World.AddBox(at + new GVec3(0f, 1.5f, 0.75f), new GVec3(3f, 1.5f, 0.1f), 0f);
            link.Host.SendEvent("wall", new List<object> { (double)at.x, (double)at.y, (double)at.z, 0.0 });
            Run(1.0);
            Assert.That(WallsIn(guest).Count, Is.EqualTo(1), "no wall where it would stand in the player");
            g.World.RemoveBox(near);
            g.World.RemoveBox(far);
            link.Host.SendEvent("wall", new List<object> { (double)at.x + 6.0, (double)at.y, (double)at.z, 0.0 });
            Run(1.0);
            Assert.That(WallsIn(guest).Count, Is.EqualTo(1), "the other phone put down its two");
        }

        /// <summary>
        /// spawn_cap: a custom room's unlimited walls ("walls": true) are DuelNet.ROOM_SPAWN_CAP a player and round on the
        /// phone that shows them; the next one the other phone sends (spaced well within the rate) is dropped.
        /// </summary>
        [Test]
        public void ACustomRoomsWallsStopAtTheCapInARound()
        {
            host.Game.RoomRules = new GDict { ["walls"] = true };
            guest.Game.RoomRules = new GDict { ["walls"] = true };
            Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(g.Rules.Custom, Is.True);
            Assert.That(g.SpawnCap("wall"), Is.EqualTo(DuelNet.ROOM_SPAWN_CAP));
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(0.5);
            for (int i = 0; i <= DuelNet.ROOM_SPAWN_CAP; i++)
            {
                link.Host.SendEvent("wall", new List<object> { -15.0 + i, 0.0, 6.0, 0.0 });
                Run(0.45);
                Assert.That(WallsIn(guest).Count, Is.EqualTo(Math.Min(i + 1, DuelNet.ROOM_SPAWN_CAP)), "wall " + (i + 1));
            }
            Assert.That(Fighting(guest, 1), Is.True, "(all in the one round)");
            Assert.That(WallsIn(guest).Count, Is.EqualTo(DuelNet.ROOM_SPAWN_CAP), "the one past the cap is dropped");
        }

        /// <summary>
        /// The states: the host's player walks, the guest's fighter for it follows (a moment late: the trip and the
        /// smoother) and stands where it stopped.
        /// </summary>
        [Test]
        public void ThePlayersWalkReachesTheOtherPhonesFighter()
        {
            Load(host, 2);
            Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(0.5);
            TickPlayers = true;
            Player p = host.Player;
            RemoteFighter them = guest.Remote;
            Vector3 from = p.transform.localPosition;
            Assert.That(Flat(them.transform.localPosition - from), Is.LessThan(0.3f), "it stands where the player stands");
            p.MoveDir = new Vector2(0f, 1f);
            Run(0.5);
            p.MoveDir = Vector2.zero;
            Assert.That(Flat(p.transform.localPosition - from), Is.GreaterThan(1f), "the host's player walked");
            Run(1.0);
            Assert.That(Flat(them.transform.localPosition - from), Is.GreaterThan(1f), "the other phone's fighter followed");
            Assert.That(Flat(them.transform.localPosition - p.transform.localPosition), Is.LessThan(0.3f),
                "and stands where the player stopped");
        }

        static int Count(LoopbackSession s, string kind) => s.Sent.FindAll(k => k == kind).Count;

        // The data of the last `kind` event `s` sent, as the other end reads it.
        static List<object> LastSent(LoopbackSession s, string kind)
        {
            int i = s.Sent.LastIndexOf(kind);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), "no \"" + kind + "\" went out");
            return (List<object>)GodotJson.ParseString(s.SentData[i]);
        }

        private protected static List<ShieldWall> WallsIn(Phone p) => new List<ShieldWall>(p.Arena.GetComponentsInChildren<ShieldWall>());

        private protected static Grenade FragIn(Phone p, bool cosmetic)
        {
            foreach (Grenade g in p.Arena.GetComponentsInChildren<Grenade>())
            {
                if (g.Cosmetic == cosmetic)
                    return g;
            }
            return null;
        }

        // A point or a direction of Unity's world in phone `p`'s arena, Godot space (what the messages carry).
        private protected static GVec3 ArenaGodot(Phone p, Vector3 world) =>
            GodotSpace.ToGodot(p.Arena.transform.InverseTransformPoint(world));

        private protected static GVec3 ArenaGodotDir(Phone p, Vector3 world) =>
            GodotSpace.ToGodot(p.Arena.transform.InverseTransformDirection(world));

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        static void Near(GVec3 a, GVec3 b, float within, string what) =>
            Assert.That(a.DistanceTo(b), Is.LessThan(within), what + ": " + a + " / " + b);

        static void Near(Vector3 a, Vector3 b, float within, string what) =>
            Assert.That((a - b).magnitude, Is.LessThan(within), what + ": " + a + " / " + b);
    }
}
