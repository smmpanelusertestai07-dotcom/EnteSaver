// Ported from Godot 4.7.2: CharacterBody3D::move_and_slide in grounded mode with its floor snap and collision
// directions (scene/3d/physics/character_body_3d.cpp), PhysicsBody3D::move_and_collide
// (scene/3d/physics/physics_body_3d.cpp) and GodotSpace3D::test_body_motion (servers/physics_3d/godot_space_3d.cpp:
// free the body from what it overlaps, sweep it, take the contacts with the margin, shape by shape), for a body of a
// vertical capsule and its prone pads among static boxes and the other fighters' capsules and pads, in single
// precision as the engine runs them. Altered from the originals: C#, without the moving platforms, the floating mode,
// the constant speed and the locked axes (fighter.gd uses none of them).
// Godot Engine: Copyright (c) 2014-present Godot Engine contributors; Copyright (c) 2007-2014 Juan Linietsky,
// Ariel Manzur. MIT licence (its text: GodotCollision.cs).
using System;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>PhysicsServer3D::MotionResult: travel, remainder, the fractions and the contacts (deepest first).</summary>
    internal sealed class MotionResult
    {
        public V3 Travel, Remainder;
        public float SafeFraction, UnsafeFraction;
        public int Count;
        public readonly RestContact[] Collisions = new RestContact[GodotBody.MaxCollisions];
    }

    /// <summary>
    /// A CharacterBody3D with fighter.gd's settings (setup_fighter and Godot's defaults) moving through a
    /// MotionWorld: the body's place, its capsule and its collision state, and the engine's steps over them.
    /// </summary>
    internal sealed class GodotBody
    {
        public const int MaxCollisions = 6;          // move_and_slide asks for 6 (2 walls x 2 + 2 for the floor)
        const int SnapCollisions = 4;                 // apply_floor_snap asks for 4

        // CharacterBody3D as fighter.gd sets it up (the rest Godot's defaults)
        public const float Margin = 0.001f;                                       // safe_margin
        public const float FloorSnapLength = 0.35f;                               // fighter.gd
        public static readonly float FloorMaxAngle = (float)(50.0 * (Math.PI / 180.0)); // fighter.gd: deg_to_rad(50)
        public static readonly float WallMinSlideAngle = 15f * (float)(Math.PI / 180.0); // deg_to_rad((real_t)15.0)
        const int MaxSlides = 6;
        const bool FloorStopOnSlope = true;
        const bool FloorBlockOnWall = true;
        const bool SlideOnCeiling = true;
        const double FloorAngleThreshold = 0.01;                                  // FLOOR_ANGLE_THRESHOLD
        const double TestMotionMarginMinValue = 0.0001;
        const double TestMotionMinContactDepthFactor = 0.05;

        // CollisionState bits
        const int FloorBit = 1, WallBit = 2, CeilingBit = 4;

        readonly MotionWorld world;
        readonly PairSink pairs = new PairSink();
        readonly RestSink rest = new RestSink();
        readonly Gjk gjk = new Gjk();
        readonly MotionResult slideResult = new MotionResult();
        readonly MotionResult snapResult = new MotionResult();
        int[] culled = new int[16];

        // the body: its place (the feet), its basis (rotation.y = aim_yaw: the engine tests its capsule through it),
        // its capsule and its collision state
        public V3 Pos;
        public GodotBasis Basis = GodotBasis.Identity;
        public float Radius, Height, ColliderY;
        public bool Floor, Wall, Ceiling;
        public V3 FloorNormal, WallNormal, CeilingNormal;

        // The other fighters' shapes this body meets (fighter.gd: LAYER_BODY in its collision_mask; MeetsBodies: with
        // bodies_on, as bodies_on false is the match server's motion.js step, the capsule's alone): the body's own
        // roster id (SelfId, 0: none), and for this move_and_slide each other living body's capsule where the engine has
        // it (BodyRoster.EngineAt: where its last physics step left it, turned as it left it), its radius and height
        // by its stance now, then its prone pads (the same transform's, at their places as last posed): each a capsule
        // (centre, basis, radius, height).
        public int SelfId;
        public bool MeetsBodies;

        // The layers of boxes this body meets (its collision_mask without LAYER_BODY, whose fighters are no boxes):
        // a living body's fighter.gd collision_mask (LAYER_WORLD | LAYER_SHIELD, MotionWorld.BodyMask); a dead one's
        // the map alone (fighter.gd die(): collision_mask = LAYER_WORLD, so a corpse never meets a wall put over it).
        public int Mask = MotionWorld.BodyMask;
        int others;
        V3[] otherC = new V3[8];
        GodotBasis[] otherB = new GodotBasis[8];
        float[] otherR = new float[8], otherH = new float[8];

        // The body's prone pads (fighter.gd _pads: CollisionShape3D children of the body, round capsules of PRONE_PAD_R
        // as tall as they are wide, on while it lies with bodies_on): how many (0 or 3) and their places in the body's
        // own space as _pose_pads put them (FighterBodies.PosePads). The engine takes them as the body's shapes 1 .. 3
        // after its capsule (shape 0), each freed, swept and rested as test_body_motion takes a body's shapes.
        public int PadCount;
        public readonly V3[] PadLocal = new V3[3];
        static readonly float PadR = (float)FighterBodies.PRONE_PAD_R, PadH = (float)(FighterBodies.PRONE_PAD_R * 2.0);

        public GodotBody(MotionWorld world)
        {
            this.world = world;
        }

        public void Reserve(int boxes)
        {
            if (culled.Length < boxes)
                Array.Resize(ref culled, Math.Max(boxes, culled.Length * 2));
        }

        V3 CapsuleCenter(V3 bodyPos) => new V3(bodyPos.x, ColliderY + bodyPos.y, bodyPos.z);

        // the body's shape j (0: its capsule; 1 .. PadCount: its pads) with its feet at bodyPos: the centre (body_transform
        // * get_shape_transform(j): the basis' xform of the shape's place plus the body's), radius and height; each is
        // turned as the body (a shape's own basis is the identity)
        V3 ShapeCenter(int j, V3 bodyPos) => j == 0 ? CapsuleCenter(bodyPos) : Basis.Xform(PadLocal[j - 1]) + bodyPos;
        float ShapeRadius(int j) => j == 0 ? Radius : PadR;
        float ShapeHeight(int j) => j == 0 ? Height : PadH;

        // the roster's other bodies on the fighters' layer (the living, and one that died this physics frame:
        // BodyRoster.OnBodyLayer; not the other phone's fighter, which is on a layer of its own that is in no fighter's
        // mask, fighter.gd LAYER_PUPPET), their shapes as the engine has them (no allocation once the arrays hold them)
        void GatherOthers()
        {
            others = 0;
            BodyRoster roster = world.Bodies;
            for (int id = 1; id < roster.Top; id++)
            {
                BodyEntry e = roster.Entries[id];
                if (e == null || !e.Used || id == SelfId || e.PlacedByNet || !roster.OnBodyLayer(e))
                    continue;
                float h = (float)FighterMotion.StanceHeight(e.Stance);
                V3 at = roster.EngineAt(e);
                GodotBasis b = roster.EngineBasisOf(e);
                AddOther(new V3(at.x, at.y + h * 0.5f, at.z), b, (float)FighterMotion.StanceRadius(e.Stance), h);   // (the collider's position.y: height / 2)
                for (int i = 0; i < e.Pads; i++)
                    AddOther(b.Xform(e.PadLocal[i]) + at, b, PadR, PadH);
            }
        }

        void AddOther(V3 c, in GodotBasis b, float r, float h)
        {
            if (others == otherC.Length)
            {
                Array.Resize(ref otherC, others * 2);
                Array.Resize(ref otherR, others * 2);
                Array.Resize(ref otherH, others * 2);
                Array.Resize(ref otherB, others * 2);
            }
            otherC[others] = c;
            otherB[others] = b;
            otherR[others] = r;
            otherH[others] = h;
            others++;
        }

        // whether the other shape k's box meets the box of a shape of the body (radius r, height h) from centre c0 to
        // c1, grown by `grow`
        bool NearOther(int k, V3 c0, V3 c1, float grow, float r, float h)
        {
            float rx = r + grow + otherR[k], ry = h * 0.5f + grow + otherH[k] * 0.5f;
            V3 o = otherC[k];
            return o.x >= MathF.Min(c0.x, c1.x) - rx && o.x <= MathF.Max(c0.x, c1.x) + rx
                && o.y >= MathF.Min(c0.y, c1.y) - ry && o.y <= MathF.Max(c0.y, c1.y) + ry
                && o.z >= MathF.Min(c0.z, c1.z) - rx && o.z <= MathF.Max(c0.z, c1.z) + rx;
        }

        // the box round all the body's shapes with its feet at bodyPos, grown by `grow` (test_body_motion's body_aabb)
        void BodyBounds(V3 bodyPos, float grow, out V3 lo, out V3 hi)
        {
            lo = new V3(float.MaxValue, float.MaxValue, float.MaxValue);
            hi = new V3(float.MinValue, float.MinValue, float.MinValue);
            for (int j = 0; j <= PadCount; j++)
            {
                V3 c = ShapeCenter(j, bodyPos);
                float r = ShapeRadius(j) + grow, h = ShapeHeight(j) * 0.5f + grow;
                lo = new V3(MathF.Min(lo.x, c.x - r), MathF.Min(lo.y, c.y - h), MathF.Min(lo.z, c.z - r));
                hi = new V3(MathF.Max(hi.x, c.x + r), MathF.Max(hi.y, c.y + h), MathF.Max(hi.z, c.z + r));
            }
        }

        int CullAround(V3 bodyPos, float grow)
        {
            BodyBounds(bodyPos, grow, out V3 lo, out V3 hi);
            return world.Cull(lo, hi, Mask, culled);
        }

        // ------------------------------------------------------------------ GodotSpace3D::test_body_motion

        bool TestBodyMotion(V3 from, V3 motion, float pMargin, int maxCollisions, MotionResult r, bool recoveryAsCollision = true)
        {
            r.Travel = V3.Zero;
            r.Remainder = V3.Zero;
            r.SafeFraction = 0f;
            r.UnsafeFraction = 0f;
            r.Count = 0;

            float margin = (float)Math.Max(pMargin, TestMotionMarginMinValue);
            float minContactDepth = (float)(margin * TestMotionMinContactDepthFactor);
            float motionLength = motion.Length();
            V3 bodyPos = from;
            bool recovered = false;
            Box[] boxes = world.Boxes;
            int shapes = 1 + PadCount;     // (the capsule, then the pads: the body's shapes in their order)

            // STEP 1, FREE BODY IF STUCK
            int recoverAttempts = 4;
            do
            {
                pairs.Count = 0;
                bool collided = false;
                int amount = CullAround(bodyPos, margin);
                for (int j = 0; j < shapes; j++)
                {
                    V3 c = ShapeCenter(j, bodyPos);
                    float sr = ShapeRadius(j), sh = ShapeHeight(j);
                    for (int i = 0; i < amount; i++)
                    {
                        pairs.Box = culled[i];
                        if (BoxCapsuleSat.Solve(boxes[culled[i]], c, Basis, sr, sh, margin, pairs))
                            collided = pairs.Count > 0;
                    }
                    for (int k = 0; k < others; k++)
                    {
                        if (!NearOther(k, c, c, margin, sr, sh))
                            continue;
                        pairs.Box = -1 - k;
                        if (BoxCapsuleSat.SolveCapsules(c, Basis, sr, sh, margin, otherC[k], otherB[k], otherR[k], otherH[k], pairs))
                            collided = pairs.Count > 0;
                    }
                }
                if (!collided)
                    break;
                recovered = true;
                V3 recoverMotion = V3.Zero;
                for (int i = 0; i < pairs.Count; i++)
                {
                    V3 a = pairs.A[i], b = pairs.B[i];
                    // compute plane on b towards a
                    V3 n = (a - b).Normalized();
                    float d = n.Dot(b);
                    // compute depth on recovered motion
                    float depth = n.Dot(a + recoverMotion) - d;
                    if (depth > minContactDepth + GodotMath.CMP_EPSILON)
                        recoverMotion -= n * (depth - minContactDepth) * 0.4f; // only recover if there is penetration
                }
                if (recoverMotion.Same(V3.Zero))
                    break;
                bodyPos += recoverMotion;
                recoverAttempts--;
            } while (recoverAttempts > 0);

            // STEP 2 ATTEMPT MOTION: each shape swept on its own, the body's fractions the least shape's
            float safe = 1f, unsafeFraction = 1f;
            int bestShape = -1;
            {
                BodyBounds(bodyPos, margin, out V3 lo0, out V3 hi0);
                V3 lo = new V3(MathF.Min(lo0.x, lo0.x + motion.x), MathF.Min(lo0.y, lo0.y + motion.y), MathF.Min(lo0.z, lo0.z + motion.z));
                V3 hi = new V3(MathF.Max(hi0.x, hi0.x + motion.x), MathF.Max(hi0.y, hi0.y + motion.y), MathF.Max(hi0.z, hi0.z + motion.z));
                int amount = world.Cull(lo, hi, Mask, culled);
                // (every shape is turned as the body: its own space is the body's)
                GodotBasis toShape = Basis.Inverse();
                for (int j = 0; j < shapes; j++)
                {
                    V3 c0 = ShapeCenter(j, bodyPos);
                    V3 c1 = c0 + motion;
                    float sr = ShapeRadius(j), sh = ShapeHeight(j);
                    // The swept shape keeps the fraction last tried when the next box is tested "all the way" (as Godot:
                    // mshape.motion is set once for the shape before the boxes and each search leaves its last fraction
                    // in it), in the shape's own space: body_shape_xform_inv.basis.xform(motion).
                    V3 sweep = toShape.Xform(motion);
                    bool stuck = false;
                    float bestSafe = 1f, bestUnsafe = 1f;
                    for (int i = 0; i < amount; i++)
                    {
                        ref Box box = ref boxes[culled[i]];
                        // does it collide if going all the way?
                        if (gjk.Separated(c0, Basis, sr, sh, sweep, box))
                            continue;
                        if (!gjk.Separated(c0, Basis, sr, sh, V3.Zero, box))
                        {
                            stuck = true;
                            break;
                        }
                        // just do kinematic solving
                        float low = 0f, high = 1f, coeff = 0.5f;
                        for (int k = 0; k < 8; k++)
                        {
                            float fraction = low + (high - low) * coeff;
                            sweep = toShape.Xform(motion * fraction);
                            if (!gjk.Separated(c0, Basis, sr, sh, sweep, box))
                            {
                                high = fraction;
                                // when alternating or first iteration, use dichotomy; colliding again: converge faster towards low
                                coeff = k == 0 || low > 0f ? 0.5f : 0.25f;
                            }
                            else
                            {
                                low = fraction;
                                // when alternating or first iteration, use dichotomy; not colliding again: towards high
                                coeff = k == 0 || high < 1f ? 0.5f : 0.75f;
                            }
                        }
                        if (low < bestSafe)
                        {
                            bestSafe = low;
                            bestUnsafe = high;
                        }
                    }
                    for (int k = 0; k < others && !stuck; k++)
                    {
                        if (!NearOther(k, c0, c1, margin, sr, sh))
                            continue;
                        if (gjk.Separated(c0, Basis, sr, sh, sweep, otherC[k], otherB[k], otherR[k], otherH[k]))
                            continue;
                        if (!gjk.Separated(c0, Basis, sr, sh, V3.Zero, otherC[k], otherB[k], otherR[k], otherH[k]))
                        {
                            stuck = true;
                            break;
                        }
                        float low = 0f, high = 1f, coeff = 0.5f;
                        for (int n = 0; n < 8; n++)
                        {
                            float fraction = low + (high - low) * coeff;
                            sweep = toShape.Xform(motion * fraction);
                            if (!gjk.Separated(c0, Basis, sr, sh, sweep, otherC[k], otherB[k], otherR[k], otherH[k]))
                            {
                                high = fraction;
                                coeff = n == 0 || low > 0f ? 0.5f : 0.25f;
                            }
                            else
                            {
                                low = fraction;
                                coeff = n == 0 || high < 1f ? 0.5f : 0.75f;
                            }
                        }
                        if (low < bestSafe)
                        {
                            bestSafe = low;
                            bestUnsafe = high;
                        }
                    }
                    if (stuck)
                    {
                        safe = 0f;
                        unsafeFraction = 0f;
                        bestShape = j;      // (sadly it's the best)
                        break;
                    }
                    if (bestSafe == 1f)
                        continue;
                    if (bestSafe < safe)
                    {
                        safe = bestSafe;
                        unsafeFraction = bestUnsafe;
                        bestShape = j;
                    }
                }
            }

            // the rest info in unsafe advance (recovery_as_collision: move_and_slide's motions also report recovery
            // contacts; a script's move_and_collide does not), of the shape the sweep stopped at (or all of them)
            bool collidedResult = false;
            if ((recoveryAsCollision && recovered) || safe < 1f)
            {
                if (safe >= 1f)
                    bestShape = -1;     // no best shape with cast, reset to -1
                V3 ugt = bodyPos + motion * unsafeFraction;
                // allowed depth can't be lower than motion length, in order to handle contacts at low speed
                rest.Reset(maxCollisions, MathF.Min(motionLength, minContactDepth));
                int amount = CullAround(ugt, margin);
                int fromShape = bestShape != -1 ? bestShape : 0;
                int toShape = bestShape != -1 ? bestShape + 1 : shapes;
                for (int j = fromShape; j < toShape; j++)
                {
                    V3 c = ShapeCenter(j, ugt);
                    float sr = ShapeRadius(j), sh = ShapeHeight(j);
                    for (int i = 0; i < amount; i++)
                    {
                        rest.Box = culled[i];
                        BoxCapsuleSat.Solve(boxes[culled[i]], c, Basis, sr, sh, margin, rest);
                    }
                    for (int k = 0; k < others; k++)
                    {
                        if (!NearOther(k, c, c, margin, sr, sh))
                            continue;
                        rest.Box = -1 - k;
                        BoxCapsuleSat.SolveCapsules(c, Basis, sr, sh, margin, otherC[k], otherB[k], otherR[k], otherH[k], rest);
                    }
                }
                if (rest.Count > 0)
                {
                    r.Count = rest.Count;
                    for (int i = 0; i < rest.Count; i++)
                        r.Collisions[i] = rest.At(i);
                    r.Travel = motion * safe;
                    r.Remainder = motion - motion * safe;
                    r.Travel += bodyPos - from;
                    r.SafeFraction = safe;
                    r.UnsafeFraction = unsafeFraction;
                    collidedResult = true;
                }
            }
            if (!collidedResult)
            {
                r.Travel = motion;
                r.Remainder = V3.Zero;
                r.Travel += bodyPos - from;
                r.SafeFraction = 1f;
                r.UnsafeFraction = 1f;
            }
            return collidedResult;
        }

        // ------------------------------------------------------------------ PhysicsBody3D::move_and_collide

        bool MoveAndCollide(V3 motion, int maxCollisions, bool testOnly, bool cancelSliding, MotionResult r,
            bool recoveryAsCollision = true)
        {
            V3 from = Pos;
            bool colliding = TestBodyMotion(from, motion, Margin, maxCollisions, r, recoveryAsCollision);
            // Restore direction of motion to be along original motion, in order to avoid sliding due to recovery,
            // but only if collision depth is low enough to avoid tunneling.
            if (cancelSliding)
            {
                float motionLength = motion.Length();
                float precision = 0.001f;
                if (colliding)
                {
                    // can't just use margin as a threshold: the depth is taken on the unsafe motion
                    precision += motionLength * (r.UnsafeFraction - r.SafeFraction);
                    if (r.Collisions[0].Len > Margin + precision)
                        cancelSliding = false;
                }
                if (cancelSliding)
                {
                    // when motion is null, recovery is the resulting motion
                    V3 motionNormal = V3.Zero;
                    if (motionLength > GodotMath.CMP_EPSILON)
                        motionNormal = motion / motionLength;
                    // check depth of recovery
                    float projectedLength = r.Travel.Dot(motionNormal);
                    V3 recovery = r.Travel - motionNormal * projectedLength;
                    float recoveryLength = recovery.Length();
                    if (recoveryLength < Margin + precision)
                    {
                        // apply adjustment to motion
                        r.Travel = motionNormal * projectedLength;
                        r.Remainder = motion - r.Travel;
                    }
                }
            }
            if (!testOnly)
                Pos = from + r.Travel;
            return colliding;
        }

        /// <summary>
        /// A script's move_and_collide(motion) (safe margin 0.001, recovery_as_collision off, one collision, the slide
        /// cancelled): the body of state `s` (its place, its basis FighterMotion.BasisOf, its capsule by its stance and
        /// its prone pads as posed) moved by `motion` against the world's boxes on RoomMask (fighter.gd _apart_move:
        /// collision_mask = MASK_ROOM for the move, the map and the walls alone). The body's place after it.
        /// </summary>
        public V3 ScriptMoveAndCollide(in FighterMotionState s, V3 motion)
        {
            float height = (float)FighterMotion.StanceHeight(s.Stance);
            Pos = V3.From(s.Position);
            Basis = FighterMotion.BasisOf(s);
            Radius = (float)FighterMotion.StanceRadius(s.Stance);
            Height = height;
            ColliderY = height * 0.5f;
            PadCount = FighterBodies.PosePads(s, PadLocal);
            Mask = MotionWorld.RoomMask;
            others = 0;     // (MASK_ROOM: the map and the walls alone)
            MoveAndCollide(motion, 1, false, true, scriptResult, false);
            return Pos;
        }

        readonly MotionResult scriptResult = new MotionResult();

        // ------------------------------------------------------------------ CharacterBody3D

        /// <summary>move_and_slide() (grounded, no platforms): moves the body by velocity for one tick.</summary>
        public void MoveAndSlide(ref V3 velocity, double delta)
        {
            others = 0;
            if (MeetsBodies)
                GatherOthers();
            bool wasOnFloor = Floor;
            Floor = false;
            Wall = false;
            Ceiling = false;
            Grounded(ref velocity, delta, wasOnFloor);
        }

        void Grounded(ref V3 velocity, double delta, bool wasOnFloor)
        {
            V3 up = V3.Up;
            V3 motion = velocity * (float)delta;
            V3 motionSlideUp = motion.Slide(up);
            V3 prevFloorNormal = FloorNormal;
            FloorNormal = V3.Zero;
            WallNormal = V3.Zero;
            CeilingNormal = V3.Zero;

            // No sliding on first attempt to keep floor motion stable when possible, when stop on slope is enabled.
            bool slidingEnabled = !FloorStopOnSlope;
            bool velDirFacingUp = velocity.Dot(up) > 0f;

            for (int iteration = 0; iteration < MaxSlides; ++iteration)
            {
                MotionResult result = slideResult;
                bool collided = MoveAndCollide(motion, MaxCollisions, false, !slidingEnabled, result);
                if (collided)
                {
                    bool previousWall = Wall;
                    int resultState = CollisionDirection(result, true, true, true);

                    if (Floor && FloorStopOnSlope && (velocity.Normalized() + up).Length() < 0.01)
                    {
                        if (result.Travel.Length() <= Margin + GodotMath.CMP_EPSILON)
                            Pos -= result.Travel;
                        velocity = V3.Zero;
                        motion = V3.Zero;
                        break;
                    }

                    if (result.Remainder.IsZeroApprox())
                    {
                        motion = V3.Zero;
                        break;
                    }

                    // apply regular sliding by default
                    bool applyDefaultSliding = true;

                    // wall collision checks
                    if ((resultState & WallBit) != 0 && motionSlideUp.Dot(WallNormal) <= 0f)
                    {
                        // move on floor only checks
                        if (FloorBlockOnWall)
                        {
                            // needs horizontal motion from current motion instead of motion_slide_up
                            V3 horizontalMotion = motion.Slide(up);
                            V3 horizontalNormal = WallNormal.Slide(up).Normalized();
                            float motionAngle = MathF.Abs(GodotMath.Acos(-horizontalNormal.Dot(horizontalMotion.Normalized())));

                            // avoid to move forward on a wall if floor_block_on_wall is true: under 90 degrees only,
                            // in order to avoid blocking lateral motion along a wall
                            if (motionAngle < 0.5 * Math.PI)
                            {
                                applyDefaultSliding = false;
                                if (wasOnFloor && !velDirFacingUp)
                                {
                                    // cancel the motion
                                    float travelTotal = result.Travel.Length();
                                    float cancelDistMax = (float)Math.Min(0.1, Margin * 20);
                                    if (travelTotal <= Margin + GodotMath.CMP_EPSILON)
                                    {
                                        Pos -= result.Travel;
                                        result.Travel = V3.Zero; // cancel for constant speed computation
                                    }
                                    else if (travelTotal < cancelDistMax)
                                    {
                                        // if the movement is large the body can be prevented from reaching the walls
                                        Pos -= result.Travel.Slide(up);
                                        // keep remaining motion in sync with amount canceled
                                        motion = motion.Slide(up);
                                        result.Travel = V3.Zero;
                                    }
                                    else
                                    {
                                        // travel is too high to be safely canceled, we take it into account
                                        result.Travel = result.Travel.Slide(up);
                                        motion = result.Remainder;
                                    }
                                    // determines if you are on the ground, and limits climbing walls through approximations
                                    SnapOnFloor(true, false);
                                }
                                else
                                {
                                    // if the movement is not canceled we only keep the remaining
                                    motion = result.Remainder;
                                }

                                // apply slide on forward in order to allow only lateral motion on next step
                                V3 forward = WallNormal.Slide(up).Normalized();
                                motion = motion.Slide(forward);

                                // scales the horizontal velocity according to the wall slope
                                if (velDirFacingUp)
                                {
                                    V3 slideMotion = velocity.Slide(result.Collisions[0].Normal);
                                    // keeps the vertical motion from velocity and add the horizontal motion of the projection
                                    velocity = up * up.Dot(velocity) + slideMotion.Slide(up);
                                }
                                else
                                {
                                    velocity = velocity.Slide(forward);
                                }

                                // allow only lateral motion along previous floor when already on floor
                                if (wasOnFloor && !velDirFacingUp && motion.Dot(up) > 0f)
                                {
                                    // slide along the corner between the wall and previous floor
                                    V3 floorSide = prevFloorNormal.Cross(WallNormal);
                                    if (!floorSide.Same(V3.Zero))
                                        motion = floorSide * motion.Dot(floorSide);
                                }

                                // stop all motion when a second wall is hit (unless sliding down or jumping)
                                bool stopAllMotion = previousWall && !velDirFacingUp;

                                // allow sliding when the body falls
                                if (!Floor && motion.Dot(up) < 0f)
                                {
                                    V3 slideMotion = motion.Slide(WallNormal);
                                    // test again to allow sliding only if the result goes downwards
                                    if (slideMotion.Dot(up) < 0f)
                                    {
                                        stopAllMotion = false;
                                        motion = slideMotion;
                                    }
                                }

                                if (stopAllMotion)
                                {
                                    motion = V3.Zero;
                                    velocity = V3.Zero;
                                }
                            }
                        }

                        // stop horizontal motion when under wall slide threshold
                        if (wasOnFloor && WallMinSlideAngle > 0f && (resultState & WallBit) != 0)
                        {
                            V3 horizontalNormal = WallNormal.Slide(up).Normalized();
                            float motionAngle = MathF.Abs(GodotMath.Acos(-horizontalNormal.Dot(motionSlideUp.Normalized())));
                            if (motionAngle < WallMinSlideAngle)
                            {
                                motion = up * motion.Dot(up);
                                velocity = up * velocity.Dot(up);
                                applyDefaultSliding = false;
                            }
                        }
                    }

                    if (applyDefaultSliding)
                    {
                        // regular sliding, the last part of the test handle the case when you don't want to slide on the ceiling
                        if ((slidingEnabled || !Floor) && (!Ceiling || SlideOnCeiling || !velDirFacingUp))
                        {
                            V3 normal0 = result.Collisions[0].Normal;
                            V3 slideMotion = result.Remainder.Slide(normal0);
                            if (Floor && !Wall && !motionSlideUp.IsZeroApprox())
                            {
                                // slide using the intersection between the motion plane and the floor plane
                                float motionLength = slideMotion.Length();
                                slideMotion = up.Cross(result.Remainder).Cross(FloorNormal);
                                // keep the length from default slide to change speed in slopes by default
                                slideMotion = slideMotion.Normalized();
                                slideMotion *= motionLength;
                            }
                            motion = slideMotion.Dot(velocity) > 0f ? slideMotion : V3.Zero;
                            if (SlideOnCeiling && (resultState & CeilingBit) != 0)
                            {
                                // apply slide only in the direction of the input motion, otherwise just stop
                                velocity = velDirFacingUp ? velocity.Slide(normal0) : up * up.Dot(velocity);
                            }
                        }
                        else
                        {
                            // no sliding on first attempt to keep floor motion stable when possible
                            motion = result.Remainder;
                        }
                    }
                }

                if (!collided || motion.IsZeroApprox())
                    break;

                slidingEnabled = true;
            }

            SnapOnFloor(wasOnFloor, velDirFacingUp);

            // reset the gravity accumulation when touching the ground
            if (Floor && !velDirFacingUp)
                velocity = velocity.Slide(up);
        }

        void SnapOnFloor(bool wasOnFloor, bool velDirFacingUp)
        {
            if (Floor || !wasOnFloor || velDirFacingUp)
                return;
            ApplyFloorSnap();
        }

        void ApplyFloorSnap()
        {
            if (Floor)
                return;
            // snap by at least collision margin to keep floor state consistent
            float length = MathF.Max(FloorSnapLength, Margin);
            MotionResult result = snapResult;
            if (MoveAndCollide(-V3.Up * length, SnapCollisions, true, false, result))
            {
                // apply direction for floor only
                int resultState = CollisionDirection(result, true, false, false);
                if ((resultState & FloorBit) != 0)
                {
                    // only along the up axis: move_and_collide may stray the body a bit getting it unstuck
                    V3 travel = result.Travel.Length() > Margin ? V3.Up * V3.Up.Dot(result.Travel) : V3.Zero;
                    Pos += travel;
                }
            }
        }

        // _set_collision_direction: the floor, wall and ceiling of a motion's contacts; returns the result's state
        int CollisionDirection(MotionResult r, bool applyFloor, bool applyWall, bool applyCeiling)
        {
            int state = 0;
            float wallDepth = -1f, floorDepth = -1f;
            bool wasOnWall = Wall;
            V3 prevWallNormal = WallNormal;
            int wallCollisionCount = 0;
            V3 combinedWallNormal = V3.Zero;
            V3 tmpWallCol = V3.Zero; // avoid duplicate on average calculation

            for (int i = r.Count - 1; i >= 0; i--)
            {
                ref RestContact collision = ref r.Collisions[i];

                // check if any collision is floor
                float floorAngle = GodotMath.Acos(collision.Normal.Dot(V3.Up));
                if (floorAngle <= FloorMaxAngle + FloorAngleThreshold)
                {
                    state |= FloorBit;
                    if (applyFloor && collision.Len > floorDepth)
                    {
                        Floor = true;
                        FloorNormal = collision.Normal;
                        floorDepth = collision.Len;
                    }
                    continue;
                }

                // check if any collision is ceiling
                float ceilingAngle = GodotMath.Acos(collision.Normal.Dot(-V3.Up));
                if (ceilingAngle <= FloorMaxAngle + FloorAngleThreshold)
                {
                    state |= CeilingBit;
                    if (applyCeiling)
                    {
                        CeilingNormal = collision.Normal;
                        Ceiling = true;
                    }
                    continue;
                }

                // collision is wall by default
                state |= WallBit;
                if (applyWall && collision.Len > wallDepth)
                {
                    Wall = true;
                    wallDepth = collision.Len;
                    WallNormal = collision.Normal;
                }

                // collect normal for calculating average
                if (!collision.Normal.IsEqualApprox(tmpWallCol))
                {
                    tmpWallCol = collision.Normal;
                    combinedWallNormal += collision.Normal;
                    wallCollisionCount++;
                }
            }

            if ((state & WallBit) != 0 && wallCollisionCount > 1 && (state & FloorBit) == 0)
            {
                // check if wall normals cancel out to floor support
                combinedWallNormal = combinedWallNormal.Normalized();
                float floorAngle = GodotMath.Acos(combinedWallNormal.Dot(V3.Up));
                if (floorAngle <= FloorMaxAngle + FloorAngleThreshold)
                {
                    state |= FloorBit;
                    state &= ~WallBit;
                    if (applyFloor)
                    {
                        Floor = true;
                        FloorNormal = combinedWallNormal;
                    }
                    if (applyWall)
                    {
                        Wall = wasOnWall;
                        WallNormal = prevWallNormal;
                    }
                }
            }
            return state;
        }
    }
}
