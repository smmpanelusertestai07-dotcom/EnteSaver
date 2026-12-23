// shield_wall.gd's blocking volume as the movement's data (unity/arena STEP 2a): the frozen-foam wall's three box shapes
// (_ready) where a wall put down stands them (Node3D.look_at, then set_scale's turn of the basis into Euler angles and
// back, and each shape's global transform, as Godot Engine 4.7.2 works them out in single precision: Basis::looking_at,
// orthonormalized, get_euler YXZ, from_euler, Transform3D's product). Godot Engine: Copyright (c) 2014-present Godot
// Engine contributors; Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. MIT licence (Licences.txt).
// Engine-free (no UnityEngine): the match server and the online lanes stand a wall where the phone does. Godot space
// throughout (right-handed, -Z forward, metres, radians).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>
    /// A shield wall's (shield_wall.gd) three box shapes along its curve, on LAYER_SHIELD, which a fighter's body
    /// collides with (fighter.gd's collision mask) and which keep the shots on the visible faces. Add puts them into a
    /// MotionWorld, so FighterMotion meets the wall as Godot's CharacterBody3D does; MotionWorld.RemoveBox takes them
    /// out again when the wall breaks or melts away. Bit for bit the boxes of Goldens/Arena/shield_wall.json, made by
    /// Godot from the wall a fighter puts down.
    /// </summary>
    public static class ShieldWallBoxes
    {
        /// <summary>SIZE: arc length, height, depth of the blocking volume (a Vector3: single precision).</summary>
        public static readonly GVec3 SIZE = new GVec3(3.5f, 2f, 0.4f);

        /// <summary>m: the radius of the curve around the thrower (+Z side).</summary>
        public const double BEND = 5.0;

        /// <summary>m: the slab's thickness.</summary>
        public const double THICK = 0.3;

        /// <summary>m: the most a wall from the other phone moves to stand clear (clear_spot).</summary>
        public const double SHIFT_MAX = 1.0;

        /// <summary>The box shapes along the curve that keep hits on the visible faces (_ready's three).</summary>
        public const int SHAPES = 3;

        /// <summary>
        /// shield_wall.gd part_along(part, origin, fwd, right) (Godot 6e8fb98d; fighter.gd _wall_along, lane sp-body): a
        /// body part (the segment a-b, radius r: fighter.gd parts()) against a wall facing `fwd` (flat, unit: away from the
        /// one who puts it down; `right`: fwd turned to its right) with its middle on the line along fwd through `origin`:
        /// how far along fwd from origin it is (the wall's face at its side bends toward the one who puts it down: BEND)
        /// and how near the wall's middle may come to it along fwd; false when it is off to the side of the wall. Godot
        /// space.
        /// </summary>
        public static bool PartAlong(GVec3 a, GVec3 b, double r, GVec3 origin, GVec3 fwd, GVec3 right, out double along,
            out double reach) => PartAlong(V3.From(a), V3.From(b), r, V3.From(origin), V3.From(fwd), V3.From(right), out along, out reach);

        internal static bool PartAlong(V3 a, V3 b, double r, V3 origin, V3 fwd, V3 right, out double along, out double reach)
        {
            V3 rel = (a + b) * 0.5f - origin;
            double side = rel.Dot(right);
            along = 0.0;
            reach = 0.0;
            if (Math.Abs(side) > SIZE.x * 0.5 + 0.05 + r)
                return false;
            double bend = BEND * (1.0 - Math.Cos(GMath.Clampf(side, -2.0, 2.0) / BEND));
            along = rel.Dot(fwd) + bend;
            reach = (THICK + 0.06) * 0.5 + r + 0.05;
            return true;
        }

        /// <summary>
        /// shield_wall.gd clear_spot(pos, fwd, fighters, space) (Godot 6e8fb98d): where a wall the other phone put down at
        /// `pos` facing `fwd` (flat, unit) stands on this phone, `at`. That phone put it clear of the fighters as it drew
        /// them, a trip and more late: one run here may have moved into the spot since, and the wall would shove it out (or
        /// stand in its lying body). Where it was unless it stands in a fighter run here (not BodyRoster.SetPlacedByNet's);
        /// else moved along fwd, the least way toward the one who put it down first (the fighter stays behind it, as that
        /// phone has it), then the least away, at most SHIFT_MAX, clear of every fighter in `world` (the other phone's as
        /// drawn here too: never onto or past the one who put it down), its middle across nothing of the map or another
        /// wall; false where there is no such spot (no wall here: the other phone's count of walls still takes it). Godot
        /// space, the world's own.
        /// </summary>
        public static bool ClearSpot(MotionWorld world, GVec3 pos, GVec3 fwd, out GVec3 at)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            at = pos;
            V3 p = V3.From(pos), f = V3.From(fwd);
            var right = new V3(-f.z, 0f, f.x);
            var spans = new List<(double from, double to)>();       // the moves along fwd that leave the wall in a body
            bool stuck = false;
            PartList parts = world.Scratch.Theirs;
            for (int id = 1; id < world.Bodies.Top; id++)
            {
                BodyEntry e = world.Bodies.Entry(id);
                if (e == null || !e.Alive)
                    continue;
                FighterBodies.Parts(e.Stance, e.Pos, e.ProneYaw, e.Tilt, parts);
                for (int i = 0; i < parts.Count; i++)
                {
                    V3 a = parts.A[i], b = parts.B[i];
                    double r = parts.R[i];
                    if (Math.Min(a.y, b.y) - r > p.y + (double)SIZE.y || Math.Max(a.y, b.y) + r < p.y)
                        continue;
                    if (!PartAlong(a, b, r, p, f, right, out double along, out double reach))
                        continue;
                    spans.Add((along - reach, along + reach));
                    if (Math.Abs(along) < reach && !e.PlacedByNet)
                        stuck = true;
                }
            }
            if (!stuck)
                return true;
            var tries = new List<double>();
            foreach ((double from, double to) in spans)
            {
                if (from != 0.0 && Math.Abs(from) <= SHIFT_MAX)
                    tries.Add(from);
                if (to != 0.0 && Math.Abs(to) <= SHIFT_MAX)
                    tries.Add(to);
            }
            tries.Sort((x, y) => x < 0.0 != y < 0.0 ? (x < 0.0 ? -1 : 1) : Math.Abs(x).CompareTo(Math.Abs(y)));
            V3 eye = p + V3.Up;
            foreach (double s in tries)
            {
                bool clear = true;
                foreach ((double from, double to) in spans)
                    clear &= !(from < s && s < to);
                if (!clear || world.RayHits(eye, eye + f * (float)(s + Math.Sign(s) * (THICK * 0.5 + 0.05)), MotionWorld.RoomMask, false))
                    continue;
                at = (p + f * (float)s).ToG();
                return true;
            }
            return false;
        }

        /// <summary>
        /// _ready's box shape `k` (0 .. SHAPES - 1, from the wall's -X end): its place and its turn about +Y (radians) in
        /// the wall's own space, and its size. GDScript works the place out in doubles; the CollisionShape3D keeps it,
        /// the turn and the BoxShape3D's size in single precision.
        /// </summary>
        public static void ShapeOf(int k, out GVec3 position, out float rotationY, out GVec3 size)
        {
            if (k < 0 || k >= SHAPES)
                throw new ArgumentOutOfRangeException(nameof(k));
            double seg = SIZE.x / 3.0;
            double phi = (k - 1) * seg / BEND;
            size = new GVec3((float)(seg + 0.06), SIZE.y, (float)(THICK + 0.06));
            position = new GVec3((float)(BEND * Math.Sin(phi)), (float)(SIZE.y * 0.5), (float)(BEND * (1.0 - Math.Cos(phi))));
            rotationY = (float)-phi;
        }

        /// <summary>
        /// The basis of a wall put down at `position` facing `forward` (both Godot space, in the wall's parent's space;
        /// forward flat, as every caller makes it: fighter.gd shield_spot, a wall sent over the net as a yaw): `wall.look_at(
        /// position + forward, Vector3.UP)` as Godot keeps it, by its columns. look_at sets Basis.looking_at(target -
        /// position) and then the node's scale again, which turns the basis into Euler angles (YXZ) and back; the result
        /// is the turn about +Y by `yaw` (radians), with its cosine and sine in single precision as the engine has them.
        /// </summary>
        public static void LookAtBasis(GVec3 position, GVec3 forward, out GVec3 axisX, out GVec3 axisY, out GVec3 axisZ,
            out float yaw)
        {
            if (forward.y != 0f)
                throw new ArgumentException("WolfArena: a shield wall stands upright: its forward is flat", nameof(forward));
            if (!(IsFinite(position.x) && IsFinite(position.y) && IsFinite(position.z) && IsFinite(forward.x)
                && IsFinite(forward.z)))
                throw new ArgumentException("WolfArena: a shield wall's place and facing are finite numbers");
            // Node3D.look_at: the direction from the node's origin to the target, both single precision
            var target = new GVec3(position.x + forward.x, position.y + forward.y, position.z + forward.z);
            var dir = new GVec3(target.x - position.x, target.y - position.y, target.z - position.z);
            // look_at refuses (an engine error, the node unturned) a target on the origin or straight above it
            if (IsZeroApprox(Cross(new GVec3(0f, 1f, 0f), dir)))
                throw new ArgumentException("WolfArena: a shield wall's forward has no length", nameof(forward));
            // Basis::looking_at(dir, UP): z = -dir.normalized(), x = UP.cross(z).normalized(), y = z.cross(x)
            GVec3 z = Normalized(dir);
            z = new GVec3(-z.x, -z.y, -z.z);
            GVec3 x = Normalized(Cross(new GVec3(0f, 1f, 0f), z));
            GVec3 y = Cross(z, x);
            // set_scale: _update_rotation_and_scale (get_euler_normalized(YXZ): orthonormalized, then get_euler), then
            // the basis from those angles and the scale (1, 1, 1). A flat forward leaves the X and Z angles at zero.
            x = Normalized(x);
            y = Normalized(Sub(y, Scale(x, Dot(x, y))));
            z = Normalized(Sub(Sub(z, Scale(x, Dot(x, z))), Scale(y, Dot(y, z))));
            yaw = MathF.Atan2(z.x, z.z);              // get_euler YXZ: euler.y = atan2(rows[0][2], rows[2][2])
            float c = MathF.Cos(yaw), s = MathF.Sin(yaw);
            axisX = new GVec3(c, 0f, -s);
            axisY = new GVec3(0f, 1f, 0f);
            axisZ = new GVec3(s, 0f, c);
        }

        /// <summary>
        /// A child's global transform under a parent turned about +Y (Godot's Transform3D product in single precision:
        /// Basis * Basis by its rows' dot products, the origin parent.basis.xform(child) + parent.origin), the child
        /// turned `childYaw` about +Y at `childOrigin`. The parent's basis is given by its columns (LookAtBasis).
        /// </summary>
        public static void ChildTransform(GVec3 parentOrigin, GVec3 parentX, GVec3 parentY, GVec3 parentZ,
            GVec3 childOrigin, float childYaw, out GVec3 origin, out GVec3 axisX, out GVec3 axisY, out GVec3 axisZ)
        {
            // the child's basis: Basis.from_euler((0, yaw, 0)), its rows (c, 0, s), (0, 1, 0), (-s, 0, c)
            float c = MathF.Cos(childYaw), s = MathF.Sin(childYaw);
            var child = new Rows(c, 0f, s, 0f, 1f, 0f, -s, 0f, c);
            var parent = new Rows(parentX.x, parentY.x, parentZ.x, parentX.y, parentY.y, parentZ.y, parentX.z, parentY.z, parentZ.z);
            Rows m = parent.Times(child);
            axisX = new GVec3(m.a, m.d, m.g);
            axisY = new GVec3(m.b, m.e, m.h);
            axisZ = new GVec3(m.c, m.f, m.i);
            GVec3 p = parent.Xform(childOrigin);
            origin = new GVec3(p.x + parentOrigin.x, p.y + parentOrigin.y, p.z + parentOrigin.z);
        }

        /// <summary>
        /// Box shape `k` of a wall put down at `position` facing `forward` (LookAtBasis) as the physics space holds it:
        /// its centre and basis columns (the CollisionShape3D's global transform) and its half extents (BoxShape3D: half
        /// its size, single precision). Godot space, the wall's parent's.
        /// </summary>
        public static void BoxOf(int k, GVec3 position, GVec3 forward, out GVec3 center, out GVec3 halfExtents,
            out GVec3 axisX, out GVec3 axisY, out GVec3 axisZ)
        {
            ShapeOf(k, out GVec3 local, out float turn, out GVec3 size);
            LookAtBasis(position, forward, out GVec3 x, out GVec3 y, out GVec3 z, out _);
            ChildTransform(position, x, y, z, local, turn, out center, out axisX, out axisY, out axisZ);
            halfExtents = new GVec3(size.x * 0.5f, size.y * 0.5f, size.z * 0.5f);
        }

        /// <summary>
        /// A wall put down at `position` facing `forward` (Godot space, the world's own) in `world`: its three boxes on
        /// LayerShield (StaticBody3D collision_layer = LAYER_SHIELD), by their indices (from the wall's -X end), which
        /// MotionWorld.RemoveBox takes out again when the wall goes.
        /// </summary>
        public static int[] Add(MotionWorld world, GVec3 position, GVec3 forward)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            var boxes = new int[SHAPES];
            for (int k = 0; k < SHAPES; k++)
            {
                BoxOf(k, position, forward, out GVec3 center, out GVec3 half, out GVec3 x, out GVec3 y, out GVec3 z);
                boxes[k] = world.AddBox(center, half, x, y, z, MotionWorld.LayerShield);
            }
            return boxes;
        }

        // ------------------------------------------------------------------ Godot's single-precision vector maths

        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        static GVec3 Sub(GVec3 a, GVec3 b) => new GVec3(a.x - b.x, a.y - b.y, a.z - b.z);

        static GVec3 Scale(GVec3 a, float k) => new GVec3(a.x * k, a.y * k, a.z * k);

        static float Dot(GVec3 a, GVec3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

        // Vector3::cross
        static GVec3 Cross(GVec3 a, GVec3 b) => new GVec3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

        // Vector3::normalize: (0, 0, 0) stays so; else each component over the length
        static GVec3 Normalized(GVec3 v)
        {
            float lengthSq = v.x * v.x + v.y * v.y + v.z * v.z;
            if (lengthSq == 0f)
                return new GVec3(0f, 0f, 0f);
            float length = MathF.Sqrt(lengthSq);
            return new GVec3(v.x / length, v.y / length, v.z / length);
        }

        // Vector3::is_zero_approx: every component within CMP_EPSILON of 0
        static bool IsZeroApprox(GVec3 v) => MathF.Abs(v.x) < 0.00001f && MathF.Abs(v.y) < 0.00001f && MathF.Abs(v.z) < 0.00001f;

        /// <summary>A Basis by its rows, multiplied as Godot's (operator*: the rows' dot products with the other's columns).</summary>
        readonly struct Rows
        {
            public readonly float a, b, c, d, e, f, g, h, i;

            public Rows(float a, float b, float c, float d, float e, float f, float g, float h, float i)
            {
                this.a = a;
                this.b = b;
                this.c = c;
                this.d = d;
                this.e = e;
                this.f = f;
                this.g = g;
                this.h = h;
                this.i = i;
            }

            // Basis::operator*: p_matrix.tdotx(rows[r]) = p[0][0] * r[0] + p[1][0] * r[1] + p[2][0] * r[2], and so on
            public Rows Times(Rows p) => new Rows(
                p.a * a + p.d * b + p.g * c, p.b * a + p.e * b + p.h * c, p.c * a + p.f * b + p.i * c,
                p.a * d + p.d * e + p.g * f, p.b * d + p.e * e + p.h * f, p.c * d + p.f * e + p.i * f,
                p.a * g + p.d * h + p.g * i, p.b * g + p.e * h + p.h * i, p.c * g + p.f * h + p.i * i);

            // Basis::xform: each row's dot product with v
            public GVec3 Xform(GVec3 v) => new GVec3(a * v.x + b * v.y + c * v.z, d * v.x + e * v.y + f * v.z, g * v.x + h * v.y + i * v.z);
        }
    }
}
