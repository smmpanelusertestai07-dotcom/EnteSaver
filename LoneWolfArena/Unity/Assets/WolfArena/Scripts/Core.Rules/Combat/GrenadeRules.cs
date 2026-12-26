// Combat lane: scripts/grenade.gd's numbers on main (041233d; the file's last commit 65f9cbc), engine-free: the fuse,
// the blast (blast_at) and the ball; fighter.gd's throw (THROW_RELEASE, grenade_launch(), _release_grenade's throw at a
// point for the bots); player.gd's wall_distance() and grenade_arc()'s step; and how a Godot RigidBody3D flies: the
// world's default damping (physics/3d/default_linear_damp and default_angular_damp, 0.1: project.godot sets none) taken
// off the velocity before the gravity is added (GodotBody3D integrate_forces), where Unity's Rigidbody has none, and
// its continuous collision detection (CcdFast, CcdVelocity). Golden: Goldens/Combat/grenade.json (make_grenade.gd);
// tests: Tests/Core.Rules/Combat/GrenadeGoldenTests.cs.
// CcdFast and CcdVelocity are the velocity rule of GodotBodyPair3D::_test_ccd of the Godot Engine 4.7.2
// (servers/physics_3d/godot_body_pair_3d.cpp). Ported from the Godot Engine; altered from the original: C#, a ball only.
// Godot Engine: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan
// Linietsky, Ariel Manzur. MIT licence (Expat): the copyright lines and the licence text go with the game
// (Assets/WolfArena/Licences.txt).
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// grenade.gd: "Thrown frag grenade with a fuse; damages fighters in radius with line of sight. The blast (the
    /// reference's February 2025 update: at least 60 anywhere in the blast, and the level 2 vest stops a quarter of it,
    /// Weapons.VEST_EXPLOSION): from MAX_DAMAGE at the centre down to MIN_DAMAGE at 5 m and on to RADIUS. It goes out as a
    /// body hit x Weapons.blast_mult (the vest then leaves three quarters of the blast), so through the vest: 97.5 at the centre as
    /// always, 45 at the edge."
    /// </summary>
    public static class GrenadeRules
    {
        public const double FUSE = 3.0;
        public const double RADIUS = 6.0;
        public const double MAX_DAMAGE = 130.0;     // at the centre
        public const double MIN_DAMAGE = 60.0;      // from MIN_FROM m to RADIUS
        public const double MIN_FROM = 5.0;

        /// <summary>What a blast takes off a shield wall within RADIUS (take_explosion(250.0)).</summary>
        public const double WALL_DAMAGE = 250.0;

        /// <summary>The camera shake a blast starts (arena.gd shake_camera(pos, 1.0): less with the distance, none from SHAKE_RANGE m).</summary>
        public const double SHAKE = 1.0;
        public const double SHAKE_RANGE = 25.0;

        /// <summary>The blast's centre over the ball (global_position + Vector3.UP * 0.25).</summary>
        public const float BLAST_LIFT = 0.25f;

        /// <summary>The ball: SphereShape3D radius, mass, its PhysicsMaterial (bounce, friction).</summary>
        public const float BALL_RADIUS = 0.07f;
        public const float MASS = 0.45f;
        public const float BOUNCE = 0.35f;
        public const float FRICTION = 0.8f;

        /// <summary>_ready: angular_velocity, each axis randf_range(-SPIN, SPIN) rad/s.</summary>
        public const double SPIN = 8.0;

        /// <summary>The world's default damping of a RigidBody3D (linear, angular; 1/s) and its gravity (m/s²).</summary>
        public const double LINEAR_DAMP = 0.1;
        public const double ANGULAR_DAMP = 0.1;
        public const double GRAVITY = 9.8;

        /// <summary>fighter.gd grenade_launch(): ahead of the eyes and to the right, the throw's speed, its lift, the share of the run it carries.</summary>
        public const double LAUNCH_AHEAD = 0.6;
        public const double LAUNCH_SIDE = 0.25;
        public const double LAUNCH_SPEED = 17.0;
        public const double LAUNCH_LIFT = 4.0;
        public const double LAUNCH_CARRY = 0.5;

        /// <summary>_release_grenade's throw at a point (bots): its flight time (flat metres / AIM_SPEED, within AIM_T_MIN..AIM_T_MAX s) and its top speed.</summary>
        public const double AIM_SPEED = 13.0;
        public const double AIM_T_MIN = 0.5;
        public const double AIM_T_MAX = 1.6;
        public const float AIM_MAX_SPEED = 22f;

        /// <summary>player.gd grenade_arc(): its step (s) and its most steps.</summary>
        public const double ARC_DT = 1.0 / 30.0;
        public const int ARC_STEPS = 90;

        /// <summary>
        /// blast_at(d): the damage a fighter `d` metres from the blast gets, before the armour (as sent online): 0 past
        /// RADIUS.
        /// </summary>
        public static double BlastAt(double d)
        {
            if (d > RADIUS)
                return 0.0;
            return GMath.Lerp(MAX_DAMAGE, MIN_DAMAGE, GMath.Clampf(d / MIN_FROM, 0.0, 1.0)) * Weapons.BlastMult();
        }

        /// <summary>
        /// fighter.gd grenade_launch(): where a grenade thrown along the aim now leaves the hand and how fast, from the eyes
        /// (eye_position()), the aim (aim_forward()), the body's right (global_basis.x) and its velocity: [eye + dir x 0.6
        /// + right x 0.25, dir x 17 + UP x 4 + (velocity.x, 0, velocity.z) x 0.5]. Godot space, float32 as Godot's.
        /// </summary>
        public static void Launch(GVec3 eye, GVec3 forward, GVec3 right, GVec3 velocity, out GVec3 position, out GVec3 speed)
        {
            position = eye + forward * (float)LAUNCH_AHEAD + right * (float)LAUNCH_SIDE;
            speed = forward * (float)LAUNCH_SPEED + GVec3.UP * (float)LAUNCH_LIFT + new GVec3(velocity.x, 0f, velocity.z) * (float)LAUNCH_CARRY;
        }

        /// <summary>
        /// _release_grenade's throw at `target` from `from` (the grenade's place): the flight time from the flat distance
        /// (clampf(flat / 13, 0.5, 1.6)) and the velocity that lands it there under `gravity` x `gravityScale`, at most
        /// 22 m/s: (to / t + UP x 0.5 x grav x t).limit_length(22). Godot space.
        /// </summary>
        public static GVec3 AimedVelocity(GVec3 from, GVec3 target, double gravity = GRAVITY, double gravityScale = 1.0)
        {
            GVec3 to = target - from;
            double flat = new GVec2(to.x, to.z).Length();
            double t = GMath.Clampf(flat / AIM_SPEED, AIM_T_MIN, AIM_T_MAX);
            double grav = gravity * gravityScale;
            // (GDScript's Vector3.UP * 0.5 * grav * t: each product a Vector3 times a float32)
            return (to / (float)t + GVec3.UP * 0.5f * (float)grav * (float)t).LimitLength(AIM_MAX_SPEED);
        }

        /// <summary>player.gd wall_distance(): how far ahead the wall in hand goes: nearer looking down, farther looking up.</summary>
        public static double WallDistance(double aimPitch) => GMath.Clampf(2.2 + GMath.RadToDeg(aimPitch) * 0.05, 1.2, 3.4);

        /// <summary>
        /// One step of grenade_arc(): v = (v + g x dt) x max(1 - damp x dt, 0), g = DOWN x gravity (float32 as Godot's).
        /// </summary>
        public static GVec3 ArcStep(GVec3 v, double dt, double gravity = GRAVITY, double damp = LINEAR_DAMP)
        {
            GVec3 g = GVec3.DOWN * (float)gravity;
            return (v + g * (float)dt) * (float)Math.Max(1.0 - damp * dt, 0.0);
        }

        /// <summary>
        /// The factor a Godot body's velocity keeps over a physics step of `dt` s at `damp` (1/s): 1 - dt x damp, not
        /// below 0 (GodotBody3D integrate_forces: the damping is taken off before the step's gravity is added).
        /// </summary>
        public static double DampFactor(double dt, double damp) => Math.Max(1.0 - dt * damp, 0.0);

        /// <summary>
        /// The ball's continuous collision detection (grenade.gd: continuous_cd = true), Godot's
        /// (GodotBodyPair3D::_test_ccd): a step that carries the ball farther than CCD_FAST of its size (its diameter
        /// along the motion) casts a segment along the motion from its leading point, backed up CCD_BACK of the motion,
        /// against each thing it does not touch yet; a hit sets the velocity to the motion's direction x (the leading
        /// point's distance to the hit + CCD_INTO of its size) / the step, so it arrives just within what it met and the
        /// next step's contact bounces it off.
        /// </summary>
        public const double CCD_FAST = 0.3;
        public const double CCD_BACK = 0.1;
        public const double CCD_INTO = 0.01;

        /// <summary>The ball's size along any motion (a sphere's projected range): its diameter.</summary>
        public const float BALL_SIZE = 2f * BALL_RADIUS;

        /// <summary>Whether a step's motion this long (m) is fast enough to test (more than CCD_FAST of the ball's size).</summary>
        public static bool CcdFast(double motionLength) => motionLength > BALL_SIZE * CCD_FAST;

        /// <summary>
        /// The velocity a CCD hit sets (Godot space or Unity's alike): `direction` (the motion's, unit) x (`hitDistance`,
        /// the leading point's distance to the hit, + CCD_INTO of the ball's size) / `dt`, in float32 as Godot's.
        /// </summary>
        public static GVec3 CcdVelocity(GVec3 direction, double hitDistance, double dt)
        {
            float length = (float)hitDistance + BALL_SIZE * (float)CCD_INTO;
            return direction * length / (float)dt;
        }
    }
}
