using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>
    /// fighter.gd's body rules (the Godot game at integ/fix-godot 09a26717, lane sp-body), engine-free: fighters never
    /// stay inside each other (_keep_apart, with the other phone's fighter's standoff: _standoff_with), never inside the
    /// map or a wall (_keep_out_of_room), and a stance change needs room for the new body (stance_plan: nudged at most
    /// NUDGE_MAX, a lying body turned off its facing if it must, refused without room). The other fighters come from
    /// the world's BodyRoster; the map and the walls are its boxes (collide_shape, intersect_ray and move_and_collide
    /// against MASK_ROOM as GodotBody and MotionWorld port them). FighterMotion calls these in fighter.gd's order of
    /// steps (Step, SetStance).
    /// What Godot's engine adds to these in its own step is not here yet: there the move_and_slide of a fighter also
    /// collides with the other fighters' capsules and pads (LAYER_BODY) and sweeps its own pads with it; here the step
    /// is the capsule's against the map alone, as the match server's motion.js steps it, and _keep_apart takes back
    /// what that move made of an overlap with another fighter (the same rule Godot runs after its step).
    /// </summary>
    public static class FighterBodies
    {
        // fighter.gd's numbers (by name)
        public const double PRONE_PAD_R = 0.28;
        public const double PRONE_TURN_RATE = 3.5;     // rad/s
        public const double FIT_SLOP = 0.002;
        public const double NUDGE_MAX = 0.09;
        public const double SOFT_PUSH = 0.04;
        public const double STANDOFF_REST = 0.3;       // m/s: the other moving slower than this is at rest
        public const double STANDOFF_MIN = 0.02;       // m: a gap this small is met as it is
        public const double STANDOFF_HELD_S = 1.0;     // s: a hold longer ago than this starts no standoff
        public const double STANDOFF_WAIT_S = 0.15;    // s: a standoff waits at most this past the newest state's age
        public const double NEAR = 3.2;                // m: feet farther apart than this (flat) never touch
        public const double EASE_S = 0.25;             // s a nudged body's drawn offset takes to ease out
        public const double TILT_MIN = 0.0785;         // rad: a slope flatter than this under a lying body: it lies level
        public const double PRONE_FIRE_CONE = 0.6;     // rad: lying, a shot goes once the body is within this of the aim

        /// <summary>fighter.gd PRONE_PADS: the lying body's pads in its own frame (x right, -z ahead, from the feet).</summary>
        internal static readonly V3[] PronePads = { new V3(0.25f, 0.30f, -0.37f), new V3(-0.02f, 0.30f, 0.44f), new V3(0.03f, 0.30f, 0.93f) };

        /// <summary>fighter.gd PRONE_TURNS: going prone, the turns off its facing it may lie at, the nearest first.</summary>
        internal static readonly double[] ProneTurns = { 0.0, Math.PI / 4.0, -Math.PI / 4.0, Math.PI / 2.0, -Math.PI / 2.0, Math.PI * 0.75, -Math.PI * 0.75, Math.PI };

        /// <summary>fighter.gd FORCE_REACH: a forced lie-down with no room within NUDGE_MAX falls this far out, the nearest first.</summary>
        internal static readonly double[] ForceReach = { 0.25, 0.5, 1.0, 1.5 };

        static readonly double[] TurnNone = { 0.0 };
        static readonly double[] TurnSteps = { 1.0, 0.5, 0.25 };

        /// <summary>How many times a body was taken out of the map after its move (fighter.gd room_fixes), all fighters.</summary>
        public static int RoomFixes;

        static readonly V3 NoPoint = new V3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);

        static bool IsNone(V3 v) => float.IsPositiveInfinity(v.x);

        // ------------------------------------------------------------------ the body's parts

        /// <summary>
        /// fighter.gd _parts(s, pos, yaw, tilt): stance s's solid body at feet `pos` (lying facing `yaw`, leaning by
        /// `tilt`), world space: the capsule's axis, then the prone pads (points), each [end, end, radius].
        /// </summary>
        internal static void Parts(Stance s, V3 pos, double yaw, V3 tilt, PartList output)
        {
            double r = FighterMotion.StanceRadius(s);
            output.Count = 0;
            output.Add(pos + V3.Up * (float)r, pos + V3.Up * (float)(FighterMotion.StanceHeight(s) - r), r);
            if (s == Stance.Prone)
            {
                GodotBasis b = ProneBasis(yaw, tilt);
                for (int i = 0; i < PronePads.Length; i++)
                {
                    V3 at = pos + b.Xform(PronePads[i]);
                    output.Add(at, at, PRONE_PAD_R);
                }
            }
        }

        /// <summary>fighter.gd prone_basis(): Basis(Vector3.UP, prone_yaw) * Basis.from_euler(_prone_tilt) (YXZ).</summary>
        internal static GodotBasis ProneBasis(double yaw, V3 tilt)
        {
            GodotBasis y = GodotBasis.FromYaw((float)yaw);
            float cx = MathF.Cos(tilt.x), sx = MathF.Sin(tilt.x);
            float cy = MathF.Cos(tilt.y), sy = MathF.Sin(tilt.y);
            float cz = MathF.Cos(tilt.z), sz = MathF.Sin(tilt.z);
            // Basis::from_euler, EULER_ORDER_YXZ: ymat * xmat * zmat
            var xmat = new GodotBasis(new V3(1f, 0f, 0f), new V3(0f, cx, -sx), new V3(0f, sx, cx));
            var ymat = new GodotBasis(new V3(cy, 0f, sy), new V3(0f, 1f, 0f), new V3(-sy, 0f, cy));
            var zmat = new GodotBasis(new V3(cz, -sz, 0f), new V3(sz, cz, 0f), new V3(0f, 0f, 1f));
            return Mul(y, Mul(Mul(ymat, xmat), zmat));
        }

        static GodotBasis Mul(in GodotBasis a, in GodotBasis b) => GodotBasis.Mul(a, b);

        /// <summary>
        /// fighter.gd _pose_pads(): the prone pads' places in the body's own space (each pad's position = rel *
        /// PRONE_PADS[i], rel = global_basis.orthonormalized().inverse() * prone_basis(): they hang off the body, whose
        /// basis is FighterMotion.BasisOf), on while it lies with bodies_on. How many there are (0 or 3), into `local`.
        /// </summary>
        internal static int PosePads(in FighterMotionState s, V3[] local)
        {
            if (s.Stance != Stance.Prone || !s.BodiesOn)
                return 0;
            GodotBasis rel = Mul(FighterMotion.BasisOf(s).Orthonormalized().Inverse(), ProneBasis(s.ProneYaw, V3.From(s.ProneTilt)));
            for (int i = 0; i < PronePads.Length; i++)
                local[i] = rel.Xform(PronePads[i]);
            return PronePads.Length;
        }

        /// <summary>
        /// fighter.gd _tilt_for(yaw, n): the lean (x, 0, z in the lying body's frame) that lays a body facing `yaw` on a
        /// floor of normal n; none on a floor flatter than TILT_MIN (or one too steep to lie on).
        /// </summary>
        public static GVec3 TiltFor(double yaw, GVec3 n) => TiltFor(yaw, V3.From(n)).ToG();

        internal static V3 TiltFor(double yaw, V3 n)
        {
            if (n.y >= Math.Cos(TILT_MIN) || n.y <= 0.1)
                return V3.Zero;
            V3 l = GodotBasis.FromYaw((float)-yaw).Xform(n.Normalized());
            return new V3((float)Math.Atan2(l.z, l.y), 0f, (float)Math.Asin(GMath.Clampf(-l.x, -1.0, 1.0)));
        }

        // ------------------------------------------------------------------ contacts between bodies

        /// <summary>fighter.gd closest_points(p1, q1, p2, q2): the closest points [on p1-q1, on p2-q2] of two segments (either may be a point).</summary>
        internal static void ClosestPoints(V3 p1, V3 q1, V3 p2, V3 q2, out V3 c1, out V3 c2)
        {
            V3 d1 = q1 - p1;
            V3 d2 = q2 - p2;
            V3 r = p1 - p2;
            double a = d1.Dot(d1);
            double e = d2.Dot(d2);
            double f = d2.Dot(r);
            double s = 0.0;
            double t = 0.0;
            if (a <= 1e-9 && e <= 1e-9)
            {
                c1 = p1;
                c2 = p2;
                return;
            }
            if (a <= 1e-9)
            {
                t = GMath.Clampf(f / e, 0.0, 1.0);
            }
            else
            {
                double c = d1.Dot(r);
                if (e <= 1e-9)
                {
                    s = GMath.Clampf(-c / a, 0.0, 1.0);
                }
                else
                {
                    double b = d1.Dot(d2);
                    double denom = a * e - b * b;
                    s = denom > 1e-9 ? GMath.Clampf((b * f - c * e) / denom, 0.0, 1.0) : 0.0;
                    t = (b * s + f) / e;
                    if (t < 0.0)
                    {
                        t = 0.0;
                        s = GMath.Clampf(-c / a, 0.0, 1.0);
                    }
                    else if (t > 1.0)
                    {
                        t = 1.0;
                        s = GMath.Clampf((b - c) / a, 0.0, 1.0);
                    }
                }
            }
            c1 = p1 + d1 * (float)s;
            c2 = p2 + d2 * (float)t;
        }

        /// <summary>
        /// fighter.gd _apart_from(f): away from f (its feet at `other`), flat, from a body with its feet at `me`; a fixed
        /// side per fighter (`salt`) when right on top of it.
        /// </summary>
        internal static V3 ApartFrom(V3 me, V3 other, int salt)
        {
            V3 v = me - other;
            v.y = 0f;
            if (v.Length() > 0.001)
                return v.Normalized();
            float angle = (float)(salt % 6283 * 0.001);
            return new V3(MathF.Cos(angle), 0f, -MathF.Sin(angle));   // Vector3.RIGHT.rotated(Vector3.UP, angle)
        }

        /// <summary>
        /// fighter.gd _contacts_in(mine, theirs, f, out): the overlaps of `mine` with `theirs` (fighter f's parts, as it
        /// is or ahead) appended to `output`: [the way out of it (unit), depth] each. `me` is the mover's feet now (the
        /// way out when right on top: _apart_from).
        /// </summary>
        internal static void ContactsIn(PartList mine, PartList theirs, BodyEntry f, V3 me, int salt, OverlapList output)
        {
            V3 fp = theirs.A[0];
            V3 at = mine.A[0];
            if (Flat(fp.x - at.x, fp.z - at.z) > NEAR || Math.Abs(fp.y - at.y) > 3.0)
                return;
            for (int j = 0; j < theirs.Count; j++)
            {
                for (int i = 0; i < mine.Count; i++)
                {
                    ClosestPoints(mine.A[i], mine.B[i], theirs.A[j], theirs.B[j], out V3 cp0, out V3 cp1);
                    V3 v = cp0 - cp1;
                    double dist = v.Length();
                    double depth = mine.R[i] + theirs.R[j] - dist;
                    if (depth > 0.0)
                        output.Add(dist > 0.0001 ? v / (float)dist : ApartFrom(me, f.Pos, salt), depth);
                }
            }
        }

        /// <summary>
        /// fighter.gd _deepest_in(mine, theirs, f): the deepest overlap of `mine` with `theirs` (fighter f's parts):
        /// its index in scratch.Found (cleared first), -1 if none.
        /// </summary>
        static int DeepestIn(PartList mine, PartList theirs, BodyEntry f, V3 me, int salt, OverlapList found)
        {
            found.Count = 0;
            ContactsIn(mine, theirs, f, me, salt, found);
            return found.Deepest();
        }

        /// <summary>fighter.gd parts() of a body in the roster: its parts as it is now.</summary>
        static void PartsOf(BodyEntry f, PartList output) => Parts(f.Stance, f.Pos, f.ProneYaw, f.Tilt, output);

        /// <summary>fighter.gd _other_bodies(): the fighters a body keeps clear of (alive, not itself).</summary>
        static bool IsOther(BodyEntry f, int selfId) => f != null && f.Used && f.Id != selfId && f.Alive;

        /// <summary>
        /// fighter.gd _near_bodies(pos): the other bodies near enough to `pos` to touch a body there, as they are or on
        /// their way ahead (ahead_motion), into scratch.Near; their count.
        /// </summary>
        static int NearBodies(BodyRoster roster, int selfId, V3 pos, BodyScratch k)
        {
            int n = 0;
            for (int id = 1; id < roster.Top; id++)
            {
                BodyEntry f = roster.Entries[id];
                if (!IsOther(f, selfId))
                    continue;
                bool near = IsNearFeet(f.Pos, pos);
                if (!near && f.HasAhead)
                    near = IsNearFeet(f.AheadPos, pos) || IsNearFeet(f.AheadPos + f.AheadVel * (float)f.AheadT, pos);
                if (!near)
                    continue;
                if (n == k.Near.Length)
                    Array.Resize(ref k.Near, n * 2);
                k.Near[n++] = f;
            }
            return n;
        }

        static bool IsNearFeet(V3 fp, V3 pos) => Flat(fp.x - pos.x, fp.z - pos.z) <= NEAR + 0.2 && Math.Abs(fp.y - pos.y) <= 3.0;

        static double Flat(float x, float z) => MathF.Sqrt(x * x + z * z);   // Vector2(x, z).length()

        /// <summary>
        /// fighter.gd _ahead_of(motion, f, me): where fighter f's phone has it now as this body (its feet at `me`, in
        /// stance `mine`) takes it: its newest state carried on, as far as where it would touch this body on the way.
        /// </summary>
        static V3 AheadOf(BodyEntry f, V3 me, Stance mine)
        {
            V3 p0 = f.AheadPos;
            V3 vel = f.AheadVel;
            double t = f.AheadT;
            double dx = p0.x - me.x, dz = p0.z - me.z;    // Vector2(p0.x - me.x, p0.z - me.z)
            float d2x = (float)dx, d2z = (float)dz;
            double reach = FighterMotion.StanceRadius(mine) + FighterMotion.StanceRadius(f.Stance);
            double a = vel.x * vel.x + vel.z * vel.z;
            double b = 2.0 * (d2x * vel.x + d2z * vel.z);
            double c = d2x * d2x + d2z * d2z - reach * reach;
            if (c <= 0.0)
            {
                t = 0.0;                                   // its newest state touches this body already
            }
            else if (a > 0.000001 && b < 0.0)
            {
                double disc = b * b - 4.0 * a * c;
                if (disc >= 0.0)
                    t = GMath.Clampf((-b - Math.Sqrt(disc)) / (2.0 * a), 0.0, t);
            }
            return p0 + vel * (float)t;
        }

        /// <summary>
        /// fighter.gd _standoff_with(f, motion, from, now): where this body (its feet at `from`) meets fighter f in a
        /// standoff (f's feet; NoPoint: none). One starts when f, whose body on its way held this one back while coming
        /// at it (_held_ahead), is seen at rest (its newest state) short of it: halfway across the gap left. It is over
        /// once f is there, goes another way, or the newest state's age and STANDOFF_WAIT_S have gone by.
        /// </summary>
        static V3 StandoffWith(BodyEntry me, BodyEntry f, V3 from, double now, Stance mine)
        {
            int id = f.Id;
            if (!f.HasAhead)
            {
                me.Standoffs.Remove(id);
                return NoPoint;
            }
            V3 newest = f.AheadPos;
            V3 vel = f.AheadVel;
            double until = now + f.AheadT + STANDOFF_WAIT_S;
            bool moving = vel.Length() > STANDOFF_REST;
            double reach = FighterMotion.StanceRadius(mine) + FighterMotion.StanceRadius(f.Stance);
            var toMe = new V3(from.x - newest.x, 0f, from.z - newest.z);
            if (me.Standoffs.TryGetValue(id, out Standoff so))
            {
                if (moving && vel.Dot(so.U) > STANDOFF_REST)
                {
                    so.Until = Math.Max(so.Until, until);  // it still comes on
                    me.Standoffs[id] = so;
                }
                else if (moving || now > so.Until || toMe.Length() <= reach + 0.05)
                {
                    me.Standoffs.Remove(id);
                    return NoPoint;
                }
                return so.Meet;
            }
            if (moving || !me.HeldAhead.TryGetValue(id, out double held) || now - held > STANDOFF_HELD_S)
                return NoPoint;
            me.HeldAhead.Remove(id);
            double gap = toMe.Length() - reach;
            if (gap <= STANDOFF_MIN)
                return NoPoint;
            V3 u = toMe / toMe.Length();
            V3 meet = newest + u * (float)(gap * 0.5);
            me.Standoffs[id] = new Standoff { Meet = meet, Until = until, U = u };
            return meet;
        }

        /// <summary>fighter.gd _keep_side(h, keep): direction h with no part toward the far side of a touch whose way out was `keep`.</summary>
        static V3 KeepSide(V3 h, V3 keep)
        {
            float k = h.Dot(keep);
            if (k >= 0f)
                return h;
            V3 v = h - keep * k;
            return v.Length() > 0.1 ? v.Normalized() : keep;
        }

        // ------------------------------------------------------------------ the map and the walls

        /// <summary>
        /// fighter.gd _overlaps(s, pos, yaw, tilt, pads_only, fighters): the overlaps of stance s's body at feet `pos`
        /// (lying facing `yaw`, leaning by `tilt`; padsOnly: the prone pads alone) with the map and the walls (the
        /// engine's contacts: collide_shape of each part, margin 0, 16 pairs) and, with `fighters`, the other fighters
        /// as they are now: [the way out of it (unit), depth] each, into `output` (cleared first).
        /// </summary>
        internal static void Overlaps(MotionWorld world, in FighterMotionState self, Stance s, V3 pos, double yaw, V3 tilt,
            bool padsOnly, bool fighters, OverlapList output)
        {
            BodyScratch k = world.Scratch;
            PartList mine = k.Probe;
            output.Count = 0;
            Parts(s, pos, yaw, tilt, mine);
            int first = padsOnly ? 1 : 0;
            if (mine.Count <= first)
                return;
            for (int i = first; i < mine.Count; i++)
            {
                V3 a = mine.A[i], b = mine.B[i];
                bool pad = a.Same(b) && i > 0;     // (_probe_shape(s if a != b else -1): a pad's round capsule)
                float radius = (float)(pad ? PRONE_PAD_R : FighterMotion.StanceRadius(s));
                float height = (float)(pad ? PRONE_PAD_R * 2.0 : FighterMotion.StanceHeight(s));
                int n = world.CollideCapsule((a + b) * 0.5f, radius, height, MotionWorld.RoomMask, out PairSink pts);
                for (int j = 0; j < n; j++)
                {
                    V3 onMe = pts.A[j], onIt = pts.B[j];
                    float d = (onIt - onMe).Length();
                    if (d > 0.00001f)
                        output.Add((onIt - onMe) / d, d);
                }
            }
            if (!fighters)
                return;
            BodyRoster roster = world.Bodies;
            BodyEntry me = roster.Entry(self.BodyId);
            int salt = me != null ? me.Salt : 7;
            V3 now = V3.From(self.Position);
            if (padsOnly)
            {
                // _contacts_with(mine.slice(1), f): the pads alone (their first is the "capsule" _contacts_in measures from)
                PartList padsList = k.Pads;
                padsList.Count = 0;
                for (int i = 1; i < mine.Count; i++)
                    padsList.Add(mine.A[i], mine.B[i], mine.R[i]);
                mine = padsList;
            }
            for (int id = 1; id < roster.Top; id++)
            {
                BodyEntry f = roster.Entries[id];
                if (!IsOther(f, self.BodyId))
                    continue;
                PartsOf(f, k.Theirs);
                ContactsIn(mine, k.Theirs, f, now, salt, output);
            }
        }

        /// <summary>
        /// fighter.gd room_depth(s, pos, yaw, tilt, pads_only): the deepest overlap (m) stance s's body would have at feet
        /// `pos` with the map, the walls and the other fighters.
        /// </summary>
        internal static double RoomDepth(MotionWorld world, in FighterMotionState self, Stance s, V3 pos, double yaw, V3 tilt, bool padsOnly = false)
        {
            OverlapList found = world.Scratch.Room;
            Overlaps(world, self, s, pos, yaw, tilt, padsOnly, true, found);
            return found.DeepestDepth();
        }

        /// <summary>fighter.gd _map_depth(pos): the deepest overlap (m) of this body with its feet at `pos` with the map and the walls alone.</summary>
        static double MapDepth(MotionWorld world, in FighterMotionState s, V3 pos)
        {
            OverlapList found = world.Scratch.Room;
            Overlaps(world, s, s.Stance, pos, s.ProneYaw, V3.From(s.ProneTilt), false, false, found);
            return found.DeepestDepth();
        }

        /// <summary>
        /// fighter.gd _way_clear(from, to, s): nothing of the map or a wall between the feet at `from` and at `to`, low,
        /// in the middle and high on the smaller of the two bodies (the one now, of stance `now`, and stance s's).
        /// </summary>
        internal static bool WayClear(MotionWorld world, V3 from, V3 to, Stance now, Stance s)
        {
            double top = Math.Min((float)FighterMotion.StanceHeight(now), FighterMotion.StanceHeight(s));
            double y0 = Math.Min(0.3, top * 0.5), y1 = top * 0.5, y2 = Math.Max(top - 0.2, top * 0.5);
            return !WayHit(world, from, to, y0) && !WayHit(world, from, to, y1) && !WayHit(world, from, to, y2);
        }

        static bool WayHit(MotionWorld world, V3 from, V3 to, double y) =>
            world.RayHits(from + V3.Up * (float)y, to + V3.Up * (float)y, MotionWorld.RoomMask, true);

        /// <summary>
        /// fighter.gd _apart_move(by): one of _keep_apart's own moves, swept against the map and the walls alone
        /// (move_and_collide with MASK_ROOM): the fighters are its business, worked out where they are now.
        /// </summary>
        static void ApartMove(ref FighterMotionState s, MotionWorld world, V3 by)
        {
            V3 at = world.Body.ScriptMoveAndCollide(s, by);
            s.Position = at.ToG();
        }

        // ------------------------------------------------------------------ after the tick's move

        /// <summary>
        /// fighter.gd _keep_apart(from): after the tick's move, never inside another fighter. What the move made of an
        /// overlap with one (the depth beyond the one it had where it started, with the other where it is now) is taken
        /// back at once: against the other's side flat (a body is a wall: nobody climbs it), on top of it or under it
        /// along the way out; where a third body or the map blocks that, back along its own move as far as that frees
        /// it (the velocity along it goes; stopped short by the map: _put_back). The other phone's fighter is kept out
        /// of also where its phone has it now (_ahead_of), which only holds a move back; held back so, they meet
        /// halfway (_standoff_with). What was there before eases out at half its depth a tick, at most SOFT_PUSH, to
        /// the side, never toward the far side of the first touch (_touch_side). The velocity into the other goes.
        /// </summary>
        internal static void KeepApart(ref FighterMotionState s, MotionWorld world, V3 from)
        {
            BodyRoster roster = world.Bodies;
            BodyEntry me = roster.Entry(s.BodyId);
            if (me == null)
                return;
            BodyScratch k = world.Scratch;
            int nearCount = NearBodies(roster, s.BodyId, from, k);
            if (nearCount == 0)
            {
                me.TouchSide.Clear();
                me.HeldAhead.Clear();
                me.Standoffs.Clear();
                return;
            }
            // what it keeps out of: [fighter, its parts, ahead (where its phone has it, or where they meet in a
            // standoff: holds back, no push), coming (its body on its way, coming at this one: a hold by it starts a
            // standoff)]
            double now = roster.Now;
            k.Ids.Clear();
            int solids = 0;
            for (int i = 0; i < nearCount; i++)
            {
                BodyEntry f = k.Near[i];
                k.Ids.Add(f.Id);
                Solid e = k.SolidAt(solids++);
                e.F = f;
                e.Ahead = false;
                e.Coming = false;
                PartsOf(f, e.Parts);
                V3 meet = StandoffWith(me, f, from, now, s.Stance);
                if (!IsNone(meet))
                {
                    e = k.SolidAt(solids++);
                    e.F = f;
                    e.Ahead = true;
                    e.Coming = false;
                    Parts(f.Stance, meet, f.ProneYaw, f.Tilt, e.Parts);
                }
                if (f.HasAhead)
                {
                    V3 aheadAt = AheadOf(f, from, s.Stance);
                    if ((aheadAt - f.Pos).Length() > 0.01f)
                    {
                        V3 p0 = f.AheadPos;
                        var toMe = new V3(from.x - p0.x, 0f, from.z - p0.z);
                        e = k.SolidAt(solids++);
                        e.F = f;
                        e.Ahead = true;
                        e.Coming = f.AheadVel.Dot(toMe.Normalized()) > STANDOFF_REST;
                        Parts(f.Stance, aheadAt, f.ProneYaw, f.Tilt, e.Parts);
                    }
                }
            }
            DropStale(me, k);
            V3 tilt = V3.From(s.ProneTilt);
            Parts(s.Stance, from, s.ProneYaw, tilt, k.Start);
            for (int i = 0; i < solids; i++)
            {
                Solid e = k.Solids[i];
                int c = DeepestIn(k.Start, e.Parts, e.F, V3.From(s.Position), me.Salt, k.Found);
                k.Was[i] = c >= 0 ? k.Found.Depth[c] : 0.0;
                k.Through[i] = false;
            }
            double wallY = Math.Cos(GodotBody.FloorMaxAngle);
            Dictionary<int, V3> sides = me.SidesNext;
            sides.Clear();
            bool touched = false;
            V3 velocity = V3.From(s.Velocity);
            for (int pass = 0; pass < 2; pass++)
            {
                V3 pos = V3.From(s.Position);
                Parts(s.Stance, pos, s.ProneYaw, tilt, k.Mine);
                V3 push = V3.Zero;
                for (int i = 0; i < solids; i++)
                {
                    Solid e = k.Solids[i];
                    BodyEntry f = e.F;
                    int c = DeepestIn(k.Mine, e.Parts, f, pos, me.Salt, k.Found);
                    if (c < 0)
                        continue;
                    V3 o = k.Found.Out[c];
                    double depth = k.Found.Depth[c] - o.Dot(push);
                    if (depth <= 0.0005)
                        continue;
                    touched = true;
                    var flat = new V3(o.x, 0f, o.z);
                    double side = flat.Length();
                    // (one it was in deeper than the middle of: the push took it out through that middle, none of the
                    // depth is its own move's)
                    double made = k.Through[i] ? 0.0 : GMath.Clampf(depth - k.Was[i], 0.0, depth);
                    if (made > 0.0005 && e.Coming)
                        me.HeldAhead[f.Id] = now;
                    double soft = pass == 0 && !e.Ahead ? Math.Min((depth - made) * 0.5, SOFT_PUSH) : 0.0;
                    int id = f.Id * (e.Ahead ? -1 : 1);
                    if (!sides.TryGetValue(id, out V3 keep) && !me.TouchSide.TryGetValue(id, out keep))
                        keep = V3.Zero;
                    if (keep.Same(V3.Zero))
                        keep = side >= 0.3 ? flat / (float)side : ApartFrom(pos, f.Pos, me.Salt);
                    sides[id] = keep;
                    if (side >= 0.3 && flat.Dot(keep) < 0f)
                    {
                        // the other came in deeper than this one's middle: out toward the side of the first touch,
                        // softly, and this tick's move toward the far side taken back (what the push so far leaves of
                        // it: the other's two solids hold back one move once)
                        k.Through[i] = true;
                        double went = -(pos + push - from).Dot(keep);
                        push += keep * (float)(Math.Max(went, 0.0) + soft);
                        double back = -velocity.Dot(keep);
                        if (back > 0.0)
                            velocity += keep * (float)back;
                        continue;
                    }
                    if (Math.Abs(o.y) < wallY)
                    {
                        V3 h = flat / (float)side;
                        push += h * (float)(made / side) + KeepSide(h, keep) * (float)soft;
                        double into = -velocity.Dot(h);
                        if (into > 0.0)
                            velocity += h * (float)into;
                    }
                    else
                    {
                        push += o * (float)made;
                        push += KeepSide(side >= 0.3 ? flat / (float)side : ApartFrom(pos, f.Pos, me.Salt), keep) * (float)soft;
                        double into = -velocity.Dot(o);
                        if (into > 0.0)
                            velocity += o * (float)into;
                    }
                }
                if (push.y < 0f && s.OnFloor)
                    push.y = 0f;                           // (the floor holds it: the push to the side stays)
                if (push.Length() < 0.0001f)
                    break;
                ApartMove(ref s, world, push);
            }
            me.SidesNext = me.TouchSide;                   // _touch_side = sides
            me.TouchSide = sides;
            if (touched)
            {
                // Squeezed: back the way it came, as far as that frees it (where it started it was free of this move's
                // overlaps).
                if (MadeAt(world, s, V3.From(s.Position), solids, me) > FIT_SLOP)
                {
                    V3 way = V3.From(s.Position) - from;
                    double lo = 0.0;
                    double hi = 1.0;
                    for (int i = 0; i < 10; i++)
                    {
                        double t = (lo + hi) * 0.5;
                        if (MadeAt(world, s, from + way * (float)t, solids, me) > FIT_SLOP)
                            hi = t;
                        else
                            lo = t;
                    }
                    V3 to = from + way * (float)lo;
                    ApartMove(ref s, world, to - V3.From(s.Position));
                    if ((V3.From(s.Position) - to).Length() > 0.001f)
                        PutBack(ref s, world, from, way, lo, solids, me);
                    if (way.Length() > 0.000001f)
                    {
                        V3 u = way.Normalized();
                        double along = velocity.Dot(u);
                        if (along > 0.0)
                            velocity -= u * (float)along;
                    }
                }
            }
            s.Velocity = velocity.ToG();
        }

        // _held_ahead and _standoff keep only the bodies near now
        static void DropStale(BodyEntry me, BodyScratch k)
        {
            int n = 0;
            foreach (int id in me.HeldAhead.Keys)
            {
                if (!k.Ids.Contains(id))
                    n = AddStale(k, n, id);
            }
            for (int i = 0; i < n; i++)
                me.HeldAhead.Remove(k.Stale[i]);
            n = 0;
            foreach (int id in me.Standoffs.Keys)
            {
                if (!k.Ids.Contains(id))
                    n = AddStale(k, n, id);
            }
            for (int i = 0; i < n; i++)
                me.Standoffs.Remove(k.Stale[i]);
        }

        static int AddStale(BodyScratch k, int n, int id)
        {
            if (n == k.Stale.Length)
                Array.Resize(ref k.Stale, n * 2);
            k.Stale[n] = id;
            return n + 1;
        }

        /// <summary>
        /// fighter.gd _made_at(pos, solids, was, through): the deepest overlap of this body with its feet at `pos` with
        /// any of _keep_apart's solids beyond what it had where its move began; one it is in deeper than the middle of
        /// (through) is left to the soft push out.
        /// </summary>
        static double MadeAt(MotionWorld world, in FighterMotionState s, V3 pos, int solids, BodyEntry me)
        {
            BodyScratch k = world.Scratch;
            Parts(s.Stance, pos, s.ProneYaw, V3.From(s.ProneTilt), k.Probe);
            double worst = 0.0;
            for (int i = 0; i < solids; i++)
            {
                if (k.Through[i])
                    continue;
                Solid e = k.Solids[i];
                int c = DeepestIn(k.Probe, e.Parts, e.F, V3.From(s.Position), me.Salt, k.Found);
                if (c >= 0)
                    worst = Math.Max(worst, k.Found.Depth[c] - k.Was[i]);
            }
            return worst;
        }

        /// <summary>
        /// fighter.gd _put_back(from, way, lo, solids, was, through): the way back (to `lo` of the move `way` from
        /// `from`) stopped short by the map. The body is put there, else nearer where it started (3/4, 1/2 and 1/4 of
        /// that, then the start): the first spot where it fits the map no worse than where it is (or within FIT_SLOP),
        /// the move's overlaps are gone and nothing of the map is in between. None: it stays.
        /// </summary>
        static void PutBack(ref FighterMotionState s, MotionWorld world, V3 from, V3 way, double lo, int solids, BodyEntry me)
        {
            V3 here = V3.From(s.Position);
            double hereDepth = MapDepth(world, s, here);
            for (int i = 0; i < 5; i++)
            {
                V3 at = from + way * (float)(lo * (1.0 - i * 0.25));
                if (MapDepth(world, s, at) <= Math.Max(FIT_SLOP, hereDepth) && MadeAt(world, s, at, solids, me) <= FIT_SLOP
                    && WayClear(world, here, at, s.Stance, s.Stance))
                {
                    s.Position = at.ToG();
                    return;
                }
            }
        }

        /// <summary>
        /// fighter.gd _keep_out_of_room(): after the tick's move, out of anything of the map or a wall the body is in.
        /// Each overlap deeper than FIT_SLOP is taken out along its own way out (as the engine's recovery, all of it at
        /// once), and the velocity into it goes; RoomFixes counts them. Never across a wall (_way_clear) and only
        /// further out, else it stays.
        /// </summary>
        internal static void KeepOutOfRoom(ref FighterMotionState s, MotionWorld world)
        {
            OverlapList found = world.Scratch.Room;
            V3 pos = V3.From(s.Position);
            V3 tilt = V3.From(s.ProneTilt);
            V3 push = V3.Zero;
            double before = 0.0;
            for (int i = 0; i < 3; i++)
            {
                V3 step = V3.Zero;
                Overlaps(world, s, s.Stance, pos + push, s.ProneYaw, tilt, false, false, found);
                for (int c = 0; c < found.Count; c++)
                {
                    V3 o = found.Out[c];
                    if (i == 0)
                        before = Math.Max(before, found.Depth[c]);
                    double depth = found.Depth[c] - o.Dot(step);
                    if (depth > FIT_SLOP)
                        step += o * (float)depth;
                }
                if (step.Length() < 0.0005f)
                    break;
                push += step;
            }
            if (push.Same(V3.Zero))
                return;
            if ((push.x != 0f || push.z != 0f) && !WayClear(world, pos, pos + new V3(push.x, 0f, push.z), s.Stance, s.Stance))
                return;
            Overlaps(world, s, s.Stance, pos + push, s.ProneYaw, tilt, false, false, found);
            double after = found.DeepestDepth();
            if (after > before - 0.0005)
                return;
            RoomFixes++;
            s.Position = (pos + push).ToG();
            V3 n = push.Normalized();
            V3 velocity = V3.From(s.Velocity);
            double into = -velocity.Dot(n);
            if (into > 0.0)
            {
                velocity += n * (float)into;
                s.Velocity = velocity.ToG();
            }
        }

        // ------------------------------------------------------------------ room for a stance

        /// <summary>fighter.gd _lie_facing(): the yaw a body lying down now lies facing (the way it is drawn facing; prone: the way it lies).</summary>
        public static double LieFacing(in FighterMotionState s) =>
            s.Stance == Stance.Prone ? s.ProneYaw : GMath.Wrapf(DrawnYaw(s), -Math.PI, Math.PI);

        /// <summary>fighter.gd drawn_yaw(): the aim's plus body_turn.</summary>
        public static double DrawnYaw(in FighterMotionState s) => s.AimYaw + s.BodyTurn;

        /// <summary>
        /// fighter.gd stance_plan(s, most): where and how the body can take stance `stance` now: its feet (at most
        /// `most` from where they are, nothing of the map in between), the way it lies and its lean (prone); false when
        /// there is no room for it anywhere so near. The other phone's fighter (placed by the net) takes any stance where it is.
        /// </summary>
        public static bool StancePlan(MotionWorld world, in FighterMotionState s, Stance stance, out GVec3 at, out double yaw,
            out GVec3 tilt, double most = NUDGE_MAX)
        {
            double face = LieFacing(s);
            V3 pos = V3.From(s.Position);
            V3 floorN = V3.From(s.FloorN);
            BodyEntry me = world.Bodies.Entry(s.BodyId);
            if (me != null && me.PlacedByNet)
            {
                at = pos.ToG();
                yaw = face;
                tilt = (stance == Stance.Prone ? TiltFor(face, floorN) : V3.Zero).ToG();
                return true;
            }
            double[] turns = stance == Stance.Prone ? ProneTurns : TurnNone;
            for (int i = 0; i < turns.Length; i++)
            {
                double y = GMath.Wrapf(face + turns[i], -Math.PI, Math.PI);
                V3 lean = stance == Stance.Prone ? TiltFor(y, floorN) : V3.Zero;
                // a lean first, then lying level
                for (int k = lean.Same(V3.Zero) ? 1 : 0; k < 2; k++)
                {
                    V3 tl = k == 0 ? lean : V3.Zero;
                    V3 room = FindRoom(world, s, stance, pos, y, tl, most);
                    if (!IsNone(room))
                    {
                        at = room.ToG();
                        yaw = y;
                        tilt = tl.ToG();
                        return true;
                    }
                }
            }
            at = default;
            yaw = 0.0;
            tilt = default;
            return false;
        }

        /// <summary>
        /// fighter.gd _find_room(s, pos, yaw, tilt, most): the feet nearest `pos` (at most `most` away, nothing of the
        /// map in between) where stance s's body fits, NoPoint if none: from `pos` it is moved out of what it overlaps,
        /// sideways (as the engine's recovery does, all of each overlap at once; from above or below there is no way out
        /// to the side).
        /// </summary>
        static V3 FindRoom(MotionWorld world, in FighterMotionState self, Stance s, V3 pos, double yaw, V3 tilt, double most)
        {
            OverlapList found = world.Scratch.Room;
            V3 at = pos;
            for (int i = 0; i < 6; i++)
            {
                V3 push = V3.Zero;
                double deepest = 0.0;
                Overlaps(world, self, s, at, yaw, tilt, false, true, found);
                for (int c = 0; c < found.Count; c++)
                {
                    V3 o = found.Out[c];
                    deepest = Math.Max(deepest, found.Depth[c]);
                    double depth = found.Depth[c] - o.Dot(push);
                    if (depth <= FIT_SLOP * 0.5)
                        continue;
                    var side = new V3(o.x, 0f, o.z);
                    double len = side.Length();
                    if (len < 0.25)
                        continue;
                    push += side / (float)len * (float)((depth + FIT_SLOP * 0.5) / len);
                }
                if (deepest <= FIT_SLOP)
                    return at.Same(pos) || WayClear(world, pos, at, self.Stance, s) ? at : NoPoint;
                if (push.Length() < 0.0005f)
                    return NoPoint;
                at += push;
                if (Flat(at.x - pos.x, at.z - pos.z) > most)
                    return NoPoint;
            }
            return NoPoint;
        }

        // ------------------------------------------------------------------ the lying body

        /// <summary>
        /// fighter.gd _turn_prone(delta): prone, the lying body turns toward its goal (s.ProneGoalYaw: player.gd
        /// _prone_goal_yaw; NaN: the aim, a bot's) at PRONE_TURN_RATE, as far as its pads fit (never into a wall or a
        /// fighter: then it stays turned as it is).
        /// </summary>
        internal static void TurnProne(ref FighterMotionState s, MotionWorld world, double delta)
        {
            double goal = double.IsNaN(s.ProneGoalYaw) ? s.AimYaw : s.ProneGoalYaw;
            double diff = GMath.Wrapf(goal - s.ProneYaw, -Math.PI, Math.PI);
            if (Math.Abs(diff) < 0.001)
                return;
            double now = -1.0;                         // (its pads' depth as it lies: looked up only when a turn is in something)
            double step = GMath.Clampf(diff, -PRONE_TURN_RATE * delta, PRONE_TURN_RATE * delta);
            V3 pos = V3.From(s.Position), tilt = V3.From(s.ProneTilt);
            for (int i = 0; i < TurnSteps.Length; i++)
            {
                double yaw = GMath.Wrapf(s.ProneYaw + step * TurnSteps[i], -Math.PI, Math.PI);
                double d = RoomDepth(world, s, Stance.Prone, pos, yaw, tilt, true);
                if (d > FIT_SLOP && now < 0.0)
                    now = RoomDepth(world, s, Stance.Prone, pos, s.ProneYaw, tilt, true);
                if (d <= Math.Max(FIT_SLOP, now))
                {
                    s.ProneYaw = yaw;
                    return;
                }
            }
        }

        /// <summary>
        /// fighter.gd _update_lean(delta): the floor under it (smoothed), and prone the lean that lays the body on it, as
        /// far as its pads fit. The lean only with BodiesOn: without the body rules the step is the match server's
        /// motion.js stepMove, which leaves the lying body as it lies (FighterMotion.Step: no pad is on, nothing reads
        /// the lean, so its room queries are not made); the floor is smoothed either way.
        /// </summary>
        internal static void UpdateLean(ref FighterMotionState s, MotionWorld world, double delta)
        {
            V3 n = s.OnFloor ? V3.From(s.FloorNormal) : V3.Up;
            V3 floorN = V3.From(s.FloorN);
            float w = (float)(1.0 - Math.Exp(-12.0 * delta));
            floorN = new V3(floorN.x + (n.x - floorN.x) * w, floorN.y + (n.y - floorN.y) * w, floorN.z + (n.z - floorN.z) * w).Normalized();
            s.FloorN = floorN.ToG();
            if (s.Stance != Stance.Prone || !s.BodiesOn)
                return;
            V3 want = TiltFor(s.ProneYaw, floorN);
            V3 tilt = V3.From(s.ProneTilt);
            if ((want - tilt).Length() < 0.002f)
                return;
            V3 next = MoveToward(tilt, want, (float)(2.0 * delta));
            V3 pos = V3.From(s.Position);
            double d = RoomDepth(world, s, Stance.Prone, pos, s.ProneYaw, next, true);
            if (d <= FIT_SLOP || d <= RoomDepth(world, s, Stance.Prone, pos, s.ProneYaw, tilt, true))
            {
                s.ProneTilt = next.ToG();
                world.Bodies.PosePads(s);
            }
        }

        // Vector3::move_toward
        static V3 MoveToward(V3 from, V3 to, float delta)
        {
            V3 vd = to - from;
            float len = vd.Length();
            return len <= delta || len < (float)GodotMath.CMP_EPSILON ? to : from + vd / len * delta;
        }

        /// <summary>
        /// fighter.gd prone_faces_aim(): whether it may shoot along its aim: lying, only once the lying body is within
        /// PRONE_FIRE_CONE of it.
        /// </summary>
        public static bool ProneFacesAim(in FighterMotionState s) =>
            s.Stance != Stance.Prone || Math.Abs(GMath.Wrapf(s.ProneYaw - s.AimYaw, -Math.PI, Math.PI)) <= PRONE_FIRE_CONE;

        /// <summary>
        /// fighter.gd _draw_offsets(delta)'s ease: the offset a nudge for room left (EaseOff) eases out over EASE_S
        /// (smoothstep). The drawn body is at the feet plus EaseOff.
        /// </summary>
        public static void DrawOffsets(ref FighterMotionState s, double delta)
        {
            if (s.EaseT >= 1.0)
                return;
            s.EaseT = Math.Min(s.EaseT + delta / EASE_S, 1.0);
            double t = s.EaseT;
            double smooth = t * t * (3.0 - 2.0 * t);   // smoothstep(0, 1, t)
            V3 from = V3.From(s.EaseFrom);
            s.EaseOff = (from * (float)(1.0 - smooth)).ToG();
        }

        // ------------------------------------------------------------------ the bodies others ask about

        /// <summary>
        /// bot.gd _team_errand's stop to revive (Godot b5f1a20c): a bot with its feet at `me` stands still to revive a
        /// mate knocked down at `down` (feet, Godot space) once it is near enough on the floor (the lying legs hold it off
        /// up to 1.62 m away there, 1.57 m on the flat, and farther in 3-D on a slope or stairs: within REVIVE_RANGE -
        /// 0.3) and within the revive's range (3-D, REVIVE_RANGE).
        /// </summary>
        public static bool NearEnoughToRevive(GVec3 me, GVec3 down)
        {
            float dx = down.x - me.x, dz = down.z - me.z;
            double flat = MathF.Sqrt(dx * dx + dz * dz);          // Vector2(...).length()
            double full = me.DistanceTo(down);
            return flat <= Combat.FighterRules.REVIVE_RANGE - 0.3 && full <= Combat.FighterRules.REVIVE_RANGE;
        }

        /// <summary>
        /// fighter.gd shield_spot's least (Godot 96693997): the nearest a wall put down from body `s` along `fwd` (flat,
        /// unit) may stand: 0.9 m, and past the thrower's own pads (lying, the aim may point back over its legs: the lying
        /// body turns slower than the aim; its capsule is at its feet, nearer than any spot). ShieldWallBoxes.PartAlong.
        /// </summary>
        public static double WallLeast(MotionWorld world, in FighterMotionState s, GVec3 fwd)
        {
            V3 f = V3.From(fwd);
            var right = new V3(-f.z, 0f, f.x);
            V3 at = V3.From(s.Position);
            PartList own = world.Scratch.Probe;
            Parts(s.Stance, at, s.ProneYaw, V3.From(s.ProneTilt), own);
            double least = 0.9;
            for (int k = 1; k < own.Count; k++)
            {
                if (ShieldWallBoxes.PartAlong(own.A[k], own.B[k], own.R[k], at, f, right, out double along, out double reach))
                    least = Math.Max(least, along + reach);
            }
            return least;
        }

        /// <summary>
        /// fighter.gd shield_spot's fighters (Godot 214088be: a quick wall is never put inside a fighter): a wall put down
        /// from body `s` `dist` m out along `fwd` (flat, unit; `least`: WallLeast, after the map's trace) comes nearer, in
        /// front of any fighter in the way (any team: alive, not itself; a part above the wall's top or under the feet is
        /// none); false when one is so close in front that no wall fits past `least`: then there is no wall.
        /// </summary>
        public static bool WallClearOfBodies(MotionWorld world, in FighterMotionState s, GVec3 fwd, double least, ref double dist)
        {
            V3 f = V3.From(fwd);
            var right = new V3(-f.z, 0f, f.x);
            V3 at = V3.From(s.Position);
            BodyRoster roster = world.Bodies;
            PartList theirs = world.Scratch.Theirs;
            for (int id = 1; id < roster.Top; id++)
            {
                BodyEntry e = roster.Entries[id];
                if (!IsOther(e, s.BodyId))
                    continue;
                PartsOf(e, theirs);
                for (int i = 0; i < theirs.Count; i++)
                {
                    V3 a = theirs.A[i], b = theirs.B[i];
                    double r = theirs.R[i];
                    if (Math.Min(a.y, b.y) - r > at.y + (double)ShieldWallBoxes.SIZE.y || Math.Max(a.y, b.y) + r < at.y)
                        continue;
                    if (!ShieldWallBoxes.PartAlong(a, b, r, at, f, right, out double along, out double reach))
                        continue;
                    if (along - reach > dist || along + reach < least)
                        continue;
                    if (along - reach < least)
                        return false;
                    dist = along - reach;
                }
            }
            return true;
        }

        /// <summary>
        /// bot.gd _blocked's fighters (Godot 214088be: its ray's mask has LAYER_BODY and LAYER_PUPPET, its own body left
        /// out: bots walk round other fighters, team mates too): whether the segment from `from` to `to` (Godot space)
        /// meets another fighter's body as it is now (its capsule; lying, its pads too). No fighter has a collider here:
        /// their bodies are the world's roster. The ray meets the bodies on the fighters' layer (intersect_ray), not the
        /// script's living ones (_other_bodies): one that died this physics frame is met to the frame's end (die()'s
        /// set_deferred("collision_layer", 0): BodyRoster.OnBodyLayer), then never.
        /// </summary>
        public static bool SegmentMeetsBodies(MotionWorld world, int selfId, GVec3 from, GVec3 to)
        {
            V3 p = V3.From(from), q = V3.From(to);
            BodyRoster roster = world.Bodies;
            PartList theirs = world.Scratch.Theirs;
            for (int id = 1; id < roster.Top; id++)
            {
                BodyEntry e = roster.Entries[id];
                if (e == null || !e.Used || e.Id == selfId || !roster.OnBodyLayer(e))
                    continue;
                PartsOf(e, theirs);
                for (int i = 0; i < theirs.Count; i++)
                {
                    ClosestPoints(p, q, theirs.A[i], theirs.B[i], out V3 onRay, out V3 onPart);
                    if ((onRay - onPart).Length() <= theirs.R[i])
                        return true;
                }
            }
            return false;
        }
    }
}
