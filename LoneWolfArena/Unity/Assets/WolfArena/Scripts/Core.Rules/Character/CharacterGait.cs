// Chars lane: character_model.gd's gait (gait_speeds, gait_weight, gait_scale, the locomotion's constants), fighter.gd's
// local velocity for update_locomotion, and the weights of the AnimationTree's blend spaces as Godot 4.7 computes them
// (AnimationNodeBlendSpace2D / 1D, BLEND_MODE_INTERPOLATED). Engine-free: CharacterAnimTree uses them and the tests
// check them under dotnet.
// Ported from the Godot Engine (the weights of AnimationNodeBlendSpace2D::_process with
// AnimationNodeBlendSpace2D::_blend_triangle, of AnimationNodeBlendSpace1D::_process, and Geometry2D::is_point_in_triangle,
// Geometry2D::get_closest_point_to_segment: scene/animation/animation_blend_space_2d.cpp, animation_blend_space_1d.cpp,
// core/math/geometry_2d.h), MIT: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c)
// 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Character
{
    /// character_model.gd's locomotion constants and its gait functions.
    public static class CharacterGait
    {
        public const double RUN_AUTHORED = 2.0;         // speed (m/s) the run_* cycles were authored at
        public const double RUNX_AUTHORED = 5.0;        // the long-stride runx_* cycles (the tree's runs when they exist)
        public const double CROUCH_AUTHORED = 1.0;
        public const double PRONE_AUTHORED = 0.30;
        public const double GAIT_SCALE_MAX = 3.5;       // no cycle plays faster than this many times its own pace;
        public const double CRAWL_SCALE_MAX = 4.8;      // the crawl's clip creeps, so it may more (3.9 for a rifle's 1.17 m/s, 4.7 for the fists')
        public const double SPRINT_AUTHORED = 5.5;      // sprint_fwd's speed: the sprint's time scale is speed / this
        public const double READY_HOLD = 0.25;          // s the gun stays up after a shot (then down across the chest),
        public const double ROW_GAP = 1.0;              // and between shots no farther apart than this (s)
        public const double ROW_HOLD = 1.2;             // for so many times as long as it was from one to the next
        public const double SPRINT_HOLD = 0.2;          // s it stays up after a shot when he sprints on
        public const double STEP_OFF = 0.62;            // of the legs' cycle: where a run begins out of a stand. The right foot, the one behind,
                                                        // pushes him off and is far behind him as he dives into it; the left one lands first
        public const double SPRINT_IN = 8.0;            // 1 / s: the sprint's own legs come in an eighth of a second (4 a second in the Godot game),
        public const double SPRINT_OUT = 6.0;           // and go in a sixth
        public const double RAISE_TIME = 0.10;          // s from low to the shoulder for a shot or an aim,
        public const double READY_TIME = 0.25;          // and with no shot yet (a crouch walk, a jump)
        public const double LOWER_TIME = 0.18;          // s from the shoulder down
        public const double SNEAKS = 0.3;               // m/s in a crouch from which the gun is at the shoulder,
        public const double SNEAKS_NOT = 0.15;          // and under which it goes down again
        public const double JUMP_FALL = 0.55;           // jump_air's fall part: where a walk off an edge starts it
        public const double CROUCH_TIME = 1.0 / 7.0;    // s down to a crouch, and up from it
        public const double PRONE_UP_MAX_SPEED = 0.8;   // prone_up plays when getting up slower than this
        public const double PRONE_TIME = 0.40;          // s down to the floor, and up from it in motion
        public const double PRONE_LOW = 0.6;            // the gun is low until he is so far down
        public const double HAND_FROM = 0.1, HAND_TO = 0.82;    // his left hand is off the gun, to the floor, from here to there,
        public const double HAND_UP = 0.55;             // and for so much of his way up again;
        public const double HAND_TIME = 0.19;           // s it takes from the gun to the floor and back,
        public const double HAND_NEAR = 0.10;           // from the gun of a man who lies, and back to it for a shot
        public const double HAND_SHOT = 0.15;
        public const double PRONE_UP_TIME = 0.5;        // s prone_up is drawn in (the clip has 1.0)
        public const double PRONE_UP_FROM = 0.9;        // he lies, this much of the way down, when prone_up gets him up
        public const double KNEEL = 0.8;                // how far the knees bend on the way down and up
        public const double KNEEL_FADE = 0.12;          // s in which prone_up takes that over, and gives it back when it is cut short
        public const double FULL_BLEND = 0.6;           // share of the stance's speed at which its cycle has full weight
        public const double LAND_TIME = 0.15;           // s the knees give after a fall
        public const double LAND_MIN_AIR = 0.22;        // s: shorter ones do not count
        public const double LAND_FULL_AIR = 0.7;        // s off the floor (a jump's) from which they give all of it:
        public const double LAND_STILL = 0.35;          // of the way down to a crouch, standing still,
        public const double LAND_RUN = 0.27;            // and at LAND_RUN_SPEED (m/s) and faster
        public const double LAND_RUN_SPEED = 3.0;
        public const double FLINCH_GAP = 0.35;          // s between two hit flinches (automatic fire does not lock the arms)

        /// gait_speeds(): the speed (m/s) a stance's moving cycle was authored at (x), and the speed from which it has
        /// the full blend weight (y). (Godot's Vector2: floats.)
        public static GVec2 GaitSpeeds(Stance stance, double runAuthored)
        {
            switch (stance)
            {
                case Stance.Crouch:
                    return new GVec2((float)CROUCH_AUTHORED, (float)(FighterMotion.CROUCH_SPEED * FULL_BLEND));
                case Stance.Prone:
                    return new GVec2((float)PRONE_AUTHORED, (float)PRONE_AUTHORED);
            }
            return new GVec2((float)runAuthored, (float)(FighterMotion.RUN_SPEED * FULL_BLEND));
        }

        /// gait_weight(): the moving cycle's share of the blend at a speed (the rest is the idle).
        public static double GaitWeight(double speed, Stance stance, double runAuthored) =>
            GMath.Clampf(speed / GaitSpeeds(stance, runAuthored).y, 0.0, 1.0);

        /// gait_scale(): the moving cycle's time scale. Weight x scale x authored speed = speed, so the feet neither
        /// slide nor skate; close to standstill it eases back to 1 (the idle's own pace). `lies`: how far he is down on the
        /// floor (0 to 1): the crawl's legs come to their pace on the way down and lose it on the way up, and only who lies
        /// there whole crawls faster than GAIT_SCALE_MAX.
        public static double GaitScale(double speed, Stance stance, double runAuthored, double lies = 1.0)
        {
            GVec2 g = GaitSpeeds(stance, runAuthored);
            double most = stance != Stance.Prone ? GAIT_SCALE_MAX : lies >= 1.0 ? CRAWL_SCALE_MAX : GMath.Lerp(1.0, GAIT_SCALE_MAX, lies);
            return GMath.Lerp(1.0, GMath.Minf(GMath.Maxf(speed, g.y) / g.x, most), GMath.Clampf(speed / 0.4, 0.0, 1.0));
        }

        /// fighter.gd _physics_process: Basis(Vector3.UP, drawn_yaw()).inverse() * velocity as
        /// Vector2(local_v.x, -local_v.z): x to the model's right, y forward (m/s).
        public static GVec2 LocalVelocity(GVec3 velocity, double yaw)
        {
            double c = Math.Cos(yaw), s = Math.Sin(yaw);
            double x = c * velocity.x - s * velocity.z;
            double z = s * velocity.x + c * velocity.z;
            return new GVec2((float)x, (float)-z);
        }
    }

    /// The weights of Godot 4.7's blend spaces (BLEND_MODE_INTERPOLATED), allocation-free.
    public static class GodotBlendSpace
    {
        /// The points of character_model.gd's loco and crouch spaces, in the order they are added: the idle at the centre,
        /// then fwd (0, 1), back (0, -1), left (-1, 0) and right (1, 0).
        public static readonly GVec2[] Diamond =
        {
            new GVec2(0f, 0f), new GVec2(0f, 1f), new GVec2(0f, -1f), new GVec2(-1f, 0f), new GVec2(1f, 0f),
        };

        /// Delaunay2D's triangulation of the Diamond (auto_triangles): the four quadrants round the centre, three point
        /// indices each.
        public static readonly int[] DiamondTriangles = { 0, 1, 4, 0, 4, 2, 0, 2, 3, 0, 3, 1 };

        /// AnimationNodeBlendSpace2D::_process's weights: the barycentric weights in the triangle that holds `pos`, else
        /// those of the closest point on the triangles' edges; every other point 0. `weights` gets one per point.
        public static void Weights2D(GVec2 pos, GVec2[] points, int[] triangles, float[] weights)
        {
            Array.Clear(weights, 0, points.Length);
            int triCount = triangles.Length / 3;
            int blendTriangle = -1;
            float w0 = 0f, w1 = 0f, w2 = 0f;
            bool first = true;
            GVec2 best = GVec2.ZERO;
            for (int i = 0; i < triCount; i++)
            {
                GVec2 a = points[triangles[i * 3]], b = points[triangles[i * 3 + 1]], c = points[triangles[i * 3 + 2]];
                if (InTriangle(pos, a, b, c))
                {
                    blendTriangle = i;
                    BlendTriangle(pos, a, b, c, out w0, out w1, out w2);
                    break;
                }
                for (int j = 0; j < 3; j++)
                {
                    GVec2 sa = j == 0 ? a : j == 1 ? b : c;
                    GVec2 sb = j == 0 ? b : j == 1 ? c : a;
                    GVec2 closest = ClosestPointToSegment(pos, sa, sb);
                    if (first || closest.DistanceTo(pos) < best.DistanceTo(pos))
                    {
                        best = closest;
                        blendTriangle = i;
                        first = false;
                        float d = sa.DistanceTo(sb);
                        float wj, wj1;
                        if (d == 0f)
                        {
                            wj = 1f;
                            wj1 = 0f;
                        }
                        else
                        {
                            float t = sa.DistanceTo(closest) / d;
                            wj = 1f - t;
                            wj1 = t;
                        }
                        // blend_weights[j] = wj, [(j + 1) % 3] = wj1, [(j + 2) % 3] = 0
                        if (j == 0) { w0 = wj; w1 = wj1; w2 = 0f; }
                        else if (j == 1) { w1 = wj; w2 = wj1; w0 = 0f; }
                        else { w2 = wj; w0 = wj1; w1 = 0f; }
                    }
                }
            }
            if (blendTriangle < 0)
                return;
            weights[triangles[blendTriangle * 3]] = w0;
            weights[triangles[blendTriangle * 3 + 1]] = w1;
            weights[triangles[blendTriangle * 3 + 2]] = w2;
        }

        /// AnimationNodeBlendSpace1D::_process's weights: the closest point below and above `pos` share the weight
        /// linearly; past the ends the end point has it all.
        public static void Weights1D(double pos, float[] points, float[] weights)
        {
            Array.Clear(weights, 0, points.Length);
            int lower = -1, higher = -1;
            float posLower = 0f, posHigher = 0f;
            for (int i = 0; i < points.Length; i++)
            {
                float p = points[i];
                if (p <= pos)
                {
                    if (lower == -1 || p > posLower)
                    {
                        lower = i;
                        posLower = p;
                    }
                }
                else if (higher == -1 || p < posHigher)
                {
                    higher = i;
                    posHigher = p;
                }
            }
            if (lower == -1 && higher != -1)
            {
                weights[higher] = 1f;
            }
            else if (higher == -1)
            {
                if (lower != -1)
                    weights[lower] = 1f;
            }
            else
            {
                float between = posHigher - posLower;
                float inBetween = (float)(pos - posLower);
                float t = inBetween / between;
                weights[lower] = 1f - t;
                weights[higher] = t;
            }
        }

        /// Geometry2D::is_point_in_triangle.
        static bool InTriangle(GVec2 s, GVec2 a, GVec2 b, GVec2 c)
        {
            GVec2 an = a - s, bn = b - s, cn = c - s;
            bool orientation = an.Cross(bn) > 0f;
            if ((bn.Cross(cn) > 0f) != orientation)
                return false;
            return (cn.Cross(an) > 0f) == orientation;
        }

        /// Geometry2D::get_closest_point_to_segment.
        static GVec2 ClosestPointToSegment(GVec2 point, GVec2 a, GVec2 b)
        {
            GVec2 p = point - a;
            GVec2 n = b - a;
            float l2 = n.LengthSquared();
            if (l2 < 1e-20f)
                return a;
            float d = n.Dot(p) / l2;
            if (d <= 0f)
                return a;
            if (d >= 1f)
                return b;
            return a + n * d;
        }

        /// AnimationNodeBlendSpace2D::_blend_triangle: barycentric weights (a point on a corner takes it all).
        static void BlendTriangle(GVec2 pos, GVec2 a, GVec2 b, GVec2 c, out float u, out float v, out float w)
        {
            if (pos.IsEqualApprox(a)) { u = 1f; v = 0f; w = 0f; return; }
            if (pos.IsEqualApprox(b)) { u = 0f; v = 1f; w = 0f; return; }
            if (pos.IsEqualApprox(c)) { u = 0f; v = 0f; w = 1f; return; }
            GVec2 v0 = b - a, v1 = c - a, v2 = pos - a;
            float d00 = v0.Dot(v0), d01 = v0.Dot(v1), d11 = v1.Dot(v1), d20 = v2.Dot(v0), d21 = v2.Dot(v1);
            float denom = d00 * d11 - d01 * d01;
            if (denom == 0f)
            {
                u = 1f; v = 0f; w = 0f;
                return;
            }
            v = (d11 * d20 - d01 * d21) / denom;
            w = (d00 * d21 - d01 * d20) / denom;
            u = 1f - v - w;
        }
    }
}
