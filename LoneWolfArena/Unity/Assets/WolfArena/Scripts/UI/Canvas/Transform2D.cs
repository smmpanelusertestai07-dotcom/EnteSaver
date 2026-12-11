// Godot's Transform2D for ICanvas2D (hud lane): two basis columns and an origin, floats like Godot's real_t.
// Ported from the Godot Engine 4.7.2 (Transform2D, in this file: core/math/transform_2d.cpp, transform_2d.h), MIT:
// Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel
// Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using UnityEngine;

namespace WolfArena.UI
{
    public readonly struct Transform2D : IEquatable<Transform2D>
    {
        /// The basis columns (Godot's columns[0] and columns[1]) and the origin (columns[2]).
        public readonly Vector2 X, Y, Origin;

        public static readonly Transform2D Identity = new Transform2D(new Vector2(1f, 0f), new Vector2(0f, 1f), Vector2.zero);

        public Transform2D(Vector2 x, Vector2 y, Vector2 origin)
        {
            X = x;
            Y = y;
            Origin = origin;
        }

        /// Godot's Transform2D(rotation, scale, skew, position): the x column cos/sin(rotation) x scale.x, the
        /// y column -sin/cos(rotation + skew) x scale.y (what draw_set_transform makes with skew 0).
        public Transform2D(float rotation, Vector2 scale, float skew, Vector2 position)
        {
            X = new Vector2(Mathf.Cos(rotation) * scale.x, Mathf.Sin(rotation) * scale.x);
            Y = new Vector2(-Mathf.Sin(rotation + skew) * scale.y, Mathf.Cos(rotation + skew) * scale.y);
            Origin = position;
        }

        public bool IsIdentity => Equals(Identity);

        /// Godot's xform (Transform2D * Vector2): the point in the parent's space.
        public Vector2 Xform(Vector2 p) => new Vector2(X.x * p.x + Y.x * p.y + Origin.x, X.y * p.x + Y.y * p.y + Origin.y);

        /// Godot's basis_xform: a direction, without the origin.
        public Vector2 BasisXform(Vector2 v) => new Vector2(X.x * v.x + Y.x * v.y, X.y * v.x + Y.y * v.y);

        /// Godot's a * b: `b` first, then `a` (the columns through a's basis, b's origin through a).
        public static Transform2D operator *(Transform2D a, Transform2D b) =>
            new Transform2D(a.BasisXform(b.X), a.BasisXform(b.Y), a.Xform(b.Origin));

        /// Godot's affine_inverse(): the transform back (the basis inverted through its determinant, the origin
        /// through the inverted basis).
        public Transform2D AffineInverse()
        {
            float det = X.x * Y.y - X.y * Y.x;
            float idet = 1.0f / det;
            var x = new Vector2(Y.y * idet, X.y * -idet);
            var y = new Vector2(Y.x * -idet, X.x * idet);
            var basis = new Transform2D(x, y, Vector2.zero);
            return new Transform2D(x, y, basis.BasisXform(-Origin));
        }

        /// Exactly equal (Unity's Vector2 == is approximate; Equals is not).
        public bool Equals(Transform2D o) => X.Equals(o.X) && Y.Equals(o.Y) && Origin.Equals(o.Origin);
        public override bool Equals(object obj) => obj is Transform2D t && Equals(t);

        public override int GetHashCode()
        {
            int h = H(X.x);
            h = h * 31 + H(X.y);
            h = h * 31 + H(Y.x);
            h = h * 31 + H(Y.y);
            h = h * 31 + H(Origin.x);
            return h * 31 + H(Origin.y);
        }

        static int H(float f) => f == 0f ? 0 : f.GetHashCode();     // -0 equals 0
        public static bool operator ==(Transform2D a, Transform2D b) => a.Equals(b);
        public static bool operator !=(Transform2D a, Transform2D b) => !a.Equals(b);

        public override string ToString() => "[X: " + V(X) + ", Y: " + V(Y) + ", O: " + V(Origin) + "]";

        static string V(Vector2 v) => "(" + v.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ", "
            + v.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ")";
    }
}
