using System;

namespace WolfArena.Core.Rules.Motion
{
    /// <summary>fighter.gd's Stance (STAND, CROUCH, PRONE).</summary>
    public enum Stance
    {
        Stand = 0,
        Crouch = 1,
        Prone = 2,
    }

    /// <summary>
    /// A fighter's movement state between physics ticks (fighter.gd and player.gd at the pin 19eeff1), Godot space:
    /// the body's place (the feet) and velocity, the aim's yaw and the stick, the stance and sprint, and the
    /// CharacterBody3D's floor state that the next tick reads. What move_speed() and the jump read from the rest of
    /// the fighter (ADS, healing, the weapon's speed factor, the round's rules...) are fields their owners set;
    /// Spawn gives them their neutral values.
    /// </summary>
    public struct FighterMotionState
    {
        public GVec3 Position;          // global_position (the feet)
        public GVec3 Velocity;          // velocity
        public double AimYaw;           // aim_yaw: radians about +Y, 0 faces -Z; the stick moves along it (a GDScript float: double)
        public GVec2 MoveDir;           // move_dir: the stick, x right, y forward
        public Stance Stance;           // stance
        public bool Sprinting;          // sprinting
        public bool WantJump;           // want_jump: do_jump() sets it, every tick clears it
        public double StanceLock;       // stance_lock: s until the stance change finishes

        // what the movement reads from the rest of the fighter
        public bool Alive;              // alive
        public bool Knocked;            // knocked (team modes): crawls at KNOCK_SPEED, no jump
        public bool Frozen;             // frozen: the stick is held at rest
        public bool Ads;                // ads
        public bool Healing;            // healing
        public bool Reviving;           // reviving != null: standing still
        public bool FiringRecently;     // is_firing_recently(): a shot in the last 0.2 s
        public double FireMove;         // the weapon's fire_move (0.85 when the def has none)     CATCH-UP guns
        public double MoveMult;         // Weapons.move_mult(the weapon in hand's def)            CATCH-UP guns
        public double RuleSpeed;        // rule_speed (the room's speed rule)
        public double RuleJump;         // rule_jump (the room's jump rule)

        // the CharacterBody3D between ticks
        public bool OnFloor;            // is_on_floor()
        public bool OnWall;             // is_on_wall()
        public bool OnCeiling;          // is_on_ceiling()
        public GVec3 FloorNormal;       // get_floor_normal(): the next tick's slide along a wall reads it
        public double PeakY;            // _peak_y: the highest point since leaving the floor
        public bool WasAir;             // _was_air

        // this tick's landing (fighter.gd _land): set by the tick that came down on a floor
        public bool Landed;
        public double LandDrop;         // _peak_y - global_position.y at the landing
    }

    /// <summary>
    /// fighter.gd's movement at the pin 19eeff1, engine-free: its constants, move_speed(), set_stance() with the
    /// head-room ray, reset_for_round()'s movement part and the movement lines of _physics_process, over Godot's
    /// CharacterBody3D.move_and_slide (GodotBody, a port of the engine's own code) against a MotionWorld's boxes.
    /// One Step is one physics tick (Dt = 1/60 s): the Unity player steps it in FixedUpdate and the match server
    /// steps the same function. Proven tick by tick against Godot's own runs (Goldens/Arena/motion_vectors.json).
    /// Lines marked CATCH-UP guns are fighter.gd's, which the Godot guns lane is rewriting (PLAN 0.2): they come
    /// back with the pin's move past its merge.
    /// </summary>
    public static class FighterMotion
    {
        /// <summary>The physics tick: Godot's 60 ticks a second (Unity's fixed timestep).</summary>
        public const double Dt = 1.0 / 60.0;

