// duelnet lane (STEP 2): the parts of scripts/arena.gd's session code on main (50e2852; the file's last commit there
// 3935ea0, which changed only apply_outlines since this branch's base) that need no scene, engine-free: _net_vec,
// _in_hall, _one_way, _net_rate_ok's token buckets, the bounds of a report (_max_remote_hit, _remote_hit_allowed's
// and _remote_shot_allowed's rates, spawn_cap), _on_sync's checks of the other phone's word and _net_decide's word
// on a round. The arena's session code itself is Game/Arena/Arena.Net.cs; final_from and the zone's seed key are
// ArenaRules' (the foundation lane's).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Net
{
    /// <summary>
    /// What the arena works out of the other phone's messages in a 1 vs 1 over a phone-to-phone session (in Unity: PLAY
    /// WITHOUT INTERNET), without its scene: points and directions out of an event's numbers (NetVec, InHall), the time a
    /// message takes (OneWay), the bounds a report keeps to (MaxRemoteHit, HitRate, ShotRate, SpawnCap; NetRates holds
    /// the token buckets), whether a "sync" is one this build reads (SyncOk), and the host's word on a round (Decide).
    /// Godot's types: a GDScript float is a double, an int a long, a Vector3 a GVec3 (float32), a Rect2 a GRect2. An
    /// event's numbers come as the session's JSON gives them: doubles (a long from a local caller counts the same).
    /// </summary>
    public static class DuelNet
    {
        /// <summary>
        /// arena.gd DEATH_SETTLE_S: the host decides a round once the other phone's report of a death up to this long
        /// after the first could have come; two deaths that close are one draw on both phones.
        /// </summary>
        public const double DEATH_SETTLE_S = 0.35;

        /// <summary>arena.gd ROOM_SPAWN_CAP: a custom room's unlimited walls or frags, at most this many per round and player.</summary>
        public const long ROOM_SPAWN_CAP = 30;

        /// <summary>
        /// _net_vec(data, i): three values of an event's data from index `i` on as a point or a direction (float32); NaN
        /// for what is not a number (or is missing), which every check rejects.
        /// </summary>
        public static GVec3 NetVec(IReadOnlyList<object> data, int i)
        {
            return new GVec3(Num(data, i), Num(data, i + 1), Num(data, i + 2));
        }

        static float Num(IReadOnlyList<object> data, int i)
        {
            if (data == null || i < 0 || i >= data.Count)
                return float.NaN;
            object v = data[i];
            return GV.IsNum(v) ? (float)GV.Float(v) : float.NaN;
        }

        /// <summary>
        /// _in_hall(p): a point the other phone may name: finite, inside the hall's rect (Godot X / Z, the map's map_rect)
        /// grown a little, not far above or below its floor.
        /// </summary>
        public static bool InHall(GVec3 p, GRect2 mapRect) =>
            p.IsFinite() && mapRect.Grow(2f).HasPoint(new GVec2(p.x, p.z)) && p.y > -3.0 && p.y < 15.0;

        /// <summary>
        /// _one_way(): the time a message takes from one phone to the other (s), at most 0.5: half the measured round trip
        /// to it (`peerRtt`, ms); before that is measured, this phone's round trip to the relay (`relayRtt`, ms: phone,
        /// relay, phone); else 0.15.
        /// </summary>
        public static double OneWay(long peerRtt, long relayRtt)
        {
            if (peerRtt > 0)
                return GMath.Clampf(peerRtt / 2000.0, 0.0, 0.5);
            if (relayRtt > 0)
                return GMath.Clampf(relayRtt / 1000.0, 0.0, 0.5);
            return 0.15;
        }

        /// <summary>
        /// _max_remote_hit(zone): the most one reported hit can do in `zone`: a bullet (one pellet) of any of `arms` at
        /// point-blank range or a punch, on the body also a frag at its centre, before the armour, with a little headroom.
        /// </summary>
        public static double MaxRemoteHit(IReadOnlyList<WeaponDef> arms, string zone)
        {
            double best = Weapons.HitCap(arms, zone);
            if (zone == "body")
                best = GMath.Maxf(best, GrenadeRules.BlastAt(0.0));
            return best * 1.02;
        }

        /// <summary>_remote_hit_allowed's bucket: Weapons.hit_rate(arms) (x: the refill a second, y: the burst).</summary>
        public static GVec2 HitRate(IReadOnlyList<WeaponDef> arms) => Weapons.HitRate(arms);

        /// <summary>
        /// _remote_shot_allowed's bucket: one report a trigger pull: the refill a second and the burst, from the fastest
        /// of `arms`, with headroom.
        /// </summary>
        public static void ShotRate(IReadOnlyList<WeaponDef> arms, out double rate, out double burst)
        {
            rate = 1.5 / GMath.Maxf(Weapons.MinInterval(arms), 0.05) + 2.0;
            burst = 8.0;
        }

        /// <summary>
        /// spawn_cap(kind): the walls ("wall") or frags ("grenade") one player may use in a round under `rules`: the
        /// round's starting items, or a custom room's unlimited ones up to ROOM_SPAWN_CAP.
        /// </summary>
        public static long SpawnCap(RoomRules rules, string kind)
        {
            if (rules == null)
                throw new ArgumentNullException(nameof(rules));
            return rules.ThrowCap(kind, kind == "wall" ? FighterRules.START_SHIELDS : FighterRules.START_GRENADES, ROOM_SPAWN_CAP);
        }

        /// <summary>
        /// _on_sync's checks of the other phone's word ("sync": [round, phase, prep left or fight time, its score, the
        /// other's score, HP, alive, x, y, z, the round's gun, what took it out, the picks]), after its size and before
        /// the rate (which it spends first): 12 or 13 values; alive a bool; the gun, the cause and the picks texts; round,
        /// phase, clock, scores, HP and place finite numbers; the round 1 to `maxRounds`, the phase 0 to 3.
        /// </summary>
        public static bool SyncSizeOk(IReadOnlyList<object> data) => data != null && data.Count >= 12 && data.Count <= 13;

        /// <summary>The rest of _on_sync's checks (SyncSizeOk first, then the rate): see SyncSizeOk.</summary>
        public static bool SyncOk(IReadOnlyList<object> data, long maxRounds)
        {
            if (!SyncSizeOk(data) || !(data[6] is bool) || !(data[10] is string) || !(data[11] is string)
                || (data.Count == 13 && !(data[12] is string)))
                return false;
            foreach (int i in SyncNumbers)
            {
                if (!GV.IsNum(data[i]) || !double.IsFinite(GV.Float(data[i])))
                    return false;
            }
            long r = GV.Int(data[0]);
            long ph = GV.Int(data[1]);
            return r >= 1 && r <= maxRounds && ph >= 0 && ph <= 3;
        }

        static readonly int[] SyncNumbers = { 0, 1, 2, 3, 4, 5, 7, 8, 9 };

        /// <summary>
        /// _net_decide on the host: the round as it stands now, from the deaths it learned of (the host's own player
        /// `hostDown` at `hostAt`, the guest's `guestDown` at `guestAt`, s on the host's clock less the guest's one-way
        /// trip) and, at the time-out, the higher HP (within half a point: a draw). Both down within DEATH_SETTLE_S: a
        /// draw; further apart, the first one down loses. Returns 1 when the host's player wins, -1 the guest's, 0 a draw;
        /// `lostBy` is whose death decided it (1 the host's player, -1 the guest's, 0 none), and a death (or two) clears
        /// `timedOut`.
        /// </summary>
        public static int Decide(bool hostDown, double hostAt, bool guestDown, double guestAt, double hostHp, double guestHp,
            ref bool timedOut, out int lostBy)
        {
            if (hostDown && guestDown)
            {
                double dt = hostAt - guestAt;
                if (Math.Abs(dt) > DEATH_SETTLE_S)
                {
                    hostDown = dt < 0.0;            // (the other death is forgotten: the first one down loses)
                    guestDown = !hostDown;
                }
            }
            lostBy = 0;
            if (hostDown != guestDown)
            {
                timedOut = false;
                lostBy = hostDown ? 1 : -1;
                return hostDown ? -1 : 1;
            }
            if (hostDown)
            {
                timedOut = false;                   // both went down that close: a draw
                return 0;
            }
            if (Math.Abs(hostHp - guestHp) >= 0.5)
                return hostHp > guestHp ? 1 : -1;
            return 0;
        }
    }

    /// <summary>
    /// arena.gd _net_buckets and _net_rate_ok(kind, rate, burst): a token bucket per kind of message from the other phone,
    /// `burst` at once, then `rate` a second; Ok is false (drop it) when they come faster. A kind's first message finds
    /// a full bucket. One allocation per kind, the first time; none after.
    /// </summary>
    public sealed class NetRates
    {
        sealed class Bucket
        {
            public double Tokens;
            public long Ms;
        }

        readonly Dictionary<string, Bucket> buckets = new Dictionary<string, Bucket>();

        /// <summary>_net_rate_ok(kind, rate, burst) at `nowMs` (Time.get_ticks_msec()).</summary>
        public bool Ok(string kind, double rate, double burst, long nowMs)
        {
            if (!buckets.TryGetValue(kind, out Bucket b))
            {
                b = new Bucket { Tokens = burst, Ms = nowMs };
                buckets[kind] = b;
            }
            double tokens = GMath.Minf(burst, b.Tokens + (nowMs - b.Ms) / 1000.0 * rate);
            bool ok = tokens >= 1.0;
            b.Tokens = ok ? tokens - 1.0 : tokens;
            b.Ms = nowMs;
            return ok;
        }

        /// <summary>The tokens a kind holds now, as its last Ok left them (-1: never asked).</summary>
        public double Tokens(string kind) => buckets.TryGetValue(kind, out Bucket b) ? b.Tokens : -1.0;
    }
}
