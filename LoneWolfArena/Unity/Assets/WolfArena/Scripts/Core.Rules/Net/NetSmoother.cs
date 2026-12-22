// duelnet lane (STEP 1): scripts/net_smoother.gd on main (a404eb58; the file's last commit aa83edd8), all of it,
// engine-free, and the trip arena.gd takes the other phone's states to take (ahead_trip_for). The match server's path
// draws the others with MatchOthers (the unet lane's) in its place; the LAN's 1 vs 1 (the phone-to-phone session) draws
// the other phone's fighter with this (Game/Fighters/RemoteFighter.cs).
// Goldens: Goldens/Duel/remote.json "smoother" (Goldens/Duel/make_remote.gd) and Goldens/Duel/ahead.json (Goldens/Duel/
// make_opponent.gd), both made by net_smoother.gd itself.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Net
{
    /// <summary>NetSmoother.sample()'s answer: where to draw the fighter (Godot space) and its yaw, pitch and body turn (radians).</summary>
    public struct NetPose
    {
        public GVec3 Pos;
        public double Yaw;
        public double Pitch;
        public double Turn;

        /// <summary>UNITY ONLY: Pos is carried on past the newest state, whose own place is From (NetPuppet.StopAtWalls).</summary>
        public bool CarriedOn;
        public GVec3 From;

        public NetPose(GVec3 pos, double yaw, double pitch, double turn)
        {
            Pos = pos;
            Yaw = yaw;
            Pitch = pitch;
            Turn = turn;
            CarriedOn = false;
            From = pos;
        }
    }

    /// <summary>NetSmoother.ahead()'s answer: where the fighter's own phone has it now, to be carried on from.</summary>
    public struct NetAhead
    {
        /// <summary>"pos": its newest state's place (Godot space).</summary>
        public GVec3 Pos;

        /// <summary>"vel": its last movement (m/s, flat, at most AHEAD_SPEED).</summary>
        public GVec3 Vel;

        /// <summary>"age": how long (s) that movement is carried on.</summary>
        public double Age;
    }

    /// <summary>
    /// The other phone's fighter among the bodies of the fighters run here (BodyRoster): remote_fighter.gd setup_fighter
    /// and _placed_by_net. It is put where its phone's states say, never moved by physics, on a layer of its own
    /// (fighter.gd LAYER_PUPPET) that is in no fighter's collision_mask: the engine would shove a body it overlaps out in
    /// one tick (a jerk), so the fighters run here keep clear of it themselves (FighterBodies.KeepApart), where it is and
    /// where its phone has it now (BodyRoster.SetAhead).
    /// </summary>
    public static class NetPuppet
    {
        // where the engine's step has it (BodyRoster.EngineAt) in place of its layer: far under everything
        static readonly V3 OffEveryMask = new V3(0f, -100000f, 0f);

        /// <summary>Body `id` of `bodies` (joined and published once) is the other phone's from now on.</summary>
        public static void Make(BodyRoster bodies, int id)
        {
            BodyEntry e = bodies.Entry(id);
            if (e == null)
                return;
            e.PlacedByNet = true;
            e.HasEngine = true;
            e.SteppedFrame = 0;                 // (as one that has stepped: the engine's view is its own, for good)
            e.EnginePos = OffEveryMask;
            e.EnginePrev = OffEveryMask;
        }

        /// <summary>m: a carried-on body goes this far at a time: well under half its width, so that no wall lets it out on its far side.</summary>
        const float CARRY_STEP = 0.25f;

        /// <summary>How often a step is put right (enough for any corner; in a wedge each time takes off less).</summary>
        const int CARRY_TRIES = 8;

        /// <summary>m: how much deeper in something than at its newest state it may be (the engine's bodies touch within this).</summary>
        const double CARRY_TOUCH = 0.001;

        /// <summary>
        /// m: a state's place is to the centimetre, so its body may be this deep in what it touches; one that is deeper has
        /// something stand in it here alone (a shield wall, which each phone keeps clear of its own player).
        /// </summary>
        const double CARRY_INSIDE = 0.02;

        /// <summary>
        /// UNITY ONLY (net_smoother.gd carries the last movement on wherever it leads): where the body of `s` gets to on the
        /// straight way from the newest state's place to the one it is carried on to (NetPose.CarriedOn; at most MAX_SPEED
        /// for EXTRAP_MS away): the map and the shield walls turn it along them or stop it, so a fighter whose states are
        /// late is never drawn through a wall it ran up to, nor in the foot of a ramp, and one that runs along a wall runs
        /// on. Nothing in its way, or something that stands in it here alone: `to` itself, the Godot game's place.
        /// </summary>
        public static GVec3 StopAtWalls(in FighterMotionState s, GVec3 from, GVec3 to, MotionWorld world)
        {
            OverlapList met = world.Scratch.Room;
            V3 tilt = V3.From(s.ProneTilt), held = V3.From(from), aside = V3.Zero;
            FighterBodies.Overlaps(world, s, s.Stance, held, s.ProneYaw, tilt, false, false, met);
            double was = met.DeepestDepth();
            if (was > CARRY_INSIDE)
                return to;
            GVec3 way = to - from;
            float length = way.Length();
            for (float gone = 0f; gone < length;)
            {
                gone += CARRY_STEP;
                V3 at = V3.From(gone < length ? from + way * (gone / length) : to);
                for (int i = 0; ; i++)
                {
                    FighterBodies.Overlaps(world, s, s.Stance, at + aside, s.ProneYaw, tilt, false, false, met);
                    double deep = met.DeepestDepth();
                    if (deep - was <= CARRY_TOUCH || i == CARRY_TRIES && deep <= CARRY_INSIDE)
                        break;
                    if (i == CARRY_TRIES)
                        return held.ToG();      // no room for it there: between two walls closer than it is wide
                    // out of all this step brought it into, as far as it goes in (FighterBodies.KeepOutOfRoom)
                    V3 push = V3.Zero;
                    for (int k = 0; k < met.Count; k++)
                    {
                        double depth = met.Depth[k] - was - met.Out[k].Dot(push);
                        if (depth > 0.0)
                            push += met.Out[k] * (float)depth;
                    }
                    aside += push;
                }
                held = at + aside;
            }
            return aside.Same(V3.Zero) ? to : held.ToG();
        }
    }

    /// <summary>
    /// net_smoother.gd: draws the other phone's fighter (RemoteFighter) a little in the past, DELAY_MS, between the
    /// states that phone sent, so it moves smoothly however unevenly the packets arrive. Each state carries the sender's
    /// clock (Cloud.send_state "t"); this phone's clock minus the sender's is taken from the quickest packet so far (the
    /// smallest delay), allowed to grow by RELAX ms per ms so a route that got slower is followed, and the states are
    /// drawn on the sender's timeline at now - offset - DELAY_MS. A gap in the packets is bridged by carrying the last
    /// movement on for at most EXTRAP_MS, then the fighter holds; the next state is blended in by the fighter, not jumped
    /// to (no rubber band). A state from an older build (no clock) counts at its arrival time. Its states are kept in a
    /// ring of MAX_SAMPLES (Godot's array, oldest first): pushing and sampling allocate nothing.
    /// </summary>
    public sealed class NetSmoother
    {
        public const double DELAY_MS = 100.0;
        public const double EXTRAP_MS = 150.0;
        public const int MAX_SAMPLES = 24;
        public const double RELAX = 0.005;

        /// <summary>m/s: faster than any fighter runs, so a carried-on jump is capped.</summary>
        public const double MAX_SPEED = 15.0;

        /// <summary>
        /// Ahead errs on the safe side: the newest state is taken to be this much older (ms) than the trip as measured
        /// says (one way may take longer than the other, and the round trip may not be measured yet): the fighters run
        /// here are held back from the other's fighter that much early, and still in time where its states took up to
        /// about that much longer than taken.
        /// </summary>
        public const double AHEAD_MARGIN_MS = 250.0;

        /// <summary>
        /// Ahead: the newest state carried on at most this long (ms): a trip of 1 s (AHEAD_TRIP_MAX_S), AHEAD_MARGIN_MS
        /// and a few states lost on the way.
        /// </summary>
        public const double AHEAD_MAX_MS = 1400.0;

        /// <summary>m/s: Ahead's carry (no fighter runs faster on the flat).</summary>
        public const double AHEAD_SPEED = 7.0;

        /// <summary>arena.gd AHEAD_TRIP_S: s, the least trip taken before the round trip to that phone is measured.</summary>
        public const double AHEAD_TRIP_S = 0.3;

        /// <summary>arena.gd AHEAD_TRIP_MAX_S: s, the longest trip taken.</summary>
        public const double AHEAD_TRIP_MAX_S = 1.0;

        struct Entry
        {
            public double T;            // ms, the sender's clock
            public GVec3 Pos;
            public double Yaw, Pitch, Turn;
        }

        readonly Entry[] ring = new Entry[MAX_SAMPLES];
        int head;                       // the oldest state's slot
        int count;
        double offset = double.PositiveInfinity;       // _offset: this phone's clock minus the sender's (quickest packet)
        double offsetAt;                // _offset_at: this phone's clock when the offset was last updated

        /// <summary>clear(): the states go (the clock's offset stays).</summary>
        public void Clear()
        {
            head = 0;
            count = 0;
        }

        /// <summary>size(): the states kept.</summary>
        public int Size => count;

        /// <summary>offset(): this phone's clock minus the sender's (0 for states without a clock: their arrival counts).</summary>
        public double Offset() => offset == double.PositiveInfinity ? 0.0 : offset;

        /// <summary>
        /// push(pos, yaw, pitch, sent_ms, now, turn): a state from the other phone, `sentMs` on its clock (-1: none),
        /// arriving at `now` (this phone's clock, ms); `turn` is its drawn body's yaw off the aim (Fighter.body_turn; 0
        /// from a phone that does not send it).
        /// </summary>
        public void Push(GVec3 pos, double yaw, double pitch, double sentMs, double now, double turn = 0.0)
        {
            double t = now;
            if (sentMs >= 0.0)
            {
                t = sentMs;
                double off = now - sentMs;
                offset = offset == double.PositiveInfinity ? off : GMath.Minf(off, offset + GMath.Maxf(now - offsetAt, 0.0) * RELAX);
                offsetAt = now;
            }
            if (count > 0)
            {
                double lastT = At(count - 1).T;
                if (t <= lastT)
                {
                    if (sentMs >= 0.0)
                    {
                        // The sender's clock went back (never on an honest phone): start over from this state, so a
                        // made-up clock cannot freeze the fighter where it was.
                        Clear();
                        offset = now - sentMs;
                        offsetAt = now;
                    }
                    else
                    {
                        t = lastT + 1.0;
                    }
                }
            }
            if (count == MAX_SAMPLES)
                PopFront();             // (Godot appends, then pops the oldest past MAX_SAMPLES)
            ref Entry e = ref ring[(head + count) % MAX_SAMPLES];
            e.T = t;
            e.Pos = pos;
            e.Yaw = yaw;
            e.Pitch = pitch;
            e.Turn = turn;
            count++;
        }

        /// <summary>
        /// sample(now): where to draw the fighter at `now` (this phone's clock, ms); false before the first state (Godot's {}).
        /// </summary>
        public bool Sample(double now, out NetPose pose)
        {
            if (count == 0)
            {
                pose = default;
                return false;
            }
            double rt = now - Offset() - DELAY_MS;
            // states older than needed go (two kept for the direction of travel)
            while (count > 2 && At(1).T <= rt)
                PopFront();
            Entry first = At(0);
            Entry last = At(count - 1);
            if (count == 1 || rt <= first.T)
            {
                pose = new NetPose(first.Pos, first.Yaw, first.Pitch, first.Turn);
                return true;
            }
            if (rt >= last.T)
            {
                // A gap: the last movement carried on for at most EXTRAP_MS, never below the lower of the last two
                // heights (a fall is not drawn into the floor).
                Entry prev = At(count - 2);
                double dt = last.T - prev.T;
                GVec3 pos = last.Pos;
                bool carried = dt > 1.0 && rt > last.T;
                if (dt > 1.0)
                {
                    GVec3 vel = (last.Pos - prev.Pos) / (float)dt;
                    vel = vel.LimitLength((float)(MAX_SPEED / 1000.0));
                    pos = last.Pos + vel * (float)GMath.Minf(rt - last.T, EXTRAP_MS);
                    pos.y = (float)GMath.Maxf(pos.y, GMath.Minf(prev.Pos.y, last.Pos.y));
                }
                pose = new NetPose(pos, last.Yaw, last.Pitch, last.Turn) { CarriedOn = carried, From = last.Pos };
                return true;
            }
            for (int i = 0; i < count - 1; i++)
            {
                Entry a = At(i);
                Entry b = At(i + 1);
                if (rt <= b.T)
                {
                    double k = GMath.Clampf((rt - a.T) / GMath.Maxf(b.T - a.T, 0.001), 0.0, 1.0);
                    pose = new NetPose(a.Pos.Lerp(b.Pos, (float)k), GMath.LerpAngle(a.Yaw, b.Yaw, k),
                        GMath.Lerp(a.Pitch, b.Pitch, k), GMath.LerpAngle(a.Turn, b.Turn, k));
                    return true;
                }
            }
            pose = new NetPose(last.Pos, last.Yaw, last.Pitch, last.Turn);
            return true;
        }

        /// <summary>
        /// ahead(now, trip_ms): where its phone has the fighter now (Sample draws it DELAY_MS and the trip late), as the
        /// newest state and how to carry it on: that state's place, the last movement, and how old it is on the sender's
        /// clock plus `tripMs` (the trip here, which the clock's offset does not hold) plus AHEAD_MARGIN_MS, at most
        /// AHEAD_MAX_MS; false before the first state (Godot's {}). (A state that came late counts as late by its own
        /// clock: only the quickest trip, which the offset holds, is a guess.)
        /// </summary>
        public bool Ahead(double now, double tripMs, out NetAhead ahead)
        {
            ahead = default;
            if (count == 0)
                return false;
            Entry last = At(count - 1);
            GVec3 vel = GVec3.ZERO;
            if (count >= 2)
            {
                Entry prev = At(count - 2);
                double dt = last.T - prev.T;
                if (dt > 1.0)
                {
                    vel = (last.Pos - prev.Pos) / (float)dt * 1000f;
                    vel.y = 0f;
                    vel = vel.LimitLength((float)AHEAD_SPEED);
                }
            }
            ahead.Pos = last.Pos;
            ahead.Vel = vel;
            ahead.Age = GMath.Clampf(now - Offset() - last.T + tripMs + AHEAD_MARGIN_MS, 0.0, AHEAD_MAX_MS) / 1000.0;
            return true;
        }

        /// <summary>
        /// arena.gd ahead_trip_for(peer_rtt, relay_rtt): the trip (s) the other phone's states are taken to take, for
        /// where its fighter is now, from the round trips (ms; 0 or less: not measured): half the other phone's once it
        /// is measured, at most AHEAD_TRIP_MAX_S; before that this phone's own to the relay (none: 0.15 s), at least
        /// AHEAD_TRIP_S. It errs long: a trip taken shorter than it is lets two players pass through each other.
        /// </summary>
        public static double AheadTripFor(long peerRtt, long relayRtt)
        {
            if (peerRtt > 0)
                return GMath.Clampf(peerRtt / 2000.0, 0.0, AHEAD_TRIP_MAX_S);
            double oneWay = relayRtt > 0 ? GMath.Clampf(relayRtt / 1000.0, 0.0, AHEAD_TRIP_MAX_S) : 0.15;
            return GMath.Maxf(oneWay, AHEAD_TRIP_S);
        }

        ref Entry At(int i) => ref ring[(head + i) % MAX_SAMPLES];

        void PopFront()
        {
            head = (head + 1) % MAX_SAMPLES;
            count--;
        }
    }
}