        public const double GRAVITY = 22.0;            // CATCH-UP guns
        public const double JUMP_V = 7.6;              // CATCH-UP guns: apex ~1.3 m, a 1.2 m crate can be jumped onto
        public const double RUN_SPEED = 4.6;           // CATCH-UP guns: base speeds (m/s) with a rifle in hand
        public const double SPRINT_SPEED = 5.5;        // CATCH-UP guns
        public const double WALK_SPEED = 1.85;         // CATCH-UP guns
        public const double CROUCH_SPEED = 1.6;        // CATCH-UP guns
        public const double PRONE_SPEED = 0.7;         // CATCH-UP guns
        public const double KNOCK_SPEED = 0.8;         // CATCH-UP guns
        public const double ADS_MULT = 0.7;            // CATCH-UP guns
        public const double HEAL_MULT = 0.6;           // CATCH-UP guns
        public const double FALL_SAFE = 4.0;           // CATCH-UP guns
        public const double FALL_DMG_PER_M = 12.0;     // CATCH-UP guns
        public const double EYE_HEIGHT = 1.6;          // CATCH-UP guns
        public const double CROUCH_EYE = 1.12;         // CATCH-UP guns
        public const double PRONE_EYE = 0.40;          // CATCH-UP guns
        public const double STAND_HEIGHT = 1.8;        // CATCH-UP guns
        public const double CROUCH_HEIGHT = 1.25;      // CATCH-UP guns
        public const double PRONE_HEIGHT = 0.7;        // CATCH-UP guns
        public const double STAND_RADIUS = 0.36;       // CATCH-UP guns: _capsule.radius (setup_fighter, set_stance)
        public const double PRONE_RADIUS = 0.32;       // CATCH-UP guns
        public const double DEFAULT_FIRE_MOVE = 0.85;  // CATCH-UP guns: d.get("fire_move", 0.85)

        // _physics_process's movement numbers
        public const double ACCEL_FLOOR = 38.0;        // CATCH-UP guns: m/s^2 toward the target speed on the floor
        public const double ACCEL_AIR = 9.0;           // CATCH-UP guns: and in the air
        public const double STICK_DEAD = 0.08;         // CATCH-UP guns: a stick under this stands still
        public const double SPRINT_STICK = 0.3;        // CATCH-UP guns: sprint needs the stick this far, and forward
        public const double WALK_DEFLECT = 0.45;       // CATCH-UP guns: a lighter push walks

        /// <summary>STANCE_TIME: s a change to the stance takes (stance_lock).</summary>
        public static double StanceTime(Stance s)
        {
            switch (s)
            {
                case Stance.Crouch: return 0.2;        // CATCH-UP guns
                case Stance.Prone: return 0.45;        // CATCH-UP guns
                default: return 0.0;                   // CATCH-UP guns
            }
        }

        /// <summary>_stance_height(s): the capsule's height.</summary>
        public static double StanceHeight(Stance s)
        {
            switch (s)
            {
                case Stance.Crouch: return CROUCH_HEIGHT;
                case Stance.Prone: return PRONE_HEIGHT;
                default: return STAND_HEIGHT;
            }
        }

        /// <summary>The capsule's radius in a stance (set_stance: 0.32 prone, else 0.36).</summary>
        public static double StanceRadius(Stance s) => s == Stance.Prone ? PRONE_RADIUS : STAND_RADIUS;

        /// <summary>eye_height(): the eyes above the feet.</summary>
        public static double EyeHeight(Stance s)
        {
            switch (s)
            {
                case Stance.Crouch: return CROUCH_EYE;
                case Stance.Prone: return PRONE_EYE;
                default: return EYE_HEIGHT;
            }
        }

        /// <summary>_land(): the fall damage of a landing after a drop of `drop` m (0 within FALL_SAFE).</summary>
        public static double FallDamage(double drop) => drop > FALL_SAFE ? (drop - FALL_SAFE) * FALL_DMG_PER_M : 0.0;

        /// <summary>
        /// A new fighter's movement state at `position` facing `yaw` (in the air until its first tick finds the
        /// floor, as a body just added to the tree), alive, standing, with the movement factors at their neutral values.
        /// </summary>
        public static FighterMotionState Spawn(GVec3 position, double yaw, MotionWorld world)
        {
            var s = new FighterMotionState
            {
                Alive = true,
                Stance = Stance.Stand,
                FireMove = DEFAULT_FIRE_MOVE,
                MoveMult = 1.0,
                RuleSpeed = 1.0,
                RuleJump = 1.0,
            };
            ResetForRound(ref s, position, yaw, world);
            return s;
        }

