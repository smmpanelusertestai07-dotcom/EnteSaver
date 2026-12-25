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
        public double Eye;              // how high it looks and shoots from, on the way to its stance's height (EaseEye)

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

        // the body's rules (fighter.gd at integ/fix-godot 09a26717: FighterBodies)
        public int BodyId;              // its body in the world's BodyRoster (0: none, it meets no other fighter)
        public bool BodiesOn;           // bodies_on: room for a stance, kept out of the map and the other fighters
        public double ProneYaw;         // prone_yaw: the yaw the lying body faces (world)
        public GVec3 ProneTilt;         // _prone_tilt: its lean on a slope (x and z in the lying body's frame)
        public GVec3 FloorN;            // _floor_n: the floor's normal under it, smoothed (the lean follows it)
        public double BodyTurn;         // body_turn: the drawn body's yaw off the aim (its owner's; a bot's: BodyFacesLie)
        public bool BodyFacesLie;       // `not is_player`: the tick sets BodyTurn (the aim; lying, the way it lies): a bot's
        public double ProneGoalYaw;     // _prone_goal_yaw(): what the lying body turns to (NaN: the aim, a bot's)
        public GVec3 EaseOff;           // _ease_off: where the drawn body is off the body after a nudge for room
        public GVec3 EaseFrom;          // _ease_from
        public double EaseT;            // _ease_t (1: eased)
        public GVec3 Nudged;            // _nudged(by): this tick's moves for room (a stance change outside a tick: its own)
        public bool StanceRefused;      // stance_refused: this tick's jump found no room to stand up

        // The body's basis as the engine has it: each living tick's rotation.y = aim_yaw rebuilds it from the angle and
        // the scale the node reads back from the basis the last tick left (the move set the transform since), and a
        // turned basis' columns are a little short of 1 (Basis::get_scale): the yaw and the x and z scale of the last
        // rotation.y (BasisSx 0: none yet, the node's identity basis). FighterMotion.TurnBasis, BasisOf.
        public float BasisYaw, BasisSx, BasisSz;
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
        // fighter.gd's base speeds (m/s) with a rifle in hand, and what an open sight leaves of them. No constants, because the
        // recorded runs (Goldens/) are played at the speeds they were recorded with: a test sets those with Speeds() and gives
        // them back. Nothing in the game sets them.
        public static double RUN_SPEED { get; private set; } = 4.05;
        public static double SPRINT_SPEED { get; private set; } = 5.65;
        public const double WALK_SPEED = 1.85;
        public static double CROUCH_SPEED { get; private set; } = 2.35;
        public static double PRONE_SPEED { get; private set; } = 1.17;
        public const double KNOCK_SPEED = 0.8;         // CATCH-UP guns
        public static double ADS_MULT { get; private set; } = 0.4;
        public const double HEAL_MULT = 0.6;           // CATCH-UP guns
        public const double FALL_SAFE = 4.0;           // CATCH-UP guns
        public const double FALL_DMG_PER_M = 12.0;     // CATCH-UP guns
        public const double EYE_HEIGHT = 1.6;          // CATCH-UP guns
        public const double CROUCH_EYE = 1.12;         // CATCH-UP guns
        public const double PRONE_EYE = 0.40;          // CATCH-UP guns
        public const double CROUCH_LOW = 0.15;         // m a crouching man's hips are lower than in his clip, his hit zones with them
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
        public static double WALK_DEFLECT { get; private set; } = 0.22;     // a lighter push walks

        /// <summary>For the tests of recorded runs alone: a fighter moves at these speeds until the answer is disposed.</summary>
        /// `walkTo`: the push of the stick under which he walked then.
        internal static IDisposable Speeds(double run, double sprint, double crouch, double prone, double ads, double walkTo = 0.45)
        {
            var back = new SpeedsBefore(RUN_SPEED, SPRINT_SPEED, CROUCH_SPEED, PRONE_SPEED, ADS_MULT, WALK_DEFLECT);
            SetSpeeds(run, sprint, crouch, prone, ads, walkTo);
            return back;
        }

        static void SetSpeeds(double run, double sprint, double crouch, double prone, double ads, double walkTo)
        {
            RUN_SPEED = run;
            SPRINT_SPEED = sprint;
            CROUCH_SPEED = crouch;
            PRONE_SPEED = prone;
            ADS_MULT = ads;
            WALK_DEFLECT = walkTo;
        }

        sealed class SpeedsBefore : IDisposable
        {
            readonly double run, sprint, crouch, prone, ads, walkTo;

            internal SpeedsBefore(double run, double sprint, double crouch, double prone, double ads, double walkTo)
            {
                this.run = run;
                this.sprint = sprint;
                this.crouch = crouch;
                this.prone = prone;
                this.ads = ads;
                this.walkTo = walkTo;
            }

            public void Dispose() => SetSpeeds(run, sprint, crouch, prone, ads, walkTo);
        }

        /// <summary>STANCE_TIME: s a change to the stance takes (stance_lock).</summary>
        public static double StanceTime(Stance s)
        {
            switch (s)
            {
                case Stance.Crouch: return 0.0;        // (0.2 until numbers 4: a crouch holds up no shot)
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

        /// <summary>EYE_RATE: 1/s, how fast the eye comes to its stance's height (90 % of the way in 0.1 s).</summary>
        public const double EYE_RATE = 22.0;

        static readonly double EyeStep = 1.0 - Math.Exp(-EYE_RATE * Dt);

        /// <summary>
        /// The eye one tick on its way to its stance's height: once a tick, before the tick's shot (the match server's
        /// motion.js easeEye). An online match's camera hangs on it and its shots leave along that camera's line, so that
        /// the two stay one through a change of the stance; the offline camera eases the same way with its own frames.
        /// </summary>
        public static void EaseEye(ref FighterMotionState s) => s.Eye += (EyeHeight(s.Stance) - s.Eye) * EyeStep;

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
                FloorN = new GVec3(0f, 1f, 0f),
                ProneGoalYaw = double.NaN,
                EaseT = 1.0,
            };
            ResetForRound(ref s, position, yaw, world);
            return s;
        }

        /// <summary>
        /// reset_for_round(pos, yaw)'s movement part: alive, not knocked, healing or reviving, no ADS or sprint, the
        /// stick at rest, no jump waiting, still, at `position` facing `yaw`, lying (when it lies down) that way and
        /// level, the drawn body on it, standing at once wherever it fits (set_stance(STAND, true, true)). A fall of the
        /// round before is over; the body's floor state carries on, as Godot's does.
        /// </summary>
        public static void ResetForRound(ref FighterMotionState s, GVec3 position, double yaw, MotionWorld world)
        {
            s.BodyTurn = 0.0;
            s.ProneYaw = yaw;
            s.ProneTilt = default;
            s.FloorN = new GVec3(0f, 1f, 0f);
            s.EaseOff = default;
            s.EaseFrom = default;
            s.EaseT = 1.0;
            BodyEntry me = world?.Bodies.Entry(s.BodyId);
            if (me != null)
            {
                me.HeldAhead.Clear();
                me.Standoffs.Clear();
            }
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
            s.WasAir = false;       // (no fall of the round before goes on)
            s.PeakY = position.y;
            s.AimYaw = yaw; // CATCH-UP guns
            SetStance(ref s, Stance.Stand, world, true, true);
            s.Eye = EYE_HEIGHT;
            world.Bodies.Publish(s);
        }

        /// <summary>
        /// fighter.gd set_stance(s, instant, force): takes stance `stance` (instant: without the STANCE_TIME lock) if the
        /// body has room for it: a taller stance needs head room (a ray up from the capsule's top - 0.1 m, 0.15 m past
        /// the new height, against LAYER_WORLD), and with BodiesOn the new body room (FighterBodies.StancePlan): moved
        /// up to NUDGE_MAX to where it fits, and lying down turned off its facing if it must; without room it stays as
        /// it was (false). `force` (knocked down, a new round): taken anyway, where it fits (lying down: as near as it
        /// can, out to FORCE_REACH), else where it is. False too when it may not change (not alive, knocked).
        /// </summary>
        public static bool SetStance(ref FighterMotionState s, Stance stance, MotionWorld world, bool instant = false, bool force = false)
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
            if (!force && h > capsuleHeight) // CATCH-UP guns
            {
                V3 from = V3.From(s.Position) + V3.Up * (float)(capsuleHeight - 0.1); // CATCH-UP guns
                V3 to = from + V3.Up * (float)(h - capsuleHeight + 0.15); // CATCH-UP guns
                if (world.RayHits(from.ToG(), to.ToG(), MotionWorld.LayerWorld)) // CATCH-UP guns
                    return false; // CATCH-UP guns
            }
            GVec3 at = s.Position;
            double yaw = FighterBodies.LieFacing(s);
            GVec3 tilt = default;
            bool planned = !s.BodiesOn || FighterBodies.StancePlan(world, s, stance, out at, out yaw, out tilt);
            if (!planned && force && stance == Stance.Prone)
            {
                for (int i = 0; i < FighterBodies.ForceReach.Length && !planned; i++)
                    planned = FighterBodies.StancePlan(world, s, stance, out at, out yaw, out tilt, FighterBodies.ForceReach[i]);
            }
            if (!planned)
            {
                if (!force)
                    return false;
                at = s.Position;
                yaw = FighterBodies.LieFacing(s);
                tilt = default;
            }
            if (!at.Equals(s.Position))
            {
                // (the drawn body eases over: no pop)
                V3 here = V3.From(s.Position), to = V3.From(at);
                V3 easeFrom = V3.From(s.EaseOff) + here - to;
                s.EaseFrom = easeFrom.ToG();
                s.EaseOff = s.EaseFrom;
                s.EaseT = 0.0;
                s.Nudged = (V3.From(s.Nudged) + (to - here)).ToG();
                s.Position = at;
                s.Velocity = new GVec3(0f, s.Velocity.y, 0f);
            }
            s.Stance = stance; // CATCH-UP guns
            s.Sprinting = s.Sprinting && stance == Stance.Stand; // CATCH-UP guns
            s.ProneYaw = yaw;
            s.ProneTilt = stance == Stance.Prone ? tilt : default;
            s.StanceLock = instant ? 0.0 : StanceTime(stance); // CATCH-UP guns
            world.Bodies.PosePads(s);         // fighter.gd set_stance: _pose_pads()
            world.Bodies.Publish(s);
            return true; // CATCH-UP guns
        }

        /// <summary>
        /// player.gd toggle_crouch(): stand from a crouch, else crouch (from prone too); false when the body has no room
        /// for the new stance (player.gd _stance_or_no_room: the HUD says NO ROOM).
        /// </summary>
        public static bool ToggleCrouch(ref FighterMotionState s, MotionWorld world) =>
            StanceOrNoRoom(ref s, s.Stance == Stance.Crouch ? Stance.Stand : Stance.Crouch, world);

        /// <summary>player.gd toggle_prone(): stand from prone, else go prone; false when the body has no room for it.</summary>
        public static bool ToggleProne(ref FighterMotionState s, MotionWorld world) =>
            StanceOrNoRoom(ref s, s.Stance == Stance.Prone ? Stance.Stand : Stance.Prone, world);

        /// <summary>player.gd _stance_or_no_room(s): set_stance(s), or not alive or knocked (a refusal the HUD does not tell).</summary>
        public static bool StanceOrNoRoom(ref FighterMotionState s, Stance stance, MotionWorld world) =>
            SetStance(ref s, stance, world) || !s.Alive || s.Knocked;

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
            s.StanceRefused = false;
            s.Nudged = default;
            world.Bodies.StepBegins(s.BodyId);   // (the engine's view of the others: BodyRoster.EngineAt)
            V3 velocity = V3.From(s.Velocity); // CATCH-UP guns
            if (!s.Alive) // CATCH-UP guns
            {
                velocity.x = 0f; // CATCH-UP guns
                velocity.z = 0f; // CATCH-UP guns
                if (!s.OnFloor) // CATCH-UP guns
                    velocity.y = (float)(velocity.y - GRAVITY * Dt); // CATCH-UP guns
                world.Bodies.PosePads(s);     // fighter.gd _pose_pads()
                // move_and_slide() with die()'s collision_mask = LAYER_WORLD (set_deferred: from the end of the physics
                // frame it died in, BodyRoster.OnBodyLayer): a corpse meets the map alone, never a fighter or a wall
                Slide(ref s, ref velocity, world, world.Bodies.OnBodyLayer(s.BodyId, false)); // CATCH-UP guns
                world.Bodies.StepEnds(s.BodyId, V3.From(s.Position), BasisOf(s));
                world.Bodies.Publish(s);
                return s; // CATCH-UP guns
            }
            s.StanceLock = Math.Max(s.StanceLock - Dt, 0.0); // CATCH-UP guns
            if (s.Frozen) // CATCH-UP guns
                s.MoveDir = new GVec2(0f, 0f); // CATCH-UP guns
            // (_think, the weapon's timers and the heal are its owner's, before this step) then rotation.y = aim_yaw and,
            // lying, the body turns toward its goal as far as it fits (fighter.gd _turn_prone). Without bodies_on this is
            // the match server's motion.js stepMove, which leaves the lying body as it lies (the room's bodies.js turns
            // it around the step; the phone's prediction turns its own: MatchPrediction): fighter.gd turns it whatever
            // bodies_on, but without the body rules no pad is on and nothing of the step reads it, so its room queries
            // are not made
            if (s.Stance == Stance.Prone && s.BodiesOn)
                FighterBodies.TurnProne(ref s, world, Dt);
            // fighter.gd `if not is_player`: a bot's body faces its aim; lying, the way it lies (the player's: its frames)
            if (s.BodyFacesLie)
                s.BodyTurn = s.Stance == Stance.Prone ? GMath.Wrapf(s.ProneYaw - s.AimYaw, -Math.PI, Math.PI) : 0.0;
            // rotation.y = aim_yaw (the body's basis: TurnBasis), then _pose_pads() (the lying body's pads where it lies,
            // hung off that basis); flat = Basis(Vector3.UP, aim_yaw): the engine takes the angle as a float
            TurnBasis(ref s);
            world.Bodies.PosePads(s);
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
                        // fighter.gd: if not set_stance(STAND): stance_refused.emit(STAND); a nudge for room stops it
                        // (set_stance: velocity.x = velocity.z = 0)
                        GVec3 before = s.Position;
                        if (!SetStance(ref s, Stance.Stand, world))
                            s.StanceRefused = true;
                        if (!s.Position.Equals(before))
                        {
                            velocity.x = 0f;
                            velocity.z = 0f;
                        }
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
            V3 from = V3.From(s.Position);
            Slide(ref s, ref velocity, world, true); // CATCH-UP guns
            if (s.BodiesOn)
            {
                // fighter.gd: if bodies_on: _keep_apart(from); _keep_out_of_room()
                FighterBodies.KeepApart(ref s, world, from);
                FighterBodies.KeepOutOfRoom(ref s, world);
            }
            FighterBodies.UpdateLean(ref s, world, Dt);
            bool nowFloor = s.OnFloor; // CATCH-UP guns
            if (s.WasAir && nowFloor) // CATCH-UP guns
            {
                s.Landed = true; // CATCH-UP guns
                s.LandDrop = s.PeakY - s.Position.y; // CATCH-UP guns
            }
            if (nowFloor) // CATCH-UP guns
                s.PeakY = s.Position.y; // CATCH-UP guns
            s.WasAir = !nowFloor; // CATCH-UP guns
            world.Bodies.StepEnds(s.BodyId, V3.From(s.Position), BasisOf(s));
            world.Bodies.Publish(s);
            return s; // CATCH-UP guns
        }

        /// <summary>
        /// fighter.gd's `rotation.y = aim_yaw` on a body whose last move_and_slide set its transform since the last one:
        /// Node3D reads the scale back from the basis the last tick left (Basis::get_scale: the columns' lengths) and
        /// builds the basis from the Euler angle and that scale (set_euler_scale). A turned basis' columns are a little
        /// short of 1 in floats (at -PI/4 the first tick's cos 0.70710677 becomes 0.70710671 the next): the engine meets
        /// the body through that basis (BasisOf).
        /// </summary>
        internal static void TurnBasis(ref FighterMotionState s)
        {
            float sx = 1f, sz = 1f;     // (never turned yet: the node's identity basis, scale 1)
            if (s.BasisSx != 0f)
                BasisOf(s).ScaleXZ(out sx, out sz);
            s.BasisYaw = (float)s.AimYaw;
            s.BasisSx = sx;
            s.BasisSz = sz;
        }

        /// <summary>The body's basis as the engine has it: its last rotation.y's (TurnBasis), or the identity before any.</summary>
        internal static GodotBasis BasisOf(in FighterMotionState s) =>
            s.BasisSx == 0f ? GodotBasis.Identity : GodotBasis.FromYawScaled(s.BasisYaw, s.BasisSx, s.BasisSz);

        // move_and_slide() on the body the state describes, and the state after it; `solid`: the body is on the fighters'
        // layer with its whole collision_mask (alive, or dead since this physics frame began: BodyRoster.OnBodyLayer)
        static void Slide(ref FighterMotionState s, ref V3 velocity, MotionWorld world, bool solid)
        {
            GodotBody body = world.Body;
            double h = StanceHeight(s.Stance);
            body.Pos = V3.From(s.Position);
            body.SelfId = s.BodyId;
            // fighter.gd's collision_mask: LAYER_WORLD | LAYER_BODY | LAYER_SHIELD; a dead body's LAYER_WORLD alone
            // (die(): "nothing collides with it any more"), so a corpse is never shoved by a fighter or a wall
            body.Mask = solid ? MotionWorld.BodyMask : MotionWorld.LayerWorld;
            if (s.Stance != Stance.Prone)
                body.Mask |= MotionWorld.LayerStep;     // (the pallets' low steps: MapSteps)
            // fighter.gd's move_and_slide meets the other fighters' capsules too (LAYER_BODY in its collision_mask), where
            // the engine has them (BodyRoster.EngineAt: where the last physics step left them, turned as it left them);
            // without bodies_on it is the match server's motion.js step, the capsule's against the map alone
            body.MeetsBodies = s.BodiesOn && solid;
            // the engine tests the capsule through the body's basis (rotation.y = aim_yaw every living tick before
            // move_and_slide: TurnBasis; a dead fighter keeps the last one)
            body.Basis = BasisOf(s);
            // and its prone pads with the capsule (fighter.gd _pose_pads, just before: the body's shapes 1 .. 3)
            body.PadCount = FighterBodies.PosePads(s, body.PadLocal);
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
