// World lane: Godot's Basis and Transform3D as the map code computes them (lanes/world.txt STEP 1d). map_builder.gd and
// map_kit.gd place every piece with Transform3D maths in Godot space (right-handed, +Y up, -Z forward, metres,
// radians); the port keeps that maths and those numbers, and converts only where a Unity Transform or mesh is written
// (GodotSpace: (x, y, z) -> (x, y, -z)). Vectors here are Godot-space vectors held in UnityEngine.Vector3 (three
// floats, as Godot's real_t), and every operation is Godot's own formula (core/math/basis.cpp and basis.h,
// transform_3d.cpp and transform_3d.h). Ported from the Godot Engine, MIT: Copyright (c) 2014-present Godot Engine
// contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
using UnityEngine;

namespace WolfArena.Game.World
{
    /// Godot's Basis: three rows; `basis * v` is the rows' dot products; the columns are the local X, Y, Z axes.
    public readonly struct GodotBasis
    {
        public readonly Vector3 Row0, Row1, Row2;

        public GodotBasis(Vector3 row0, Vector3 row1, Vector3 row2)
        {
            Row0 = row0;
            Row1 = row1;
            Row2 = row2;
        }

        public static readonly GodotBasis Identity = new GodotBasis(new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f),
            new Vector3(0f, 0f, 1f));

        /// Basis(x_axis, y_axis, z_axis): the three COLUMNS (Godot's constructor sets columns).
        public static GodotBasis FromColumns(Vector3 x, Vector3 y, Vector3 z) =>
            new GodotBasis(new Vector3(x.x, y.x, z.x), new Vector3(x.y, y.y, z.y), new Vector3(x.z, y.z, z.z));

        /// Basis(axis, angle): Basis::set_axis_angle, the right-handed turn by `angle` radians about a unit axis.
        public static GodotBasis FromAxisAngle(Vector3 axis, double angle)
        {
            float a = (float)angle;          // the real_t parameter
            var sq = new Vector3(axis.x * axis.x, axis.y * axis.y, axis.z * axis.z);
            float cosine = Mathf.Cos(a);
            float r00 = sq.x + cosine * (1f - sq.x);
            float r11 = sq.y + cosine * (1f - sq.y);
            float r22 = sq.z + cosine * (1f - sq.z);
            float sine = Mathf.Sin(a);
            float t = 1f - cosine;
            float xyzt = axis.x * axis.y * t;
            float zyxs = axis.z * sine;
            float r01 = xyzt - zyxs;
            float r10 = xyzt + zyxs;
            xyzt = axis.x * axis.z * t;
            zyxs = axis.y * sine;
            float r02 = xyzt + zyxs;
            float r20 = xyzt - zyxs;
            xyzt = axis.y * axis.z * t;
            zyxs = axis.x * sine;
            float r12 = xyzt - zyxs;
            float r21 = xyzt + zyxs;
            return new GodotBasis(new Vector3(r00, r01, r02), new Vector3(r10, r11, r12), new Vector3(r20, r21, r22));
        }

        /// Basis(Vector3.UP, angle): a turn of `angle` radians about +Y.
        public static GodotBasis Yaw(double angle) => FromAxisAngle(new Vector3(0f, 1f, 0f), angle);

        /// Basis.from_euler(radians, EULER_ORDER_YXZ) (Basis::from_euler), the order of a Node3D's rotation: Y * X * Z.
        public static GodotBasis FromEulerYxz(Vector3 euler)
        {
            float c = Mathf.Cos(euler.x), s = Mathf.Sin(euler.x);
            var xmat = new GodotBasis(new Vector3(1f, 0f, 0f), new Vector3(0f, c, -s), new Vector3(0f, s, c));
            c = Mathf.Cos(euler.y);
            s = Mathf.Sin(euler.y);
            var ymat = new GodotBasis(new Vector3(c, 0f, s), new Vector3(0f, 1f, 0f), new Vector3(-s, 0f, c));
            c = Mathf.Cos(euler.z);
            s = Mathf.Sin(euler.z);
            var zmat = new GodotBasis(new Vector3(c, -s, 0f), new Vector3(s, c, 0f), new Vector3(0f, 0f, 1f));
            return ymat * xmat * zmat;
        }