        /// <summary>
        /// reset_for_round(pos, yaw)'s movement part: alive, not knocked, healing or reviving, no ADS or sprint, the
        /// stick at rest, no jump waiting, still, at `position` facing `yaw`, standing at once (set_stance(STAND, true)).
        /// The body's floor state carries on, as Godot's does.
        /// </summary>
        public static void ResetForRound(ref FighterMotionState s, GVec3 position, double yaw, MotionWorld world)
        {
            s.Alive = true; // CATCH-UP guns
            s.Knocked = false; // CATCH-UP guns
            s.Reviving = false; // CATCH-UP guns
            s.Healing = false; // CATCH-UP guns
            s.Ads = false; // CATCH-UP guns
            s.Sprinting = false; // CATCH-UP guns
            s.MoveDir = new GVec2(0f, 0f); // CATCH-UP guns
            s.WantJump = false; // CATCH-UP guns
            s.Velocity = new GVec3(0f, 0f, 0f); // CATCH-UP guns
            s.Position = position; // CATCH-UP guns
            s.AimYaw = yaw; // CATCH-UP guns
            SetStance(ref s, Stance.Stand, world, true); // CATCH-UP guns
        }

        /// <summary>
        /// set_stance(s, instant): false when it may not change (not alive, knocked) or a taller stance has no head room
        /// (a ray up from the capsule's top - 0.1 m, 0.15 m past the new height, against LAYER_WORLD).
        /// </summary>
        public static bool SetStance(ref FighterMotionState s, Stance stance, MotionWorld world, bool instant = false)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (stance == s.Stance) // CATCH-UP guns
                return true; // CATCH-UP guns
            if (!s.Alive || s.Knocked) // CATCH-UP guns
                return false; // CATCH-UP guns
            // standing/crouching up needs head room
            double h = StanceHeight(stance); // CATCH-UP guns
            float capsuleHeight = (float)StanceHeight(s.Stance); // CATCH-UP guns
            if (h > capsuleHeight) // CATCH-UP guns
            {
                V3 from = V3.From(s.Position) + V3.Up * (float)(capsuleHeight - 0.1); // CATCH-UP guns
                V3 to = from + V3.Up * (float)(h - capsuleHeight + 0.15); // CATCH-UP guns
                if (world.RayHits(from.ToG(), to.ToG(), MotionWorld.LayerWorld)) // CATCH-UP guns
                    return false; // CATCH-UP guns
            }
            s.Stance = stance; // CATCH-UP guns
            s.Sprinting = s.Sprinting && stance == Stance.Stand; // CATCH-UP guns
            s.StanceLock = instant ? 0.0 : StanceTime(stance); // CATCH-UP guns
            return true; // CATCH-UP guns
        }

        /// <summary>player.gd toggle_crouch(): stand from a crouch, else crouch (from prone too).</summary>
        public static bool ToggleCrouch(ref FighterMotionState s, MotionWorld world) =>
            SetStance(ref s, s.Stance == Stance.Crouch ? Stance.Stand : Stance.Crouch, world);

        /// <summary>player.gd toggle_prone(): stand from prone, else go prone.</summary>
        public static bool ToggleProne(ref FighterMotionState s, MotionWorld world) =>
            SetStance(ref s, s.Stance == Stance.Prone ? Stance.Stand : Stance.Prone, world);

        /// <summary>player.gd do_jump(): the next tick on the floor jumps (from a crouch or prone it stands up).</summary>
        public static void DoJump(ref FighterMotionState s)
        {
            s.WantJump = !s.Knocked; // CATCH-UP guns
        }

        /// <summary>
        /// player.gd set_sprint(on): never while crouched or prone, aiming, healing or with FIRE held (`firing`);
        /// the HUD asks every frame while the stick is pushed past its ring.
        /// </summary>
        public static void SetSprint(ref FighterMotionState s, bool on, bool firing)
        {
            s.Sprinting = on && s.Stance == Stance.Stand && !s.Ads && !s.Healing && !firing; // CATCH-UP guns
        }

