// Ported from Godot 4.7.2 (GodotPhysics3D): the box-capsule separating-axis test and its contact generation
// (servers/physics_3d/godot_collision_solver_3d_sat.cpp: _collision_box_capsule<withMargin>, SeparatorAxisTest,
// _generate_contacts_*; godot_shape_3d.cpp: get_supports, project_range, get_support), the contact callbacks of
// body_test_motion (godot_physics_server_3d.cpp _shape_col_cbk, godot_space_3d.cpp _rest_cbk_result) and
// GJK's distance test (thirdparty: gjk_epa.cpp GjkEpa2::Distance's GJK, by Nathanael Presson for the Bullet
// Physics Library, with GodotMotionShape3D's swept support), in single precision as the engine runs them.
// Altered from the originals: C#, only what a body's upright capsules (its capsule and its round prone pads) against
// boxes and other upright capsules use (_collision_capsule_capsule too).
//
// Godot Engine: Copyright (c) 2014-present Godot Engine contributors; Copyright (c) 2007-2014 Juan Linietsky,
// Ariel Manzur. MIT licence: Permission is hereby granted, free of charge, to any person obtaining a copy of
// this software and associated documentation files (the "Software"), to deal in the Software without
// restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute,
// sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do
// so, subject to the following conditions: The above copyright notice and this permission notice shall be
// included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT
// WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
// LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
// FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// Bullet Continuous Collision Detection and Physics Library, Copyright (c) 2003-2008 Erwin Coumans (zlib licence):
// This software is provided 'as-is', without any express or implied warranty. In no event will the authors be
// held liable for any damages arising from the use of this software. Permission is granted to anyone to use this
// software for any purpose, including commercial applications, and to alter it and redistribute it freely,
// subject to the following restrictions: 1. The origin of this software must not be misrepresented; you must not
// claim that you wrote the original software. If you use this software in a product, an acknowledgment in the
// product documentation would be appreciated but is not required. 2. Altered source versions must be plainly
// marked as such, and must not be misrepresented as being the original software. 3. This notice may not be
// removed or altered from any source distribution. GJK-EPA collision solver by Nathanael Presson, 2008.
using System;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>Where a collision test reports its contacts: (the capsule's point, the box's point, the normal).</summary>
    internal abstract class ContactSink
    {
        /// <summary>The box the contacts being reported come from.</summary>
        public int Box;

        public abstract void Add(V3 a, V3 b, V3 normal);
    }

    /// <summary>
    /// GodotPhysicsServer3D::_shape_col_cbk: contact pairs, at most `max` (the shallowest replaced): 32 for the
    /// recovery of test_body_motion, the query's result_max for collide_shape (fighter.gd _overlaps asks for 16).
    /// </summary>
    internal sealed class PairSink : ContactSink
    {
        public readonly int Max;
        public readonly V3[] A;
        public readonly V3[] B;
        public int Count;

        public PairSink(int max = 32)
        {
            Max = max;
            A = new V3[max];
            B = new V3[max];
        }

        public override void Add(V3 a, V3 b, V3 normal)
        {
            if (Count == Max)
            {
                // find the least deep
                float minDepth = 1e20f;
                int minIndex = 0;
                for (int i = 0; i < Count; i++)
                {
                    float d = (B[i] - A[i]).LengthSquared();
                    if (d < minDepth)
                    {
                        minDepth = d;
                        minIndex = i;
                    }
                }
                if ((b - a).LengthSquared() < minDepth)
                    return;
                A[minIndex] = a;
                B[minIndex] = b;
            }
            else
            {
                A[Count] = a;
                B[Count] = b;
                Count++;
            }
        }
    }

    /// <summary>One contact of _RestResultData: the box's point, the normal, the depth (len) and the box.</summary>
    internal struct RestContact
    {
        public V3 Contact, Normal;
        public float Len;
        public int Box;
    }

    /// <summary>godot_space_3d.cpp _rest_cbk_result: the deepest contact first, then up to max - 1 others.</summary>
    internal sealed class RestSink : ContactSink
    {
        public RestContact Best;
        public readonly RestContact[] Others = new RestContact[GodotBody.MaxCollisions];
        public int MaxResults;
        public int Count;
        public float MinAllowedDepth;

        public void Reset(int maxCollisions, float minAllowedDepth)
        {
            MaxResults = maxCollisions > 1 ? maxCollisions : 0;
            Count = 0;
            MinAllowedDepth = minAllowedDepth;
            Best = default;
        }

        public override void Add(V3 a, V3 b, V3 normal)
        {
            float len = (b - a).Length();
            if (len < MinAllowedDepth)
                return;
            bool isBest = len > Best.Len;
            if (MaxResults > 0 && Count > 0)
            {
                // a new result by default
                int prevCount = Count++;
                int index = 0;
                float testedLen = isBest ? Best.Len : len;
                for (; index < prevCount - 1; ++index)
                {
                    if (testedLen > Others[index].Len)
                    {
                        // reusing a previous result
                        Count--;
                        break;
                    }
                }
                if (index < MaxResults - 1)
                {
                    if (isBest)
                        Others[index] = Best; // the previous best kept as a separate result
                    else
                        Others[index] = new RestContact { Len = len, Contact = b, Normal = normal, Box = Box };
                }
                else
                {
                    Count--; // discarded
                }
            }
            else if (isBest)
            {
                Count = 1;
            }
            if (!isBest)
                return;
            Best = new RestContact { Len = len, Contact = b, Normal = normal, Box = Box };
        }

        /// <summary>The i-th collision of the motion result: the best first, then the others.</summary>
        public RestContact At(int i) => i == 0 ? Best : Others[i - 1];
    }

    /// <summary>
    /// GodotCollisionSolver3D::solve_static(capsule, box) with the capsule's margin: Godot orders the pair as
    /// (box A, capsule B) and runs _collision_box_capsule&lt;true&gt; with margin_A 0 and margin_B the margin; the
    /// contacts reach the sink as (the capsule's point, the box's point, the normal from the first to the second).
    /// The capsule stands upright in its body's basis (a body turned only about +Y): its axis is the same, but the
    /// engine takes its projections and supports through that basis (xform_inv, then xform), and so does this.
    /// </summary>
    internal static class BoxCapsuleSat
    {
        // godot_shape_3d.cpp
        const double EdgeSupportThreshold = 0.99999998;
        static readonly double EdgeSupportThresholdLower = Math.Sqrt(1.0 - EdgeSupportThreshold * EdgeSupportThreshold);
        const double FaceSupportThreshold = 0.9998;

        // GodotShape3D::FeatureType
        const int Point = 0, Edge = 1, Face = 2;

        static readonly int[] Next = { 1, 2, 0 };
        static readonly int[] Next2 = { 2, 0, 1 };
        static readonly float[,] FaceSign = { { -1f, 1f }, { 1f, 1f }, { 1f, -1f }, { -1f, -1f } };

        /// <summary>
        /// The box against the capsule (centre `capC`, its body's `basis`, `radius`, full `height`, grown by
        /// `margin`): false when apart; else the contacts go to `sink` and it is true.
        /// </summary>
        public static bool Solve(in Box box, V3 capC, in GodotBasis basis, float radius, float height, float margin, ContactSink sink)
        {
            var s = new Separator(box, capC, basis, radius, height, margin);

            // faces of A
            for (int i = 0; i < 3; i++)
            {
                if (!s.TestAxis(box.Column(i).Normalized()))
                    return false;
            }

            V3 cylAxis = V3.Up; // the capsule's basis column 1, normalized: (0, 1, 0) for a body turned about +Y

            // edges of A, capsule cylinder
            for (int i = 0; i < 3; i++)
            {
                V3 axis = box.Column(i).Cross(cylAxis);
                if (GodotMath.IsZeroApprox(axis.LengthSquared()))
                    continue;
                if (!s.TestAxis(axis.Normalized()))
                    return false;
            }

            // points of A, capsule cylinder (Godot projects the corners' world positions, not their offsets)
            for (int i = 0; i < 2; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        V3 he = box.H;
                        he.x *= i * 2 - 1;
                        he.y *= j * 2 - 1;
                        he.z *= k * 2 - 1;
                        V3 point = box.C;
                        for (int l = 0; l < 3; l++)
                            point += box.Column(l) * he[l];
                        // Plane(cyl_axis).project(point)
                        V3 axis = (point - cylAxis * cylAxis.Dot(point)).Normalized();
                        if (!s.TestAxis(axis))
                            return false;
                    }
                }
            }

            // capsule balls, edges of A
            float cylHalf = (float)(height * 0.5 - radius);
            for (int i = 0; i < 2; i++)
            {
                V3 capsuleAxis = cylAxis * cylHalf;
                V3 spherePos = capC + (i == 0 ? capsuleAxis : -capsuleAxis);
                V3 cnormal = box.ToLocal(spherePos);
                V3 cpoint = box.ToWorld(new V3(
                    cnormal.x < 0f ? -box.H.x : box.H.x,
                    cnormal.y < 0f ? -box.H.y : box.H.y,
                    cnormal.z < 0f ? -box.H.z : box.H.z));
                // use point to test axis
                V3 pointAxis = (spherePos - cpoint).Normalized();
                if (!s.TestAxis(pointAxis))
                    return false;
                // test edges of A
                for (int j = 0; j < 3; j++)
                {
                    V3 col = box.Column(j);
                    if (!s.TestAxis(pointAxis.Cross(col).Cross(col).Normalized()))
                        return false;
                }
            }

            return s.GenerateContacts(sink);
        }

        /// <summary>SeparatorAxisTest&lt;GodotBoxShape3D, GodotCapsuleShape3D, true&gt; with margin_A 0.</summary>
        struct Separator
        {
            readonly Box box;
            readonly V3 capC;
            readonly GodotBasis basis;
            readonly float radius, height, margin;
            float bestDepth;
            V3 bestAxis;

            public Separator(in Box box, V3 capC, in GodotBasis basis, float radius, float height, float margin)
            {
                this.box = box;
                this.capC = capC;
                this.basis = basis;
                this.radius = radius;
                this.height = height;
                this.margin = margin;
                bestDepth = 1e15f;
                bestAxis = V3.Zero;
            }

            public bool TestAxis(V3 axis)
            {
                if (axis.IsZeroApprox())
                    axis = V3.Up; // strange case, try an upwards separator

                // GodotBoxShape3D::project_range
                V3 local = box.DirToLocal(axis);
                float length = local.Abs().Dot(box.H);
                float distance = axis.Dot(box.C);
                float minA = distance - length, maxA = distance + length;

                // GodotCapsuleShape3D::project_range: in the capsule's space, then back (Transform3D::xform)
                V3 n = basis.XformInv(axis).Normalized();
                float h = (float)(height * 0.5 - radius);
                n *= radius;
                n.y += n.y > 0f ? h : -h;
                float maxB = axis.Dot(basis.Xform(n) + capC);
                float minB = axis.Dot(basis.Xform(-n) + capC);

                // withMargin: margin_A is 0
                minB -= margin;
                maxB += margin;

                minB -= (maxA - minA) * 0.5f;
                maxB += (maxA - minA) * 0.5f;
                minB -= (minA + maxA) * 0.5f;
                maxB -= (minA + maxA) * 0.5f;

                if (minB > 0f || maxB < 0f)
                    return false; // doesn't contain 0

                // use the smallest depth
                if (minB < 0f)
                    minB = -minB;
                if (maxB < minB)
                {
                    if (maxB < bestDepth)
                    {
                        bestDepth = maxB;
                        bestAxis = axis;
                    }
                }
                else if (minB < bestDepth)
                {
                    bestDepth = minB;
                    bestAxis = -axis; // keep it as A axis
                }
                return true;
            }

            public bool GenerateContacts(ContactSink sink)
            {
                // nothing to do, don't generate
                if (bestAxis.Same(V3.Zero))
                    return false;

                Span<V3> supportsA = stackalloc V3[4];
                BoxSupports(box.DirToLocal(-bestAxis).Normalized(), box.H, supportsA, out int countA, out int typeA);
                for (int i = 0; i < countA; i++)
                    supportsA[i] = box.ToWorld(supportsA[i]);

                Span<V3> supportsB = stackalloc V3[2];
                CapsuleSupports(basis.XformInv(bestAxis).Normalized(), radius, height, supportsB, out int countB, out int typeB);
                for (int i = 0; i < countB; i++)
                {
                    supportsB[i] = basis.Xform(supportsB[i]) + capC;
                    supportsB[i] += bestAxis * margin;
                }

                V3 side0 = supportsB[0], side1 = countB > 1 ? supportsB[1] : supportsB[0];
                var callback = new Collector { Sink = sink, Swap = true, Normal = bestAxis };
                FromSupports(supportsA, countA, typeA, supportsB, countB, typeB, ref callback);
                if (callback.Made == 0)
                {
                    // Unity's own (Godot's makes no contact here, and the body hangs in the corner until the stick lets go): they
                    // overlap, but the capsule's side line stands just beside the box's face, so nothing of it is left between
                    // the face's borders: the line's middle against the face's plane
                    V3 mid = (side0 + side1) * 0.5f;
                    sink.Add(mid, mid - bestAxis * bestDepth, -bestAxis);
                }
                return true;
            }
        }

        /// <summary>
        /// GodotCollisionSolver3D::solve_static(capsule A, capsule B) as body_test_motion asks it of the moving body's
        /// capsule (centre `capC`, its body's `basis`, `radius`, full `height`, margin_A `margin`) and another
        /// fighter's (centre `otherC`, its body's `otherBasis`, `otherRadius`, `otherHeight`, margin_B 0): the same shape type, so no
        /// swap; _collision_capsule_capsule&lt;true&gt; (godot_collision_solver_3d_sat.cpp of Godot 4.7.2: analytic): the
        /// closest points of the two capsules' segments (Geometry3D::get_closest_points_between_segments), then the
        /// two balls there (analytic_sphere_collision): one contact. False when apart.
        /// </summary>
        public static bool SolveCapsules(V3 capC, in GodotBasis basis, float radius, float height, float margin, V3 otherC,
            in GodotBasis otherBasis, float otherRadius, float otherHeight, ContactSink sink)
        {
            // scale = basis[0].length() (the basis' first row: a turned basis' may be a little short of 1); the axes:
            // basis.get_column(1) * (height * 0.5 - radius), the half height in double as the engine's 0.5 makes it
            float scaleA = basis.R0.Length();
            float scaleB = otherBasis.R0.Length();
            V3 axisA = basis.Column1() * (float)(height * 0.5 - radius);
            V3 axisB = otherBasis.Column1() * (float)(otherHeight * 0.5 - otherRadius);
            ClosestPointsBetweenSegments(capC + axisA, capC - axisA, otherC + axisB, otherC - axisB, out V3 closestA,
                out V3 closestB);
            var callback = new Collector { Sink = sink, Swap = false };
            return AnalyticSphereCollision(closestA, radius * scaleA, closestB, otherRadius * scaleB, ref callback,
                margin, 0f);
        }

        /// <summary>
        /// godot_collision_solver_3d_sat.cpp analytic_sphere_collision&lt;true&gt;: two balls grown by their margins; one
        /// contact from the smaller ball's side across the overlap (the normal from B to A). False when apart.
        /// </summary>
        static bool AnalyticSphereCollision(V3 originA, float radiusA, V3 originB, float radiusB, ref Collector collector,
            float marginA, float marginB)
        {
            radiusA += marginA;
            radiusB += marginB;
            V3 bToA = originA - originB;
            float bToALen = bToA.Length();
            float overlap = radiusA + radiusB - bToALen;
            if (overlap < 0f)
                return false;
            if (bToALen < GodotMath.CMP_EPSILON)
                bToA = new V3(0f, 1f, 0f); // spheres coincident, use an arbitrary direction
            else
                bToA /= bToALen;
            // the first point from the smaller ball, then across the overlap to the larger one's
            if (radiusA < radiusB)
            {
                V3 pointA = originA - bToA * radiusA;
                V3 pointB = pointA + bToA * overlap;
                collector.Call(pointA, pointB, bToA);
            }
            else
            {
                V3 pointB = originB + bToA * radiusB;
                V3 pointA = pointB - bToA * overlap;
                collector.Call(pointA, pointB, bToA);
            }
            return true;
        }

        /// <summary>
        /// core/math/geometry_3d.cpp Geometry3D::get_closest_points_between_segments (David Eberly's distance between
        /// line segments), in single precision as the engine runs it: the points of segments p0-p1 and q0-q1 nearest
        /// each other.
        /// </summary>
        internal static void ClosestPointsBetweenSegments(V3 p0, V3 p1, V3 q0, V3 q1, out V3 ps, out V3 qt)
        {
            V3 p = p1 - p0;
            V3 q = q1 - q0;
            V3 r = p0 - q0;
            float a = p.Dot(p);
            float b = p.Dot(q);
            float c = q.Dot(q);
            float d = p.Dot(r);
            float e = q.Dot(r);
            float s, t;
            float det = a * c - b * b;
            if (det > GodotMath.CMP_EPSILON)
            {
                // non-parallel segments
                float bte = b * e;
                float ctd = c * d;
                if (bte <= ctd)
                {
                    // s <= 0
                    if (e <= 0f)
                    {
                        // t <= 0
                        s = -d >= a ? 1f : (-d > 0f ? -d / a : 0f);
                        t = 0f;
                    }
                    else if (e < c)
                    {
                        // 0 < t < 1
                        s = 0f;
                        t = e / c;
                    }
                    else
                    {
                        // t >= 1
                        s = b - d >= a ? 1f : (b - d > 0f ? (b - d) / a : 0f);
                        t = 1f;
                    }
                }
                else
                {
                    // s > 0
                    s = bte - ctd;
                    if (s >= det)
                    {
                        // s >= 1
                        if (b + e <= 0f)
                        {
                            // t <= 0
                            s = -d <= 0f ? 0f : (-d < a ? -d / a : 1f);
                            t = 0f;
                        }
                        else if (b + e < c)
                        {
                            // 0 < t < 1
                            s = 1f;
                            t = (b + e) / c;
                        }
                        else
                        {
                            // t >= 1
                            s = b - d <= 0f ? 0f : (b - d < a ? (b - d) / a : 1f);
                            t = 1f;
                        }
                    }
                    else
                    {
                        // 0 < s < 1
                        float ate = a * e;
                        float btd = b * d;
                        if (ate <= btd)
                        {
                            // t <= 0
                            s = -d <= 0f ? 0f : (-d >= a ? 1f : -d / a);
                            t = 0f;
                        }
                        else
                        {
                            // t > 0
                            t = ate - btd;
                            if (t >= det)
                            {
                                // t >= 1
                                s = b - d <= 0f ? 0f : (b - d >= a ? 1f : (b - d) / a);
                                t = 1f;
                            }
                            else
                            {
                                // 0 < t < 1
                                s /= det;
                                t /= det;
                            }
                        }
                    }
                }
            }
            else
            {
                // parallel segments
                if (e <= 0f)
                {
                    s = -d <= 0f ? 0f : (-d >= a ? 1f : -d / a);
                    t = 0f;
                }
                else if (e >= c)
                {
                    s = b - d <= 0f ? 0f : (b - d >= a ? 1f : (b - d) / a);
                    t = 1f;
                }
                else
                {
                    s = 0f;
                    t = e / c;
                }
            }
            ps = (1f - s) * p0 + s * p1;
            qt = (1f - t) * q0 + t * q1;
        }

        /// <summary>_CollectorCallback: the shapes were swapped once (capsule, box -> box, capsule).</summary>
        struct Collector
        {
            public ContactSink Sink;
            public bool Swap;
            public V3 Normal;
            public int Made;

            public void Call(V3 a, V3 b, V3 normal)
            {
                Made++;
                if (normal.Dot(b - a) < 0f)
                    normal = -normal;
                if (Swap)
                    Sink.Add(b, a, -normal);
                else
                    Sink.Add(a, b, normal);
            }
        }

        // _generate_contacts_from_supports
        static void FromSupports(Span<V3> pointsA, int countA, int typeA, Span<V3> pointsB, int countB, int typeB, ref Collector callback)
        {
            if (typeA > typeB)
            {
                callback.Swap = !callback.Swap;
                callback.Normal = -callback.Normal;
                Span<V3> p = pointsA;
                pointsA = pointsB;
                pointsB = p;
                int c = countA;
                countA = countB;
                countB = c;
                int t = typeA;
                typeA = typeB;
                typeB = t;
            }
            if (typeA == Point)
            {
                if (typeB == Point)
                {
                    callback.Call(pointsA[0], pointsB[0], callback.Normal);
                }
                else if (typeB == Edge)
                {
                    V3 closestB = ClosestPointToSegmentUncapped(pointsA[0], pointsB[0], pointsB[1]);
                    callback.Call(pointsA[0], closestB, callback.Normal);
                }
                else
                {
                    PlaneFromPoints(pointsB[0], pointsB[1], pointsB[2], out V3 n, out float d);
                    V3 closestB = pointsA[0] - n * (n.Dot(pointsA[0]) - d);
                    callback.Call(pointsA[0], closestB, n);
                }
            }
            else if (typeA == Edge && typeB == Edge)
            {
                EdgeEdge(pointsA, pointsB, ref callback);
            }
            else
            {
                FaceFace(pointsA, countA, pointsB, countB, ref callback);
            }
        }

        // _generate_contacts_edge_edge
        static void EdgeEdge(Span<V3> pointsA, Span<V3> pointsB, ref Collector callback)
        {
            V3 relA = pointsA[1] - pointsA[0];
            V3 relB = pointsB[1] - pointsB[0];
            V3 c = relA.Cross(relB).Cross(relB);
            if (GodotMath.IsZeroApprox(relA.Dot(c)))
            {
                V3 axis = relA.Normalized(); // make an axis
                V3 baseA = pointsA[0] - axis * axis.Dot(pointsA[0]);
                V3 baseB = pointsB[0] - axis * axis.Dot(pointsB[0]);
                // sort all 4 points in axis
                Span<float> dvec = stackalloc float[4];
                dvec[0] = axis.Dot(pointsA[0]);
                dvec[1] = axis.Dot(pointsA[1]);
                dvec[2] = axis.Dot(pointsB[0]);
                dvec[3] = axis.Dot(pointsB[1]);
                for (int i = 1; i < 4; i++)
                {
                    float v = dvec[i];
                    int j = i - 1;
                    while (j >= 0 && v < dvec[j])
                    {
                        dvec[j + 1] = dvec[j];
                        j--;
                    }
                    dvec[j + 1] = v;
                }
                // use the middle ones as contacts
                callback.Call(baseA + axis * dvec[1], baseB + axis * dvec[1], callback.Normal);
                callback.Call(baseA + axis * dvec[2], baseB + axis * dvec[2], callback.Normal);
                return;
            }
            float d = (c.Dot(pointsB[0]) - pointsA[0].Dot(c)) / relA.Dot(c);
            if (d < 0f)
                d = 0f;
            else if (d > 1f)
                d = 1f;
            V3 closestA = pointsA[0] + relA * d;
            V3 closestB = ClosestPointToSegmentUncapped(closestA, pointsB[0], pointsB[1]);
            // the normal should be perpendicular to both edges
            V3 normal = relA.Cross(relB);
            float normalLen = normal.Length();
            if (normalLen > 1e-3f)
                normal /= normalLen;
            else
                normal = callback.Normal;
            callback.Call(closestA, closestB, normal);
        }

        // _generate_contacts_face_face (A an edge or a face, B a face)
        static void FaceFace(Span<V3> pointsA, int countA, Span<V3> pointsB, int countB, ref Collector callback)
        {
            Span<V3> bufA = stackalloc V3[8];
            Span<V3> bufB = stackalloc V3[8];
            Span<V3> src = bufA, dst = bufB;
            int len = countA;
            for (int i = 0; i < countA; i++)
                src[i] = pointsA[i];

            PlaneFromPoints(pointsB[0], pointsB[1], pointsB[2], out V3 planeN, out float planeD);

            // go through all of B points
            for (int i = 0; i < countB; i++)
            {
                int iN = (i + 1) % countB;
                V3 edge0 = pointsB[i];
                V3 edge1 = pointsB[iN];
                V3 clipN = (edge0 - edge1).Cross(planeN).Normalized();
                float clipD = clipN.Dot(edge0);
                // avoid double clip if A is edge
                int dstCount = 0;
                bool edge = len == 2;
                for (int j = 0; j < len; j++)
                {
                    int jN = (j + 1) % len;
                    V3 a0 = src[j];
                    V3 a1 = src[jN];
                    float dist0 = clipN.Dot(a0) - clipD;
                    float dist1 = clipN.Dot(a1) - clipD;
                    if (dist0 <= 0f)
                        dst[dstCount++] = src[j]; // behind plane
                    // check for different sides and non coplanar
                    if (dist0 * dist1 < 0f && !(edge && j != 0))
                    {
                        V3 rel = a1 - a0;
                        float den = clipN.Dot(rel);
                        float dist = -(clipN.Dot(a0) - clipD) / den;
                        dst[dstCount++] = a0 + rel * dist;
                    }
                }
                len = dstCount;
                Span<V3> t = src;
                src = dst;
                dst = t;
            }

            // generate contacts
            for (int i = 0; i < len; i++)
            {
                float d = planeN.Dot(src[i]) - planeD;
                V3 closestB = src[i] - planeN * d;
                if (callback.Normal.Dot(src[i]) >= callback.Normal.Dot(closestB))
                    continue;
                callback.Call(src[i], closestB, planeN);
            }
        }

        // GodotBoxShape3D::get_supports (box space)
        static void BoxSupports(V3 n, V3 he, Span<V3> r, out int count, out int type)
        {
            for (int i = 0; i < 3; i++)
            {
                float dot = n[i];
                if (MathF.Abs(dot) > FaceSupportThreshold)
                {
                    bool neg = dot < 0f;
                    count = 4;
                    type = Face;
                    V3 point = V3.Zero;
                    point[i] = he[i];
                    int iN = Next[i], iN2 = Next2[i];
                    for (int j = 0; j < 4; j++)
                    {
                        point[iN] = FaceSign[j, 0] * he[iN];
                        point[iN2] = FaceSign[j, 1] * he[iN2];
                        r[j] = neg ? -point : point;
                    }
                    if (neg)
                    {
                        V3 t = r[1];
                        r[1] = r[2];
                        r[2] = t;
                        t = r[0];
                        r[0] = r[3];
                        r[3] = t;
                    }
                    return;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                if (MathF.Abs(n[i]) < EdgeSupportThresholdLower)
                {
                    count = 2;
                    type = Edge;
                    int iN = Next[i], iN2 = Next2[i];
                    V3 point = he;
                    if (n[iN] < 0f)
                        point[iN] = -point[iN];
                    if (n[iN2] < 0f)
                        point[iN2] = -point[iN2];
                    r[0] = point;
                    point[i] = -point[i];
                    r[1] = point;
                    return;
                }
            }
            // use point
            r[0] = new V3(n.x < 0f ? -he.x : he.x, n.y < 0f ? -he.y : he.y, n.z < 0f ? -he.z : he.z);
            count = 1;
            type = Point;
        }

        // GodotCapsuleShape3D::get_supports (capsule space)
        static void CapsuleSupports(V3 n, float radius, float height, Span<V3> r, out int count, out int type)
        {
            float d = n.y;
            float h = (float)(height * 0.5 - radius); // half-height of the cylinder part
            if (h > 0f && MathF.Abs(d) < EdgeSupportThresholdLower)
            {
                // make it flat
                n.y = 0f;
                n = n.Normalized();
                n *= radius;
                count = 2;
                type = Edge;
                r[0] = n;
                r[0] = new V3(r[0].x, r[0].y + h, r[0].z);
                r[1] = n;
                r[1] = new V3(r[1].x, r[1].y - h, r[1].z);
            }
            else
            {
                n *= radius;
                n.y += d > 0f ? h : -h;
                count = 1;
                type = Point;
                r[0] = n;
            }
        }

        // Geometry3D::get_closest_point_to_segment_uncapped
        static V3 ClosestPointToSegmentUncapped(V3 point, V3 a, V3 b)
        {
            V3 p = point - a;
            V3 n = b - a;
            float l2 = n.LengthSquared();
            if (l2 < 1e-20f)
                return a; // both points are the same, just give any
            float d = n.Dot(p) / l2;
            return a + n * d;
        }

        // Plane(p1, p2, p3) with Godot's default clockwise winding
        static void PlaneFromPoints(V3 p1, V3 p2, V3 p3, out V3 normal, out float d)
        {
            normal = (p1 - p3).Cross(p1 - p2).Normalized();
            d = normal.Dot(p1);
        }
    }

    /// <summary>
    /// GJK's distance test as GodotCollisionSolver3D::solve_distance runs it for a capsule (or the capsule swept
    /// along a motion: GodotMotionShape3D, the motion in the capsule's space) against a box, the capsule through its
    /// body's basis as the engine's MinkowskiDiff takes it: Separated is GjkEpa2::Distance's answer (true: apart,
    /// false: touching, inside or GJK failed). Its tolerances decide "touching" as the engine's do.
    /// </summary>
    internal sealed class Gjk
    {
        const float GJK_MIN_DISTANCE = 0.0001f;
        const float GJK_ACCURACY = 0.0001f;
        const float GJK_DUPLICATED_EPS = 0.0001f;
        const int GJK_MAX_ITERATIONS = 128;
        const float GJK_SIMPLEX2_EPS = 0f, GJK_SIMPLEX3_EPS = 0f, GJK_SIMPLEX4_EPS = 0f;
        const int Valid = 0, Inside = 1, Failed = 2;
        static readonly int[] Imd3 = { 1, 2, 0 };

        // the support vertices (sSV) and the two simplices
        readonly V3[] svD = new V3[4], svW = new V3[4];
        readonly int[][] simC = { new int[4], new int[4] };
        readonly float[][] simP = { new float[4], new float[4] };
        readonly int[] simRank = new int[2];
        readonly int[] free = new int[4];
        int nfree;
        readonly V3[] lastw = new V3[4];
        readonly float[] weights = new float[4];
        readonly float[] sub2 = new float[2], sub3 = new float[3];

        // the shapes: the capsule (centre, basis, radius, height) swept by motion (in its own space), and the box
        V3 capC, motion;
        GodotBasis basis;
        float radius, height;
        Box box;
        // or another fighter's capsule (upright: centre, its body's basis, radius, height) in the box's place
        bool otherCapsule;
        V3 otherC;
        GodotBasis otherBasis;
        float otherR, otherH;

        /// <summary>
        /// The capsule at `capsuleCenter` in its body's `capsuleBasis`, swept by `localSweep` (GodotMotionShape3D's
        /// motion: the world motion through the inverse basis; zero for the capsule alone), against the box.
        /// </summary>
        public bool Separated(V3 capsuleCenter, in GodotBasis capsuleBasis, float capsuleRadius, float capsuleHeight, V3 localSweep, in Box b)
        {
            capC = capsuleCenter;
            basis = capsuleBasis;
            radius = capsuleRadius;
            height = capsuleHeight;
            motion = localSweep;
            box = b;
            otherCapsule = false;
            // gjk_epa_calculate_distance's guess: transform_B.origin - transform_A.origin
            return Evaluate(box.C - capC) == Valid;
        }

        /// <summary>The same against another fighter's capsule (upright, centre `c`, its body's basis `b`, radius `r`,
        /// full height `h`).</summary>
        public bool Separated(V3 capsuleCenter, in GodotBasis capsuleBasis, float capsuleRadius, float capsuleHeight, V3 localSweep,
            V3 c, in GodotBasis b, float r, float h)
        {
            capC = capsuleCenter;
            basis = capsuleBasis;
            radius = capsuleRadius;
            height = capsuleHeight;
            motion = localSweep;
            otherCapsule = true;
            otherC = c;
            otherBasis = b;
            otherR = r;
            otherH = h;
            return Evaluate(otherC - capC) == Valid;
        }

        // MinkowskiDiff::Support0: transform_A.xform(the capsule's support (GodotMotionShape3D: plus the motion along
        // it) for transform_A.basis.xform_inv(d), normalized)
        V3 Support0(V3 d)
        {
            V3 n = basis.XformInv(d).Normalized();
            float h = (float)(height * 0.5 - radius);
            V3 s = n * radius;
            s.y += s.y > 0f ? h : -h;
            if (n.Dot(motion) > 0f)
                s += motion;
            return basis.Xform(s) + capC;
        }

        // MinkowskiDiff::Support1: the box (or the other fighter's capsule)
        V3 Support1(V3 d)
        {
            if (otherCapsule)
            {
                // transform_B.xform(GodotCapsuleShape3D::get_support(transform_B.basis.xform_inv(d).normalized()))
                V3 n = otherBasis.XformInv(d).Normalized();
                float half = (float)(otherH * 0.5 - otherR);
                n *= otherR;
                n.y += n.y > 0f ? half : -half;
                return otherBasis.Xform(n) + otherC;
            }
            V3 l = box.DirToLocal(d).Normalized();
            return box.ToWorld(new V3(l.x < 0f ? -box.H.x : box.H.x, l.y < 0f ? -box.H.y : box.H.y, l.z < 0f ? -box.H.z : box.H.z));
        }

        void GetSupport(V3 d, int sv)
        {
            svD[sv] = d / d.Length();
            svW[sv] = Support0(svD[sv]) - Support1(-svD[sv]);
        }

        void AppendVertice(int s, V3 v)
        {
            int r = simRank[s];
            simP[s][r] = 0f;
            simC[s][r] = free[--nfree];
            simRank[s] = r + 1;
            GetSupport(v, simC[s][r]);
        }

        void RemoveVertice(int s)
        {
            free[nfree++] = simC[s][--simRank[s]];
        }

        int Evaluate(V3 guess)
        {
            int iterations = 0;
            float sqdist;
            float alpha = 0f;
            int clastw = 0;
            // initialize solver
            for (int i = 0; i < 4; i++)
                free[i] = i;
            nfree = 4;
            int current = 0;
            int status = Valid;
            // initialize simplex
            simRank[0] = 0;
            V3 ray = guess;
            float sqrl = ray.LengthSquared();
            AppendVertice(0, sqrl > 0f ? -ray : new V3(1f, 0f, 0f));
            simP[0][0] = 1f;
            ray = svW[simC[0][0]];
            for (int i = 0; i < 4; i++)
                lastw[i] = ray;
            do
            {
                int next = 1 - current;
                // check zero
                float rl = ray.Length();
                if (rl < GJK_MIN_DISTANCE)
                {
                    status = Inside; // touching or inside
                    break;
                }
                // append new vertice in -'v' direction
                AppendVertice(current, -ray);
                V3 w = svW[simC[current][simRank[current] - 1]];
                bool found = false;
                for (int i = 0; i < 4; i++)
                {
                    if ((w - lastw[i]).LengthSquared() < GJK_DUPLICATED_EPS)
                    {
                        found = true;
                        break;
                    }
                }
                if (found)
                {
                    RemoveVertice(current); // return old simplex
                    break;
                }
                lastw[clastw = (clastw + 1) & 3] = w;
                // check for termination
                float omega = ray.Dot(w) / rl;
                alpha = omega > alpha ? omega : alpha;
                if (((rl - alpha) - (GJK_ACCURACY * rl)) <= 0f)
                {
                    RemoveVertice(current); // return old simplex
                    break;
                }
                // reduce simplex
                uint mask = 0;
                int[] cs = simC[current];
                switch (simRank[current])
                {
                    case 2:
                        sqdist = Project(svW[cs[0]], svW[cs[1]], weights, ref mask);
                        break;
                    case 3:
                        sqdist = Project(svW[cs[0]], svW[cs[1]], svW[cs[2]], weights, ref mask);
                        break;
                    default:
                        sqdist = Project(svW[cs[0]], svW[cs[1]], svW[cs[2]], svW[cs[3]], weights, ref mask);
                        break;
                }
                if (sqdist >= 0f)
                {
                    // valid
                    simRank[next] = 0;
                    ray = V3.Zero;
                    int from = current;
                    current = next;
                    for (int i = 0, ni = simRank[from]; i < ni; ++i)
                    {
                        if ((mask & (1u << i)) != 0)
                        {
                            simC[next][simRank[next]] = simC[from][i];
                            simP[next][simRank[next]++] = weights[i];
                            ray += svW[simC[from][i]] * weights[i];
                        }
                        else
                        {
                            free[nfree++] = simC[from][i];
                        }
                    }
                    if (mask == 15)
                        status = Inside;
                }
                else
                {
                    RemoveVertice(current); // return old simplex
                    break;
                }
                status = ++iterations < GJK_MAX_ITERATIONS ? status : Failed;
            } while (status == Valid);
            return status;
        }

        static float Det(V3 a, V3 b, V3 c) =>
            a.y * b.z * c.x + a.z * b.x * c.y - a.x * b.z * c.y - a.y * b.x * c.z + a.x * b.y * c.z - a.z * b.y * c.x;

        static float Project(V3 a, V3 b, float[] w, ref uint m)
        {
            V3 d = b - a;
            float l = d.LengthSquared();
            if (l > GJK_SIMPLEX2_EPS)
            {
                float t = l > 0f ? -a.Dot(d) / l : 0f;
                if (t >= 1f)
                {
                    w[0] = 0f;
                    w[1] = 1f;
                    m = 2;
                    return b.LengthSquared();
                }
                if (t <= 0f)
                {
                    w[0] = 1f;
                    w[1] = 0f;
                    m = 1;
                    return a.LengthSquared();
                }
                w[1] = t;
                w[0] = 1f - t;
                m = 3;
                return (a + d * t).LengthSquared();
            }
            return -1f;
        }

        float Project(V3 a, V3 b, V3 c, float[] w, ref uint m)
        {
            V3 dl0 = a - b, dl1 = b - c, dl2 = c - a;
            V3 n = dl0.Cross(dl1);
            float l = n.LengthSquared();
            if (l > GJK_SIMPLEX3_EPS)
            {
                float mindist = -1f;
                sub2[0] = 0f;
                sub2[1] = 0f;
                uint subm = 0;
                for (int i = 0; i < 3; ++i)
                {
                    V3 vi = i == 0 ? a : i == 1 ? b : c;
                    V3 dli = i == 0 ? dl0 : i == 1 ? dl1 : dl2;
                    if (vi.Dot(dli.Cross(n)) > 0f)
                    {
                        int j = Imd3[i];
                        V3 vj = j == 0 ? a : j == 1 ? b : c;
                        float subd = Project(vi, vj, sub2, ref subm);
                        if (mindist < 0f || subd < mindist)
                        {
                            mindist = subd;
                            m = ((subm & 1) != 0 ? 1u << i : 0u) + ((subm & 2) != 0 ? 1u << j : 0u);
                            w[i] = sub2[0];
                            w[j] = sub2[1];
                            w[Imd3[j]] = 0f;
                        }
                    }
                }
                if (mindist < 0f)
                {
                    float d = a.Dot(n);
                    float s = MathF.Sqrt(l);
                    V3 p = n * (d / l);
                    mindist = p.LengthSquared();
                    m = 7;
                    w[0] = dl1.Cross(b - p).Length() / s;
                    w[1] = dl2.Cross(c - p).Length() / s;
                    w[2] = 1f - (w[0] + w[1]);
                }
                return mindist;
            }
            return -1f;
        }

        float Project(V3 a, V3 b, V3 c, V3 d, float[] w, ref uint m)
        {
            V3 dl0 = a - d, dl1 = b - d, dl2 = c - d;
            float vl = Det(dl0, dl1, dl2);
            bool ng = (vl * a.Dot((b - c).Cross(a - b))) <= 0f;
            if (ng && MathF.Abs(vl) > GJK_SIMPLEX4_EPS)
            {
                float mindist = -1f;
                sub3[0] = 0f;
                sub3[1] = 0f;
                sub3[2] = 0f;
                uint subm = 0;
                for (int i = 0; i < 3; ++i)
                {
                    int j = Imd3[i];
                    V3 dli = i == 0 ? dl0 : i == 1 ? dl1 : dl2;
                    V3 dlj = j == 0 ? dl0 : j == 1 ? dl1 : dl2;
                    float s = vl * d.Dot(dli.Cross(dlj));
                    if (s > 0f)
                    {
                        V3 vi = i == 0 ? a : i == 1 ? b : c;
                        V3 vj = j == 0 ? a : j == 1 ? b : c;
                        float subd = Project(vi, vj, d, sub3, ref subm);
                        if (mindist < 0f || subd < mindist)
                        {
                            mindist = subd;
                            m = ((subm & 1) != 0 ? 1u << i : 0u) + ((subm & 2) != 0 ? 1u << j : 0u) + ((subm & 4) != 0 ? 8u : 0u);
                            w[i] = sub3[0];
                            w[j] = sub3[1];
                            w[Imd3[j]] = 0f;
                            w[3] = sub3[2];
                        }
                    }
                }
                if (mindist < 0f)
                {
                    mindist = 0f;
                    m = 15;
                    w[0] = Det(c, b, d) / vl;
                    w[1] = Det(a, c, d) / vl;
                    w[2] = Det(b, a, d) / vl;
                    w[3] = 1f - (w[0] + w[1] + w[2]);
                }
                return mindist;
            }
            return -1f;
        }
    }
}
