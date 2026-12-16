// duelnet lane (STEP 1): scripts/net_smoother.gd on main (b2353d6; the file's last commit 0058b05), all of it,
// engine-free. The match server's path draws the others with MatchOthers (the unet lane's) in its place; the LAN's
// 1 vs 1 (the phone-to-phone session) draws the other phone's fighter with this (Game/Fighters/RemoteFighter.cs).
// Golden: Goldens/Duel/remote.json "smoother" (Goldens/Duel/make_remote.gd runs net_smoother.gd itself).
using WolfArena.Core;

namespace WolfArena.Core.Rules.Net
{
    /// <summary>NetSmoother.sample()'s answer: where to draw the fighter (Godot space) and its yaw, pitch and body turn (radians).</summary>
    public struct NetPose
    {
        public GVec3 Pos;
        public double Yaw;
        public double Pitch;
        public double Turn;

        public NetPose(GVec3 pos, double yaw, double pitch, double turn)
        {
            Pos = pos;
            Yaw = yaw;
            Pitch = pitch;
            Turn = turn;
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
                if (dt > 1.0)
                {
                    GVec3 vel = (last.Pos - prev.Pos) / (float)dt;
                    vel = vel.LimitLength((float)(MAX_SPEED / 1000.0));
                    pos = last.Pos + vel * (float)GMath.Minf(rt - last.T, EXTRAP_MS);
                    pos.y = (float)GMath.Maxf(pos.y, GMath.Minf(prev.Pos.y, last.Pos.y));
                }
                pose = new NetPose(pos, last.Yaw, last.Pitch, last.Turn);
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

        ref Entry At(int i) => ref ring[(head + i) % MAX_SAMPLES];

        void PopFront()
        {
            head = (head + 1) % MAX_SAMPLES;
            count--;
        }
    }
}