        /// <summary>move_speed(): the speed the stick asks for (m/s).</summary>
        public static double MoveSpeed(in FighterMotionState s)
        {
            if (s.Knocked) // CATCH-UP guns
                return KNOCK_SPEED; // CATCH-UP guns: crawling, whatever the gun
            double deflect = Math.Min(Math.Max(Length(s.MoveDir.x, s.MoveDir.y), 0.0), 1.0); // CATCH-UP guns
            double speed = RUN_SPEED; // CATCH-UP guns
            switch (s.Stance) // CATCH-UP guns
            {
                case Stance.Crouch: // CATCH-UP guns
                    speed = CROUCH_SPEED; // CATCH-UP guns
                    break; // CATCH-UP guns
                case Stance.Prone: // CATCH-UP guns
                    speed = PRONE_SPEED; // CATCH-UP guns
                    break; // CATCH-UP guns
                default: // CATCH-UP guns
                    if (s.Sprinting && s.MoveDir.y > SPRINT_STICK) // CATCH-UP guns
                        speed = SPRINT_SPEED; // CATCH-UP guns
                    else if (deflect < WALK_DEFLECT) // CATCH-UP guns
                        speed = WALK_SPEED * deflect / WALK_DEFLECT; // CATCH-UP guns: a light push walks, a normal push runs
                    break; // CATCH-UP guns
            }
            speed *= s.MoveMult; // CATCH-UP guns: Weapons.move_mult(d)
            if (s.Ads) // CATCH-UP guns
                speed *= ADS_MULT; // CATCH-UP guns
            if (s.FiringRecently) // CATCH-UP guns
                speed *= s.FireMove; // CATCH-UP guns
            if (s.Healing) // CATCH-UP guns
                speed *= HEAL_MULT; // CATCH-UP guns
            if (s.Reviving) // CATCH-UP guns
                speed = 0.0; // CATCH-UP guns: a revive is done standing still
            return speed * s.RuleSpeed; // CATCH-UP guns
        }

