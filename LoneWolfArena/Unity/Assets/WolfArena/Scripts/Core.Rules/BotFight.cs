// Brain lane: Assets/WolfArena/Scripts/Core.Rules/BotFight.cs, assembly WolfArena.Core.Rules (engine-free). The sums
// of scripts/bot.gd's fight on main (b2353d6; the file's last commit 3508844) that need no world: _aim_and_shoot's aim
// error (how wide, then where it drifts), and _choose_arm's pick of the kit. The Unity Bot (Bot.Fight.cs) runs them;
// BotFightTests and Goldens/Bot/bot_fight.json (Goldens/Bot/make_bot_fight.gd: bot.gd's own lines in Godot) check them.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules
{
    /// bot.gd's fight sums: GDScript floats as doubles, Vector3 as Godot's float32 vectors, the bot's generator drawn in
    /// bot.gd's order.
    public static class BotFight
    {
        /// s: _aim_and_shoot draws a new aim error this often.
        public const double ERR_S = 0.22;
        /// The share of the way the aim error moves to the new one (aim_err.lerp(..., 0.6)).
        public const float ERR_LERP = 0.6f;
        /// s: _engage's strafe holds a side from STRAFE_MIN_S to STRAFE_MAX_S ...
        public const double STRAFE_MIN_S = 0.35;
        public const double STRAFE_MAX_S = 1.2;
        /// ... and flips it at each turn with this chance.
        public const double STRAFE_FLIP = 0.7;
        /// m: with a sniper rifle past this, _engage may go prone (the level's crouch x 1.5).
        public const double PRONE_FAR_M = 18.0;
        /// _engage's step back from a target nearer than the range band (forward is 1).
        public const float BACK_OFF = -0.7f;

        /// <summary>
        /// _aim_and_shoot's err_deg: the level's `error` (degrees), wider while it has tracked the target only a short
        /// while (1 + 1.4 e^(-1.6 trackTime)) and on a moving one (0.75 + 0.12 per m/s of `targetSpeed`, its flat
        /// speed), and 1.1 times on a crouching one.
        /// </summary>
        public static double ErrorDeg(double error, double trackTime, double targetSpeed, bool targetCrouching)
        {
            double e = error * (1.0 + 1.4 * Math.Exp(-trackTime * 1.6)) * (0.75 + targetSpeed / 5.0 * 0.6);
            if (targetCrouching)
                e *= 1.1;
            return e;
        }

        /// <summary>
        /// _aim_and_shoot's next aim_err: err_m = tan(errDeg) x `dist` (the eyes to the aim point), then a random way
        /// (x and z -1..1, y -0.6..0.8, made a unit vector) times err_m times a random share, and aimErr moved ERR_LERP of
        /// the way to it. Four draws of `rng`: x, y, z, the share.
        /// </summary>
        public static GVec3 NextAimErr(GVec3 aimErr, double errDeg, float dist, Pcg32 rng)
        {
            double errM = Math.Tan(GMath.DegToRad(errDeg)) * dist;
            float x = (float)rng.RandfRange(-1, 1);
            float y = (float)rng.RandfRange(-0.6, 0.8);
            float z = (float)rng.RandfRange(-1, 1);
            GVec3 way = new GVec3(x, y, z).Normalized() * (float)errM;
            way = way * (float)rng.Randf();
            return aimErr.Lerp(way, ERR_LERP);
        }

        /// <summary>
        /// _aim_and_shoot's goal: the aim point plus the error; EASY and NORMAL aiming at the chest keep it under the
        /// neck (at most HEAD_CLEAR_M over the chest), so headshots come only from the bursts aimed at the head.
        /// </summary>
        public static GVec3 AimGoal(GVec3 aimPoint, GVec3 aimErr, long difficulty, bool aimHead)
        {
            GVec3 goal = aimPoint + aimErr;
            if (difficulty < 2 && !aimHead)
                goal.y = (float)GMath.Minf(goal.y, aimPoint.y + BotRules.HEAD_CLEAR_M);
            return goal;
        }

        /// A weapon of the kit as _choose_arm reads it.
        public readonly struct Arm
        {
            public readonly int Ammo;
            public readonly int Reserve;
            public readonly bool Reloading;
            /// reload_progress(): 0..1 through the reload (0 when none).
            public readonly double Progress;

            public Arm(int ammo, int reserve, bool reloading, double progress)
            {
                Ammo = ammo;
                Reserve = reserve;
                Reloading = reloading;
                Progress = progress;
            }

            public static Arm Of(WeaponState w) => new Arm(w.Ammo, w.Reserve, w.Reloading, w.ReloadProgress());

            /// No rounds in the magazine nor in reserve, and no reload coming.
            public bool Dry => Ammo <= 0 && Reserve <= 0 && !Reloading;
        }

        /// <summary>
        /// _choose_arm(dist): the slot (Weapons.GUN, FISTS, SIDE) to switch to in a fight with the enemy `dist` m away,
        /// -1 to keep `current`. The gun while it has rounds; its magazine empty with the enemy within SIDEARM_DRAW_M, the
        /// sidearm (`side`; null: the kit has none) instead of a reload in the open, unless the reload is past 60 %; back
        /// to the gun once the sidearm's magazine is empty or the enemy is past SIDEARM_KEEP_M; the fists only when both
        /// are dry.
        /// </summary>
        public static int ChooseArm(int current, Arm gun, Arm? side, double dist)
        {
            bool gunDry = gun.Dry;
            bool sideDry = side == null || side.Value.Dry;
            switch (current)
            {
                case Weapons.SIDE:
                    if (!gunDry && (side == null || side.Value.Ammo <= 0 || dist > BotRules.SIDEARM_KEEP_M))
                        return Weapons.GUN;
                    if (gunDry && sideDry)
                        return Weapons.FISTS;
                    return -1;
                case Weapons.GUN:
                    if (gun.Ammo <= 0 && dist <= BotRules.SIDEARM_DRAW_M && side != null && side.Value.Ammo > 0
                        && !(gun.Reloading && gun.Progress > 0.6))
                        return Weapons.SIDE;
                    if (gunDry)
                        return sideDry ? Weapons.FISTS : Weapons.SIDE;
                    return -1;
                default:
                    if (!gunDry)
                        return Weapons.GUN;
                    if (!sideDry)
                        return Weapons.SIDE;
                    return -1;
            }
        }
    }
}
