// Brain lane: Assets/WolfArena/Scripts/Core.Rules/BotSteer.cs, assembly WolfArena.Core.Rules (engine-free). The sums of
// scripts/bot.gd on main (b2353d6; the file's last commit 3508844) that its brain does on the bot's own frame: the facing
// _perceive reads (-global_basis.z, the body turned to aim_yaw), whether it looks for its target at all (_perceive's
// range, field of view and alert, before the line of sight), how far it hears (hear), the stick for a direction in the
// world (_set_move_world) and the stick held off a closing zone's edge (_zone_clamp_move). Basis(Vector3.UP, aim_yaw) is
// Godot's in float32: set_axis_angle's rows for the Y axis and invert()'s cofactors. The Unity Bot (Bot.Brain.cs,
// Bot.Move.cs) calls these; BotSteerTests checks them.
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// bot.gd's steering and noticing sums, as pure functions (Godot space, Godot's float32 vectors; a GDScript float is
    /// a double).
    public static class BotSteer
    {
        /// m: _perceive looks no farther for its target's chest.
        public const double SIGHT_M = 85.0;
        /// Degrees: _perceive's field of view each side of the facing.
        public const double FOV_DEG = 70.0;
        /// m: _perceive notices its target this close whichever way it faces.
        public const double NEAR_M = 6.0;
        /// s: _perceive is alerted while it saw its target in the last this many seconds ...
        public const double ALERT_SEEN_S = 4.0;
        /// s: ... or was hit by an enemy in the last this many.
        public const double ALERT_HIT_S = 3.0;
        /// m: hear's range for a sound of loudness 1 before configure (p.get("hear", 40.0)).
        public const double HEAR_DEFAULT_M = 40.0;
        /// m/s: a move this short stands still (_set_move_world).
        public const double MOVE_MIN = 0.05;
        /// _zone_clamp_move: a stick shorter than this is left alone ...
        public const double CLAMP_STICK_MIN = 0.05;
        /// m: ... and so is a bot nearer the centre than this, or more than ZONE_CLAMP_IN inside the edge.
        public const double CLAMP_CENTRE_M = 0.1;
        public const double ZONE_CLAMP_IN = 2.0;
        /// The lean back in (_zone_clamp_move: the outward part dropped, and this much more).
        public const double ZONE_LEAN = 0.35;

        /// -global_basis.z of a body turned to `yaw` (rotation.y = aim_yaw, Basis.from_euler YXZ with x = z = 0): where
        /// the bot faces, flat.
        public static GVec3 Facing(double yaw)
        {
            float a = (float)yaw;
            float c = MathF.Cos(a), s = MathF.Sin(a);
            // the basis' z column is (s, 0, c)
            return new GVec3(-s, -0f, -c);
        }

        /// Basis(Vector3.UP, yaw) * v (set_axis_angle's rows for the Y axis: (c, 0, s), (0, 1, 0), (-s, 0, c)).
        public static GVec3 RotY(double yaw, GVec3 v)
        {
            float a = (float)yaw;
            float c = MathF.Cos(a), s = MathF.Sin(a);
            return new GVec3(
                (float)((float)((float)(c * v.x) + (float)(0f * v.y)) + (float)(s * v.z)),
                (float)((float)((float)(0f * v.x) + (float)(1f * v.y)) + (float)(0f * v.z)),
                (float)((float)((float)(-s * v.x) + (float)(0f * v.y)) + (float)(c * v.z)));
        }

        /// Basis(Vector3.UP, yaw).inverse() * v: Godot's invert() of those rows (cofactors over the determinant, in
        /// float32), not their transpose.
        public static GVec3 InvRotY(double yaw, GVec3 v)
        {
            float a = (float)yaw;
            float c = MathF.Cos(a), s = MathF.Sin(a);
            float ns = -s;
            // the rows (r00 r01 r02 / r10 r11 r12 / r20 r21 r22) = (c 0 s / 0 1 0 / -s 0 c)
            float co0 = (float)((float)(1f * c) - (float)(0f * 0f));
            float co1 = (float)((float)(0f * ns) - (float)(0f * c));
            float co2 = (float)((float)(0f * 0f) - (float)(1f * ns));
            float det = (float)((float)((float)(c * co0) + (float)(0f * co1)) + (float)(s * co2));
            float k = 1f / det;
            float i00 = co0 * k, i01 = (float)((float)(s * 0f) - (float)(0f * c)) * k, i02 = (float)((float)(0f * 0f) - (float)(s * 1f)) * k;
            float i10 = co1 * k, i11 = (float)((float)(c * c) - (float)(s * ns)) * k, i12 = (float)((float)(s * 0f) - (float)(c * 0f)) * k;
            float i20 = co2 * k, i21 = (float)((float)(0f * ns) - (float)(c * 0f)) * k, i22 = (float)((float)(c * 1f) - (float)(0f * 0f)) * k;
            return new GVec3(
                (float)((float)((float)(i00 * v.x) + (float)(i01 * v.y)) + (float)(i02 * v.z)),
                (float)((float)((float)(i10 * v.x) + (float)(i11 * v.y)) + (float)(i12 * v.z)),
                (float)((float)((float)(i20 * v.x) + (float)(i21 * v.y)) + (float)(i22 * v.z)));
        }

        /// _perceive's first tests, before the line of sight: whether the bot at `eye` (eye_position()) facing `yaw` (the
        /// body's, rotation.y) looks for a target whose chest is at `chest`: within SIGHT_M, and in its field of view
        /// (FOV_DEG each side), or alerted (`sinceSeen` s since it last saw it under ALERT_SEEN_S, or `sinceHit` s since
        /// an enemy hit it under ALERT_HIT_S), or within NEAR_M.
        public static bool Looks(double yaw, GVec3 eye, GVec3 chest, double sinceSeen, double sinceHit)
        {
            GVec3 to = chest - eye;
            float dist = to.Length();
            if (dist > SIGHT_M)
                return false;
            bool inFov = Facing(yaw).AngleTo(to / (float)GMath.Maxf(dist, 0.01)) < GMath.DegToRad(FOV_DEG);
            bool alerted = sinceSeen < ALERT_SEEN_S || sinceHit < ALERT_HIT_S;
            return inFov || alerted || dist <= NEAR_M;
        }

        /// hear(pos, loudness)'s range test: a sound at `pos` reaches the bot at `position` when within `hear` (the level's
        /// "hear", HEAR_DEFAULT_M before configure) x `loudness`.
        public static bool Hears(GVec3 position, GVec3 pos, double hear, double loudness) =>
            position.DistanceTo(pos) <= hear * loudness;

        /// _set_move_world(dir): the stick (move_dir: x right, y forward) that moves the bot facing `yaw` along `dir`
        /// (flat; its length does not matter), zero for a direction shorter than MOVE_MIN.
        public static GVec2 MoveFor(double yaw, GVec3 dir)
        {
            if (dir.Length() < MOVE_MIN)
                return GVec2.ZERO;
            dir = dir.Normalized();
            GVec3 local = InvRotY(yaw, dir);
            return new GVec2(local.x, -local.z);
        }

        /// _zone_clamp_move()'s sums once the zone closes (its phase and state are the caller's): the stick `move` of the
        /// bot at `position` facing `yaw`, with the zone's centre `center` and radius `radius`; a bot within
        /// ZONE_CLAMP_IN of the edge (or past it) never steps outward: the outward part of its move is dropped and it
        /// leans ZONE_LEAN back in, the stick held to length 1. Anything else keeps `move`.
        public static GVec2 ZoneClamp(GVec2 move, double yaw, GVec3 position, GVec3 center, double radius)
        {
            if (move.Length() < CLAMP_STICK_MIN)
                return move;
            var outDir = new GVec3((float)((double)position.x - center.x), 0f, (float)((double)position.z - center.z));
            float flat = outDir.Length();
            if (flat < CLAMP_CENTRE_M || flat < radius - ZONE_CLAMP_IN)
                return move;
            outDir /= flat;
            GVec3 world = RotY(yaw, new GVec3(move.x, 0f, -move.y));
            float radial = world.Dot(outDir);
            if (radial > 0.0)
            {
                world -= outDir * (float)(radial + ZONE_LEAN);
                GVec3 local = InvRotY(yaw, world);
                return new GVec2(local.x, -local.z).LimitLength(1f);
            }
            return move;
        }
    }
}