        /// <summary>
        /// One physics tick of fighter.gd's _physics_process (its movement lines) and move_and_slide against `world`:
        /// the state after it. Pure: the same state and world give the same result (the world's scratch aside).
        /// </summary>
        public static FighterMotionState Step(FighterMotionState s, MotionWorld world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            s.Landed = false; // CATCH-UP guns
            s.LandDrop = 0.0; // CATCH-UP guns
            V3 velocity = V3.From(s.Velocity); // CATCH-UP guns
            if (!s.Alive) // CATCH-UP guns
            {
                velocity.x = 0f; // CATCH-UP guns
                velocity.z = 0f; // CATCH-UP guns
                if (!s.OnFloor) // CATCH-UP guns
                    velocity.y = (float)(velocity.y - GRAVITY * Dt); // CATCH-UP guns
                Slide(ref s, ref velocity, world); // CATCH-UP guns
                return s; // CATCH-UP guns
            }
            s.StanceLock = Math.Max(s.StanceLock - Dt, 0.0); // CATCH-UP guns
            if (s.Frozen) // CATCH-UP guns
                s.MoveDir = new GVec2(0f, 0f); // CATCH-UP guns
            // rotation.y = aim_yaw; flat = Basis(Vector3.UP, aim_yaw): the engine takes the angle as a float
            float yaw = (float)s.AimYaw; // CATCH-UP guns
            float cos = MathF.Cos(yaw), sin = MathF.Sin(yaw); // CATCH-UP guns
            // dir2 = move_dir.limit_length(1.0)
            float dx = s.MoveDir.x, dy = s.MoveDir.y; // CATCH-UP guns
            float stick = MathF.Sqrt(dx * dx + dy * dy); // CATCH-UP guns
            if (stick > 0f && 1f < stick) // CATCH-UP guns
            {
                dx /= stick; // CATCH-UP guns
                dy /= stick; // CATCH-UP guns
            }
            float dir2Length = MathF.Sqrt(dx * dx + dy * dy); // CATCH-UP guns
            // wish = flat * Vector3(dir2.x, 0, -dir2.y)
            float vz = -dy; // CATCH-UP guns
            var wish = new V3(cos * dx + sin * vz, 0f, -sin * dx + cos * vz); // CATCH-UP guns
            if (wish.Length() > 0.001) // CATCH-UP guns
                wish = wish.Normalized(); // CATCH-UP guns
            if (s.Sprinting && (dir2Length < SPRINT_STICK || dy < SPRINT_STICK || s.Stance != Stance.Stand || s.Ads || s.Healing)) // CATCH-UP guns
                s.Sprinting = false; // CATCH-UP guns
            V3 targetV = wish * (float)(dir2Length > STICK_DEAD ? MoveSpeed(s) : 0.0); // CATCH-UP guns
            bool onFloor = s.OnFloor; // CATCH-UP guns
            double accel = onFloor ? ACCEL_FLOOR : ACCEL_AIR; // CATCH-UP guns
            velocity.x = (float)GodotMath.MoveToward(velocity.x, targetV.x, accel * Dt); // CATCH-UP guns
            velocity.z = (float)GodotMath.MoveToward(velocity.z, targetV.z, accel * Dt); // CATCH-UP guns
            if (onFloor) // CATCH-UP guns
            {
                if (s.WantJump && !s.Healing && !s.Knocked) // CATCH-UP guns
                {
                    if (s.Stance != Stance.Stand) // CATCH-UP guns
                    {
                        SetStance(ref s, Stance.Stand, world); // CATCH-UP guns
                    }
                    else // CATCH-UP guns
                    {
                        velocity.y = (float)(JUMP_V * s.RuleJump); // CATCH-UP guns
                        s.PeakY = s.Position.y; // CATCH-UP guns
                    }
                }
            }
            else // CATCH-UP guns
            {
                velocity.y = (float)(velocity.y - GRAVITY * Dt); // CATCH-UP guns
                s.PeakY = Math.Max(s.PeakY, s.Position.y); // CATCH-UP guns
            }
            s.WantJump = false; // CATCH-UP guns
            Slide(ref s, ref velocity, world); // CATCH-UP guns
            bool nowFloor = s.OnFloor; // CATCH-UP guns
            if (s.WasAir && nowFloor) // CATCH-UP guns
            {
                s.Landed = true; // CATCH-UP guns
                s.LandDrop = s.PeakY - s.Position.y; // CATCH-UP guns
            }
            if (nowFloor) // CATCH-UP guns
                s.PeakY = s.Position.y; // CATCH-UP guns
            s.WasAir = !nowFloor; // CATCH-UP guns
            return s; // CATCH-UP guns
        }

        // move_and_slide() on the body the state describes, and the state after it
        static void Slide(ref FighterMotionState s, ref V3 velocity, MotionWorld world)
        {
            GodotBody body = world.Body;
            double h = StanceHeight(s.Stance);
            body.Pos = V3.From(s.Position);
            // rotation.y = aim_yaw, every living tick before move_and_slide (a dead fighter keeps the last one: its
            // aim does not move): the engine tests the capsule through the body's basis
            body.Basis = GodotBasis.FromYaw((float)s.AimYaw);
            body.Radius = (float)StanceRadius(s.Stance);
            body.Height = (float)h;
            body.ColliderY = (float)(h * 0.5);
            body.Floor = s.OnFloor;
            body.Wall = s.OnWall;
            body.Ceiling = s.OnCeiling;
            body.FloorNormal = V3.From(s.FloorNormal);
            body.MoveAndSlide(ref velocity, Dt);
            s.Position = body.Pos.ToG();
            s.Velocity = velocity.ToG();
            s.OnFloor = body.Floor;
            s.OnWall = body.Wall;
            s.OnCeiling = body.Ceiling;
            s.FloorNormal = body.FloorNormal.ToG();
        }

        static double Length(float x, float y) => MathF.Sqrt(x * x + y * y);
    }
}
