// setup lane: Assets/WolfArena/Scripts/Game/Online/OnlineFragSounds.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// grenade.gd _ready's body_entered: a frag's first touch of the floor or a wall is heard there ("land" at -14 dB, pitch
// 1.6), once a frag. The room flies the frags and sends only where they are, so the touch is read off the way they are
// drawn (MatchOthers: between two snapshots): in the air only gravity bends a frag's way, a bounce kinks it. Looked at a
// snapshot's interval apart in the room's ticks (never the phone's frame time), and only where the drawing is between two
// snapshots: a frag carried on or held over a late line has no way of its own to read. A frag first seen past its bounce
// (a phone that joined late) is heard at its next one; one heard before the connection was lost is not heard again after.
// Turn: _ready's angular_velocity (each axis randf_range(-8, 8)). The room sends no turn of a frag, as no Godot phone told
// another its frag's: the spin is the look of one throw on one phone. In the air it turns about its spin; from its first
// touch on it rolls with the way it is drawn going, as the floor's friction makes a ball do, and of its spin only the part
// about the upright goes on. Allocates nothing.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// The frags' first bounce as heard, and their turn (see the file's head).
    public sealed class OnlineFragSounds
    {
        /// grenade.gd: Audio.play_at("land", global_position, -14.0, 1.6).
        public const double LAND_DB = -14.0, LAND_PITCH = 1.6;
        /// How far apart a frag's places are looked at (ticks: a snapshot's interval), and the change of its velocity past
        /// gravity's that is a bounce (m/s: a frag falling 2 m meets the floor at 6 and leaves it at 2).
        const double SPAN = MatchProtocol.TickHz / 30.0, KINK = 1.5;

        struct Flight
        {
            public int Seen;                    // the step it was last drawn in
            public bool Placed, Moving, Heard;
            public double Last;                 // when it was last drawn (the app's seconds)
            public double At;                   // ticks
            public double X, Y, Z, Vx, Vy, Vz;  // metres, m/s, Godot space
            public double Span;                 // s between the two places the velocity is of
            public bool Turns;                  // it has its spin (Turn)
            public Vector3 Spin, Drawn;         // rad/s, and where it was last drawn (Unity space)
        }

        readonly Flight[] flights = new Flight[256];
        int step = 1;

        /// One frame of `drawn`, as its last Advance left it.
        public void Step(MatchOthers drawn)
        {
            step++;
            double at = drawn.RenderTick, now = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < drawn.FragCount; i++)
            {
                ref readonly MatchShownFrag g = ref drawn.Frag(i);
                ref Flight f = ref flights[g.Id];
                if (f.Seen != step - 1)         // a new frag (the room counts its ids round), or the same one back in time
                    f = new Flight { Heard = f.Heard && now - f.Last < GrenadeRules.FUSE };
                f.Seen = step;
                f.Last = now;
                if (f.Heard)
                    continue;
                if (g.How != MatchShownHow.Interpolated)
                {
                    f.Placed = f.Moving = false;
                    continue;
                }
                double s = (at - f.At) / MatchProtocol.TickHz;
                if (f.Placed && s * MatchProtocol.TickHz < SPAN - 1e-6)
                    continue;
                if (f.Placed)
                {
                    double vx = (g.X - f.X) / s, vy = (g.Y - f.Y) / s, vz = (g.Z - f.Z) / s;
                    if (f.Moving)
                    {
                        double dx = vx - f.Vx, dy = vy - f.Vy + GrenadeRules.GRAVITY * 0.5 * (s + f.Span), dz = vz - f.Vz;
                        if (dx * dx + dy * dy + dz * dz > KINK * KINK)
                        {
                            f.Heard = true;
                            if (Services.TryGet(out IAudio audio))
                                audio.PlayAt("land", new GVec3((float)g.X, (float)g.Y, (float)g.Z), LAND_DB, LAND_PITCH);
                            continue;
                        }
                    }
                    f.Moving = true;
                    f.Vx = vx;
                    f.Vy = vy;
                    f.Vz = vz;
                    f.Span = s;
                }
                f.Placed = true;
                f.At = at;
                f.X = g.X;
                f.Y = g.Y;
                f.Z = g.Z;
            }
        }

        /// One frame of `delta` seconds of the frags' turn, after Step (their first touch): on the frags `session` drew
        /// (MatchSession.FragOf: at their places, upright until turned here).
        public void Turn(MatchOthers drawn, MatchSession session, float delta)
        {
            for (int i = 0; i < drawn.FragCount; i++)
            {
                int id = drawn.Frag(i).Id;
                Transform frag = session.FragOf(id);
                if (frag == null)
                    continue;
                ref Flight f = ref flights[id];
                Vector3 at = frag.position;
                if (!f.Turns)
                {
                    f.Turns = true;
                    f.Spin = new Vector3(RandomSpin(), RandomSpin(), RandomSpin());
                    f.Drawn = at;
                    frag.rotation = Quaternion.identity;
                }
                f.Spin *= (float)GrenadeRules.DampFactor(delta, GrenadeRules.ANGULAR_DAMP);
                Vector3 turn = f.Spin * delta;                  // (radians about its own direction)
                if (f.Heard)
                {
                    Vector3 roll = Vector3.Cross(Vector3.up, at - f.Drawn) / GrenadeRules.BALL_RADIUS;
                    turn = new Vector3(roll.x, turn.y, roll.z);
                }
                f.Drawn = at;
                float angle = turn.magnitude;
                if (angle > 0f)
                    frag.rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, turn / angle) * frag.rotation;
            }
        }

        static float RandomSpin() => (float)Pcg32.Global.RandfRange(-GrenadeRules.SPIN, GrenadeRules.SPIN);
    }
}