        /// Basis.from_scale(scale): the diagonal basis.
        public static GodotBasis FromScale(Vector3 scale) => new GodotBasis(new Vector3(scale.x, 0f, 0f),
            new Vector3(0f, scale.y, 0f), new Vector3(0f, 0f, scale.z));

        /// Basis.looking_at(target, up) (Basis::looking_at, use_model_front false): its -Z along `target`, X = up x Z,
        /// Y = Z x X. Node3D.look_at(target, up) gives a node this basis of (target - its position). Used by the
        /// effects (tracers, bullet holes) and the shader warm-up's camera.
        public static GodotBasis LookingAt(Vector3 target, Vector3 up)
        {
            Vector3 z = -target.normalized;
            Vector3 x = Vector3.Cross(up, z).normalized;
            Vector3 y = Vector3.Cross(z, x);
            return FromColumns(x, y, z);
        }

        public Vector3 X => new Vector3(Row0.x, Row1.x, Row2.x);
        public Vector3 Y => new Vector3(Row0.y, Row1.y, Row2.y);
        public Vector3 Z => new Vector3(Row0.z, Row1.z, Row2.z);

        /// basis * v (Basis::xform).
        public Vector3 Xform(Vector3 v) => new Vector3(Vector3.Dot(Row0, v), Vector3.Dot(Row1, v), Vector3.Dot(Row2, v));

        public static Vector3 operator *(GodotBasis b, Vector3 v) => b.Xform(v);

        /// a * b (Basis::operator*): rows of a against the columns of b.
        public static GodotBasis operator *(GodotBasis a, GodotBasis b)
        {
            Vector3 bx = b.X, by = b.Y, bz = b.Z;
            return new GodotBasis(new Vector3(Vector3.Dot(a.Row0, bx), Vector3.Dot(a.Row0, by), Vector3.Dot(a.Row0, bz)),
                new Vector3(Vector3.Dot(a.Row1, bx), Vector3.Dot(a.Row1, by), Vector3.Dot(a.Row1, bz)),
                new Vector3(Vector3.Dot(a.Row2, bx), Vector3.Dot(a.Row2, by), Vector3.Dot(a.Row2, bz)));
        }

        /// The Unity rotation of a node with this (orthonormal, right-handed) Godot basis: GodotSpace's mirror of Z
        /// on both sides (S * basis * S), so the node's Godot -Z front becomes its Unity +Z front.
        public Quaternion ToUnity() => Quaternion.LookRotation(GodotVec.ToUnity(-Z), GodotVec.ToUnity(Y));

        /// The Godot basis of a Unity rotation (the inverse of ToUnity).
        public static GodotBasis FromUnity(Quaternion q) => FromColumns(GodotVec.ToGodot(q * Vector3.right),
            GodotVec.ToGodot(q * Vector3.up), -GodotVec.ToGodot(q * Vector3.forward));
    }

    /// GodotSpace's conversion for a Godot-space vector held in a Vector3: (x, y, z) <-> (x, y, -z), its own inverse.
    public static class GodotVec
    {
        public static Vector3 ToUnity(Vector3 godot) => new Vector3(godot.x, godot.y, -godot.z);
        public static Vector3 ToGodot(Vector3 unity) => new Vector3(unity.x, unity.y, -unity.z);
    }

    /// Godot's Transform3D: a basis and an origin; `xf * p` is basis * p + origin.
    public readonly struct GodotXform
    {
        public readonly GodotBasis Basis;
        public readonly Vector3 Origin;

        public GodotXform(GodotBasis basis, Vector3 origin)
        {
            Basis = basis;
            Origin = origin;
        }

        public static readonly GodotXform Identity = new GodotXform(GodotBasis.Identity, Vector3.zero);

        public static Vector3 operator *(GodotXform t, Vector3 p) => t.Basis.Xform(p) + t.Origin;

        /// a * b (Transform3D::operator*): b's place seen from a.
        public static GodotXform operator *(GodotXform a, GodotXform b) => new GodotXform(a.Basis * b.Basis, a * b.Origin);
    }
}
